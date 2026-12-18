namespace ArchiveForgeExtractor.Models;

/// <summary>Progress information reported by an archive operation.</summary>
public sealed record ArchiveProgress(
    ulong CompletedBytes,
    ulong? TotalBytes,
    string? CurrentEntry = null)
{
    public double? Percentage => TotalBytes is > 0
        ? Math.Clamp((double)CompletedBytes / TotalBytes.Value * 100d, 0d, 100d)
        : null;
}

