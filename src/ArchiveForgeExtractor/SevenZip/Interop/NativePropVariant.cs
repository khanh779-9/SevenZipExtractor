using System.Runtime.InteropServices;

namespace ArchiveForgeExtractor.SevenZip.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct NativePropVariantArray
{
    public uint Length;
    public IntPtr Values;
}

[StructLayout(LayoutKind.Explicit)]
internal struct NativePropVariant
{
    [FieldOffset(0)] public ushort VariantType;
    [FieldOffset(8)] public long Int64Value;
    [FieldOffset(8)] public IntPtr PointerValue;
    [FieldOffset(8)] public byte ByteValue;
    [FieldOffset(8)] public short Int16Value;
    [FieldOffset(8)] public ushort UInt16Value;
    [FieldOffset(8)] public int Int32Value;
    [FieldOffset(8)] public uint UInt32Value;
    [FieldOffset(8)] public float SingleValue;
    [FieldOffset(8)] public double DoubleValue;
    // Keeps the union's size correct: 16 bytes on x64 and 8 bytes on x86.
    [FieldOffset(8)] private NativePropVariantArray _array;

    public object? ToObject()
    {
        return (VarEnum)VariantType switch
        {
            VarEnum.VT_EMPTY or VarEnum.VT_NULL => null,
            VarEnum.VT_BSTR => PointerValue == IntPtr.Zero ? null : Marshal.PtrToStringBSTR(PointerValue),
            VarEnum.VT_BOOL => Int16Value != 0,
            VarEnum.VT_I1 => unchecked((sbyte)ByteValue),
            VarEnum.VT_UI1 => ByteValue,
            VarEnum.VT_I2 => Int16Value,
            VarEnum.VT_UI2 => UInt16Value,
            VarEnum.VT_I4 or VarEnum.VT_INT or VarEnum.VT_ERROR or VarEnum.VT_HRESULT => Int32Value,
            VarEnum.VT_UI4 or VarEnum.VT_UINT => UInt32Value,
            VarEnum.VT_I8 => Int64Value,
            VarEnum.VT_UI8 => unchecked((ulong)Int64Value),
            VarEnum.VT_R4 => SingleValue,
            VarEnum.VT_R8 => DoubleValue,
            VarEnum.VT_DATE => DateTime.FromOADate(DoubleValue),
            VarEnum.VT_CY => (decimal)Int64Value / 10_000m,
            VarEnum.VT_FILETIME => DateTime.FromFileTimeUtc(Int64Value),
            _ => null
        };
    }

    public Guid ToGuid()
    {
        if ((VarEnum)VariantType != VarEnum.VT_BSTR || PointerValue == IntPtr.Zero)
        {
            throw new InvalidOperationException("The native property does not contain a GUID value.");
        }

        var byteLength = Marshal.ReadInt32(PointerValue, -4);
        if (byteLength != 16)
        {
            throw new InvalidOperationException("The native GUID property has an unexpected binary length.");
        }

        var bytes = new byte[16];
        Marshal.Copy(PointerValue, bytes, 0, bytes.Length);
        return new Guid(bytes);
    }

    public void Clear()
    {
        var type = (VarEnum)VariantType;
        if (type is VarEnum.VT_EMPTY or VarEnum.VT_NULL or VarEnum.VT_I1 or VarEnum.VT_UI1
            or VarEnum.VT_I2 or VarEnum.VT_UI2 or VarEnum.VT_I4 or VarEnum.VT_UI4
            or VarEnum.VT_I8 or VarEnum.VT_UI8 or VarEnum.VT_INT or VarEnum.VT_UINT
            or VarEnum.VT_BOOL or VarEnum.VT_FILETIME)
        {
            VariantType = 0;
            Int64Value = 0;
            return;
        }

        var copy = this;
        _ = PropVariantClear(ref copy);
        this = copy;
    }

    [DllImport("ole32.dll", PreserveSig = true)]
    private static extern int PropVariantClear(ref NativePropVariant value);
}

