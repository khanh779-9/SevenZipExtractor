namespace ArchiveForgeExtractor.Options;

/// <summary>Optional limits for processing archives that may be untrusted.</summary>
public sealed class ArchiveSafetyLimits
{
    /// <summary>Zero disables the corresponding limit.</summary>
    public uint MaximumEntries { get; init; }
    public ulong MaximumSingleEntryBytes { get; init; }
    public ulong MaximumTotalExpandedBytes { get; init; }

    /// <summary>Zero disables the compression-ratio check.</summary>
    public double MaximumCompressionRatio { get; init; }

    /// <summary>A conservative profile intended for untrusted input. Adjust to the host application's workload.</summary>
    public static ArchiveSafetyLimits Conservative { get; } = new()
    {
        MaximumEntries = 100_000,
        MaximumSingleEntryBytes = 8UL * 1024 * 1024 * 1024,
        MaximumTotalExpandedBytes = 32UL * 1024 * 1024 * 1024,
        MaximumCompressionRatio = 1_000
    };
}

