using ArchiveForgeExtractor.Models;
using ArchiveForgeExtractor.SevenZip.Interop;

namespace ArchiveForgeExtractor.SevenZip.Native;

internal sealed class NativeFormatDescriptor
{
    public required uint HandlerIndex { get; init; }
    public required ArchiveFormat PublicFormat { get; init; }
    public IsArcFunctionDelegate? SignatureProbe { get; init; }
}

