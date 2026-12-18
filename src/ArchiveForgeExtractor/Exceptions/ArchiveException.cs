namespace ArchiveForgeExtractor.Exceptions;

/// <summary>Base exception for archive access and extraction failures.</summary>
public class ArchiveException : Exception
{
    public ArchiveException(string message) : base(message) { }
    public ArchiveException(string message, Exception innerException) : base(message, innerException) { }
}

