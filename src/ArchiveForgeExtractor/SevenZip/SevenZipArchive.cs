using System.Globalization;
using System.Runtime.InteropServices;
using ArchiveForgeExtractor.Contracts;
using ArchiveForgeExtractor.Exceptions;
using ArchiveForgeExtractor.Models;
using ArchiveForgeExtractor.Options;
using ArchiveForgeExtractor.SevenZip.Callbacks;
using ArchiveForgeExtractor.SevenZip.Interop;
using ArchiveForgeExtractor.SevenZip.Internal;
using ArchiveForgeExtractor.SevenZip.Native;
using ArchiveForgeExtractor.SevenZip.Streams;

namespace ArchiveForgeExtractor.SevenZip;

/// <summary>Opens and extracts archives through the native 7z.dll archive-handler interface.</summary>
public sealed class SevenZipArchive : IArchive
{
    private readonly object _operationLock = new();
    private readonly SevenZipNativeLibrary _nativeLibrary;
    private readonly IInArchiveNative _nativeArchive;
    private readonly Stream _inputStream;
    private readonly bool _leaveInputOpen;
    private SevenZipInputStreamAdapter? _inputAdapter;
    private readonly Dictionary<uint, ArchiveEntry> _entriesByIndex;
    private readonly IReadOnlyList<ArchiveEntry> _entries;
    private bool _disposed;

    public ArchiveFormat Format { get; }
    public string FormatName => Format.Name;
    public IReadOnlyList<ArchiveEntry> Entries => _entries;
    public IReadOnlyList<ArchiveFormat> AvailableFormats => _nativeLibrary.Formats.Select(x => x.PublicFormat).ToArray();
    public string NativeLibraryPath => _nativeLibrary.LibraryPath;

    private SevenZipArchive(
        Stream inputStream,
        bool leaveInputOpen,
        string? fileExtension,
        string? requestedFormatName,
        ArchiveOpenOptions options)
    {
        _inputStream = inputStream;
        _leaveInputOpen = leaveInputOpen;
        _nativeLibrary = SevenZipNativeLibrary.Load(options);

        try
        {
            if (!_inputStream.CanRead || !_inputStream.CanSeek)
            {
                throw new ArchiveException("The input stream must support both reading and seeking.");
            }

            if (options.SignatureProbeLimit <= 0 || options.SignatureProbeLimit > 16 * 1024 * 1024)
            {
                throw new ArgumentOutOfRangeException(nameof(options.SignatureProbeLimit), "The signature probe limit must be between 1 byte and 16 MiB.");
            }

            _inputStream.Position = 0;
            var format = ResolveFormat(fileExtension, requestedFormatName, options.SignatureProbeLimit);
            Format = format.PublicFormat;
            _nativeArchive = _nativeLibrary.CreateArchive(Format.ClassId);

            _inputAdapter = new SevenZipInputStreamAdapter(_inputStream);
            ulong maximumCheckPosition = 1024 * 1024;
            var openCallback = new ArchiveOpenCallback(options.HeaderPassword);
            var openResult = _nativeArchive.Open(_inputAdapter, ref maximumCheckPosition, openCallback);
            SevenZipNativeLibrary.ThrowForNonZeroHResult(openResult, "The native archive handler could not open the input stream. The file may not be a valid archive or the selected format may be incorrect.");

            var countResult = _nativeArchive.GetNumberOfItems(out var itemCount);
            SevenZipNativeLibrary.ThrowForNonZeroHResult(countResult, "Unable to read the archive entry count.");
            if (options.MaximumEntryCount > 0 && itemCount > options.MaximumEntryCount)
            {
                throw new ArchiveSafetyException($"Archive contains {itemCount} entries, exceeding the configured maximum of {options.MaximumEntryCount}.");
            }
            if (itemCount > int.MaxValue)
            {
                throw new ArchiveSafetyException("The archive reports too many entries for a managed collection.");
            }

            _entriesByIndex = new Dictionary<uint, ArchiveEntry>(checked((int)itemCount));
            var entries = new List<ArchiveEntry>(checked((int)itemCount));
            for (uint index = 0; index < itemCount; index++)
            {
                var entry = ReadEntry(index);
                entries.Add(entry);
                _entriesByIndex.Add(index, entry);
            }
            _entries = entries.AsReadOnly();
        }
        catch
        {
            DisposeCore();
            throw;
        }
    }

