using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    public class Entry
    {
        private readonly IInArchive archive;
        private readonly uint index;

        internal Entry(IInArchive archive, uint index)
        {
            this.archive = archive;
            this.index = index;
        }

        internal uint Index
        {
            get { return this.index; }
        }

        internal string DefaultPassword { get; set; }

        /// <summary>
        /// Name of the file with its relative path within the archive
        /// </summary>
        public string FileName { get; internal set; }
        /// <summary>
        /// True if entry is a folder, false if it is a file
        /// </summary>
        public bool IsFolder { get; internal set; }
        /// <summary>
        /// Original entry size
        /// </summary>
        public ulong Size { get; internal set; }
        /// <summary>
        /// Entry size in a archived state
        /// </summary>
        public ulong PackedSize { get; internal set; }

        /// <summary>
        /// Date and time of the file (entry) creation
        /// </summary>
        public DateTime CreationTime { get; internal set; }

        /// <summary>
        /// Date and time of the last change of the file (entry)
        /// </summary>
        public DateTime LastWriteTime { get; internal set; }

        /// <summary>
        /// Date and time of the last access of the file (entry)
        /// </summary>
        public DateTime LastAccessTime { get; internal set; }

        /// <summary>
        /// CRC hash of the entry
        /// </summary>
        public UInt32 CRC { get; internal set; }

        /// <summary>
        /// Attributes of the entry
        /// </summary>
        public UInt32 Attributes { get; internal set; }

        /// <summary>
        /// True if entry is encrypted, otherwise false
        /// </summary>
        public bool IsEncrypted { get; internal set; }

        /// <summary>
        /// Comment of the entry
        /// </summary>
        public string Comment { get; internal set; }

        /// <summary>
        /// Compression method of the entry
        /// </summary>
        public string Method { get; internal set; }

        /// <summary>
        /// Host operating system of the entry
        /// </summary>
        public string HostOS { get; internal set; }

        /// <summary>
        /// True if there are parts of this file in previous split archive parts
        /// </summary>
        public bool IsSplitBefore { get; set; }

        /// <summary>
        /// True if there are parts of this file in next split archive parts
        /// </summary>
        public bool IsSplitAfter { get; set; }

        /// <summary>Dictionary size reported for compressed entries, when available.</summary>
        public uint? DictionarySize { get; internal set; }

        /// <summary>Block index for solid archives, when available.</summary>
        public ulong? Block { get; internal set; }

        /// <summary>Item position/offset reported by the handler, when available.</summary>
        public ulong? Position { get; internal set; }

        /// <summary>True if the entry is an anti-file (deletion marker).</summary>
        public bool IsAnti { get; internal set; }

        /// <summary>Entry type string reported by the handler.</summary>
        public string Type { get; internal set; }

        /// <summary>Owner user name for formats that store it.</summary>
        public string User { get; internal set; }

        /// <summary>Owner group name for formats that store it.</summary>
        public string Group { get; internal set; }

        /// <summary>File system name for disk image handlers.</summary>
        public string FileSystem { get; internal set; }

        /// <summary>Symbolic link target stored in the archive, if any.</summary>
        public string SymLink { get; internal set; }

        /// <summary>Hard link target stored in the archive, if any.</summary>
        public string HardLink { get; internal set; }

        /// <summary>File system inode identifier, when available.</summary>
        public string INode { get; internal set; }

        /// <summary>True if this item is an alternate data stream (for example NTFS ADS).</summary>
        public bool IsAlternateDataStream { get; internal set; }

        /// <summary>Alternate data stream id, when available.</summary>
        public uint? StreamId { get; internal set; }

        /// <summary>Metadata change time (ctime on Unix), when available.</summary>
        public DateTime ChangeTime { get; internal set; }

        /// <summary>POSIX mode bits, when available.</summary>
        public uint? PosixAttributes { get; internal set; }

        /// <summary>SHA-1 value stored by the handler, when available.</summary>
        public string Sha1 { get; internal set; }

        /// <summary>SHA-256 value stored by the handler, when available.</summary>
        public string Sha256 { get; internal set; }

        public bool IsSymLink
        {
            get { return !string.IsNullOrEmpty(this.SymLink); }
        }

        public bool IsHardLink
        {
            get { return !string.IsNullOrEmpty(this.HardLink); }
        }

        public void Extract(string fileName, bool preserveTimestamp = true, string password = null)
        {
            if (this.IsFolder)
            {
                Directory.CreateDirectory(fileName);
                return;
            }

            string directoryName = Path.GetDirectoryName(fileName);

            if (!string.IsNullOrWhiteSpace(directoryName))
            {
                Directory.CreateDirectory(directoryName);
            }

            using (FileStream fileStream = File.Create(fileName))
            {
                this.Extract(fileStream, password);
            }

            if (preserveTimestamp && this.LastWriteTime != DateTime.MinValue)
            {
                File.SetLastWriteTime(fileName, this.LastWriteTime);
            }
        }

        public void Extract(Stream stream, string password = null)
        {
            this.Extract(stream, password, null);
        }

        public void Extract(Stream stream, string password, ArchiveOptions options)
        {
            if (stream == null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            if (!stream.CanWrite)
            {
                throw new ArgumentException("The destination stream must be writable.", nameof(stream));
            }

            string effectivePassword = password ?? this.DefaultPassword;
            ArchiveStreamCallback callback = new ArchiveStreamCallback(this.index, stream, effectivePassword, options, null);
            int result = this.archive.Extract(new[] { this.index }, 1, 0, callback);

            if (options != null && options.CancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(options.CancellationToken);
            }

            if (result != 0)
            {
                Marshal.ThrowExceptionForHR(result);
                throw new SevenZipException("7z.dll extraction failed with HRESULT 0x" + result.ToString("X8", CultureInfo.InvariantCulture));
            }

            if (callback.Errors.Count > 0)
            {
                throw new SevenZipException("7z.dll could not extract entry '" + this.FileName + "': " + callback.Errors[0].Message);
            }
        }

        /// <summary>
        /// Opens a read-only stream for this entry through IInArchiveGetStream.
        /// The stream is sequential (non-seekable) and does not support writing.
        /// Handlers that do not implement IInArchiveGetStream throw
        /// NotSupportedException.
        /// </summary>
        public Stream OpenReadStream()
        {
            IInArchiveGetStream getStream = this.archive as IInArchiveGetStream;
            if (getStream == null)
            {
                throw new NotSupportedException("The archive handler does not support IInArchiveGetStream.");
            }

            ISequentialInStream sequentialStream = getStream.GetStream(this.index);
            if (sequentialStream == null)
            {
                throw new SevenZipException("7z.dll could not open a stream for entry '" + this.FileName + "'.");
            }

            return new SequentialReadStream(sequentialStream);
        }

        /// <summary>
        /// Reads any item property directly from the handler.
        /// </summary>
        public T GetProperty<T>(ItemPropId propId)
        {
            PropVariant propVariant = new PropVariant();
            object value;
            try
            {
                this.archive.GetProperty(this.index, propId, ref propVariant);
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
                return (T) value;
            }

            return (T) Convert.ChangeType(value, underlyingType, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Reads a raw (undecoded) item property through IArchiveGetRawProps.
        /// Returns null when the handler or property does not provide data.
        /// </summary>
        public byte[] GetRawProperty(ItemPropId propId)
        {
            IArchiveGetRawProps rawProps = this.archive as IArchiveGetRawProps;
            if (rawProps == null)
            {
                throw new NotSupportedException("The archive handler does not support IArchiveGetRawProps.");
            }

            IntPtr data;
            uint dataSize;
            uint propType;
            rawProps.GetRawProp(this.index, propId, out data, out dataSize, out propType);
            if (data == IntPtr.Zero || dataSize == 0)
            {
                return null;
            }

            byte[] result = new byte[dataSize];
            Marshal.Copy(data, result, 0, (int) dataSize);
            return result;
        }

        /// <summary>
        /// Gets the parent item index and parent type (0 = directory, 1 = alternate stream).
        /// </summary>
        public bool TryGetParent(out uint parentIndex, out uint parentType)
        {
            IArchiveGetRawProps rawProps = this.archive as IArchiveGetRawProps;
            if (rawProps == null)
            {
                parentIndex = uint.MaxValue;
                parentType = 0;
                return false;
            }

            rawProps.GetParent(this.index, out parentIndex, out parentType);
            return parentIndex != uint.MaxValue;
        }
    }

    internal sealed class SequentialReadStream : Stream
    {
        private readonly ISequentialInStream baseStream;
        private bool disposed;

        public SequentialReadStream(ISequentialInStream baseStream)
        {
            this.baseStream = baseStream;
        }

        public override bool CanRead
        {
            get { return !this.disposed; }
        }

        public override bool CanSeek
        {
            get { return false; }
        }

        public override bool CanWrite
        {
            get { return false; }
        }

        public override long Length
        {
            get { throw new NotSupportedException(); }
        }

        public override long Position
        {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (this.disposed)
            {
                throw new ObjectDisposedException("SequentialReadStream");
            }

            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            if (offset < 0 || count < 0 || offset + count > buffer.Length)
            {
                throw new ArgumentOutOfRangeException("count");
            }

            if (count == 0)
            {
                return 0;
            }

            if (offset == 0 && count == buffer.Length)
            {
                return (int) this.baseStream.Read(buffer, (uint) count);
            }

            byte[] temp = new byte[count];
            int read = (int) this.baseStream.Read(temp, (uint) count);
            if (read > 0)
            {
                Buffer.BlockCopy(temp, 0, buffer, offset, read);
            }

            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (!this.disposed)
            {
                this.disposed = true;
                if (disposing && this.baseStream != null && Marshal.IsComObject(this.baseStream))
                {
                    Marshal.ReleaseComObject(this.baseStream);
                }
            }

            base.Dispose(disposing);
        }
    }
}
