using System.Runtime.InteropServices;
using ArchiveForgeExtractor.SevenZip.Interop;

namespace ArchiveForgeExtractor.SevenZip.Streams;

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class SevenZipInputStreamAdapter : IInStreamNative
{
    private readonly Stream _source;

    public SevenZipInputStreamAdapter(Stream source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    public int Read(byte[] buffer, uint size, out uint processedSize)
    {
        try
        {
            var requested = checked((int)Math.Min(size, (uint)buffer.Length));
            processedSize = (uint)_source.Read(buffer, 0, requested);
            return 0;
        }
        catch (Exception exception)
        {
            processedSize = 0;
            return Marshal.GetHRForException(exception);
        }
    }

    public int Seek(long offset, uint seekOrigin, out long newPosition)
    {
        try
        {
            newPosition = _source.Seek(offset, (SeekOrigin)seekOrigin);
            return 0;
        }
        catch (Exception exception)
        {
            newPosition = 0;
            return Marshal.GetHRForException(exception);
        }
    }
}

