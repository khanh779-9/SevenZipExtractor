using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    internal sealed class SevenZipHandle : IDisposable
    {
        private SafeLibraryHandle sevenZipSafeHandle;
        private CreateObjectDelegate createObject;
        private GetNumberOfFormatsDelegate getNumberOfFormats;
        private GetHandlerProperty2Delegate getHandlerProperty2;
        private GetIsArcDelegate getIsArc;
        private readonly IList<ArchiveFormatInfo> formats;

        public IList<ArchiveFormatInfo> Formats
        {
            get { return this.formats; }
        }

        public SevenZipHandle(string sevenZipLibPath)
        {
            this.sevenZipSafeHandle = Kernel32Dll.LoadLibrary(sevenZipLibPath);
            if (this.sevenZipSafeHandle == null || this.sevenZipSafeHandle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                this.Dispose();
                throw new Win32Exception(error, "Unable to load 7z.dll.");
            }

            try
            {
                this.createObject = this.LoadExport<CreateObjectDelegate>("CreateObject", true);
                this.getNumberOfFormats = this.LoadExport<GetNumberOfFormatsDelegate>("GetNumberOfFormats", true);
                this.getHandlerProperty2 = this.LoadExport<GetHandlerProperty2Delegate>("GetHandlerProperty2", true);
                this.getIsArc = this.LoadExport<GetIsArcDelegate>("GetIsArc", false);
                this.formats = this.LoadFormats();
            }
            catch
            {
                this.Dispose();
                throw;
            }

            if (this.formats.Count == 0)
            {
                this.Dispose();
                throw new SevenZipException("The loaded 7z.dll did not report any archive handlers.");
            }
        }

        ~SevenZipHandle()
        {
            this.Dispose(false);
        }

        private T LoadExport<T>(string name, bool required) where T : class
        {
            IntPtr address = Kernel32Dll.GetProcAddress(this.sevenZipSafeHandle, name);
            if (address == IntPtr.Zero)
            {
                if (required)
                {
                    throw new SevenZipException("The loaded 7z.dll is missing the required export '" + name + "'.");
                }

                return null;
            }

            return Marshal.GetDelegateForFunctionPointer(address, typeof(T)) as T;
        }

        private IList<ArchiveFormatInfo> LoadFormats()
        {
            uint count = 0;
            int hr = this.getNumberOfFormats(out count);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            // A valid 7z.dll has a modest number of handlers. This guard also
            // protects the managed side from a malformed or hostile DLL.
            if (count > 4096)
            {
                throw new SevenZipException("The loaded 7z.dll reported an unreasonable number of formats.");
            }

            List<ArchiveFormatInfo> result = new List<ArchiveFormatInfo>((int)count);
            for (uint index = 0; index < count; index++)
            {
                Guid classId;
                if (!this.TryGetClassId(index, out classId))
                {
                    continue;
                }

                string name = this.GetStringProperty(index, ArchivePropId.kName);
                string extension = this.GetStringProperty(index, ArchivePropId.kExtension);
                string additionalExtension = this.GetStringProperty(index, ArchivePropId.kAddExtension);

                List<string> extensions = SplitExtensions(extension, additionalExtension);
                IsArcFunctionDelegate isArc = this.LoadIsArcHandler(index);
                result.Add(new ArchiveFormatInfo(index, classId, name, extensions, isArc));
            }

            return result;
        }


        private IsArcFunctionDelegate LoadIsArcHandler(uint index)
        {
            if (this.getIsArc == null)
            {
                return null;
            }

            IntPtr functionPointer;
            int hr = this.getIsArc(index, out functionPointer);
            if (hr < 0 || functionPointer == IntPtr.Zero)
            {
                return null;
            }

            return (IsArcFunctionDelegate)Marshal.GetDelegateForFunctionPointer(
                functionPointer, typeof(IsArcFunctionDelegate));
        }

        private bool TryGetClassId(uint index, out Guid classId)
        {
            PropVariant value = new PropVariant();
            try
            {
                int hr = this.getHandlerProperty2(index, ArchivePropId.kClassID, ref value);
                if (hr < 0 || value.VarType != VarEnum.VT_BSTR)
                {
                    classId = Guid.Empty;
                    return false;
                }

                classId = value.GetGuid();
                return classId != Guid.Empty;
            }
            catch
            {
                classId = Guid.Empty;
                return false;
            }
            finally
            {
                value.Clear();
            }
        }

        private string GetStringProperty(uint index, ArchivePropId propertyId)
        {
            PropVariant value = new PropVariant();
            try
            {
                int hr = this.getHandlerProperty2(index, propertyId, ref value);
                if (hr < 0 || value.VarType == VarEnum.VT_EMPTY)
                {
                    return string.Empty;
                }

                object result = value.GetObject();
                return result as string ?? string.Empty;
            }
            finally
            {
                value.Clear();
            }
        }

        private static List<string> SplitExtensions(string extension, string additionalExtension)
        {
            List<string> result = new List<string>();
            AddExtensions(result, extension);
            AddExtensions(result, additionalExtension);
            return result;
        }

        private static void AddExtensions(ICollection<string> destination, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            string[] tokens = value.Split(new[] { ' ', '\t', '\r', '\n', ';', ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string token in tokens)
            {
                string extension = token.Trim().TrimStart('.');
                if (extension.Length > 0 && !destination.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    destination.Add(extension);
                }
            }
        }

        public IList<ArchiveFormatInfo> FindFormatsByExtension(string extension)
        {
            if (string.IsNullOrWhiteSpace(extension))
            {
                return new List<ArchiveFormatInfo>();
            }

            string normalized = extension.Trim().TrimStart('.');
            return this.formats.Where(format => format.SupportsExtension(normalized)).ToList();
        }

        public ArchiveFormatInfo FindFormatByClassId(Guid classId)
        {
            return this.formats.FirstOrDefault(format => format.ClassId == classId);
        }

        /// <summary>
        /// Uses 7z.dll's own IsArc handlers to identify content when the file
        /// extension is missing or unknown. The probe is bounded to 1 MiB.
        /// </summary>
        public ArchiveFormatInfo FindFormatBySignature(System.IO.Stream stream)
        {
            if (this.getIsArc == null || stream == null || !stream.CanRead || !stream.CanSeek)
            {
                return null;
            }

            const int probeLimit = 1024 * 1024;
            long originalPosition = stream.Position;
            byte[] buffer = new byte[probeLimit];
            int bytesRead = 0;
            try
            {
                while (bytesRead < buffer.Length)
                {
                    int read = stream.Read(buffer, bytesRead, buffer.Length - bytesRead);
                    if (read <= 0)
                    {
                        break;
                    }

                    bytesRead += read;
                }

                if (bytesRead == 0)
                {
                    return null;
                }

                GCHandle pinnedBuffer = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                try
                {
                    IntPtr data = pinnedBuffer.AddrOfPinnedObject();
                    UIntPtr size = new UIntPtr((uint)bytesRead);
                    foreach (ArchiveFormatInfo format in this.formats)
                    {
                        if (format.IsArc == null)
                        {
                            continue;
                        }

                        uint detectionResult = format.IsArc(data, size);
                        if (detectionResult == 1) // k_IsArc_Res_YES
                        {
                            return format;
                        }
                    }
                }
                finally
                {
                    pinnedBuffer.Free();
                }

                return null;
            }
            finally
            {
                stream.Position = originalPosition;
            }
        }

        public IInArchive CreateInArchive(Guid classId)
        {
            if (this.sevenZipSafeHandle == null || this.sevenZipSafeHandle.IsClosed)
            {
                throw new ObjectDisposedException("SevenZipHandle");
            }

            object result = null;
            Guid interfaceId = typeof(IInArchive).GUID;
            int hr = this.createObject(ref classId, ref interfaceId, out result);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            IInArchive archive = result as IInArchive;
            if (archive == null)
            {
                if (result != null && Marshal.IsComObject(result))
                {
                    Marshal.ReleaseComObject(result);
                }

                throw new SevenZipException("7z.dll did not create an IInArchive handler for CLSID " + classId + ".");
            }

            return archive;
        }

        protected void Dispose(bool disposing)
        {
            if (this.sevenZipSafeHandle != null)
            {
                if (!this.sevenZipSafeHandle.IsClosed)
                {
                    this.sevenZipSafeHandle.Close();
                }

                this.sevenZipSafeHandle = null;
            }

            this.createObject = null;
            this.getNumberOfFormats = null;
            this.getHandlerProperty2 = null;
            this.getIsArc = null;
        }

        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }
    }
}
