namespace ArchiveForgeExtractor.Models;

/// <summary>Summary of an extraction operation.</summary>
public sealed record ArchiveExtractionResult(
    int ExtractedFiles,
    int CreatedDirectories,
    int SkippedEntries,
    ulong BytesWritten);

