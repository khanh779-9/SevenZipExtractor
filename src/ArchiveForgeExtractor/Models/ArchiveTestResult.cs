namespace ArchiveForgeExtractor.Models;

/// <summary>Summary of an archive integrity test.</summary>
public sealed record ArchiveTestResult(int TestedEntries, ulong ExpectedExpandedBytes);

