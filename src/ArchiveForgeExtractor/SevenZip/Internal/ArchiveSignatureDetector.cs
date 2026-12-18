namespace ArchiveForgeExtractor.SevenZip.Internal;

/// <summary>
/// Conservative built-in signatures used when a loaded 7z.dll does not expose
/// GetIsArc or its handler probes cannot identify a common format. Native
/// handler probes remain authoritative and are always tried first.
/// </summary>
internal static class ArchiveSignatureDetector
{
    private static readonly byte[] SevenZip = [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C];
    private static readonly byte[] Rar4 = [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00];
    private static readonly byte[] Rar5 = [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00];
    private static readonly byte[] ZipLocal = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] ZipEmpty = [0x50, 0x4B, 0x05, 0x06];
    private static readonly byte[] ZipSpanned = [0x50, 0x4B, 0x07, 0x08];
    private static readonly byte[] GZip = [0x1F, 0x8B];
    private static readonly byte[] BZip2 = [0x42, 0x5A, 0x68];
    private static readonly byte[] Lzh = "-lh"u8.ToArray();
    private static readonly byte[] Xz = [0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00];
    private static readonly byte[] Zstd = [0x28, 0xB5, 0x2F, 0xFD];
    private static readonly byte[] Cab = [0x4D, 0x53, 0x43, 0x46];
    private static readonly byte[] Arj = [0x60, 0xEA];
    private static readonly byte[] Chm = [0x49, 0x54, 0x53, 0x46];
    private static readonly byte[] Xar = [0x78, 0x61, 0x72, 0x21];
    private static readonly byte[] Vhd = "conectix"u8.ToArray();
    private static readonly byte[] Dmg = [0x78, 0x01, 0x73, 0x0D, 0x62, 0x62, 0x60];
    private static readonly byte[] Flv = "FLV"u8.ToArray();
    private static readonly byte[] Swf = "FWS"u8.ToArray();
    private static readonly byte[] SwfCompressed = "CWS"u8.ToArray();
    private static readonly byte[] SwfLzma = "ZWS"u8.ToArray();
    private static readonly byte[] Rpm = [0xED, 0xAB, 0xEE, 0xDB];
    private static readonly byte[] CpioNew = "070701"u8.ToArray();
    private static readonly byte[] CpioCrc = "070702"u8.ToArray();
    private static readonly byte[] CpioOld = "070707"u8.ToArray();
    private static readonly byte[] Ar = "!<arch>"u8.ToArray();
    private static readonly byte[] Wim = [0x4D, 0x53, 0x57, 0x49, 0x4D, 0x00, 0x00, 0x00];
    private static readonly byte[] SquashFsLittleEndian = [0x68, 0x73, 0x71, 0x73];
    private static readonly byte[] SquashFsBigEndian = [0x73, 0x71, 0x73, 0x68];

    public static IReadOnlyList<string>? Detect(ReadOnlySpan<byte> data)
    {
        if (StartsWith(data, SevenZip)) return ["7z"];
        if (StartsWith(data, Rar5)) return ["Rar5", "rar"];
        if (StartsWith(data, Rar4)) return ["Rar", "rar"];
        if (StartsWith(data, ZipLocal) || StartsWith(data, ZipEmpty) || StartsWith(data, ZipSpanned)) return ["zip"];
        if (StartsWith(data, GZip)) return ["gzip", "gz"];
        if (StartsWith(data, BZip2)) return ["bzip2", "bz2"];
        if (StartsWith(data, Lzh)) return ["Lzh", "lzh", "lha"];
        if (StartsWith(data, Xz)) return ["xz"];
        if (StartsWith(data, Zstd)) return ["zstd", "zst"];
        if (StartsWith(data, Cab)) return ["cab"];
        if (StartsWith(data, Arj)) return ["arj"];
        if (StartsWith(data, Chm)) return ["chm"];
        if (StartsWith(data, Xar)) return ["xar"];
        if (StartsWith(data, Vhd)) return ["vhd"];
        if (StartsWith(data, Dmg)) return ["dmg"];
        if (StartsWith(data, Flv)) return ["flv"];
        if (StartsWith(data, Swf) || StartsWith(data, SwfCompressed) || StartsWith(data, SwfLzma)) return ["swf"];
        if (StartsWith(data, Rpm)) return ["rpm"];
        if (StartsWith(data, CpioNew) || StartsWith(data, CpioCrc) || StartsWith(data, CpioOld)) return ["cpio"];
        if (StartsWith(data, Wim)) return ["wim"];
        if (StartsWith(data, SquashFsLittleEndian) || StartsWith(data, SquashFsBigEndian)) return ["squashfs"];
        if (StartsWith(data, Ar)) return ["ar", "deb"];

        // POSIX tar magic is located at byte offset 257, not at the beginning.
        if (data.Length >= 262 && data.Slice(257, 5).SequenceEqual("ustar"u8)) return ["tar"];

        // ISO-9660 volume descriptors start at sector 16 (2048-byte sectors).
        if (HasAt(data, 0x8001, "CD001"u8) || HasAt(data, 0x8801, "CD001"u8) || HasAt(data, 0x9001, "CD001"u8))
            return ["iso"];

        return null;
    }


    public static IReadOnlyList<string>? DetectTrailer(Stream stream, long streamLength)
    {
        if (!stream.CanRead || !stream.CanSeek || streamLength < 512)
        {
            return null;
        }

        var originalPosition = stream.Position;
        try
        {
            stream.Position = streamLength - 512;
            Span<byte> signature = stackalloc byte[8];
            var bytesRead = stream.Read(signature);
            if (bytesRead >= 8 && signature.SequenceEqual("conectix"u8))
            {
                return ["vhd"];
            }
            if (bytesRead >= 4 && signature[..4].SequenceEqual("koly"u8))
            {
                return ["dmg"];
            }
            return null;
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }

    private static bool StartsWith(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) =>
        data.Length >= signature.Length && data[..signature.Length].SequenceEqual(signature);

    private static bool HasAt(ReadOnlySpan<byte> data, int offset, ReadOnlySpan<byte> signature) =>
        offset >= 0 && data.Length >= offset + signature.Length && data.Slice(offset, signature.Length).SequenceEqual(signature);
}

