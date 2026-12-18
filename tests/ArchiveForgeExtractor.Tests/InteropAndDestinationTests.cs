using System.Runtime.InteropServices;
using ArchiveForgeExtractor.Exceptions;
using ArchiveForgeExtractor.SevenZip;
using ArchiveForgeExtractor.SevenZip.Callbacks;
using ArchiveForgeExtractor.SevenZip.Interop;
using ArchiveForgeExtractor.SevenZip.Internal;
using ArchiveForgeExtractor.SevenZip.Native;
using ArchiveForgeExtractor.SevenZip.Streams;

namespace ArchiveForgeExtractor.Tests;

[TestClass]
public sealed class InteropAndDestinationTests
{
    [TestMethod]
    public void PropVariantUsesPointerWidthSpecificNativeSize()
    {
        var expected = IntPtr.Size == 8 ? 24 : 16;
        Assert.AreEqual(expected, Marshal.SizeOf<NativePropVariant>());
    }

    [TestMethod]
    public void RejectsAFilePathThatIsAlsoAnAncestorDirectory()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ArchiveForgeExtractorCollision"));
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(root, "node"),
            Path.Combine(root, "node", "child.txt")
        };
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(root, "node")
        };

        Assert.ThrowsException<ArchiveException>(
            () => SevenZipArchive.ValidateNoFileDirectoryCollisions(files, directories));
    }
    [TestMethod]
    public void TreatsOnlySOkAsSuccessForNativeOperations()
    {
        SevenZipNativeLibrary.ThrowForNonZeroHResult(0, "expected success");
        Assert.ThrowsException<ArchiveException>(() =>
            SevenZipNativeLibrary.ThrowForNonZeroHResult(1, "S_FALSE is not success for this operation"));
    }

    [TestMethod]
    public void OpenCallbackRequiresPasswordOnlyWhenOneIsConfigured()
    {
        var noPassword = new ArchiveOpenCallback(null);
        Assert.AreEqual(unchecked((int)0x80004004), noPassword.CryptoGetTextPassword(out var missing));
        Assert.AreEqual(string.Empty, missing);

        var withPassword = new ArchiveOpenCallback("test-secret");
        Assert.AreEqual(0, withPassword.CryptoGetTextPassword(out var supplied));
        Assert.AreEqual("test-secret", supplied);
    }

    [TestMethod]
    public void MapsNativeOperationResultValuesToThePublishedSevenZipAbi()
    {
        Assert.AreEqual(4, (int)NativeOperationResult.Unavailable);
        Assert.AreEqual(5, (int)NativeOperationResult.UnexpectedEnd);
        Assert.AreEqual(6, (int)NativeOperationResult.DataAfterEnd);
        Assert.AreEqual(7, (int)NativeOperationResult.IsNotArchive);
        Assert.AreEqual(8, (int)NativeOperationResult.HeadersError);
        Assert.AreEqual(9, (int)NativeOperationResult.WrongPassword);
    }

    [TestMethod]
    public void RejectsNativeWritesLargerThanTheMarshalledBuffer()
    {
        using var destination = new MemoryStream();
        Exception? failure = null;
        var adapter = new SevenZipOutputStreamAdapter(
            destination,
            exception => failure = exception,
            () => failure,
            CancellationToken.None);

        var hresult = adapter.Write(new byte[] { 0x01, 0x02 }, 3, out var processed);

        Assert.IsTrue(hresult < 0);
        Assert.AreEqual(0u, processed);
        Assert.IsInstanceOfType<InvalidDataException>(failure);
        Assert.AreEqual(0, destination.Length);
    }

    [TestMethod]
    public void CapturesFirstNativeEntryFailureForCrcAndPasswordErrors()
    {
        var budget = new ExtractionBudget(null);
        var callback = new ArchiveExtractCallback(
            destinations: null,
            entries: new Dictionary<uint, ArchiveForgeExtractor.Models.ArchiveEntry>(),
            budget: budget,
            password: null,
            overwrite: false,
            progress: null,
            cancellationToken: CancellationToken.None);

        callback.SetOperationResult(NativeOperationResult.CrcError);
        callback.SetOperationResult(NativeOperationResult.WrongPassword);

        Assert.AreEqual<NativeOperationResult?>(NativeOperationResult.CrcError, callback.OperationResult);
        callback.Dispose();
    }

    [TestMethod]
    public void RollsBackPreviouslyCommittedFilesWhenALaterCommitFails()
    {
        var root = Path.Combine(Path.GetTempPath(), "ArchiveForgeExtractorRollback", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var firstStage = Path.Combine(root, "first.stage");
            var secondStage = Path.Combine(root, "second.stage");
            var firstDestination = Path.Combine(root, "first.txt");
            var secondDestination = Path.Combine(root, "blocked-directory");
            Directory.CreateDirectory(secondDestination);
            File.WriteAllText(firstStage, "new-content");
            File.WriteAllText(secondStage, "second-content");
            File.WriteAllText(firstDestination, "original-content");

            var staged = new Dictionary<uint, string>
            {
                [0] = firstStage,
                [1] = secondStage
            };
            var destinations = new Dictionary<uint, string>
            {
                [0] = firstDestination,
                [1] = secondDestination
            };

            Assert.ThrowsException<IOException>(() => SevenZipArchive.CommitStagedFiles(
                staged,
                destinations,
                overwrite: true,
                safeRoot: null));

            Assert.AreEqual("original-content", File.ReadAllText(firstDestination));
            Assert.IsTrue(Directory.Exists(secondDestination));
            Assert.IsFalse(Directory.EnumerateFiles(root, "*.bak", SearchOption.TopDirectoryOnly).Any());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [TestMethod]
    public void DetectsCommonArchiveMagicWithoutRelyingOnFileExtension()
    {
        Assert.AreEqual("7z", ArchiveSignatureDetector.Detect([0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C])![0]);
        Assert.AreEqual("Rar5", ArchiveSignatureDetector.Detect([0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00])![0]);
        Assert.AreEqual("gzip", ArchiveSignatureDetector.Detect([0x1F, 0x8B, 0x08])![0]);
        Assert.AreEqual("Lzh", ArchiveSignatureDetector.Detect("-lh5-"u8)![0]);
        Assert.AreEqual("vhd", ArchiveSignatureDetector.Detect("conectix"u8)![0]);
        Assert.AreEqual("flv", ArchiveSignatureDetector.Detect("FLV"u8)![0]);
        Assert.AreEqual("swf", ArchiveSignatureDetector.Detect("CWS"u8)![0]);
        Assert.IsNull(ArchiveSignatureDetector.Detect([0x00, 0x00, 0x00, 0x00]));
    }

    [TestMethod]
    public void DetectsVhdAndDmgTrailerSignatures()
    {
        using var vhd = new MemoryStream(new byte[1024]);
        vhd.Position = 0;
        var vhdBytes = vhd.ToArray();
        System.Text.Encoding.ASCII.GetBytes("conectix").CopyTo(vhdBytes, 512);
        using var vhdWithFooter = new MemoryStream(vhdBytes);
        Assert.AreEqual("vhd", ArchiveSignatureDetector.DetectTrailer(vhdWithFooter, vhdWithFooter.Length)![0]);

        var dmgBytes = new byte[1024];
        System.Text.Encoding.ASCII.GetBytes("koly").CopyTo(dmgBytes, 512);
        using var dmgWithFooter = new MemoryStream(dmgBytes);
        Assert.AreEqual("dmg", ArchiveSignatureDetector.DetectTrailer(dmgWithFooter, dmgWithFooter.Length)![0]);
    }

    [TestMethod]
    public void DetectsTarAndIsoSignaturesAtTheirDefinedOffsets()
    {
        var tar = new byte[512];
        System.Text.Encoding.ASCII.GetBytes("ustar").CopyTo(tar, 257);
        Assert.AreEqual("tar", ArchiveSignatureDetector.Detect(tar)![0]);

        var iso = new byte[0x8006];
        System.Text.Encoding.ASCII.GetBytes("CD001").CopyTo(iso, 0x8001);
        Assert.AreEqual("iso", ArchiveSignatureDetector.Detect(iso)![0]);
    }

}

