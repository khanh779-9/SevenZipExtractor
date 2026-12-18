namespace ArchiveForgeExtractor.Options;

/// <summary>Controls how the native archive provider is initialized.</summary>
public sealed class ArchiveOpenOptions
{
    /// <summary>Explicit path to the architecture-matched 7z.dll. Null enables standard path discovery.</summary>
    public string? NativeLibraryPath { get; init; }

    /// <summary>Password used only when an archive has encrypted headers.</summary>
    public string? HeaderPassword { get; init; }

    /// <summary>Leave a caller-provided input stream open when the archive is disposed.</summary>
    public bool LeaveInputStreamOpen { get; init; } = true;

    /// <summary>Maximum number of entries accepted while reading the archive directory.</summary>
    public uint MaximumEntryCount { get; init; } = 1_000_000;

    /// <summary>Maximum number of bytes used when probing native format handlers.</summary>
    public int SignatureProbeLimit { get; init; } = 1024 * 1024;
}

