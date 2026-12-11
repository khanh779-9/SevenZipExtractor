using System;
using System.Collections.Generic;

namespace SevenZipExtractor
{
    /// <summary>
    /// Describes a format reported by the loaded 7z.dll.
    /// The format list is read from the native library at runtime so newer
    /// handlers do not require a hard-coded CLSID update in this wrapper.
    /// </summary>
    internal sealed class ArchiveFormatInfo
    {
        public uint Index { get; private set; }
        public Guid ClassId { get; private set; }
        public string Name { get; private set; }
        public IList<string> Extensions { get; private set; }
        public IsArcFunctionDelegate IsArc { get; private set; }

        public ArchiveFormatInfo(uint index, Guid classId, string name, IEnumerable<string> extensions, IsArcFunctionDelegate isArc)
        {
            Index = index;
            ClassId = classId;
            Name = name ?? string.Empty;
            Extensions = new List<string>(extensions ?? new string[0]);
            IsArc = isArc;
        }

        public bool SupportsExtension(string extension)
        {
            if (string.IsNullOrWhiteSpace(extension))
            {
                return false;
            }

            string normalized = extension.Trim().TrimStart('.');
            foreach (string candidate in Extensions)
            {
                if (string.Equals(candidate, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
