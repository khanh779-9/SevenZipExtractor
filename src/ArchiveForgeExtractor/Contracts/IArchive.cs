using ArchiveForgeExtractor.Models;
using ArchiveForgeExtractor.Options;

namespace ArchiveForgeExtractor.Contracts;

/// <summary>Provider-neutral read and extraction contract for an archive.</summary>
public interface IArchive : IDisposable
{
    ArchiveFormat Format { get; }
    IReadOnlyList<ArchiveEntry> Entries { get; }

    ArchiveExtractionResult ExtractToDirectory(
        string outputDirectory,
        ArchiveExtractionOptions? options = null);

    /// <summary>
    /// Extracts entries to caller-selected destinations. Returning null skips an entry.
    /// The caller is responsible for validating custom paths and avoiding collisions.
    /// </summary>
    ArchiveExtractionResult Extract(
        Func<ArchiveEntry, string?> outputPathResolver,
        ArchiveExtractionOptions? options = null);

    void ExtractEntryToStream(
        ArchiveEntry entry,
        Stream destination,
        ArchiveExtractionOptions? options = null);

    void ExtractEntryToFile(
        ArchiveEntry entry,
        string destinationPath,
        ArchiveExtractionOptions? options = null);

    ArchiveTestResult Test(ArchiveTestOptions? options = null);
}

