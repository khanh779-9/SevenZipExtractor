namespace ArchiveForgeExtractor.Models;

/// <summary>Metadata for a single item stored in an archive.</summary>
public sealed record ArchiveEntry
{
    public required uint Index { get; init; }
    public required string Name { get; init; }
    public string FullPath { get; init; } = string.Empty;
    public bool IsDirectory { get; init; }
    public ulong Size { get; init; }
    public ulong PackedSize { get; init; }
    public DateTimeOffset? CreationTime { get; init; }
    public DateTimeOffset? LastWriteTime { get; init; }
    public DateTimeOffset? LastAccessTime { get; init; }
    public uint? Crc32 { get; init; }
    public uint? Attributes { get; init; }
    public bool IsEncrypted { get; init; }
    public bool IsSolid { get; init; }
    public bool IsAnti { get; init; }
    public ulong? DictionarySize { get; init; }
    public string? Type { get; init; }
    public string? FileSystem { get; init; }
    public string? User { get; init; }
    public string? Group { get; init; }
    public uint? Block { get; init; }
    public ulong? Position { get; init; }
    public string? Prefix { get; init; }
    public bool IsSplitBefore { get; init; }
    public bool IsSplitAfter { get; init; }
    public string? Comment { get; init; }
    public string? CompressionMethod { get; init; }
    public string? HostOperatingSystem { get; init; }
}