    /// <summary>Opens an archive file. The file stream is owned by this object.</summary>
    public static SevenZipArchive Open(string archivePath, ArchiveOpenOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        var fullPath = Path.GetFullPath(archivePath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("The archive file does not exist.", fullPath);
        }

        var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan);
        try
        {
            return new SevenZipArchive(
                stream,
                leaveInputOpen: false,
                fileExtension: Path.GetExtension(fullPath),
                requestedFormatName: null,
                options: options ?? new ArchiveOpenOptions());
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Opens a readable and seekable stream. By default, the caller retains ownership of the stream.</summary>
    public static SevenZipArchive Open(Stream archiveStream, string? formatName = null, ArchiveOpenOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(archiveStream);
        var effectiveOptions = options ?? new ArchiveOpenOptions();
        if (!archiveStream.CanRead || !archiveStream.CanSeek)
        {
            throw new ArgumentException("The archive stream must support reading and seeking.", nameof(archiveStream));
        }

        try
        {
            return new SevenZipArchive(
                archiveStream,
                leaveInputOpen: effectiveOptions.LeaveInputStreamOpen,
                fileExtension: null,
                requestedFormatName: formatName,
                options: effectiveOptions);
        }
        catch
        {
            if (!effectiveOptions.LeaveInputStreamOpen)
            {
                archiveStream.Dispose();
            }
            throw;
        }
    }

    private NativeFormatDescriptor ResolveFormat(string? extension, string? requestedFormatName, int signatureProbeLimit)
    {
        if (!string.IsNullOrWhiteSpace(requestedFormatName))
        {
            return _nativeLibrary.FindByName(requestedFormatName)
                ?? throw new ArchiveFormatNotSupportedException($"The loaded 7z.dll does not provide a handler named '{requestedFormatName}'.");
        }

        var candidates = _nativeLibrary.FindAllByExtension(extension);
        var signatureMatch = _nativeLibrary.FindBySignature(_inputStream, signatureProbeLimit);
        if (signatureMatch is not null)
        {
            // Content is a stronger signal than a potentially incorrect file extension.
            return signatureMatch;
        }

        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        if (candidates.Count > 1)
        {
            throw new ArchiveFormatNotSupportedException(
                $"The extension '{extension}' matches multiple handlers, and the native signature probe could not disambiguate them. Specify a format name.");
        }

        throw new ArchiveFormatNotSupportedException(
            "No handler in the loaded 7z.dll recognized the archive. Specify a valid format name when the native library cannot probe this format.");
    }

    private ArchiveEntry ReadEntry(uint index)
    {
        var fullPath = GetStringProperty(index, ItemPropertyId.Path) ?? string.Empty;
        var name = GetStringProperty(index, ItemPropertyId.Name) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            fullPath = name;
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            name = Path.GetFileName(fullPath.Replace('\\', '/'));
        }

        return new ArchiveEntry
        {
            Index = index,
            Name = name,
            FullPath = fullPath,
            IsDirectory = GetBooleanProperty(index, ItemPropertyId.IsFolder),
            Size = GetUInt64Property(index, ItemPropertyId.Size),
            PackedSize = GetUInt64Property(index, ItemPropertyId.PackedSize),
            CreationTime = GetDateTimeProperty(index, ItemPropertyId.CreationTime),
            LastAccessTime = GetDateTimeProperty(index, ItemPropertyId.LastAccessTime),
            LastWriteTime = GetDateTimeProperty(index, ItemPropertyId.LastWriteTime),
            Crc32 = GetNullableUInt32Property(index, ItemPropertyId.Crc),
            Attributes = GetNullableUInt32Property(index, ItemPropertyId.Attributes),
            IsEncrypted = GetBooleanProperty(index, ItemPropertyId.Encrypted),
            IsSolid = GetBooleanProperty(index, ItemPropertyId.Solid),
            IsAnti = GetBooleanProperty(index, ItemPropertyId.IsAnti),
            DictionarySize = GetNullableUInt64Property(index, ItemPropertyId.DictionarySize),
            Type = GetStringProperty(index, ItemPropertyId.Type),
            FileSystem = GetStringProperty(index, ItemPropertyId.FileSystem),
            User = GetStringProperty(index, ItemPropertyId.User),
            Group = GetStringProperty(index, ItemPropertyId.Group),
            Block = GetNullableUInt32Property(index, ItemPropertyId.Block),
            Position = GetNullableUInt64Property(index, ItemPropertyId.Position),
            Prefix = GetStringProperty(index, ItemPropertyId.Prefix),
            IsSplitBefore = GetBooleanProperty(index, ItemPropertyId.SplitBefore),
            IsSplitAfter = GetBooleanProperty(index, ItemPropertyId.SplitAfter),
            Comment = GetStringProperty(index, ItemPropertyId.Comment),
            CompressionMethod = GetStringProperty(index, ItemPropertyId.Method),
            HostOperatingSystem = GetStringProperty(index, ItemPropertyId.HostOperatingSystem)
        };
    }

