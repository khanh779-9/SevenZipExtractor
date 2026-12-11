using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    /// <summary>
    /// Reads archive entries through the native 7z.dll IInArchive interface.
    /// The loaded DLL supplies the format list at runtime, so the wrapper can
    /// use handlers added in newer 7-Zip releases without a hard-coded CLSID table.
    /// </summary>
    public class ArchiveFile : IDisposable
    {
        private SevenZipHandle sevenZipHandle;
        private readonly IInArchive archive;
        private readonly InStreamWrapper archiveStream;
        private IList<Entry> entries;
        private string libraryFilePath;

        /// <summary>
        /// The legacy strongly-typed format value. Newly added native formats
        /// that are not represented by this enum return Undefined.
        /// </summary>
        public SevenZipFormat Format { get; private set; }

        /// <summary>
        /// The format name reported by the loaded 7z.dll (for example, ISO or APFS).
        /// </summary>
        public string FormatName { get; private set; }

        public ArchiveFile(string archiveFilePath, string libraryFilePath = null)
        {
            if (string.IsNullOrWhiteSpace(archiveFilePath))
            {
                throw new ArgumentNullException(nameof(archiveFilePath));
            }

            if (!File.Exists(archiveFilePath))
            {
                throw new SevenZipException("Archive file not found: " + archiveFilePath);
            }

            this.libraryFilePath = libraryFilePath;
            this.InitializeAndValidateLibrary();

            try
            {
                ArchiveFormatInfo formatInfo;
                using (FileStream detectionStream = new FileStream(archiveFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    string extension = Path.GetExtension(archiveFilePath);
                    formatInfo = this.FindFormatByExtension(extension, detectionStream);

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
                this.archiveStream = new InStreamWrapper(new FileStream(archiveFilePath, FileMode.Open, FileAccess.Read, FileShare.Read));
            }
            catch
            {
                this.Dispose(true);
                throw;
            }
        }

        public ArchiveFile(Stream archiveStream, SevenZipFormat? format = null, string libraryFilePath = null)
        {
            if (archiveStream == null)
            {
                throw new ArgumentNullException(nameof(archiveStream));
            }

            if (!archiveStream.CanRead || !archiveStream.CanSeek)
            {
                throw new SevenZipException("The input stream must support reading and seeking because 7z.dll uses IInStream.");
            }

            this.libraryFilePath = libraryFilePath;
            this.InitializeAndValidateLibrary();

            try
            {
                ArchiveFormatInfo detectedNativeFormat = null;
                if (format == null)
                {
                    detectedNativeFormat = this.sevenZipHandle.FindFormatBySignature(archiveStream);
                    if (detectedNativeFormat == null)
                    {
                        SevenZipFormat detectedFormat;
                        if (this.GuessFormatFromSignature(archiveStream, out detectedFormat))
                        {
                            format = detectedFormat;
                        }
                        else
                        {
                            throw new SevenZipException("Unable to guess the archive format from the stream. Specify SevenZipFormat explicitly.");
                        }
                    }
                }

                ArchiveFormatInfo formatInfo = detectedNativeFormat;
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
                this.archiveStream = new InStreamWrapper(archiveStream);
            }
            catch
            {
                this.Dispose(true);
                throw;
            }
        }

        /// <summary>
        /// Extracts entries to a directory. Entry paths are canonicalized and
        /// checked to prevent Zip Slip / path traversal outside outputFolder.
        /// </summary>
        public void Extract(string outputFolder, bool overwrite = false, string password = null)
        {
            if (string.IsNullOrWhiteSpace(outputFolder))
            {
                throw new ArgumentNullException(nameof(outputFolder));
            }

            string outputRoot = Path.GetFullPath(outputFolder);
            Directory.CreateDirectory(outputRoot);

            this.Extract(entry =>
            {
                string fileName = GetSafeOutputPath(outputRoot, entry.FileName);
                if (entry.IsFolder || !File.Exists(fileName) || overwrite)
                {
                    return fileName;
                }

                return null;
            }, password);
        }

        /// <summary>
        /// Extracts entries using caller-provided output paths. The caller is
        /// responsible for validating any custom paths returned by getOutputPath.
        /// Returning null skips an entry.
        /// </summary>
        public void Extract(Func<Entry, string> getOutputPath, string password = null)
        {
            if (getOutputPath == null)
            {
                throw new ArgumentNullException(nameof(getOutputPath));
            }

            IList<Stream> fileStreams = new List<Stream>();
            try
            {
                foreach (Entry entry in this.Entries)
                {
                    string outputPath = getOutputPath(entry);
                    if (outputPath == null)
                    {
                        fileStreams.Add(null);
                        continue;
                    }

                    if (entry.IsFolder)
                    {
                        Directory.CreateDirectory(outputPath);
                        fileStreams.Add(null);
                        continue;
                    }

                    string directoryName = Path.GetDirectoryName(outputPath);
                    if (!string.IsNullOrWhiteSpace(directoryName))
                    {
                        Directory.CreateDirectory(directoryName);
                    }

                    fileStreams.Add(File.Create(outputPath));
                }

                ArchiveStreamsCallback callback = new ArchiveStreamsCallback(fileStreams, password);
                int result = this.archive.Extract(null, 0xFFFFFFFF, 0, callback);
                if (result != 0)
                {
                    Marshal.ThrowExceptionForHR(result);
                    throw new SevenZipException("7z.dll extraction failed with HRESULT 0x" + result.ToString("X8", CultureInfo.InvariantCulture));
                }

                if (callback.Error.HasValue)
                {
                    throw new SevenZipException("7z.dll reported an extraction error: " + callback.Error.Value);
                }
            }
            finally
            {
                foreach (Stream stream in fileStreams)
                {
                    if (stream != null)
                    {
                        stream.Dispose();
                    }
                }
            }
        }

        public IList<Entry> Entries
        {
            get
            {
                if (this.entries != null)
                {
                    return this.entries;
                }

                ulong checkPosition = 32 * 1024;
                int openResult = this.archive.Open(this.archiveStream, ref checkPosition, null);
                if (openResult != 0)
                {
                    throw new SevenZipException("Unable to open archive. HRESULT: 0x" + openResult.ToString("X8", CultureInfo.InvariantCulture));
                }

                uint itemsCount = this.archive.GetNumberOfItems();
                // Avoid reserving attacker-controlled amounts of memory from the
                // archive header. The list grows as entries are actually read.
                int initialCapacity = itemsCount > 4096 ? 4096 : (int)itemsCount;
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
                        IsSplitAfter = isSplitAfter
                    });
                }

                this.entries = loadedEntries;
                return this.entries;
            }
        }

        private static string GetSafeOutputPath(string outputRoot, string entryPath)
        {
            if (string.IsNullOrWhiteSpace(entryPath))
            {
                throw new SevenZipException("Archive entry has an empty path.");
            }

            // Windows alternate data streams and drive-qualified paths are not valid
            // archive-relative names for this extraction helper.
            if (entryPath.IndexOf(':') >= 0)
            {
                throw new SevenZipException("Archive entry contains a drive or alternate-stream separator: " + entryPath);
            }

            string relativePath = entryPath
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);

            if (Path.IsPathRooted(relativePath))
            {
                throw new SevenZipException("Archive entry contains a rooted path: " + entryPath);
            }

            string fullRoot = Path.GetFullPath(outputRoot);
            string fullPath = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
            string rootPrefix = fullRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? fullRoot
                : fullRoot + Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(fullPath, fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new SevenZipException("Archive entry resolves outside the extraction directory: " + entryPath);
            }

            return fullPath;
        }

        private ArchiveFormatInfo FindFormatByExtension(string extension, Stream detectionStream)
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

        private ArchiveFormatInfo FindFormatByLegacyFormat(SevenZipFormat format)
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

        private T GetPropertySafe<T>(uint fileIndex, ItemPropId name)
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

        private T GetProperty<T>(uint fileIndex, ItemPropId name)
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

            if (underlyingType.IsInstanceOfType(value))
            {
                return (T)value;
            }

            object converted = Convert.ChangeType(value, underlyingType, CultureInfo.InvariantCulture);
            return (T)converted;
        }

        private void InitializeAndValidateLibrary()
        {
            if (string.IsNullOrWhiteSpace(this.libraryFilePath))
            {
                string currentArchitecture = IntPtr.Size == 4 ? "x86" : "x64";
                string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;

                string[] candidates =
                {
                    Path.Combine(baseDirectory, "7z-" + currentArchitecture + ".dll"),
                    Path.Combine(baseDirectory, "bin", "7z-" + currentArchitecture + ".dll"),
                    Path.Combine(baseDirectory, "bin", currentArchitecture, "7z.dll"),
                    Path.Combine(baseDirectory, currentArchitecture, "7z.dll"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.dll")
                };

                this.libraryFilePath = candidates.FirstOrDefault(File.Exists);
            }

            if (string.IsNullOrWhiteSpace(this.libraryFilePath))
            {
                throw new SevenZipException("libraryFilePath is not set and 7z.dll could not be located.");
            }

            if (!File.Exists(this.libraryFilePath))
            {
                throw new SevenZipException("7z.dll not found: " + this.libraryFilePath);
            }

            // Pass an absolute path to LoadLibrary to avoid ambient DLL search
            // order resolving a different 7z.dll from the process working folder.
            this.libraryFilePath = Path.GetFullPath(this.libraryFilePath);

            try
            {
                this.sevenZipHandle = new SevenZipHandle(this.libraryFilePath);
            }
            catch (Exception exception)
            {
                throw new SevenZipException("Unable to initialize 7z.dll: " + this.libraryFilePath, exception);
            }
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
                    this.archive.Close();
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
            }

            if (this.archiveStream != null)
            {
                this.archiveStream.Dispose();
            }

            if (this.sevenZipHandle != null)
            {
                this.sevenZipHandle.Dispose();
                this.sevenZipHandle = null;
            }
        }
    }
}
