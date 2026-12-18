using System.ComponentModel;
using System.Runtime.InteropServices;
using ArchiveForgeExtractor.Exceptions;
using ArchiveForgeExtractor.Models;
using ArchiveForgeExtractor.Options;
using ArchiveForgeExtractor.SevenZip.Interop;
using ArchiveForgeExtractor.SevenZip.Internal;

namespace ArchiveForgeExtractor.SevenZip.Native;

/// <summary>Owns a loaded 7z.dll and the format handlers exported by that binary.</summary>
internal sealed class SevenZipNativeLibrary : IDisposable
{
    private IntPtr _libraryHandle;
    private readonly CreateObjectDelegate _createObject;
    private readonly GetHandlerProperty2Delegate _getHandlerProperty;
    private readonly GetIsArcDelegate? _getIsArc;
    private bool _disposed;

    public IReadOnlyList<NativeFormatDescriptor> Formats { get; }
    public string LibraryPath { get; }

    private SevenZipNativeLibrary(string libraryPath)
    {
        LibraryPath = Path.GetFullPath(libraryPath);
        try
        {
            _libraryHandle = NativeLibrary.Load(LibraryPath);
            _createObject = LoadExport<CreateObjectDelegate>("CreateObject", required: true)!;
            var getNumberOfFormats = LoadExport<GetNumberOfFormatsDelegate>("GetNumberOfFormats", required: true)!;
            _getHandlerProperty = LoadExport<GetHandlerProperty2Delegate>("GetHandlerProperty2", required: true)!;
            _getIsArc = LoadExport<GetIsArcDelegate>("GetIsArc", required: false);

            var hr = getNumberOfFormats(out var count);
            ThrowForNonZeroHResult(hr, "Unable to enumerate native archive handlers.");
            if (count is 0 or > 4096)
            {
                throw new ArchiveException($"The loaded native library reported an invalid handler count: {count}.");
            }

            var formats = new List<NativeFormatDescriptor>(checked((int)count));
            for (uint index = 0; index < count; index++)
            {
                if (!TryGetGuid(index, out var classId))
                {
                    continue;
                }

                var name = ReadStringProperty(index, ArchivePropertyId.Name);
                var primaryExtensions = ReadStringProperty(index, ArchivePropertyId.Extension);
                var additionalExtensions = ReadStringProperty(index, ArchivePropertyId.AdditionalExtension);
                var extensions = ParseExtensions(primaryExtensions, additionalExtensions);
                var probe = LoadSignatureProbe(index);

                formats.Add(new NativeFormatDescriptor
                {
                    HandlerIndex = index,
                    PublicFormat = new ArchiveFormat
                    {
                        Name = string.IsNullOrWhiteSpace(name) ? $"Handler-{index}" : name,
                        ClassId = classId,
                        Extensions = extensions
                    },
                    SignatureProbe = probe
                });
            }

            if (formats.Count == 0)
            {
                throw new ArchiveException("The loaded native library did not expose any usable archive handlers.");
            }

            Formats = formats.AsReadOnly();
        }
        catch (Exception exception)
        {
            Dispose();
            if (exception is ArchiveException)
            {
                throw;
            }

            throw new ArchiveException($"Unable to initialize native archive engine '{LibraryPath}'.", exception);
        }
    }

    public static SevenZipNativeLibrary Load(ArchiveOpenOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var path = string.IsNullOrWhiteSpace(options.NativeLibraryPath)
            ? FindDefaultLibraryPath()
            : Path.GetFullPath(options.NativeLibraryPath);

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new ArchiveException(
                "Unable to locate 7z.dll. Set ArchiveOpenOptions.NativeLibraryPath or place the architecture-matched DLL beside the application.");
        }

