namespace ArchiveForgeExtractor.Exceptions;

/// <summary>Raised when no handler in the selected native library recognizes the input.</summary>
public sealed class ArchiveFormatNotSupportedException : ArchiveException
{
    public ArchiveFormatNotSupportedException(string message) : base(message) { }
}

