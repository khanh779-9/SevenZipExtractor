using System;
using System.Collections.Generic;
using System.Threading;

namespace SevenZipExtractor
{
    public sealed class ArchiveProgressEventArgs : EventArgs
    {
        public ArchiveProgressEventArgs(ulong completed, ulong? total)
        {
            this.Completed = completed;
            this.Total = total;
            if (total.HasValue && total.Value > 0)
            {
                double percent = (double) completed * 100.0 / total.Value;
                this.Percent = percent > 100.0 ? 100.0 : percent;
            }
        }

        public ulong Completed { get; private set; }
        public ulong? Total { get; private set; }
        public double? Percent { get; private set; }
    }

    public class ArchiveOptions
    {
        /// <summary>Password used when opening/extracting an encrypted archive.</summary>
        public string Password { get; set; }

        /// <summary>When cancelled, the native operation stops as soon as possible.</summary>
        public CancellationToken CancellationToken { get; set; }

        /// <summary>
        /// Optional memory limit in bytes. When set, 7z.dll is told this limit
        /// through IArchiveRequestMemoryUseCallback. Large-dictionary archives
        /// that need more memory are skipped instead of exhausting RAM.
        /// </summary>
        public ulong? MemoryLimit { get; set; }
    }

    public sealed class ExtractOptions : ArchiveOptions
    {
        public bool Overwrite { get; set; }

        /// <summary>Restore creation/access/write times after extraction.</summary>
        public bool PreserveTimestamps { get; set; }

        /// <summary>Restore Windows file attributes after extraction.</summary>
        public bool PreserveAttributes { get; set; }

        /// <summary>
        /// Create symbolic links for entries that carry a symlink target.
        /// Targets that resolve outside the output root are not created.
        /// </summary>
        public bool CreateSymbolicLinks { get; set; }

        /// <summary>
        /// Create hard links for entries that carry a hard link target.
        /// Targets that resolve outside the output root are not created.
        /// </summary>
        public bool CreateHardLinks { get; set; }

        /// <summary>Extract NTFS alternate data streams (NTFS volumes only).</summary>
        public bool ExtractAlternateDataStreams { get; set; }

        public ExtractOptions()
        {
            this.PreserveTimestamps = true;
            this.PreserveAttributes = true;
            this.CreateSymbolicLinks = true;
            this.CreateHardLinks = true;
            this.ExtractAlternateDataStreams = true;
        }
    }

    public sealed class ArchiveItemError
    {
        public uint Index { get; set; }
        public string FileName { get; set; }
        public string Message { get; set; }
    }

    public sealed class ArchiveProperty
    {
        public ArchiveProperty(ItemPropId id, string name, ushort varType, object value)
        {
            this.Id = id;
            this.Name = name;
            this.VarType = varType;
            this.Value = value;
        }

        public ItemPropId Id { get; private set; }
        public string Name { get; private set; }
        public ushort VarType { get; private set; }
        public object Value { get; private set; }
    }
}
