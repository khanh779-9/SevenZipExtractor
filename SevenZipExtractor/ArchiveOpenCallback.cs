using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    /// <summary>
    /// Implements the open-time callbacks used by 7z.dll:
    /// password prompt (including encrypted headers), multi-volume streams,
    /// sub-archive name and open progress.
    /// </summary>
    internal sealed class ArchiveOpenCallback : IArchiveOpenCallback, IArchiveOpenVolumeCallback, IArchiveOpenSetSubArchiveName, ICryptoGetTextPassword, ICryptoGetTextPassword2, IDisposable
    {
        private readonly string password;
        private readonly string baseDirectory;
        private readonly string baseFileName;
        private readonly Action<ArchiveProgressEventArgs> onProgress;
        private readonly List<Stream> volumeStreams = new List<Stream>();
        private readonly FileInfo baseFileInfo;
        private string subArchiveName;
        private ulong? total;
        private bool disposed;

        public ArchiveOpenCallback(string password, string archiveFilePath, string subArchiveName, Action<ArchiveProgressEventArgs> onProgress)
        {
            this.password = password;
            this.subArchiveName = subArchiveName;
            this.onProgress = onProgress;
            if (!string.IsNullOrEmpty(archiveFilePath))
            {
                this.baseDirectory = Path.GetDirectoryName(Path.GetFullPath(archiveFilePath));
                this.baseFileName = Path.GetFileName(archiveFilePath);
                try
                {
                    this.baseFileInfo = new FileInfo(archiveFilePath);
                }
                catch
                {
                    this.baseFileInfo = null;
                }
            }
        }

        public string SubArchiveName
        {
            get { return this.subArchiveName; }
        }

        public void SetTotal(IntPtr files, IntPtr bytes)
        {
            if (bytes != IntPtr.Zero)
            {
                this.total = unchecked((ulong) Marshal.ReadInt64(bytes));
                this.Report(0);
            }
        }

        public void SetCompleted(IntPtr files, IntPtr bytes)
        {
            if (bytes != IntPtr.Zero)
            {
                this.Report(unchecked((ulong) Marshal.ReadInt64(bytes)));
            }
        }

        private void Report(ulong completed)
        {
            Action<ArchiveProgressEventArgs> handler = this.onProgress;
            if (handler != null)
            {
                handler(new ArchiveProgressEventArgs(completed, this.total));
            }
        }

        public void GetProperty(ItemPropId propID, IntPtr value)
        {
            NativePropVariant.SetEmpty(value);

            if (!string.IsNullOrEmpty(this.subArchiveName))
            {
                if (propID == ItemPropId.kpidName)
                {
                    NativePropVariant.SetString(value, this.subArchiveName);
                }

                return;
            }

            if (this.baseFileInfo == null || !this.baseFileInfo.Exists)
            {
                if (propID == ItemPropId.kpidName && this.baseFileName != null)
                {
                    NativePropVariant.SetString(value, this.baseFileName);
                }

                return;
            }

            switch (propID)
            {
                case ItemPropId.kpidName:
                    NativePropVariant.SetString(value, this.baseFileInfo.Name);
                    break;
                case ItemPropId.kpidIsFolder:
                    NativePropVariant.SetBool(value, false);
                    break;
                case ItemPropId.kpidSize:
                    NativePropVariant.SetUInt64(value, (ulong) this.baseFileInfo.Length);
                    break;
                case ItemPropId.kpidAttributes:
                    NativePropVariant.SetUInt32(value, (uint) this.baseFileInfo.Attributes);
                    break;
                case ItemPropId.kpidCreationTime:
                    if (this.baseFileInfo.Exists)
                    {
                        NativePropVariant.SetFileTime(value, this.baseFileInfo.CreationTimeUtc);
                    }
                    break;
                case ItemPropId.kpidLastAccessTime:
                    if (this.baseFileInfo.Exists)
                    {
                        NativePropVariant.SetFileTime(value, this.baseFileInfo.LastAccessTimeUtc);
                    }
                    break;
                case ItemPropId.kpidLastWriteTime:
                    if (this.baseFileInfo.Exists)
                    {
                        NativePropVariant.SetFileTime(value, this.baseFileInfo.LastWriteTimeUtc);
                    }
                    break;
            }
        }

        [PreserveSig]
        public int GetStream(string name, out IInStream inStream)
        {
            inStream = null;
            const int sFalse = 1;

            if (this.disposed || string.IsNullOrEmpty(this.baseDirectory) || !string.IsNullOrEmpty(this.subArchiveName) || string.IsNullOrEmpty(name))
            {
                return sFalse;
            }

            try
            {
                string normalized = name.Replace('/', Path.DirectorySeparatorChar);
                if (Path.IsPathRooted(normalized))
                {
                    return sFalse;
                }

                string fullDirectory = this.baseDirectory;
                if (!fullDirectory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                {
                    fullDirectory += Path.DirectorySeparatorChar;
                }

                string fullPath = Path.GetFullPath(Path.Combine(fullDirectory, normalized));
                if (!fullPath.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
                {
                    return sFalse;
                }

                FileStream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                this.volumeStreams.Add(stream);
                inStream = new InStreamWrapper(stream);
                return 0;
            }
            catch
            {
                inStream = null;
                return sFalse;
            }
        }

        public int SetSubArchiveName(string name)
        {
            this.subArchiveName = name;
            return 0;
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
            if (this.disposed)
            {
                return;
            }

            this.disposed = true;
            foreach (Stream stream in this.volumeStreams)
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

            this.volumeStreams.Clear();
        }
    }
}