    private object? GetProperty(uint index, ItemPropertyId propertyId)
    {
        var value = new NativePropVariant();
        try
        {
            var hr = _nativeArchive.GetProperty(index, propertyId, ref value);
            if (hr < 0)
            {
                return null;
            }
            return value.ToObject();
        }
        finally
        {
            value.Clear();
        }
    }

    private string? GetStringProperty(uint index, ItemPropertyId propertyId)
    {
        try { return GetProperty(index, propertyId) as string; }
        catch { return null; }
    }

    private bool GetBooleanProperty(uint index, ItemPropertyId propertyId)
    {
        var value = GetProperty(index, propertyId);
        if (value is null) return false;
        try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
        catch { return false; }
    }

    private ulong GetUInt64Property(uint index, ItemPropertyId propertyId)
    {
        var value = GetProperty(index, propertyId);
        if (value is null) return 0;
        try { return Convert.ToUInt64(value, CultureInfo.InvariantCulture); }
        catch { return 0; }
    }

    private ulong? GetNullableUInt64Property(uint index, ItemPropertyId propertyId)
    {
        var value = GetProperty(index, propertyId);
        if (value is null) return null;
        try { return Convert.ToUInt64(value, CultureInfo.InvariantCulture); }
        catch { return null; }
    }

    private uint? GetNullableUInt32Property(uint index, ItemPropertyId propertyId)
    {
        var value = GetProperty(index, propertyId);
        if (value is null) return null;
        try { return Convert.ToUInt32(value, CultureInfo.InvariantCulture); }
        catch { return null; }
    }

    private DateTimeOffset? GetDateTimeProperty(uint index, ItemPropertyId propertyId)
    {
        var value = GetProperty(index, propertyId);
        if (value is DateTime dateTime)
        {
            return new DateTimeOffset(DateTime.SpecifyKind(dateTime, DateTimeKind.Utc));
        }
        return null;
    }

    public ArchiveExtractionResult ExtractToDirectory(string outputDirectory, ArchiveExtractionOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ThrowIfDisposed();
        options ??= new ArchiveExtractionOptions();
        options.CancellationToken.ThrowIfCancellationRequested();

        var root = Path.GetFullPath(outputDirectory);
        var destinations = new Dictionary<uint, string>();
        var createdDirectories = 0;
        var skippedEntries = 0;
        var budget = new ExtractionBudget(options.SafetyLimits);
        budget.EnsureEntriesAllowed(_entries.Count);
        var distinctDestinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plannedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plannedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in _entries)
        {
            var path = ArchivePathGuard.ResolveInsideRoot(root, entry.FullPath);
            if (!entry.IsDirectory && string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArchiveSafetyException($"A file entry cannot target the extraction root: '{entry.FullPath}'.");
            }
            if (entry.IsDirectory)
            {
                plannedDirectories.Add(path);
                continue;
            }

            if (!distinctDestinations.Add(path))
            {
                throw new ArchiveException($"Multiple archive entries resolve to the same destination path: '{path}'.");
            }

            if (Directory.Exists(path))
            {
                throw new ArchiveException($"A directory already exists at the destination for archive file '{entry.FullPath}'.");
            }

            plannedFiles.Add(path);
            if (!options.OverwriteExistingFiles && File.Exists(path))
            {
                skippedEntries++;
                continue;
            }

            budget.EnsureEntryAllowed(entry);
            destinations.Add(entry.Index, path);
        }

