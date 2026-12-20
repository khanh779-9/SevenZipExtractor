using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SevenZipExtractor
{
    /// <summary>
    /// Describes one item to add to a new or existing archive.
    /// </summary>
    public sealed class ArchiveEntrySource
    {
        /// <summary>Path/name of the item inside the archive (use '/' or '\').</summary>
        public string FileName { get; set; }

        /// <summary>Path of a file on disk. Used when SourceStream is null.</summary>
        public string SourceFilePath { get; set; }

        /// <summary>Stream with the file data. The caller keeps ownership of the stream.</summary>
        public Stream SourceStream { get; set; }

        public bool IsFolder { get; set; }

        /// <summary>True when the entry is an NTFS alternate data stream (for example "file.txt:stream").</summary>
        public bool IsAlternateDataStream { get; set; }

        /// <summary>Size in bytes. Required for non-seekable streams.</summary>
        public ulong? Size { get; set; }

        public DateTime? CreationTime { get; set; }
        public DateTime? LastWriteTime { get; set; }
        public DateTime? LastAccessTime { get; set; }
        public uint? Attributes { get; set; }
        public uint? PosixAttributes { get; set; }

        public static ArchiveEntrySource FromFile(string filePath, string entryName = null)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentNullException(nameof(filePath));
            }

            FileInfo info = new FileInfo(filePath);
            if (!info.Exists)
            {
                throw new FileNotFoundException("Source file not found.", filePath);
            }

            ArchiveEntrySource source = new ArchiveEntrySource();
            source.SourceFilePath = info.FullName;
            source.FileName = entryName ?? info.Name;
            source.IsFolder = false;
            source.Size = (ulong) info.Length;
            source.CreationTime = info.CreationTime;
            source.LastWriteTime = info.LastWriteTime;
            source.LastAccessTime = info.LastAccessTime;
            source.Attributes = (uint) info.Attributes;
            return source;
        }

        public static ArchiveEntrySource FromStream(Stream stream, string entryName, DateTime? lastWriteTime = null)
        {
            if (stream == null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            if (string.IsNullOrWhiteSpace(entryName))
            {
                throw new ArgumentNullException(nameof(entryName));
            }

            ArchiveEntrySource source = new ArchiveEntrySource();
            source.SourceStream = stream;
            source.FileName = entryName;
            source.IsFolder = false;
            if (stream.CanSeek)
            {
                source.Size = (ulong) (stream.Length - stream.Position);
            }

            source.LastWriteTime = lastWriteTime ?? DateTime.Now;
            source.Attributes = (uint) FileAttributes.Archive;
            return source;
        }

        public static ArchiveEntrySource Folder(string entryName)
        {
            if (string.IsNullOrWhiteSpace(entryName))
            {
                throw new ArgumentNullException(nameof(entryName));
            }

            ArchiveEntrySource source = new ArchiveEntrySource();
            source.FileName = entryName;
            source.IsFolder = true;
            source.Size = 0;
            source.Attributes = (uint) FileAttributes.Directory;
            return source;
        }
    }

    public sealed class ArchiveCreateOptions
    {
        /// <summary>Password for the created archive (AES-256 in 7z/ZIP).</summary>
        public string Password { get; set; }

        /// <summary>Password used to open the existing archive during Update.</summary>
        public string ExistingArchivePassword { get; set; }

        /// <summary>Compression level 0 (store) to 9 (ultra).</summary>
        public int? CompressionLevel { get; set; }

        /// <summary>Compression method name, for example LZMA2, Deflate, BZip2, Copy.</summary>
        public string CompressionMethod { get; set; }

        /// <summary>Dictionary size in bytes for LZMA/LZMA2.</summary>
        public uint? DictionarySize { get; set; }

        /// <summary>Solid compression flag for formats that support it.</summary>
        public bool? Solid { get; set; }

        /// <summary>Number of compression threads.</summary>
        public int? Threads { get; set; }

        /// <summary>Encrypt archive headers (7z format).</summary>
        public bool? EncryptHeaders { get; set; }

        /// <summary>Additional 7-Zip handler properties keyed by 7-Zip property name.</summary>
        public IDictionary<string, object> CustomProperties { get; set; }

        /// <summary>Optional explicit path to 7z.dll.</summary>
        public string LibraryFilePath { get; set; }

        public CancellationToken CancellationToken { get; set; }

        public Action<ArchiveProgressEventArgs> Progress { get; set; }
    }
}
