using ArchiveForgeExtractor.Exceptions;
using ArchiveForgeExtractor.Models;
using ArchiveForgeExtractor.Options;

namespace ArchiveForgeExtractor.SevenZip.Streams;

internal sealed class ExtractionBudget
{
    private readonly ArchiveSafetyLimits? _limits;
    private readonly object _sync = new();
    private ulong _written;

    public ulong BytesWritten
    {
        get { lock (_sync) return _written; }
    }

    public ExtractionBudget(ArchiveSafetyLimits? limits)
    {
        if (limits is not null
            && (double.IsNaN(limits.MaximumCompressionRatio)
                || double.IsInfinity(limits.MaximumCompressionRatio)
                || limits.MaximumCompressionRatio < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(limits), "MaximumCompressionRatio must be finite and non-negative.");
        }

        _limits = limits;
    }

    public void EnsureEntriesAllowed(int entryCount)
    {
        if (_limits is not null && _limits.MaximumEntries > 0 && (uint)entryCount > _limits.MaximumEntries)
        {
            throw new ArchiveSafetyException($"Archive entry count {entryCount} exceeds the configured limit {_limits.MaximumEntries}.");
        }
    }

    public void EnsureCompletedBytesAllowed(ulong completedBytes)
    {
        if (_limits is not null
            && _limits.MaximumTotalExpandedBytes > 0
            && completedBytes > _limits.MaximumTotalExpandedBytes)
        {
            throw new ArchiveSafetyException("The archive test exceeded the configured total expanded-size limit.");
        }
    }

    public ulong EnsureExpectedTotalAllowed(IEnumerable<ArchiveEntry> entries)
    {
        ulong expectedTotal = 0;
        try
        {
            foreach (var entry in entries)
            {
                if (!entry.IsDirectory)
                {
                    expectedTotal = checked(expectedTotal + entry.Size);
                }
            }
        }
        catch (OverflowException exception)
        {
            throw new ArchiveSafetyException("The selected entries' declared expanded size exceeds the supported 64-bit range.", exception);
        }

        if (_limits is not null
            && _limits.MaximumTotalExpandedBytes > 0
            && expectedTotal > _limits.MaximumTotalExpandedBytes)
        {
            throw new ArchiveSafetyException("The selected entries' expected expanded size exceeds the configured total limit.");
        }

        return expectedTotal;
    }

    public void EnsureEntryAllowed(ArchiveEntry entry)
    {
        if (_limits is null)
        {
            return;
        }

        if (_limits.MaximumSingleEntryBytes > 0 && entry.Size > _limits.MaximumSingleEntryBytes)
        {
            throw new ArchiveSafetyException($"Entry '{entry.FullPath}' exceeds the configured per-entry expanded-size limit.");
        }

        if (_limits.MaximumCompressionRatio > 0 && entry.Size > 0)
        {
            if (entry.PackedSize == 0 || (double)entry.Size / entry.PackedSize > _limits.MaximumCompressionRatio)
            {
                throw new ArchiveSafetyException($"Entry '{entry.FullPath}' exceeds the configured compression-ratio limit.");
            }
        }
    }

    public void AddBytes(ArchiveEntry entry, int count)
    {
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        lock (_sync)
        {
            ulong nextTotal;
            ulong nextEntry;
            try
            {
                nextTotal = checked(_written + (ulong)count);
                _entryBytes.TryGetValue(entry.Index, out var currentEntryBytes);
                nextEntry = checked(currentEntryBytes + (ulong)count);
            }
            catch (OverflowException exception)
            {
                throw new ArchiveSafetyException("The extraction byte count exceeded the supported 64-bit range.", exception);
            }

            if (_limits is not null && _limits.MaximumTotalExpandedBytes > 0 && nextTotal > _limits.MaximumTotalExpandedBytes)
            {
                throw new ArchiveSafetyException("The extraction exceeded the configured total expanded-size limit.");
            }

            if (_limits is not null && _limits.MaximumSingleEntryBytes > 0 && nextEntry > _limits.MaximumSingleEntryBytes)
            {
                throw new ArchiveSafetyException($"Entry '{entry.FullPath}' exceeded the configured per-entry expanded-size limit while extracting.");
            }

            _entryBytes[entry.Index] = nextEntry;
            _written = nextTotal;
        }
    }

    private readonly Dictionary<uint, ulong> _entryBytes = new();
}

