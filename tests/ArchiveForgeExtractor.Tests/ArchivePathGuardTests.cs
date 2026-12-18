using ArchiveForgeExtractor.Exceptions;
using ArchiveForgeExtractor.SevenZip.Internal;

namespace ArchiveForgeExtractor.Tests;

[TestClass]
public sealed class ArchivePathGuardTests
{
    private string _root = null!;

    [TestInitialize]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "ArchiveForgeExtractorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void TearDown()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [TestMethod]
    public void ResolvesNormalRelativePathInsideRoot()
    {
        var result = ArchivePathGuard.ResolveInsideRoot(_root, "docs/readme.txt");
        Assert.AreEqual(Path.GetFullPath(Path.Combine(_root, "docs", "readme.txt")), result);
    }

    [TestMethod]
    public void NormalizesHarmlessCurrentDirectorySegmentsCommonInTarArchives()
    {
        var result = ArchivePathGuard.ResolveInsideRoot(_root, "./docs/./readme.txt");
        Assert.AreEqual(Path.GetFullPath(Path.Combine(_root, "docs", "readme.txt")), result);
    }

    [TestMethod]
    public void ResolvesExplicitArchiveRootDirectoryToOutputRoot()
    {
        var result = ArchivePathGuard.ResolveInsideRoot(_root, "./");
        Assert.AreEqual(Path.GetFullPath(_root), result);
    }

    [DataTestMethod]
    [DataRow("../escape.txt")]
    [DataRow("folder/../../escape.txt")]
    [DataRow("C:/Windows/system.ini")]
    [DataRow("//server/share/file.txt")]
    [DataRow("folder/file.txt:secret")]
    [DataRow("CON.txt")]
    [DataRow("CON .txt")]
    [DataRow("CONIN$.txt")]
    [DataRow("COM¹.txt")]
    [DataRow("folder/name.")]
    [DataRow("folder/name ")]
    [DataRow("folder/invalid?.txt")]
    [DataRow("folder/pipe|name.txt")]
    [DataRow("CLOCK$.txt")]
    public void RejectsUnsafeArchivePath(string archivePath)
    {
        Assert.ThrowsException<ArchiveSafetyException>(
            () => ArchivePathGuard.ResolveInsideRoot(_root, archivePath));
    }
}

