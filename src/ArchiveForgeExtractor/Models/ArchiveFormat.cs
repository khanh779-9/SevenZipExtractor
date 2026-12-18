namespace ArchiveForgeExtractor.Models;

/// <summary>A format handler reported by the active archive provider.</summary>
public sealed record ArchiveFormat
{
    public required string Name { get; init; }
    public required Guid ClassId { get; init; }
    public IReadOnlyList<string> Extensions { get; init; } = Array.Empty<string>();
}

