using System.Runtime.InteropServices;
using ArchiveForgeExtractor.Models;
using ArchiveForgeExtractor.SevenZip.Interop;
using ArchiveForgeExtractor.SevenZip.Streams;

namespace ArchiveForgeExtractor.SevenZip.Callbacks;

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class ArchiveExtractCallback :
    IArchiveExtractCallbackNative,
    ICryptoGetTextPasswordNative,
    ICryptoGetTextPassword2Native,
    IDisposable
{
    private const int HResultAbort = unchecked((int)0x80004004);
    private readonly IReadOnlyDictionary<uint, string> _destinations;
    private readonly IReadOnlyDictionary<uint, ArchiveEntry> _entries;
    private readonly ExtractionBudget _budget;
    private readonly string? _password;
    private readonly IProgress<ArchiveProgress>? _progress;
    private readonly CancellationToken _cancellationToken;
    private readonly bool _overwrite;
    private readonly Stream? _singleDestination;
    private readonly uint? _singleEntryIndex;
    private Stream? _currentOutputStream;
    private string? _currentEntry;
    private ulong? _totalBytes;
    private readonly object _progressSync = new();
    private Exception? _failure;
    private int _operationResult = -1;
    private bool _disposed;

    public Exception? Failure => Volatile.Read(ref _failure);
    public NativeOperationResult? OperationResult
    {
        get
        {
            var value = Volatile.Read(ref _operationResult);
            return value < 0 ? null : (NativeOperationResult)value;
        }
    }
    public ulong BytesWritten => _budget.BytesWritten;

    public ArchiveExtractCallback(
        IReadOnlyDictionary<uint, string>? destinations,
        IReadOnlyDictionary<uint, ArchiveEntry> entries,
        ExtractionBudget budget,
        string? password,
        bool overwrite,
        IProgress<ArchiveProgress>? progress,
        CancellationToken cancellationToken,
        Stream? singleDestination = null,
        uint? singleEntryIndex = null)
    {
        _destinations = destinations ?? new Dictionary<uint, string>();
        _entries = entries;
        _budget = budget;
        _password = password;
        _overwrite = overwrite;
        _progress = progress;
        _cancellationToken = cancellationToken;
        _singleDestination = singleDestination;
        _singleEntryIndex = singleEntryIndex;
    }

    public int SetTotal(ulong total)
    {
        if (_cancellationToken.IsCancellationRequested)
        {
            RecordFailure(new OperationCanceledException(_cancellationToken));
            return HResultAbort;
        }

        lock (_progressSync)
        {
            _totalBytes = total;
        }
        ReportProgress(0);
        return Failure is null ? 0 : HResultAbort;
    }

    public int SetCompleted(ref ulong completed)
    {
        if (_cancellationToken.IsCancellationRequested)
        {
            RecordFailure(new OperationCanceledException(_cancellationToken));
            return HResultAbort;
        }

        try
        {
            _budget.EnsureCompletedBytesAllowed(completed);
        }
        catch (Exception exception)
        {
            RecordFailure(exception);
            return HResultAbort;
        }

        ReportProgress(completed);
        return Failure is null ? 0 : HResultAbort;
    }

    public int GetStream(uint index, out ISequentialOutStreamNative? outputStream, NativeAskMode askMode)
    {
        outputStream = null;
        if (_cancellationToken.IsCancellationRequested)
        {
            RecordFailure(new OperationCanceledException(_cancellationToken));
            return HResultAbort;
        }
        if (Failure is not null)
        {
            return HResultAbort;
        }

        if (askMode != NativeAskMode.Extract)
        {
            return 0;
        }

        Stream? destination = null;
        var ownsDestination = false;
        try
        {
            if (!_entries.TryGetValue(index, out var entry))
            {
                return 0;
            }

            if (_singleDestination is not null && _singleEntryIndex == index)
            {
                destination = _singleDestination;
            }
            else if (_destinations.TryGetValue(index, out var path))
            {
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var mode = _overwrite ? FileMode.Create : FileMode.CreateNew;
                destination = new FileStream(path, mode, FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.SequentialScan);
                ownsDestination = true;
            }

            if (destination is null)
            {
                return 0;
            }

            CloseCurrentOutputStream();
            var budgeted = new BudgetedWriteStream(destination, _budget, entry, leaveOpen: !ownsDestination);
            _currentOutputStream = budgeted;
            lock (_progressSync)
            {
                _currentEntry = entry.FullPath;
            }
            outputStream = new SevenZipOutputStreamAdapter(budgeted, RecordFailure, () => Failure, _cancellationToken);
            return 0;
        }
        catch (Exception exception)
        {
            if (ownsDestination)
            {
                try { destination?.Dispose(); } catch { }
            }
            RecordFailure(exception);
            return Marshal.GetHRForException(exception);
        }
    }

    public int PrepareOperation(NativeAskMode askMode)
    {
        if (_cancellationToken.IsCancellationRequested)
        {
            RecordFailure(new OperationCanceledException(_cancellationToken));
        }
        return Failure is null ? 0 : HResultAbort;
    }

    public int SetOperationResult(NativeOperationResult operationResult)
    {
        if (operationResult != NativeOperationResult.Ok)
        {
            Interlocked.CompareExchange(ref _operationResult, (int)operationResult, -1);
        }

        CloseCurrentOutputStream();
        return Failure is null ? 0 : HResultAbort;
    }

    public int CryptoGetTextPassword(out string password)
    {
        password = _password ?? string.Empty;
        return _password is null ? HResultAbort : 0;
    }

    public int CryptoGetTextPassword2(ref int passwordIsDefined, out string password)
    {
        passwordIsDefined = _password is null ? 0 : 1;
        password = _password ?? string.Empty;
        return 0;
    }

    private void ReportProgress(ulong completedBytes)
    {
        try
        {
            ulong? totalBytes;
            string? currentEntry;
            lock (_progressSync)
            {
                totalBytes = _totalBytes;
                currentEntry = _currentEntry;
            }
            _progress?.Report(new ArchiveProgress(completedBytes, totalBytes, currentEntry));
        }
        catch (Exception exception)
        {
            // Progress observers must not destabilize the native callback contract.
            RecordFailure(exception);
        }
    }

    private void RecordFailure(Exception exception)
    {
        Interlocked.CompareExchange(ref _failure, exception, null);
    }

    private void CloseCurrentOutputStream()
    {
        var stream = _currentOutputStream;
        _currentOutputStream = null;
        if (stream is null)
        {
            return;
        }

        try { stream.Dispose(); }
        catch (Exception exception) { RecordFailure(exception); }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseCurrentOutputStream();
    }
}