        budget.EnsureExpectedTotalAllowed(destinations.Keys.Select(index => _entriesByIndex[index]));
        AddParentDirectories(plannedFiles, plannedDirectories);
        AddParentDirectories(plannedDirectories.ToArray(), plannedDirectories);
        ValidateNoFileDirectoryCollisions(plannedFiles, plannedDirectories);
        Directory.CreateDirectory(root);
        foreach (var directoryPath in plannedDirectories.OrderBy(path => path.Length))
        {
            if (!Directory.Exists(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
                createdDirectories++;
            }
        }

        if (destinations.Count == 0)
        {
            return new ArchiveExtractionResult(0, createdDirectories, skippedEntries, 0);
        }

        lock (_operationLock)
        {
            ThrowIfDisposed();
            var stagedDestinations = CreateStagingPaths(destinations);
            var callback = new ArchiveExtractCallback(
                stagedDestinations,
                _entriesByIndex,
                budget,
                options.Password,
                overwrite: false,
                options.Progress,
                options.CancellationToken);

            try
            {
                RunExtract(indices: null, numberOfItems: uint.MaxValue, testMode: 0, callback);
                if (options.PreserveTimestamps)
                {
                    foreach (var (index, stagedPath) in stagedDestinations)
                    {
                        var timestamp = _entriesByIndex[index].LastWriteTime;
                        if (timestamp.HasValue && File.Exists(stagedPath))
                        {
                            File.SetLastWriteTimeUtc(stagedPath, timestamp.Value.UtcDateTime);
                        }
                    }
                }
                CommitStagedFiles(stagedDestinations, destinations, options.OverwriteExistingFiles, safeRoot: root);
            }
            catch
            {
                CleanupPartialFiles(stagedDestinations.Values);
                throw;
            }

            return new ArchiveExtractionResult(destinations.Count, createdDirectories, skippedEntries, budget.BytesWritten);
        }
    }

