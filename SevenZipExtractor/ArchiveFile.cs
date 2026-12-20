using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    /// <summary>
    /// Reads archives through the native 7z.dll IInArchive interface.
    /// The loaded DLL supplies the format list at runtime, so the wrapper can
    /// use handlers added in newer 7-Zip releases without a hard-coded CLSID table.
    /// </summary>
    public partial class ArchiveFile : IDisposable
    {
        private SevenZipHandle sevenZipHandle;
        private IInArchive archive;
        private IInStream archiveStream;
        private ArchiveOpenCallback openCallback;
        private bool ownsSourceStream;
        private IList<Entry> entries;
        private string libraryFilePath;
        private string defaultPassword;
        private bool archiveOpened;
        private IList<ArchiveItemError> lastErrors;
        private ArchiveFile chainedParent;

        /// <summary>
        /// Raised while opening, extracting, testing or updating an archive.
        /// Values are the raw byte counts reported by 7z.dll.
        /// </summary>
        public event EventHandler<ArchiveProgressEventArgs> Progress;

        /// <summary>
        /// The legacy strongly-typed format value. Newly added native formats
        /// that are not represented by this enum return Undefined.
        /// </summary>
        public SevenZipFormat Format { get; private set; }

        /// <summary>
        /// The format name reported by the loaded 7z.dll (for example, ISO or APFS).
        /// </summary>
        public string FormatName { get; private set; }

        /// <summary>
        /// Per-item errors from the most recent extract or test operation.
        /// </summary>
        public IList<ArchiveItemError> LastErrors
        {
            get { return this.lastErrors ?? new List<ArchiveItemError>(); }
        }

        internal SevenZipHandle Handle
        {
            get { return this.sevenZipHandle; }
        }

        internal IInArchive NativeArchive
        {
            get { return this.archive; }
        }

        internal string LibraryFilePath
        {
            get { return this.libraryFilePath; }
        }

        internal string DefaultPassword
        {
            get { return this.defaultPassword; }
        }

        internal IInStream ArchiveStream
        {
            get { return this.archiveStream; }
        }

        private ArchiveFile()
        {
        }

        public ArchiveFile(string archiveFilePath, string libraryFilePath = null, string password = null)
        {
            if (string.IsNullOrWhiteSpace(archiveFilePath))
            {
                throw new ArgumentNullException(nameof(archiveFilePath));
            }

            if (!File.Exists(archiveFilePath))
            {
                throw new SevenZipException("Archive file not found: " + archiveFilePath);
            }

            this.defaultPassword = password;

            try
            {
                this.sevenZipHandle = SevenZipLibrary.CreateHandle(libraryFilePath, out this.libraryFilePath);

                ArchiveFormatInfo formatInfo;
                using (FileStream detectionStream = new FileStream(archiveFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    string extension = Path.GetExtension(archiveFilePath);
                    formatInfo = this.FindFormatByExtension(extension, detectionStream);
                    if (formatInfo == null)
                    {
                        string innerExtension = GetInnerVolumeExtension(archiveFilePath);
                        if (!string.IsNullOrEmpty(innerExtension))
                        {
                            formatInfo = this.FindFormatByExtension(innerExtension, detectionStream);
                        }
                    }

                    if (formatInfo == null)
                    {
                        formatInfo = this.sevenZipHandle.FindFormatBySignature(detectionStream);
                    }

                    if (formatInfo == null)
                    {
                        SevenZipFormat detectedFormat;
                        if (this.GuessFormatFromSignature(detectionStream, out detectedFormat))
                        {
                            formatInfo = this.FindFormatByLegacyFormat(detectedFormat);
                        }
                    }
                }

                if (formatInfo == null)
                {
                    throw new SevenZipException(Path.GetFileName(archiveFilePath) + " is not a supported archive type in the loaded 7z.dll");
                }

                this.FormatName = formatInfo.Name;
                this.Format = this.GetLegacyFormat(formatInfo.ClassId);
                this.archive = this.sevenZipHandle.CreateInArchive(formatInfo.ClassId);
                this.openCallback = new ArchiveOpenCallback(password, archiveFilePath, null, this.ReportProgress);
                FileStream fileStream = new FileStream(archiveFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                this.ownsSourceStream = true;
                this.archiveStream = new InStreamWrapper(fileStream);
                this.TryChainSplitArchive();
            }
            catch
            {
                this.Dispose(true);
                throw;
            }
        }

        public ArchiveFile(Stream archiveStream, SevenZipFormat? format = null, string libraryFilePath = null, string password = null)
            : this(archiveStream, format, libraryFilePath, password, null, null, false)
        {
        }

        internal ArchiveFile(Stream archiveStream, SevenZipFormat? format, string libraryFilePath, string password, string fileNameHint, string subArchiveName, bool ownsStream)
        {
            if (archiveStream == null)
            {
                throw new ArgumentNullException(nameof(archiveStream));
            }

            if (!archiveStream.CanRead || !archiveStream.CanSeek)
            {
                throw new SevenZipException("The input stream must support reading and seeking because 7z.dll uses IInStream.");
            }

            this.defaultPassword = password;

            try
            {
                this.sevenZipHandle = SevenZipLibrary.CreateHandle(libraryFilePath, out this.libraryFilePath);

                ArchiveFormatInfo formatInfo = null;
                if (format == null)
                {
                    string extension = string.IsNullOrEmpty(fileNameHint) ? string.Empty : Path.GetExtension(fileNameHint);
                    if (!string.IsNullOrEmpty(extension))
                    {
                        formatInfo = this.FindFormatByExtension(extension, archiveStream);
                    }

                    if (formatInfo == null && !string.IsNullOrEmpty(fileNameHint))
                    {
                        string innerExtension = GetInnerVolumeExtension(fileNameHint);
                        if (!string.IsNullOrEmpty(innerExtension))
                        {
                            formatInfo = this.FindFormatByExtension(innerExtension, archiveStream);
                        }
                    }

                    if (formatInfo == null)
                    {
                        formatInfo = this.sevenZipHandle.FindFormatBySignature(archiveStream);
                    }

                    if (formatInfo == null)
                    {
                        SevenZipFormat detectedFormat;
                        if (this.GuessFormatFromSignature(archiveStream, out detectedFormat))
                        {
                            format = detectedFormat;
                        }
                        else if (formatInfo == null)
                        {
                            throw new SevenZipException("Unable to guess the archive format from the stream. Specify SevenZipFormat explicitly.");
                        }
                    }
                }

                if (formatInfo == null && format.HasValue)
                {
                    formatInfo = this.FindFormatByLegacyFormat(format.Value);
                }

                if (formatInfo == null)
                {
                    string requestedFormat = format.HasValue ? format.Value.ToString() : "unknown";
                    throw new SevenZipException("The selected archive format is not supported by the loaded 7z.dll: " + requestedFormat);
                }

                // Keep the existing enum API source-compatible. Formats added by
                // newer 7-Zip releases are exposed through FormatName instead.
                this.Format = format.HasValue ? format.Value : this.GetLegacyFormat(formatInfo.ClassId);
                this.FormatName = formatInfo.Name;
                this.archive = this.sevenZipHandle.CreateInArchive(formatInfo.ClassId);
                this.openCallback = new ArchiveOpenCallback(password, null, subArchiveName, this.ReportProgress);
                this.ownsSourceStream = ownsStream;
                this.archiveStream = new InStreamWrapper(archiveStream);
            }
            catch
            {
                this.Dispose(true);
                throw;
            }
        }

        /// <summary>
        /// Opens an archive stored as an entry inside another archive.
        /// The nested archive is read into memory, then opened with its entry
        /// name passed through IArchiveOpenSetSubArchiveName.
        /// </summary>
        public static ArchiveFile OpenSubArchive(ArchiveFile parent, string entryPath, string password = null)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (string.IsNullOrWhiteSpace(entryPath))
            {
                throw new ArgumentNullException(nameof(entryPath));
            }

            Entry target = parent.Entries.FirstOrDefault(
                entry => !entry.IsFolder && (string.Equals(entry.FileName, entryPath, StringComparison.Ordinal) || string.Equals(entry.FileName, entryPath, StringComparison.OrdinalIgnoreCase)));

            if (target == null)
            {
                throw new SevenZipException("Entry not found in archive: " + entryPath);
            }

            MemoryStream memoryStream = new MemoryStream();
            try
            {
                target.Extract(memoryStream, password ?? parent.defaultPassword);
                memoryStream.Position = 0;
               
                ArchiveFile nested = new ArchiveFile(memoryStream, null, parent.libraryFilePath, password, target.FileName, target.FileName, true);
                return nested;
            }
            catch
            {
                memoryStream.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Opens an archive stored as an entry inside a file-based archive.
        /// </summary>
        public static ArchiveFile OpenSubArchive(string archiveFilePath, string entryPath, string password = null, string libraryFilePath = null)
        {
            ArchiveFile outer = new ArchiveFile(archiveFilePath, libraryFilePath, password);
            try
            {
                // OpenSubArchive only needs the outer archive while extracting the entry.
                return OpenSubArchive(outer, entryPath, password);
            }
            finally
            {
                // The nested ArchiveFile owns its own memory stream and native handle.
                outer.Dispose();
            }
        }

        /// <summary>
        /// Opens a nested archive through a native IInStream (used to chain the
        /// Split handler for multi-volume files such as archive.7z.001).
        /// </summary>
        internal ArchiveFile(IInStream comStream, string fileNameHint, string subArchiveName, string libraryFilePath, string password)
        {
            this.defaultPassword = password;
            try
            {
                this.sevenZipHandle = SevenZipLibrary.CreateHandle(libraryFilePath, out this.libraryFilePath);

                ArchiveFormatInfo formatInfo = null;
                string extension = string.IsNullOrEmpty(fileNameHint) ? string.Empty : Path.GetExtension(fileNameHint);
                if (!string.IsNullOrEmpty(extension))
                {
                    formatInfo = this.FindFormatByExtensionOnComStream(extension, comStream);
                }

                if (formatInfo == null && !string.IsNullOrEmpty(fileNameHint))
                {
                    string innerExtension = GetInnerVolumeExtension(fileNameHint);
                    if (!string.IsNullOrEmpty(innerExtension))
                    {
                        formatInfo = this.FindFormatByExtensionOnComStream(innerExtension, comStream);
                    }
                }

                if (formatInfo == null)
                {
                    SevenZipFormat legacyFormat;
                    if (TryGuessFormatFromComStream(comStream, out legacyFormat))
                    {
                        formatInfo = this.FindFormatByLegacyFormat(legacyFormat);
                    }
                }

                if (formatInfo == null)
                {
                    throw new SevenZipException("Unable to detect the inner archive format: " + fileNameHint);
                }

                this.FormatName = formatInfo.Name;
                this.Format = this.GetLegacyFormat(formatInfo.ClassId);
                this.archive = this.sevenZipHandle.CreateInArchive(formatInfo.ClassId);
                this.openCallback = new ArchiveOpenCallback(password, null, subArchiveName, this.ReportProgress);
                this.ownsSourceStream = true;
                this.archiveStream = comStream;
            }
            catch
            {
                this.Dispose(true);
                throw;
            }
        }

        private ArchiveFormatInfo FindFormatByExtensionOnComStream(string extension, IInStream comStream)
        {
            if (string.IsNullOrWhiteSpace(extension))
            {
                return null;
            }

            string normalizedExtension = extension.Trim().TrimStart('.');
            System.Collections.Generic.IList<ArchiveFormatInfo> candidates = this.sevenZipHandle.FindFormatsByExtension(normalizedExtension);
            if (candidates.Count == 0)
            {
                return null;
            }

            if (candidates.Count == 1)
            {
                return candidates[0];
            }

            byte[] probe = ReadComStreamPrefix(comStream, 1024 * 1024);
            if (probe.Length > 0)
            {
                using (MemoryStream memory = new MemoryStream(probe, false))
                {
                    ArchiveFormatInfo signatureMatch = this.sevenZipHandle.FindFormatBySignature(memory);
                    if (signatureMatch != null)
                    {
                        foreach (ArchiveFormatInfo candidate in candidates)
                        {
                            if (candidate.ClassId == signatureMatch.ClassId)
                            {
                                return candidate;
                            }
                        }
                    }

                    SevenZipFormat legacyFormat;
                    if (TryGuessSignature(probe, out legacyFormat))
                    {
                        ArchiveFormatInfo legacyInfo = this.FindFormatByLegacyFormat(legacyFormat);
                        if (legacyInfo != null)
                        {
                            return legacyInfo;
                        }
                    }
                }
            }

            return candidates[0];
        }

        private static byte[] ReadComStreamPrefix(IInStream comStream, int maxLength)
        {
            const uint seekSet = 0;
            using (MemoryStream memory = new MemoryStream())
            {
                byte[] buffer = new byte[64 * 1024];
                int remaining = maxLength;
                while (remaining > 0)
                {
                    uint read = comStream.Read(buffer, (uint) Math.Min(buffer.Length, remaining));
                    if (read == 0)
                    {
                        break;
                    }

                    memory.Write(buffer, 0, (int) read);
                    remaining -= (int) read;
                }

                comStream.Seek(0, seekSet, IntPtr.Zero);
                return memory.ToArray();
            }
        }

        private static bool TryGuessFormatFromComStream(IInStream comStream, out SevenZipFormat format)
        {
            byte[] probe = ReadComStreamPrefix(comStream, 1024 * 1024);
            return TryGuessSignature(probe, out format);
        }

        private static bool TryGuessSignature(byte[] data, out SevenZipFormat format)
        {
            foreach (KeyValuePair<SevenZipFormat, byte[]> pair in Formats.FileSignatures)
            {
                if (data.Length >= pair.Value.Length)
                {
                    bool match = true;
                    for (int i = 0; i < pair.Value.Length; i++)
                    {
                        if (data[i] != pair.Value[i])
                        {
                            match = false;
                            break;
                        }
                    }

                    if (match)
                    {
                        format = pair.Key;
                        return true;
                    }
                }
            }

            format = SevenZipFormat.Undefined;
            return false;
        }

        /// <summary>
        /// Modern 7-Zip handles .001 files with the Split handler: it exposes one
        /// virtual item with the concatenated volume data, and the archive opens
        /// that item through IInArchiveGetStream. Do the same here so that
        /// archive.7z.001 opens directly as a 7z archive.
        /// </summary>
        private void TryChainSplitArchive()
        {
            if (!string.Equals(this.FormatName, "Split", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            this.EnsureOpened();
            if (this.archive.GetNumberOfItems() != 1)
            {
                return;
            }

            object mainSubfile = this.GetArchiveProperty(ItemPropId.kpidMainSubfile);
            uint mainIndex = 0;
            if (mainSubfile is uint)
            {
                mainIndex = (uint) mainSubfile;
            }
            else if (mainSubfile is ulong)
            {
                mainIndex = (uint) (ulong) mainSubfile;
            }
            else if (mainSubfile is int)
            {
                int value = (int) mainSubfile;
                if (value < 0)
                {
                    return;
                }

                mainIndex = (uint) value;
            }

            string innerName = this.GetPropertySafe<string>(mainIndex, ItemPropId.kpidPath);
            if (string.IsNullOrEmpty(innerName))
            {
                // Fall back to the base archive name without the .001 suffix.
                string fullName = this.openCallback != null && !string.IsNullOrEmpty(this.openCallback.SubArchiveName)
                    ? this.openCallback.SubArchiveName
                    : null;
                innerName = fullName;
            }

            IInArchiveGetStream getStream = this.archive as IInArchiveGetStream;
            if (getStream == null)
            {
                return;
            }

            ISequentialInStream sequential = getStream.GetStream(mainIndex);
            if (sequential == null)
            {
                return;
            }

            IInStream seekable = sequential as IInStream;
            if (seekable == null)
            {
                return;
            }

            ComInStreamWrapper wrapper = new ComInStreamWrapper(sequential, seekable);
            ArchiveFile nested = new ArchiveFile(wrapper, innerName, innerName, this.libraryFilePath, this.defaultPassword);

            ArchiveFile outer = new ArchiveFile();
            outer.sevenZipHandle = this.sevenZipHandle;
            outer.archive = this.archive;
            outer.archiveStream = this.archiveStream;
            outer.openCallback = this.openCallback;
            outer.ownsSourceStream = this.ownsSourceStream;
            outer.archiveOpened = true;
            outer.Format = this.Format;
            outer.FormatName = this.FormatName;
            outer.defaultPassword = this.defaultPassword;

            this.sevenZipHandle = nested.sevenZipHandle;
            nested.sevenZipHandle = null;
            this.archive = nested.archive;
            nested.archive = null;
            this.archiveStream = nested.archiveStream;
            nested.archiveStream = null;
            this.openCallback = nested.openCallback;
            nested.openCallback = null;
            this.Format = nested.Format;
            this.FormatName = nested.FormatName;
            this.ownsSourceStream = true;
            this.archiveOpened = false;
            this.entries = null;
            this.chainedParent = outer;
        }

        public IList<Entry> Entries
        {
            get
            {
                if (this.entries != null)
                {
                    return this.entries;
                }

                this.EnsureOpened();

                uint itemsCount = this.archive.GetNumberOfItems();
                // Avoid reserving attacker-controlled amounts of memory from the
                // archive header. The list grows as entries are actually read.
                int initialCapacity = itemsCount > 4096 ? 4096 : (int) itemsCount;
                List<Entry> loadedEntries = new List<Entry>(initialCapacity);

                for (uint fileIndex = 0; fileIndex < itemsCount; fileIndex++)
                {
                    string fileName = this.GetProperty<string>(fileIndex, ItemPropId.kpidPath);
                    bool isFolder = this.GetProperty<bool>(fileIndex, ItemPropId.kpidIsFolder);
                    bool isEncrypted = this.GetProperty<bool>(fileIndex, ItemPropId.kpidEncrypted);
                    ulong size = this.GetProperty<ulong>(fileIndex, ItemPropId.kpidSize);
                    ulong packedSize = this.GetProperty<ulong>(fileIndex, ItemPropId.kpidPackedSize);
                    DateTime creationTime = this.GetPropertySafe<DateTime>(fileIndex, ItemPropId.kpidCreationTime);
                    DateTime lastWriteTime = this.GetPropertySafe<DateTime>(fileIndex, ItemPropId.kpidLastWriteTime);
                    DateTime lastAccessTime = this.GetPropertySafe<DateTime>(fileIndex, ItemPropId.kpidLastAccessTime);
                    uint crc = this.GetPropertySafe<uint>(fileIndex, ItemPropId.kpidCRC);
                    uint attributes = this.GetPropertySafe<uint>(fileIndex, ItemPropId.kpidAttributes);
                    string comment = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidComment);
                    string hostOS = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidHostOS);
                    string method = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidMethod);
                    bool isSplitBefore = this.GetPropertySafe<bool>(fileIndex, ItemPropId.kpidSplitBefore);
                    bool isSplitAfter = this.GetPropertySafe<bool>(fileIndex, ItemPropId.kpidSplitAfter);

                    loadedEntries.Add(new Entry(this.archive, fileIndex)
                    {
                        FileName = fileName,
                        IsFolder = isFolder,
                        IsEncrypted = isEncrypted,
                        Size = size,
                        PackedSize = packedSize,
                        CreationTime = creationTime,
                        LastWriteTime = lastWriteTime,
                        LastAccessTime = lastAccessTime,
                        CRC = crc,
                        Attributes = attributes,
                        Comment = comment,
                        HostOS = hostOS,
                        Method = method,
                        IsSplitBefore = isSplitBefore,
                        IsSplitAfter = isSplitAfter,
                        DictionarySize = this.GetPropertyNullable<uint>(fileIndex, ItemPropId.kpidDictionarySize),
                        Block = this.GetPropertyNullable<ulong>(fileIndex, ItemPropId.kpidBlock),
                        Position = this.GetPropertyNullable<ulong>(fileIndex, ItemPropId.kpidPosition),
                        IsAnti = this.GetPropertySafe<bool>(fileIndex, ItemPropId.kpidIsAnti),
                        Type = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidType),
                        User = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidUser),
                        Group = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidGroup),
                        FileSystem = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidFileSystem),
                        SymLink = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidSymLink),
                        HardLink = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidHardLink),
                        INode = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidINode),
                        IsAlternateDataStream = this.GetPropertySafe<bool>(fileIndex, ItemPropId.kpidIsAltStream),
                        StreamId = this.GetPropertyNullable<uint>(fileIndex, ItemPropId.kpidStreamId),
                        ChangeTime = this.GetPropertySafe<DateTime>(fileIndex, ItemPropId.kpidChangeTime),
                        PosixAttributes = this.GetPropertyNullable<uint>(fileIndex, ItemPropId.kpidPosixAttrib),
                        Sha1 = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidSha1),
                        Sha256 = this.GetPropertySafe<string>(fileIndex, ItemPropId.kpidSha256),
                        DefaultPassword = this.defaultPassword
                    });
                }

                this.entries = loadedEntries;
                return this.entries;
            }
        }

        private static string GetInnerVolumeExtension(string archiveFilePath)
        {
            string extension = Path.GetExtension(archiveFilePath);
            if (string.IsNullOrEmpty(extension))
            {
                return null;
            }

            // Multi-volume archives such as archive.7z.001 can fall back to the
            // inner extension when no handler claims the numeric suffix.
            string trimmed = extension.TrimStart('.');
            bool allDigits = trimmed.Length > 0 && trimmed.All(char.IsDigit);
            if (allDigits)
            {
                return Path.GetExtension(Path.GetFileNameWithoutExtension(archiveFilePath));
            }

            return null;
        }

        internal void EnsureOpened()
        {
            if (this.archiveOpened)
            {
                return;
            }

            ulong checkPosition = 32 * 1024;
            int openResult = this.archive.Open(this.archiveStream, ref checkPosition, this.openCallback);
            if (openResult != 0)
            {
                throw new SevenZipException("Unable to open archive. HRESULT: 0x" + openResult.ToString("X8", CultureInfo.InvariantCulture));
            }

            this.archiveOpened = true;
        }

        internal ArchiveFormatInfo FindFormatByExtension(string extension, Stream detectionStream)
        {
            if (string.IsNullOrWhiteSpace(extension))
            {
                return null;
            }

            string normalizedExtension = extension.Trim().TrimStart('.');
            IList<ArchiveFormatInfo> candidates = this.sevenZipHandle.FindFormatsByExtension(normalizedExtension);
            if (candidates.Count == 0)
            {
                return null;
            }

            // Some extensions (notably .exe and .rar) are shared by multiple
            // handlers. Prefer 7-Zip's own signature probe when there is ambiguity.
            if (candidates.Count > 1)
            {
                ArchiveFormatInfo signatureMatch = this.sevenZipHandle.FindFormatBySignature(detectionStream);
                if (signatureMatch != null)
                {
                    ArchiveFormatInfo matchingCandidate = candidates.FirstOrDefault(
                        candidate => candidate.ClassId == signatureMatch.ClassId);
                    if (matchingCandidate != null)
                    {
                        return matchingCandidate;
                    }
                }
            }

            if (string.Equals(normalizedExtension, "rar", StringComparison.OrdinalIgnoreCase) && candidates.Count > 1)
            {
                bool isRar5 = IsRar5(detectionStream);
                Guid expectedId = Formats.FormatGuidMapping[isRar5 ? SevenZipFormat.Rar5 : SevenZipFormat.Rar];
                ArchiveFormatInfo rarFormat = candidates.FirstOrDefault(candidate => candidate.ClassId == expectedId);
                if (rarFormat != null)
                {
                    return rarFormat;
                }
            }

            return candidates[0];
        }

        internal ArchiveFormatInfo FindFormatByLegacyFormat(SevenZipFormat format)
        {
            Guid classId;
            if (!Formats.FormatGuidMapping.TryGetValue(format, out classId))
            {
                return null;
            }

            return this.sevenZipHandle.FindFormatByClassId(classId);
        }

        private SevenZipFormat GetLegacyFormat(Guid classId)
        {
            foreach (KeyValuePair<SevenZipFormat, Guid> pair in Formats.FormatGuidMapping)
            {
                if (pair.Value == classId)
                {
                    return pair.Key;
                }
            }

            return SevenZipFormat.Undefined;
        }

        private static bool IsRar5(Stream stream)
        {
            if (stream == null || !stream.CanRead || !stream.CanSeek)
            {
                return false;
            }

            long originalPosition = stream.Position;
            try
            {
                byte[] signature = new byte[8];
                int bytesRead = stream.Read(signature, 0, signature.Length);
                byte[] rar5Signature = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00 };
                return bytesRead == rar5Signature.Length && signature.SequenceEqual(rar5Signature);
            }
            finally
            {
                stream.Position = originalPosition;
            }
        }

        internal T GetPropertySafe<T>(uint fileIndex, ItemPropId name)
        {
            try
            {
                return this.GetProperty<T>(fileIndex, name);
            }
            catch (InvalidCastException)
            {
                return default(T);
            }
            catch (FormatException)
            {
                return default(T);
            }
            catch (OverflowException)
            {
                return default(T);
            }
        }

        internal T? GetPropertyNullable<T>(uint fileIndex, ItemPropId name) where T : struct
        {
            try
            {
                PropVariant propVariant = new PropVariant();
                object value;
                try
                {
                    this.archive.GetProperty(fileIndex, name, ref propVariant);
                    if (propVariant.VarType == VarEnum.VT_EMPTY || propVariant.VarType == VarEnum.VT_NULL)
                    {
                        return null;
                    }

                    value = propVariant.GetObject();
                }
                finally
                {
                    propVariant.Clear();
                }

                if (value == null)
                {
                    return null;
                }

                if (value is T)
                {
                    return (T) value;
                }

                return (T) Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture);
            }
            catch (InvalidCastException)
            {
                return null;
            }
            catch (FormatException)
            {
                return null;
            }
            catch (OverflowException)
            {
                return null;
            }
        }

        internal T GetProperty<T>(uint fileIndex, ItemPropId name)
        {
            PropVariant propVariant = new PropVariant();
            object value;
            try
            {
                this.archive.GetProperty(fileIndex, name, ref propVariant);
                value = propVariant.GetObject();
            }
            finally
            {
                propVariant.Clear();
            }

            if (value == null)
            {
                return default(T);
            }

            Type targetType = typeof(T);
            bool isNullable = targetType.IsGenericType && targetType.GetGenericTypeDefinition() == typeof(Nullable<>);
            Type underlyingType = isNullable ? Nullable.GetUnderlyingType(targetType) : targetType;

            if (underlyingType == typeof(byte[]) && value is string)
            {
                // Raw props may arrive as a VT_BSTR containing binary bytes.
                byte[] bytes = new byte[((string) value).Length];
                for (int i = 0; i < bytes.Length; i++)
                {
                    bytes[i] = (byte) ((string) value)[i];
                }

                return (T) (object) bytes;
            }

            if (underlyingType.IsInstanceOfType(value))
            {
                return (T) value;
            }

            object converted = Convert.ChangeType(value, underlyingType, CultureInfo.InvariantCulture);
            return (T) converted;
        }

        private bool GuessFormatFromSignature(Stream stream, out SevenZipFormat format)
        {
            if (stream == null || !stream.CanRead || !stream.CanSeek)
            {
                format = SevenZipFormat.Undefined;
                return false;
            }

            long originalPosition = stream.Position;
            try
            {
                int longestSignature = Formats.FileSignatures.Values.Max(value => value.Length);
                byte[] archiveSignature = new byte[longestSignature];
                int bytesRead = stream.Read(archiveSignature, 0, archiveSignature.Length);
                if (bytesRead == 0)
                {
                    format = SevenZipFormat.Undefined;
                    return false;
                }

                foreach (KeyValuePair<SevenZipFormat, byte[]> pair in Formats.FileSignatures)
                {
                    if (bytesRead >= pair.Value.Length && archiveSignature.Take(pair.Value.Length).SequenceEqual(pair.Value))
                    {
                        format = pair.Key;
                        return true;
                    }
                }

                format = SevenZipFormat.Undefined;
                return false;
            }
            finally
            {
                stream.Position = originalPosition;
            }
        }

        internal void ReportProgress(ArchiveProgressEventArgs args)
        {
            EventHandler<ArchiveProgressEventArgs> handler = this.Progress;
            if (handler != null)
            {
                handler(this, args);
            }
        }

        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }

        ~ArchiveFile()
        {
            this.Dispose(false);
        }

        protected void Dispose(bool disposing)
        {
            if (this.archive != null)
            {
                try
                {
                    if (this.archiveOpened)
                    {
                        this.archive.Close();
                    }
                }
                catch
                {
                    // Continue releasing native resources even when Close fails.
                }

                try
                {
                    if (Marshal.IsComObject(this.archive))
                    {
                        Marshal.ReleaseComObject(this.archive);
                    }
                }
                catch
                {
                    // Finalizer and dispose paths must not leave the DLL loaded.
                }

                this.archive = null;
            }

            this.archiveOpened = false;
            this.entries = null;

            if (this.openCallback != null)
            {
                this.openCallback.Dispose();
                this.openCallback = null;
            }

            if (this.archiveStream != null)
            {
                // Only close streams that this instance owns (file-based, nested
                // memory or chained COM stream).
                if (this.ownsSourceStream)
                {
                    IDisposable disposableStream = this.archiveStream as IDisposable;
                    if (disposableStream != null)
                    {
                        try
                        {
                            disposableStream.Dispose();
                        }
                        catch
                        {
                            // Ignore cleanup failures.
                        }
                    }
                }

                this.archiveStream = null;
            }

            if (this.sevenZipHandle != null)
            {
                this.sevenZipHandle.Dispose();
                this.sevenZipHandle = null;
            }

            if (this.chainedParent != null)
            {
                ArchiveFile parent = this.chainedParent;
                this.chainedParent = null;
                try
                {
                    parent.Dispose();
                }
                catch
                {
                    // Ignore cleanup failures.
                }
            }
        }
    }
}
