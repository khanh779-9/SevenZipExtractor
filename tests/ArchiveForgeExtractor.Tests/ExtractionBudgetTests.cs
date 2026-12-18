using ArchiveForgeExtractor.Exceptions;
using ArchiveForgeExtractor.Models;
using ArchiveForgeExtractor.Options;
using ArchiveForgeExtractor.SevenZip.Streams;

namespace ArchiveForgeExtractor.Tests;

[TestClass]
public sealed class ExtractionBudgetTests
{
    private static ArchiveEntry Entry(uint index, ulong size, ulong packedSize = 100) => new()
    {
        Index = index,
        Name = $"file-{index}.bin",
        FullPath = $"file-{index}.bin",
        Size = size,
        PackedSize = packedSize
    };

    [TestMethod]
    public void RejectsExpectedTotalBeforeTestModeStarts()
    {
        var budget = new ExtractionBudget(new ArchiveSafetyLimits { MaximumTotalExpandedBytes = 150 });
        var entries = new[] { Entry(0, 100), Entry(1, 100) };

        Assert.ThrowsException<ArchiveSafetyException>(() => budget.EnsureExpectedTotalAllowed(entries));
    }

    [TestMethod]
    public void AllowsExpectedTotalAtLimit()
    {
        var budget = new ExtractionBudget(new ArchiveSafetyLimits { MaximumTotalExpandedBytes = 200 });
        var entries = new[] { Entry(0, 100), Entry(1, 100) };

        Assert.AreEqual(200UL, budget.EnsureExpectedTotalAllowed(entries));
    }

    [TestMethod]
    public void RejectsActualBytesBeyondSingleEntryLimit()
    {
        var budget = new ExtractionBudget(new ArchiveSafetyLimits { MaximumSingleEntryBytes = 5 });

        Assert.ThrowsException<ArchiveSafetyException>(() => budget.AddBytes(Entry(0, 10), 6));
    }

    [TestMethod]
    public void RejectsActualBytesBeyondTotalLimitAcrossEntries()
    {
        var budget = new ExtractionBudget(new ArchiveSafetyLimits { MaximumTotalExpandedBytes = 7 });
        budget.AddBytes(Entry(0, 4), 4);

        Assert.ThrowsException<ArchiveSafetyException>(() => budget.AddBytes(Entry(1, 4), 4));
        Assert.AreEqual(4UL, budget.BytesWritten);
    }

    [TestMethod]
    public void ComputesSelectedEntryBudgetWithoutCountingSkippedEntries()
    {
        var budget = new ExtractionBudget(new ArchiveSafetyLimits { MaximumTotalExpandedBytes = 100 });
        var selected = Entry(0, 100);
        var skipped = Entry(1, 10_000);

        Assert.AreEqual(100UL, budget.EnsureExpectedTotalAllowed(new[] { selected }));
        Assert.AreEqual(0UL, budget.BytesWritten);
    }

    [TestMethod]
    public void RejectsActualCompletedBytesBeyondTestLimit()
    {
        var budget = new ExtractionBudget(new ArchiveSafetyLimits { MaximumTotalExpandedBytes = 150 });

        Assert.ThrowsException<ArchiveSafetyException>(() => budget.EnsureCompletedBytesAllowed(151));
    }

    [TestMethod]
    public void AllowsActualCompletedBytesAtTestLimit()
    {
        var budget = new ExtractionBudget(new ArchiveSafetyLimits { MaximumTotalExpandedBytes = 150 });

        budget.EnsureCompletedBytesAllowed(150);
    }

    [TestMethod]
    public void RejectsHighCompressionRatio()
    {
        var budget = new ExtractionBudget(new ArchiveSafetyLimits { MaximumCompressionRatio = 10 });

        Assert.ThrowsException<ArchiveSafetyException>(() => budget.EnsureEntryAllowed(Entry(0, 1_001, packedSize: 100)));
    }
}

