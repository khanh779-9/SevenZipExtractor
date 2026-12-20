using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    /// <summary>
    /// Creates new archives and updates existing archives through the native
    /// IOutArchive interface. Formats that can be written include 7z, ZIP, TAR,
    /// GZIP, BZIP2, XZ and WIM (handler dependent).
    /// </summary>
    public static class ArchiveWriter
    {
        public static void Create(string archiveFilePath, SevenZipFormat format, IEnumerable<ArchiveEntrySource> entries, ArchiveCreateOptions options = null)
        {
            if (string.IsNullOrWhiteSpace(archiveFilePath))
            {
                throw new ArgumentNullException(nameof(archiveFilePath));
            }

            if (options == null)
            {
                options = new ArchiveCreateOptions();
            }

            string fullPath = Path.GetFullPath(archiveFilePath);
            string directoryName = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(directoryName))
            {
                Directory.CreateDirectory(directoryName);
            }

            FileStream fileStream = new FileStream(fullPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            try
            {
                Create(fileStream, format, entries, options);
                fileStream.Flush();
            }
            catch
            {
                fileStream.Dispose();
                try
                {
                    if (File.Exists(fullPath))
                    {
                        File.Delete(fullPath);
                    }
                }
                catch
                {
                    // Ignore cleanup failure.
                }

                throw;
            }
            finally
            {
                fileStream.Dispose();
            }
        }

        public static void Create(Stream outputStream, SevenZipFormat format, IEnumerable<ArchiveEntrySource> entries, ArchiveCreateOptions options = null)
        {
            if (outputStream == null)
            {
                throw new ArgumentNullException(nameof(outputStream));
            }

            if (!outputStream.CanWrite)
            {
                throw new ArgumentException("The output stream must be writable.", nameof(outputStream));
            }

            if (entries == null)
            {
                throw new ArgumentNullException(nameof(entries));
            }

            if (options == null)
            {
                options = new ArchiveCreateOptions();
            }

            List<UpdateItem> items = new List<UpdateItem>();
            foreach (ArchiveEntrySource source in entries)
            {
                ValidateSource(source);
                UpdateItem item = new UpdateItem();
                item.Source = source;
                item.NewData = true;
                item.NewProps = true;
                item.IndexInArchive = uint.MaxValue;
                items.Add(item);
            }

            string resolvedPath;
            SevenZipHandle handle = SevenZipLibrary.CreateHandle(options.LibraryFilePath, out resolvedPath);
            try
            {
                Guid classId = SevenZipLibrary.GetClassId(format);
                ArchiveFormatInfo formatInfo = handle.FindFormatByClassId(classId);
                if (formatInfo == null)
                {
                    throw new SevenZipException("The loaded 7z.dll does not provide a handler for format " + format + ".");
                }

                IOutArchive outArchive = CreateOutArchive(handle, classId, formatInfo.Name);
                ApplyProperties(outArchive, options);
                RunUpdate(outArchive, outputStream, items, options, formatInfo.Name, null);
            }
            finally
            {
                handle.Dispose();
            }
        }

        /// <summary>
        /// Updates an existing archive in place: entries listed in
        /// entriesToAddOrReplace replace entries with the same path or are added,
        /// and entries listed in entriesToRemove are dropped. All other entries
        /// are copied from the old archive by the native handler without
        /// recompressing them from managed code.
        /// </summary>
        public static void Update(string archiveFilePath, IEnumerable<ArchiveEntrySource> entriesToAddOrReplace, IEnumerable<string> entriesToRemove = null, ArchiveCreateOptions options = null)
        {
            if (string.IsNullOrWhiteSpace(archiveFilePath))
            {
                throw new ArgumentNullException(nameof(archiveFilePath));
            }

            if (!File.Exists(archiveFilePath))
            {
                throw new SevenZipException("Archive file not found: " + archiveFilePath);
            }

            if (options == null)
            {
                options = new ArchiveCreateOptions();
            }

            List<ArchiveEntrySource> additions = entriesToAddOrReplace == null
                ? new List<ArchiveEntrySource>()
                : entriesToAddOrReplace.ToList();
            foreach (ArchiveEntrySource source in additions)
            {
                ValidateSource(source);
            }

            HashSet<string> removeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (entriesToRemove != null)
            {
                foreach (string name in entriesToRemove)
                {
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        removeSet.Add(NormalizeEntryName(name));
                    }
                }
            }

            Dictionary<string, ArchiveEntrySource> replacementMap = new Dictionary<string, ArchiveEntrySource>(StringComparer.OrdinalIgnoreCase);
            foreach (ArchiveEntrySource source in additions)
            {
                replacementMap[NormalizeEntryName(source.FileName)] = source;
            }

            string fullPath = Path.GetFullPath(archiveFilePath);
            string directoryName = Path.GetDirectoryName(fullPath);
            string tempPath = Path.Combine(directoryName ?? string.Empty, "." + Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            string openPassword = !string.IsNullOrEmpty(options.ExistingArchivePassword) ? options.ExistingArchivePassword : options.Password;

            ArchiveFile archiveFile = new ArchiveFile(fullPath, options.LibraryFilePath, openPassword);
            try
            {
                IList<Entry> existingEntries = archiveFile.Entries;
                IOutArchive outArchive = archiveFile.NativeArchive as IOutArchive;
                if (outArchive == null)
                {
                    throw new SevenZipException("The archive format '" + archiveFile.FormatName + "' does not support updating archives.");
                }

                List<UpdateItem> items = new List<UpdateItem>();
                HashSet<string> usedReplacements = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (Entry entry in existingEntries)
                {
                    string normalized = NormalizeEntryName(entry.FileName);

                    bool removed = removeSet.Contains(normalized);
                    if (!removed)
                    {
                        foreach (string removeName in removeSet)
                        {
                            if (normalized.StartsWith(removeName + "/", StringComparison.OrdinalIgnoreCase))
                            {
                                removed = true;
                                break;
                            }
                        }
                    }

                    if (removed)
                    {
                        continue;
                    }

                    ArchiveEntrySource replacement;
                    if (replacementMap.TryGetValue(normalized, out replacement))
                    {
                        UpdateItem replaceItem = new UpdateItem();
                        replaceItem.Source = replacement;
                        replaceItem.NewData = true;
                        replaceItem.NewProps = true;
                        replaceItem.IndexInArchive = entry.Index;
                        items.Add(replaceItem);
                        usedReplacements.Add(normalized);
                        continue;
                    }

                    UpdateItem copyItem = new UpdateItem();
                    copyItem.Source = null;
                    copyItem.NewData = false;
                    copyItem.NewProps = false;
                    copyItem.IndexInArchive = entry.Index;
                    items.Add(copyItem);
                }

                foreach (ArchiveEntrySource source in additions)
                {
                    string normalized = NormalizeEntryName(source.FileName);
                    if (usedReplacements.Contains(normalized))
                    {
                        continue;
                    }

                    UpdateItem newItem = new UpdateItem();
                    newItem.Source = source;
                    newItem.NewData = true;
                    newItem.NewProps = true;
                    newItem.IndexInArchive = uint.MaxValue;
                    items.Add(newItem);
                }

                ApplyProperties(outArchive, options);

                using (FileStream tempStream = new FileStream(tempPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                {
                    RunUpdate(outArchive, tempStream, items, options, archiveFile.FormatName, null);
                    tempStream.Flush();
                }

                archiveFile.Dispose();
                archiveFile = null;

                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }

                File.Move(tempPath, fullPath);
            }
            finally
            {
                if (archiveFile != null)
                {
                    archiveFile.Dispose();
                }

                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                    // Ignore cleanup failure.
                }
            }
        }

        private static IOutArchive CreateOutArchive(SevenZipHandle handle, Guid classId, string formatName)
        {
            try
            {
                return handle.CreateOutArchive(classId);
            }
            catch (Exception exception)
            {
                throw new SevenZipException("The archive format '" + formatName + "' does not support creating archives.", exception);
            }
        }

        private static void RunUpdate(IOutArchive outArchive, Stream outputStream, IList<UpdateItem> items, ArchiveCreateOptions options, string formatName, object unused)
        {
            using (ArchiveUpdateCallback callback = new ArchiveUpdateCallback(items, options.Password, options))
            {
                int result;
                try
                {
                    result = outArchive.UpdateItems(new OutStreamWrapper(outputStream), (uint) items.Count, callback);
                }
                catch (COMException exception)
                {
                    throw new SevenZipException("7z.dll could not create the " + formatName + " archive: " + exception.Message, exception);
                }

                if (options.CancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(options.CancellationToken);
                }

                if (result != 0 || callback.OperationError != 0)
                {
                    int code = result != 0 ? result : callback.OperationError;
                    Marshal.ThrowExceptionForHR(code);
                    throw new SevenZipException("7z.dll could not create the " + formatName + " archive. HRESULT: 0x" + code.ToString("X8", CultureInfo.InvariantCulture));
                }
            }
        }

        private static void ApplyProperties(IOutArchive outArchive, ArchiveCreateOptions options)
        {
            List<KeyValuePair<string, object>> properties = new List<KeyValuePair<string, object>>();

            if (options.CompressionLevel.HasValue)
            {
                if (options.CompressionLevel.Value < 0 || options.CompressionLevel.Value > 9)
                {
                    throw new ArgumentOutOfRangeException("CompressionLevel", "CompressionLevel must be between 0 and 9.");
                }

                properties.Add(new KeyValuePair<string, object>("x", (uint) options.CompressionLevel.Value));
            }

            if (!string.IsNullOrEmpty(options.CompressionMethod))
            {
                properties.Add(new KeyValuePair<string, object>("m", options.CompressionMethod));
            }

            if (options.DictionarySize.HasValue)
            {
                properties.Add(new KeyValuePair<string, object>("d", options.DictionarySize.Value));
            }

            if (options.Solid.HasValue)
            {
                properties.Add(new KeyValuePair<string, object>("s", options.Solid.Value));
            }

            if (options.Threads.HasValue)
            {
                if (options.Threads.Value <= 0)
                {
                    throw new ArgumentOutOfRangeException("Threads", "Threads must be greater than zero.");
                }

                properties.Add(new KeyValuePair<string, object>("mt", (uint) options.Threads.Value));
            }

            if (options.EncryptHeaders.HasValue)
            {
                properties.Add(new KeyValuePair<string, object>("he", options.EncryptHeaders.Value));
            }

            if (options.CustomProperties != null)
            {
                foreach (KeyValuePair<string, object> pair in options.CustomProperties)
                {
                    if (string.IsNullOrEmpty(pair.Key) || pair.Value == null)
                    {
                        continue;
                    }

                    object value = pair.Value;
                    if (value is int)
                    {
                        int intValue = (int) value;
                        value = intValue >= 0 ? (object) (uint) intValue : intValue;
                    }

                    properties.Add(new KeyValuePair<string, object>(pair.Key, value));
                }
            }

            if (properties.Count == 0)
            {
                return;
            }

            ISetProperties setter = outArchive as ISetProperties;
            if (setter == null)
            {
                throw new SevenZipException("The archive handler does not support ISetProperties (compression options).");
            }

            using (NativePropertySet native = NativePropertySet.FromProperties(properties, true))
            {
                int hr = setter.SetProperties(native.Names, native.Values, native.Count);
                if (hr != 0)
                {
                    Marshal.ThrowExceptionForHR(hr);
                    throw new SevenZipException("7z.dll rejected the compression properties. HRESULT: 0x" + hr.ToString("X8", CultureInfo.InvariantCulture));
                }
            }
        }

        private static void ValidateSource(ArchiveEntrySource source)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            if (string.IsNullOrWhiteSpace(source.FileName))
            {
                throw new SevenZipException("Archive entry name is empty.");
            }

            if (source.IsFolder)
            {
                return;
            }

            if (source.SourceStream == null && string.IsNullOrEmpty(source.SourceFilePath))
            {
                throw new SevenZipException("Archive item '" + source.FileName + "' has no source file or stream.");
            }

            if (source.SourceStream != null)
            {
                if (!source.SourceStream.CanRead)
                {
                    throw new SevenZipException("Source stream for '" + source.FileName + "' is not readable.");
                }

                if (!source.SourceStream.CanSeek && !source.Size.HasValue)
                {
                    throw new SevenZipException("Size must be set for the non-seekable stream of '" + source.FileName + "'.");
                }
            }
            else if (!File.Exists(source.SourceFilePath))
            {
                throw new FileNotFoundException("Source file not found: " + source.SourceFilePath);
            }
        }

        private static string NormalizeEntryName(string name)
        {
            return (name ?? string.Empty).Replace('\\', '/').Trim('/');
        }
    }
}
