using System.IO.Compression;
using System.Text;
using ArchiveForgeExtractor.Options;
using ArchiveForgeExtractor.SevenZip;

namespace ArchiveForgeExtractor.Tests;

[TestClass]
public sealed class ArchiveIntegrationTests
{
    [TestMethod]
    public void ListsTestsAndExtractsThroughFileStreamAndCustomDestinations()
    {
        var nativeLibrary = Environment.GetEnvironmentVariable("ArchiveForgeExtractor_7Z_DLL");
        if (string.IsNullOrWhiteSpace(nativeLibrary) || !File.Exists(nativeLibrary))
        {
            Assert.Inconclusive("Set ArchiveForgeExtractor_7Z_DLL to the architecture-matched 7z.dll to run native integration tests.");
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), "ArchiveForgeExtractorIntegration", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        var archivePath = Path.Combine(tempRoot, "sample.zip");
        var outputPath = Path.Combine(tempRoot, "output");
        var customOutputPath = Path.Combine(tempRoot, "custom-output");
        const string expectedText = "ArchiveForgeExtractor integration fixture";
        var options = new ArchiveOpenOptions { NativeLibraryPath = nativeLibrary };

        try
        {
            using (var file = new FileStream(archivePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: false))
            using (var writer = new StreamWriter(zip.CreateEntry("nested/hello.txt").Open(), Encoding.UTF8))
            {
                writer.Write(expectedText);
            }

            using (var archive = SevenZipArchive.Open(archivePath, options))
            {
                Assert.IsTrue(archive.Entries.Any(entry =>
                    entry.FullPath.Replace('\\', '/').EndsWith("nested/hello.txt", StringComparison.OrdinalIgnoreCase)));
                Assert.AreEqual(1, archive.Test().TestedEntries);

                var extracted = archive.ExtractToDirectory(outputPath, new ArchiveExtractionOptions
                {
                    SafetyLimits = ArchiveSafetyLimits.Conservative
                });
                Assert.AreEqual(1, extracted.ExtractedFiles);
                Assert.AreEqual(expectedText, File.ReadAllText(Path.Combine(outputPath, "nested", "hello.txt")).TrimStart('\uFEFF'));

                var skipped = archive.ExtractToDirectory(outputPath, new ArchiveExtractionOptions
                {
                    OverwriteExistingFiles = false
                });
                Assert.AreEqual(1, skipped.SkippedEntries);

                var entry = archive.Entries.Single(item => !item.IsDirectory);
                using (var memory = new MemoryStream())
                {
                    archive.ExtractEntryToStream(entry, memory);
                    Assert.AreEqual(expectedText, Encoding.UTF8.GetString(memory.ToArray()).TrimStart('\uFEFF'));
                }

                var singleFilePath = Path.Combine(tempRoot, "single", "hello.txt");
                archive.ExtractEntryToFile(entry, singleFilePath);
                Assert.AreEqual(expectedText, File.ReadAllText(singleFilePath).TrimStart('\uFEFF'));

                var custom = archive.Extract(item => item.IsDirectory
                    ? null
                    : Path.Combine(customOutputPath, "renamed.txt"));
                Assert.AreEqual(1, custom.ExtractedFiles);
                Assert.AreEqual(expectedText, File.ReadAllText(Path.Combine(customOutputPath, "renamed.txt")).TrimStart('\uFEFF'));
            }

            using var inputStream = File.OpenRead(archivePath);
            using (var streamArchive = SevenZipArchive.Open(inputStream, options: options))
            {
                Assert.AreEqual(1, streamArchive.Entries.Count);
            }
            Assert.IsTrue(inputStream.CanRead, "The input stream should remain caller-owned by default.");
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

}

