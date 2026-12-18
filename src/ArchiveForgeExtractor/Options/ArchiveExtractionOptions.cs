namespace ArchiveForgeExtractor.Options;

/// <summary>Options shared by directory and entry extraction operations.</summary>
public sealed class ArchiveExtractionOptions
{
    public string? Password { get; init; }
    public bool OverwriteExistingFiles { get; init; }
    public bool PreserveTimestamps { get; init; } = true;
    public ArchiveSafetyLimits? SafetyLimits { get; init; }
    public IProgress<Models.ArchiveProgress>? Progress { get; init; }
    public CancellationToken CancellationToken { get; init; }
}