        return new SevenZipNativeLibrary(path);
    }

    public IInArchiveNative CreateArchive(Guid classId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var interfaceId = typeof(IInArchiveNative).GUID;
        var hr = _createObject(ref classId, ref interfaceId, out var archive);
        ThrowForNonZeroHResult(hr, $"7z.dll could not create the archive handler {classId}.");
        return archive ?? throw new ArchiveException("7z.dll returned an empty archive handler.");
    }

    public NativeFormatDescriptor? FindByExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return null;
        }

        var normalized = extension.Trim().TrimStart('.');
        return Formats.FirstOrDefault(format => format.PublicFormat.Extensions
            .Any(candidate => string.Equals(candidate, normalized, StringComparison.OrdinalIgnoreCase)));
    }

    public IReadOnlyList<NativeFormatDescriptor> FindAllByExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return Array.Empty<NativeFormatDescriptor>();
        }

        var normalized = extension.Trim().TrimStart('.');
        return Formats.Where(format => format.PublicFormat.Extensions
            .Any(candidate => string.Equals(candidate, normalized, StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    public NativeFormatDescriptor? FindByName(string name)
    {
        return Formats.FirstOrDefault(format => string.Equals(
            format.PublicFormat.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public NativeFormatDescriptor? FindBySignature(Stream stream, int probeLimit)
    {
        if (!stream.CanRead || !stream.CanSeek || probeLimit <= 0)
        {
            return null;
        }

        var originalPosition = stream.Position;
        var requestedLength = probeLimit;
        long? streamLength = null;
        try
        {
            try
            {
                streamLength = stream.Length;
                var available = Math.Max(0L, streamLength.Value - originalPosition);
                requestedLength = (int)Math.Min(requestedLength, available);
            }
            catch (Exception exception) when (exception is NotSupportedException or IOException)
            {
                // Some custom seekable streams do not expose Length. Keep the bounded probe size.
            }

            if (requestedLength == 0)
            {
                return null;
            }

            var buffer = new byte[requestedLength];
            var bytesRead = 0;
            while (bytesRead < buffer.Length)
            {
                var read = stream.Read(buffer, bytesRead, buffer.Length - bytesRead);
                if (read == 0)
                {
                    break;
                }
                bytesRead += read;
            }

            if (bytesRead == 0)
            {
                return null;
            }

            var data = buffer.AsSpan(0, bytesRead);
            if (_getIsArc is not null)
            {
                var pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                try
                {
                    var address = pinned.AddrOfPinnedObject();
                    var size = new UIntPtr((uint)bytesRead);
                    foreach (var format in Formats)
                    {
                        if (format.SignatureProbe is not null && format.SignatureProbe(address, size) == 1)
                        {
                            return format;
                        }
                    }
                }
                finally
                {
                    pinned.Free();
                }
            }

            var aliases = ArchiveSignatureDetector.Detect(data)
                ?? (streamLength.HasValue
                    ? ArchiveSignatureDetector.DetectTrailer(stream, streamLength.Value)
                    : null);
            return aliases is null ? null : FindByAliases(aliases);
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }

    private NativeFormatDescriptor? FindByAliases(IReadOnlyList<string> aliases)
    {
        foreach (var alias in aliases)
        {
            var byName = Formats.FirstOrDefault(format =>
                string.Equals(NormalizeFormatName(format.PublicFormat.Name), NormalizeFormatName(alias), StringComparison.OrdinalIgnoreCase));
            if (byName is not null)
            {
                return byName;
            }

            var byExtension = Formats.Where(format => format.PublicFormat.Extensions.Any(extension =>
                string.Equals(extension, alias, StringComparison.OrdinalIgnoreCase))).Take(2).ToArray();
            if (byExtension.Length == 1)
            {
                return byExtension[0];
            }
        }

        return null;
    }

    private static string NormalizeFormatName(string value) =>
        new string(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private T? LoadExport<T>(string exportName, bool required) where T : Delegate
    {
        if (!NativeLibrary.TryGetExport(_libraryHandle, exportName, out var address))
        {
            if (required)
            {
                throw new ArchiveException($"The selected 7z.dll does not export the required function '{exportName}'.");
            }
            return null;
        }

        return Marshal.GetDelegateForFunctionPointer<T>(address);
    }

    private bool TryGetGuid(uint formatIndex, out Guid classId)
    {
        var value = new NativePropVariant();
        try
        {
            var hr = _getHandlerProperty(formatIndex, ArchivePropertyId.ClassId, ref value);
            if (hr != 0 || value.VariantType != (ushort)VarEnum.VT_BSTR)
            {
                classId = Guid.Empty;
                return false;
            }

            classId = value.ToGuid();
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

    private string ReadStringProperty(uint formatIndex, ArchivePropertyId propertyId)
    {
        var value = new NativePropVariant();
        try
        {
            var hr = _getHandlerProperty(formatIndex, propertyId, ref value);
            if (hr != 0)
            {
                return string.Empty;
            }
            return value.ToObject() as string ?? string.Empty;
        }
        finally
        {
            value.Clear();
        }
    }

    private IsArcFunctionDelegate? LoadSignatureProbe(uint formatIndex)
    {
        if (_getIsArc is null)
        {
            return null;
        }

        var hr = _getIsArc(formatIndex, out var pointer);
        if (hr != 0 || pointer == IntPtr.Zero)
        {
            return null;
        }

        return Marshal.GetDelegateForFunctionPointer<IsArcFunctionDelegate>(pointer);
    }

    private static IReadOnlyList<string> ParseExtensions(params string[] values)
    {
        var extensions = new List<string>();
        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            foreach (var token in value.Split(new[] { ' ', '\t', '\r', '\n', ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var extension = token.Trim().TrimStart('.');
                if (extension.Length > 0 && !extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    extensions.Add(extension);
                }
            }
        }
        return extensions.AsReadOnly();
    }

    private static string? FindDefaultLibraryPath()
    {
        var architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X86 => "x86",
            Architecture.X64 => "x64",
            _ => null
        };

        if (architecture is null)
        {
            throw new ArchiveException($"The current process architecture '{RuntimeInformation.ProcessArchitecture}' is not supported by this provider. Use an x86 or x64 process.");
        }

        var baseDirectory = AppContext.BaseDirectory;
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var candidates = new[]
        {
            // Bundled native libraries (highest priority - shipped with the package),
            // placed in x64/ or x86/ beside the application just like SevenZipExtractor.
            Path.Combine(baseDirectory, architecture, "7z.dll"),
            Path.Combine(baseDirectory, "7z.dll"),
            Path.Combine(baseDirectory, $"7z-{architecture}.dll"),
            Path.Combine(baseDirectory, "bin", $"7z-{architecture}.dll"),
            Path.Combine(baseDirectory, "bin", architecture, "7z.dll"),
            Path.Combine(baseDirectory, "native", architecture, "7z.dll"),
            Path.Combine(programFiles, "7-Zip", "7z.dll")
        };
        var architectureSpecificCandidates = architecture == "x86"
            ? candidates.Concat(new[] { Path.Combine(programFilesX86, "7-Zip", "7z.dll") })
            : candidates;

        return architectureSpecificCandidates.FirstOrDefault(File.Exists);
    }

    internal static void ThrowForHResult(int hresult, string message)
    {
        if (hresult < 0)
        {
            throw new ArchiveException($"{message} HRESULT: 0x{hresult:X8}.", Marshal.GetExceptionForHR(hresult) ?? new Win32Exception(hresult));
        }
    }

    internal static void ThrowForNonZeroHResult(int hresult, string message)
    {
        if (hresult == 0)
        {
            return;
        }

        if (hresult < 0)
        {
            ThrowForHResult(hresult, message);
        }

        throw new ArchiveException($"{message} The native handler returned a non-S_OK status: 0x{hresult:X8}.");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_libraryHandle != IntPtr.Zero)
        {
            NativeLibrary.Free(_libraryHandle);
            _libraryHandle = IntPtr.Zero;
        }
    }
}

