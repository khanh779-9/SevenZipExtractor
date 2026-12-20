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
        private GetNumberOfMethodsDelegate getNumberOfMethods;
        private GetMethodPropertyDelegate getMethodProperty;
        private CreateCoderDelegate createDecoder;
        private CreateCoderDelegate createEncoder;
        private GetHashersDelegate getHashers;
        private SetCaseSensitiveDelegate setCaseSensitive;
        private SetLargePageModeDelegate setLargePageMode;
        private SetLargePageMode2Delegate setLargePageMode2;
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
                this.getNumberOfMethods = this.LoadExport<GetNumberOfMethodsDelegate>("GetNumberOfMethods", false);
                this.getMethodProperty = this.LoadExport<GetMethodPropertyDelegate>("GetMethodProperty", false);
                this.createDecoder = this.LoadExport<CreateCoderDelegate>("CreateDecoder", false);
                this.createEncoder = this.LoadExport<CreateCoderDelegate>("CreateEncoder", false);
                this.getHashers = this.LoadExport<GetHashersDelegate>("GetHashers", false);
                this.setCaseSensitive = this.LoadExport<SetCaseSensitiveDelegate>("SetCaseSensitive", false);
                this.setLargePageMode = this.LoadExport<SetLargePageModeDelegate>("SetLargePageMode", false);
                this.setLargePageMode2 = this.LoadExport<SetLargePageMode2Delegate>("SetLargePageMode2", false);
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
            return this.CreateComObject<IInArchive>(classId, "IInArchive");
        }

        public IOutArchive CreateOutArchive(Guid classId)
        {
            return this.CreateComObject<IOutArchive>(classId, "IOutArchive");
        }

        private T CreateComObject<T>(Guid classId, string interfaceName) where T : class
        {
            if (this.sevenZipSafeHandle == null || this.sevenZipSafeHandle.IsClosed)
            {
                throw new ObjectDisposedException("SevenZipHandle");
            }

            object result = null;
            Guid interfaceId = typeof(T).GUID;
            int hr = this.createObject(ref classId, ref interfaceId, out result);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            T instance = result as T;
            if (instance == null)
            {
                if (result != null && Marshal.IsComObject(result))
                {
                    Marshal.ReleaseComObject(result);
                }

                throw new SevenZipException("7z.dll did not create an " + interfaceName + " handler for CLSID " + classId + ".");
            }

            return instance;
        }

        public IList<SevenZipCodecInfo> GetCodecs()
        {
            List<SevenZipCodecInfo> result = new List<SevenZipCodecInfo>();
            if (this.getNumberOfMethods == null || this.getMethodProperty == null)
            {
                return result;
            }

            uint count;
            int hr = this.getNumberOfMethods(out count);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            if (count > 4096)
            {
                throw new SevenZipException("The loaded 7z.dll reported an unreasonable number of codecs.");
            }

            for (uint index = 0; index < count; index++)
            {
                SevenZipCodecInfo info = new SevenZipCodecInfo();
                info.Index = index;

                PropVariant value = new PropVariant();
                try
                {
                    hr = this.getMethodProperty(index, 0, ref value); // NMethodPropID::kID
                    if (hr >= 0 && value.VarType != VarEnum.VT_EMPTY)
                    {
                        object id = value.GetObject();
                        if (id is ulong)
                        {
                            info.Id = (ulong) id;
                        }
                    }
                }
                finally
                {
                    value.Clear();
                }

                info.Name = this.GetMethodString(index, 1); // kName

                value = new PropVariant();
                try
                {
                    hr = this.getMethodProperty(index, 7, ref value); // kDecoderIsAssigned
                    info.CanDecode = hr >= 0 && value.VarType == VarEnum.VT_BOOL && Convert.ToBoolean(value.GetObject(), System.Globalization.CultureInfo.InvariantCulture);
                }
                catch
                {
                    info.CanDecode = false;
                }
                finally
                {
                    value.Clear();
                }

                value = new PropVariant();
                try
                {
                    hr = this.getMethodProperty(index, 8, ref value); // kEncoderIsAssigned
                    info.CanEncode = hr >= 0 && value.VarType == VarEnum.VT_BOOL && Convert.ToBoolean(value.GetObject(), System.Globalization.CultureInfo.InvariantCulture);
                }
                catch
                {
                    info.CanEncode = false;
                }
                finally
                {
                    value.Clear();
                }

                value = new PropVariant();
                try
                {
                    hr = this.getMethodProperty(index, 10, ref value); // kIsFilter
                    info.IsFilter = hr >= 0 && value.VarType == VarEnum.VT_BOOL && Convert.ToBoolean(value.GetObject(), System.Globalization.CultureInfo.InvariantCulture);
                }
                catch
                {
                    info.IsFilter = false;
                }
                finally
                {
                    value.Clear();
                }

                result.Add(info);
            }

            return result;
        }

        private string GetMethodString(uint index, uint propID)
        {
            PropVariant value = new PropVariant();
            try
            {
                int hr = this.getMethodProperty(index, propID, ref value);
                if (hr < 0 || value.VarType == VarEnum.VT_EMPTY)
                {
                    return string.Empty;
                }

                return value.GetObject() as string ?? string.Empty;
            }
            finally
            {
                value.Clear();
            }
        }

        public ICompressCoder CreateDecoder(uint index)
        {
            return this.CreateCoder(this.createDecoder, index, "decoder");
        }

        public ICompressCoder CreateEncoder(uint index)
        {
            return this.CreateCoder(this.createEncoder, index, "encoder");
        }

        private ICompressCoder CreateCoder(CreateCoderDelegate export, uint index, string kind)
        {
            if (export == null)
            {
                throw new SevenZipException("The loaded 7z.dll does not export codec factories.");
            }

            Guid interfaceId = typeof(ICompressCoder).GUID;
            object result;
            int hr = export(index, ref interfaceId, out result);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            ICompressCoder coder = result as ICompressCoder;
            if (coder == null)
            {
                if (result != null && Marshal.IsComObject(result))
                {
                    Marshal.ReleaseComObject(result);
                }

                throw new SevenZipException("7z.dll could not create the " + kind + " for codec index " + index + ".");
            }

            return coder;
        }

        public IHashers GetHashers()
        {
            if (this.getHashers == null)
            {
                throw new SevenZipException("The loaded 7z.dll does not export GetHashers.");
            }

            IHashers hashers;
            int hr = this.getHashers(out hashers);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            if (hashers == null)
            {
                throw new SevenZipException("7z.dll did not return a hasher collection.");
            }

            return hashers;
        }

        public void SetCaseSensitive(bool caseSensitive)
        {
            if (this.setCaseSensitive == null)
            {
                return;
            }

            int hr = this.setCaseSensitive(caseSensitive ? 1 : 0);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }
        }

        public void SetLargePageMode(bool enabled)
        {
            int hr;
            if (this.setLargePageMode2 != null)
            {
                hr = this.setLargePageMode2(enabled ? 1u : 0u, UIntPtr.Zero, UIntPtr.Zero);
            }
            else if (enabled && this.setLargePageMode != null)
            {
                hr = this.setLargePageMode();
            }
            else
            {
                return;
            }

            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }
        }

        private void Dispose(bool disposing)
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
            this.getNumberOfMethods = null;
            this.getMethodProperty = null;
            this.createDecoder = null;
            this.createEncoder = null;
            this.getHashers = null;
            this.setCaseSensitive = null;
            this.setLargePageMode = null;
            this.setLargePageMode2 = null;
        }

        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }
    }
}
