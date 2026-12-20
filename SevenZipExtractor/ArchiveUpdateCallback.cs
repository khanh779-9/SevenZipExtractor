using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace SevenZipExtractor
{
    internal sealed class UpdateItem
    {
        public ArchiveEntrySource Source { get; set; }
        public bool NewData { get; set; }
        public bool NewProps { get; set; }
        public uint IndexInArchive { get; set; }
    }

    internal sealed class ArchiveUpdateCallback : IArchiveUpdateCallback, ICryptoGetTextPassword, ICryptoGetTextPassword2, IDisposable
    {
        private readonly IList<UpdateItem> items;
        private readonly string password;
        private readonly CancellationToken cancellationToken;
        private readonly Action<ArchiveProgressEventArgs> onProgress;
        private readonly List<IDisposable> ownedStreams = new List<IDisposable>();
        private int operationError;
        private ulong? total;

        public ArchiveUpdateCallback(IList<UpdateItem> items, string password, ArchiveCreateOptions options)
        {
            this.items = items;
            this.password = password;
            if (options != null)
            {
                this.cancellationToken = options.CancellationToken;
                this.onProgress = options.Progress;
            }
        }

        public int OperationError
        {
            get { return this.operationError; }
        }

        public int Count
        {
            get { return this.items.Count; }
        }

        public void SetTotal(ulong total)
        {
            this.total = total;
            this.Report(0);
        }

        public void SetCompleted(ref ulong completeValue)
        {
            this.Report(completeValue);
        }

        private void Report(ulong completed)
        {
            Action<ArchiveProgressEventArgs> handler = this.onProgress;
            if (handler != null)
            {
                handler(new ArchiveProgressEventArgs(completed, this.total));
            }
        }

        public int GetUpdateItemInfo(uint index, out int newData, out int newProps, out uint indexInArchive)
        {
            if (index >= (uint) this.items.Count)
            {
                newData = 0;
                newProps = 0;
                indexInArchive = uint.MaxValue;
                return unchecked((int) 0x80070057); // E_INVALIDARG
            }

            UpdateItem item = this.items[(int) index];
            newData = item.NewData ? 1 : 0;
            newProps = item.NewProps ? 1 : 0;
            indexInArchive = item.IndexInArchive;
            return 0;
        }

        public void GetProperty(uint index, ItemPropId propID, IntPtr value)
        {
            NativePropVariant.SetEmpty(value);
            if (index >= (uint) this.items.Count)
            {
                return;
            }

            UpdateItem item = this.items[(int) index];
            ArchiveEntrySource source = item.Source;
            if (source == null || !item.NewProps)
            {
                return;
            }

            try
            {
                switch (propID)
                {
                    case ItemPropId.kpidPath:
                        NativePropVariant.SetString(value, (source.FileName ?? string.Empty).Replace('/', '\\'));
                        break;
                    case ItemPropId.kpidIsFolder:
                        NativePropVariant.SetBool(value, source.IsFolder);
                        break;
                    case ItemPropId.kpidSize:
                        NativePropVariant.SetUInt64(value, GetSize(source));
                        break;
                    case ItemPropId.kpidIsAnti:
                        NativePropVariant.SetBool(value, false);
                        break;
                    case ItemPropId.kpidIsAltStream:
                        NativePropVariant.SetBool(value, source.IsAlternateDataStream);
                        break;
                    case ItemPropId.kpidAttributes:
                        NativePropVariant.SetUInt32(value, source.Attributes ?? (uint) (source.IsFolder ? FileAttributes.Directory : FileAttributes.Archive));
                        break;
                    case ItemPropId.kpidPosixAttrib:
                        if (source.PosixAttributes.HasValue)
                        {
                            NativePropVariant.SetUInt32(value, source.PosixAttributes.Value);
                        }
                        break;
                    case ItemPropId.kpidCreationTime:
                        if (source.CreationTime.HasValue && source.CreationTime.Value.Year > 1900)
                        {
                            NativePropVariant.SetFileTime(value, source.CreationTime.Value);
                        }
                        break;
                    case ItemPropId.kpidLastWriteTime:
                        if (source.LastWriteTime.HasValue && source.LastWriteTime.Value.Year > 1900)
                        {
                            NativePropVariant.SetFileTime(value, source.LastWriteTime.Value);
                        }
                        break;
                    case ItemPropId.kpidLastAccessTime:
                        if (source.LastAccessTime.HasValue && source.LastAccessTime.Value.Year > 1900)
                        {
                            NativePropVariant.SetFileTime(value, source.LastAccessTime.Value);
                        }
                        break;
                }
            }
            catch
            {
                NativePropVariant.SetEmpty(value);
            }
        }

        private static ulong GetSize(ArchiveEntrySource source)
        {
            if (source.IsFolder)
            {
                return 0;
            }

            if (source.Size.HasValue)
            {
                return source.Size.Value;
            }

            if (source.SourceStream != null)
            {
                if (source.SourceStream.CanSeek)
                {
                    return (ulong) (source.SourceStream.Length - source.SourceStream.Position);
                }
            }
            else if (!string.IsNullOrEmpty(source.SourceFilePath))
            {
                FileInfo info = new FileInfo(source.SourceFilePath);
                if (info.Exists)
                {
                    return (ulong) info.Length;
                }
            }

            throw new SevenZipException("Size is unknown for archive item '" + source.FileName + "'. Set ArchiveEntrySource.Size for non-seekable streams.");
        }

        [PreserveSig]
        public int GetStream(uint index, out ISequentialInStream inStream)
        {
            inStream = null;
            if (this.cancellationToken.IsCancellationRequested)
            {
                return unchecked((int) 0x80004004); // E_ABORT
            }

            if (index >= (uint) this.items.Count)
            {
                return 0;
            }

            UpdateItem item = this.items[(int) index];
            ArchiveEntrySource source = item.Source;
            if (source == null || !item.NewData || source.IsFolder)
            {
                return 0;
            }

            try
            {
                if (source.SourceStream != null)
                {
                    inStream = new SequentialInStreamWrapper(source.SourceStream, false);
                    return 0;
                }

                if (string.IsNullOrEmpty(source.SourceFilePath) || !File.Exists(source.SourceFilePath))
                {
                    return 1; // S_FALSE: skip this item
                }

                FileStream fileStream = new FileStream(source.SourceFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                this.ownedStreams.Add(fileStream);
                inStream = new SequentialInStreamWrapper(fileStream, false);
                return 0;
            }
            catch
            {
                inStream = null;
                return 1; // S_FALSE
            }
        }

        public void SetOperationResult(int operationResult)
        {
            if (operationResult != 0 && this.operationError == 0)
            {
                this.operationError = operationResult;
            }
        }

        public int CryptoGetTextPassword(out string password)
        {
            password = this.password ?? string.Empty;
            return 0;
        }

        public int CryptoGetTextPassword2(ref int passwordIsDefined, out string password)
        {
            if (this.password == null)
            {
                passwordIsDefined = 0;
                password = null;
            }
            else
            {
                passwordIsDefined = 1;
                password = this.password;
            }

            return 0;
        }

        public void Dispose()
        {
            foreach (IDisposable stream in this.ownedStreams)
            {
                try
                {
                    stream.Dispose();
                }
                catch
                {
                    // Ignore cleanup failures.
                }
            }

            this.ownedStreams.Clear();
        }
    }
}
