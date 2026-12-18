namespace ArchiveForgeExtractor.Options;

/// <summary>Options for testing the integrity of archive entries without writing files.</summary>
public sealed class ArchiveTestOptions
{
    public string? Password { get; init; }
    public ArchiveSafetyLimits? SafetyLimits { get; init; }
    public IProgress<Models.ArchiveProgress>? Progress { get; init; }
    public CancellationToken CancellationToken { get; init; }
}