    public ArchiveExtractionResult Extract(
        Func<ArchiveEntry, string?> outputPathResolver,
        ArchiveExtractionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(outputPathResolver);
        ThrowIfDisposed();
        options ??= new ArchiveExtractionOptions();
        options.CancellationToken.ThrowIfCancellationRequested();

        var destinations = new Dictionary<uint, string>();
        var distinctPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plannedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plannedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directoriesCreated = 0;
        var skipped = 0;
        var budget = new ExtractionBudget(options.SafetyLimits);
        budget.EnsureEntriesAllowed(_entries.Count);

        foreach (var entry in _entries)
        {
            var target = outputPathResolver(entry);
            if (target is null)
            {
                skipped++;
                continue;
            }
            if (string.IsNullOrWhiteSpace(target))
            {
                throw new ArchiveException($"The output path resolver returned an empty path for '{entry.FullPath}'.");
            }

            var fullTarget = Path.GetFullPath(target);
            if (!distinctPaths.Add(fullTarget))
            {
                throw new ArchiveException($"Multiple archive entries resolve to the same output path: '{fullTarget}'.");
            }

            if (entry.IsDirectory)
            {
                plannedDirectories.Add(fullTarget);
                continue;
            }

            if (Directory.Exists(fullTarget))
            {
                throw new ArchiveException($"A directory already exists at the destination for archive file '{entry.FullPath}'.");
            }

            plannedFiles.Add(fullTarget);
            if (!options.OverwriteExistingFiles && File.Exists(fullTarget))
            {
                skipped++;
                continue;
            }

            budget.EnsureEntryAllowed(entry);
            destinations.Add(entry.Index, fullTarget);
        }

        budget.EnsureExpectedTotalAllowed(destinations.Keys.Select(index => _entriesByIndex[index]));
        AddParentDirectories(plannedFiles, plannedDirectories);
        AddParentDirectories(plannedDirectories.ToArray(), plannedDirectories);
        ValidateNoFileDirectoryCollisions(plannedFiles, plannedDirectories);
        foreach (var directoryPath in plannedDirectories.OrderBy(path => path.Length))
        {
            if (!Directory.Exists(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
                directoriesCreated++;
            }
        }

        if (destinations.Count == 0)
        {
            return new ArchiveExtractionResult(0, directoriesCreated, skipped, 0);
        }

        lock (_operationLock)
        {
            ThrowIfDisposed();
            var stagedDestinations = CreateStagingPaths(destinations);
            var callback = new ArchiveExtractCallback(
                stagedDestinations,
                _entriesByIndex,
                budget,
                options.Password,
                overwrite: false,
                options.Progress,
                options.CancellationToken);

            try
            {
                RunExtract(indices: null, numberOfItems: uint.MaxValue, testMode: 0, callback);
                if (options.PreserveTimestamps)
                {
                    foreach (var (index, stagedPath) in stagedDestinations)
                    {
                        var timestamp = _entriesByIndex[index].LastWriteTime;
                        if (timestamp.HasValue && File.Exists(stagedPath))
                        {
                            File.SetLastWriteTimeUtc(stagedPath, timestamp.Value.UtcDateTime);
                        }
                    }
                }
                CommitStagedFiles(stagedDestinations, destinations, options.OverwriteExistingFiles, safeRoot: null);
            }
            catch
            {
                CleanupPartialFiles(stagedDestinations.Values);
                throw;
            }

            return new ArchiveExtractionResult(destinations.Count, directoriesCreated, skipped, budget.BytesWritten);
        }
    }

    public void ExtractEntryToStream(ArchiveEntry entry, Stream destination, ArchiveExtractionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(destination);
        ThrowIfDisposed();
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));
        }
        EnsureOwnedEntry(entry);
        if (entry.IsDirectory)
        {
            throw new ArgumentException("Directory entries cannot be extracted to a data stream.", nameof(entry));
        }
        options ??= new ArchiveExtractionOptions();
        options.CancellationToken.ThrowIfCancellationRequested();

        var budget = new ExtractionBudget(options.SafetyLimits);
        budget.EnsureEntryAllowed(entry);
        lock (_operationLock)
        {
            ThrowIfDisposed();
            var callback = new ArchiveExtractCallback(
                destinations: null,
                _entriesByIndex,
                budget,
                options.Password,
                overwrite: true,
                options.Progress,
                options.CancellationToken,
                singleDestination: destination,
                singleEntryIndex: entry.Index);

            RunExtract(new[] { entry.Index }, 1, 0, callback);
        }
    }

    public void ExtractEntryToFile(ArchiveEntry entry, string destinationPath, ArchiveExtractionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        options ??= new ArchiveExtractionOptions();

        lock (_operationLock)
        {
            ThrowIfDisposed();
            EnsureOwnedEntry(entry);

            var fullPath = Path.GetFullPath(destinationPath);
            if (entry.IsDirectory)
            {
                Directory.CreateDirectory(fullPath);
                return;
            }

            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            if (Directory.Exists(fullPath))
            {
                throw new IOException("The destination path points to a directory.");
            }
            if (!options.OverwriteExistingFiles && File.Exists(fullPath))
            {
                throw new IOException("The destination file already exists and overwrite is disabled.");
            }

            var stagingPath = CreateStagingPath(fullPath);
            try
            {
                using (var file = new FileStream(
                    stagingPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    128 * 1024,
                    FileOptions.SequentialScan))
                {
                    // Monitor locks are re-entrant, so the inner extraction call
                    // remains serialized without exposing a second concurrency path.
                    ExtractEntryToStream(entry, file, options);
                    file.Flush(true);
                }

                if (options.PreserveTimestamps && entry.LastWriteTime.HasValue)
                {
                    File.SetLastWriteTimeUtc(stagingPath, entry.LastWriteTime.Value.UtcDateTime);
                }
                File.Move(stagingPath, fullPath, options.OverwriteExistingFiles);
            }
            catch
            {
                try { File.Delete(stagingPath); } catch { /* Preserve the extraction failure. */ }
                throw;
            }
        }
    }

    public ArchiveTestResult Test(ArchiveTestOptions? options = null)
    {
        ThrowIfDisposed();
        options ??= new ArchiveTestOptions();
        options.CancellationToken.ThrowIfCancellationRequested();
        var budget = new ExtractionBudget(options.SafetyLimits);
        budget.EnsureEntriesAllowed(_entries.Count);
        var expectedExpandedBytes = budget.EnsureExpectedTotalAllowed(_entries);
        foreach (var entry in _entries)
        {
            budget.EnsureEntryAllowed(entry);
        }

        lock (_operationLock)
        {
            ThrowIfDisposed();
            var callback = new ArchiveExtractCallback(
                destinations: null,
                _entriesByIndex,
                budget,
                options.Password,
                overwrite: false,
                options.Progress,
                options.CancellationToken);
            RunExtract(indices: null, numberOfItems: uint.MaxValue, testMode: 1, callback);
            return new ArchiveTestResult(_entries.Count, expectedExpandedBytes);
        }
    }

    private void RunExtract(uint[]? indices, uint numberOfItems, int testMode, ArchiveExtractCallback callback)
    {
        int result;
        try
        {
            result = _nativeArchive.Extract(indices, numberOfItems, testMode, callback);
        }
        finally
        {
            callback.Dispose();
        }

        if (callback.Failure is OperationCanceledException canceled)
        {
            throw canceled;
        }
        if (callback.Failure is ArchiveSafetyException safetyException)
        {
            throw safetyException;
        }
        if (callback.Failure is not null)
        {
            throw new ArchiveException("A managed stream or progress callback failed during native extraction.", callback.Failure);
        }
        SevenZipNativeLibrary.ThrowForNonZeroHResult(result, "The native archive operation failed.");
        if (callback.OperationResult.HasValue)
        {
            throw new ArchiveException($"The native archive engine reported an entry error: {callback.OperationResult.Value}.");
        }
    }

    private void EnsureOwnedEntry(ArchiveEntry entry)
    {
        if (!_entriesByIndex.TryGetValue(entry.Index, out var known) || !ReferenceEquals(known, entry))
        {
            throw new ArgumentException("The entry does not belong to this archive instance.", nameof(entry));
        }
    }

    private static void AddParentDirectories(
        IEnumerable<string> files,
        ISet<string> plannedDirectories)
    {
        foreach (var file in files)
        {
            var parent = Path.GetDirectoryName(file);
            while (!string.IsNullOrEmpty(parent))
            {
                plannedDirectories.Add(parent);
                var next = Path.GetDirectoryName(parent);
                if (string.Equals(next, parent, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
                parent = next;
            }
        }
    }

    internal static void ValidateNoFileDirectoryCollisions(
        IReadOnlySet<string> plannedFiles,
        IReadOnlySet<string> plannedDirectories)
    {
        foreach (var directory in plannedDirectories)
        {
            if (plannedFiles.Contains(directory) || File.Exists(directory))
            {
                throw new ArchiveException($"An archive file conflicts with a directory destination: '{directory}'.");
            }
        }

        foreach (var file in plannedFiles)
        {
            var parent = Path.GetDirectoryName(file);
            while (!string.IsNullOrEmpty(parent))
            {
                if (plannedFiles.Contains(parent) || File.Exists(parent))
                {
                    throw new ArchiveException($"A file destination is used as a parent directory: '{parent}'.");
                }
                var next = Path.GetDirectoryName(parent);
                if (string.Equals(next, parent, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
                parent = next;
            }
        }
    }

    private static Dictionary<uint, string> CreateStagingPaths(IReadOnlyDictionary<uint, string> destinations)
    {
        return destinations.ToDictionary(pair => pair.Key, pair => CreateStagingPath(pair.Value));
    }

    private static string CreateStagingPath(string destinationPath)
    {
        var directory = Path.GetDirectoryName(destinationPath);
        if (string.IsNullOrEmpty(directory))
        {
            directory = Environment.CurrentDirectory;
        }
        return Path.Combine(directory, $".ArchiveForgeExtractor-{Guid.NewGuid():N}.tmp");
    }

    internal static void CommitStagedFiles(
        IReadOnlyDictionary<uint, string> stagedPaths,
        IReadOnlyDictionary<uint, string> finalPaths,
        bool overwrite,
        string? safeRoot)
    {
        var backups = new Dictionary<uint, string>();
        var installed = new List<uint>();

        try
        {
            foreach (var (index, stagedPath) in stagedPaths)
            {
                var finalPath = finalPaths[index];
                if (!File.Exists(stagedPath))
                {
                    throw new ArchiveException($"The native handler did not produce the expected staged file for '{finalPath}'.");
                }

                if (Directory.Exists(finalPath))
                {
                    throw new IOException($"A directory exists at the destination path '{finalPath}'.");
                }

                if (safeRoot is not null)
                {
                    ArchivePathGuard.EnsureNoExistingReparsePoint(safeRoot, finalPath);
                }

                if (File.Exists(finalPath))
                {
                    if (!overwrite)
                    {
                        throw new IOException($"The destination file appeared during extraction and overwrite is disabled: '{finalPath}'.");
                    }

                    var backupPath = CreateStagingPath(finalPath) + ".bak";
                    File.Move(finalPath, backupPath, overwrite: false);
                    backups.Add(index, backupPath);
                }

                File.Move(stagedPath, finalPath, overwrite: false);
                installed.Add(index);
            }
        }
        catch (Exception commitFailure)
        {
            var rollbackFailures = new List<Exception>();

            foreach (var index in installed.AsEnumerable().Reverse())
            {
                try
                {
                    var path = finalPaths[index];
                    if (File.Exists(path)) File.Delete(path);
                }
                catch (Exception exception)
                {
                    rollbackFailures.Add(exception);
                }
            }

            foreach (var (index, backupPath) in backups.Reverse())
            {
                try
                {
                    var originalPath = finalPaths[index];
                    // Never delete a path that reappeared after rollback began:
                    // it may belong to another process. Keep the original backup
                    // beside it and surface the incomplete rollback instead.
                    if (File.Exists(originalPath) || Directory.Exists(originalPath))
                    {
                        throw new IOException(
                            $"Cannot restore the original file because the destination now exists. The backup was preserved at '{backupPath}'.");
                    }

                    if (File.Exists(backupPath))
                    {
                        File.Move(backupPath, originalPath, overwrite: false);
                    }
                }
                catch (Exception exception)
                {
                    rollbackFailures.Add(exception);
                }
            }

            if (rollbackFailures.Count > 0)
            {
                rollbackFailures.Insert(0, commitFailure);
                throw new AggregateException(
                    "Archive extraction could not commit all files, and rollback was not fully successful. Check the destination directory for backup files.",
                    rollbackFailures);
            }

            throw;
        }

        foreach (var backupPath in backups.Values)
        {
            try { File.Delete(backupPath); } catch { /* The new files are committed; leave an undeleted backup for manual recovery. */ }
        }
    }

    private static void CleanupPartialFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // Preserve the original extraction failure.
            }
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private void DisposeCore()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        try
        {
            if (_nativeArchive is not null)
            {
                try { _ = _nativeArchive.Close(); } catch { }
                try
                {
                    if (Marshal.IsComObject(_nativeArchive))
                    {
                        Marshal.ReleaseComObject(_nativeArchive);
                    }
                }
                catch { }
            }
        }
        finally
        {
            if (!_leaveInputOpen)
            {
                try { _inputStream.Dispose(); } catch { }
            }
            _inputAdapter = null;
            try { _nativeLibrary.Dispose(); } catch { }
        }
    }

    ~SevenZipArchive()
    {
        // Fallback only: callers should always dispose archives deterministically.
        // This releases the native COM instance before unloading its DLL.
        DisposeCore();
    }

    public void Dispose()
    {
        lock (_operationLock)
        {
            DisposeCore();
        }
        GC.SuppressFinalize(this);
    }
}

