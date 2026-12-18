namespace ArchiveForgeExtractor.Exceptions;

/// <summary>Raised when an archive operation violates a configured safety limit or path policy.</summary>
public sealed class ArchiveSafetyException : ArchiveException
{
    public ArchiveSafetyException(string message) : base(message) { }

    public ArchiveSafetyException(string message, Exception innerException) : base(message, innerException) { }
}

