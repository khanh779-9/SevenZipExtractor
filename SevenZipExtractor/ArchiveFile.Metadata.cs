using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    public partial class ArchiveFile
    {
        /// <summary>
        /// Lists the archive-level properties reported by the handler
        /// (comment, physical size, header size, total size, error flags, ...).
        /// </summary>
        public IList<ArchiveProperty> GetArchiveProperties()
        {
            this.EnsureOpened();
            List<ArchiveProperty> result = new List<ArchiveProperty>();
            uint count = this.archive.GetNumberOfArchiveProperties();
            for (uint index = 0; index < count; index++)
            {
                string name;
                uint propId;
                ushort varType;
                this.archive.GetArchivePropertyInfo(index, out name, out propId, out varType);

                PropVariant propVariant = new PropVariant();
                object value;
                try
                {
                    this.archive.GetArchiveProperty(propId, ref propVariant);
                    value = propVariant.GetObject();
                }
                finally
                {
                    propVariant.Clear();
                }

                result.Add(new ArchiveProperty((ItemPropId) propId, name ?? string.Empty, varType, value));
            }

            return result;
        }

        /// <summary>
        /// Reads one archive-level property directly from the handler.
        /// Returns null when the handler does not provide the property.
        /// </summary>
        public object GetArchiveProperty(ItemPropId propId)
        {
            this.EnsureOpened();
            PropVariant propVariant = new PropVariant();
            try
            {
                this.archive.GetArchiveProperty((uint) propId, ref propVariant);
                return propVariant.GetObject();
            }
            finally
            {
                propVariant.Clear();
            }
        }

        public T GetArchiveProperty<T>(ItemPropId propId)
        {
            object value = this.GetArchiveProperty(propId);
            if (value == null)
            {
                return default(T);
            }

            Type targetType = typeof(T);
            bool isNullable = targetType.IsGenericType && targetType.GetGenericTypeDefinition() == typeof(Nullable<>);
            Type underlyingType = isNullable ? Nullable.GetUnderlyingType(targetType) : targetType;

            if (underlyingType.IsInstanceOfType(value))
            {
                return (T) value;
            }

            return (T) Convert.ChangeType(value, underlyingType, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Reads a root raw property through IArchiveGetRootProps.
        /// </summary>
        public byte[] GetRootRawProperty(ItemPropId propId)
        {
            this.EnsureOpened();
            IArchiveGetRootProps rootProps = this.archive as IArchiveGetRootProps;
            if (rootProps == null)
            {
                throw new NotSupportedException("The archive handler does not support IArchiveGetRootProps.");
            }

            IntPtr data;
            uint dataSize;
            uint propType;
            rootProps.GetRootRawProp(propId, out data, out dataSize, out propType);
            if (data == IntPtr.Zero || dataSize == 0)
            {
                return null;
            }

            byte[] result = new byte[dataSize];
            Marshal.Copy(data, result, 0, (int) dataSize);
            return result;
        }

        /// <summary>
        /// Reads a root property through IArchiveGetRootProps.
        /// </summary>
        public T GetRootProperty<T>(ItemPropId propId)
        {
            this.EnsureOpened();
            IArchiveGetRootProps rootProps = this.archive as IArchiveGetRootProps;
            if (rootProps == null)
            {
                throw new NotSupportedException("The archive handler does not support IArchiveGetRootProps.");
            }

            PropVariant propVariant = new PropVariant();
            object value;
            try
            {
                rootProps.GetRootProp(propId, ref propVariant);
                value = propVariant.GetObject();
            }
            finally
            {
                propVariant.Clear();
            }

            if (value == null)
            {
                return default(T);
            }

            Type targetType = typeof(T);
            if (targetType.IsInstanceOfType(value))
            {
                return (T) value;
            }

            return (T) Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
        }
    }
}
