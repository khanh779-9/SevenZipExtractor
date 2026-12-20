using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    public partial class ArchiveFile
    {
        /// <summary>
        /// Extracts entries to a directory. Entry paths are canonicalized and
        /// checked to prevent Zip Slip / path traversal outside outputFolder.
        /// </summary>
        public void Extract(string outputFolder, bool overwrite = false, string password = null)
        {
            ExtractOptions options = new ExtractOptions();
            options.Overwrite = overwrite;
            options.Password = password;
            this.Extract(outputFolder, options);
        }

        /// <summary>
        /// Extracts entries to a directory with full options: password,
        /// cancellation, progress (via Progress event), timestamps, attributes,
        /// symbolic/hard links and alternate data streams.
        /// </summary>
        public void Extract(string outputFolder, ExtractOptions options)
        {
            if (string.IsNullOrWhiteSpace(outputFolder))
            {
                throw new ArgumentNullException(nameof(outputFolder));
            }

            if (options == null)
            {
                options = new ExtractOptions();
            }

            string outputRoot = Path.GetFullPath(outputFolder);
            Directory.CreateDirectory(outputRoot);

            this.ExtractCore(entry =>
            {
                string fileName = GetSafeOutputPath(outputRoot, entry, options);
                if (entry.IsFolder || options.Overwrite || !File.Exists(fileName))
                {
                    return fileName;
                }

                return null;
            }, options, outputRoot);
        }

        /// <summary>
        /// Extracts entries using caller-provided output paths. The caller is
        /// responsible for validating any custom paths returned by getOutputPath.
        /// Returning null skips an entry.
        /// </summary>
        public void Extract(Func<Entry, string> getOutputPath, string password = null)
        {
            ExtractOptions options = new ExtractOptions();
            options.Password = password;
            options.Overwrite = true;
            this.Extract(getOutputPath, options);
        }

        /// <summary>
        /// Extracts entries using caller-provided output paths and options.
        /// Link targets are not created with custom paths because there is no
        /// single output root to validate them against.
        /// </summary>
        public void Extract(Func<Entry, string> getOutputPath, ExtractOptions options)
        {
            if (getOutputPath == null)
            {
                throw new ArgumentNullException(nameof(getOutputPath));
            }

            if (options == null)
            {
                options = new ExtractOptions();
            }

            this.ExtractCore(getOutputPath, options, null);
        }

        private void ExtractCore(Func<Entry, string> getOutputPath, ExtractOptions options, string outputRoot)
        {
            IList<Entry> allEntries = this.Entries;
            int count = allEntries.Count;

            string password = !string.IsNullOrEmpty(options.Password) ? options.Password : this.defaultPassword;
            string[] outputPaths = new string[count];
            List<Stream> streams = new List<Stream>(count);
            for (int i = 0; i < count; i++)
            {
                streams.Add(null);
            }

            List<uint> mainIndices = new List<uint>();
            List<uint> adsIndices = new List<uint>();
            List<KeyValuePair<Entry, string>> links = new List<KeyValuePair<Entry, string>>();
            List<KeyValuePair<Entry, string>> extractedFiles = new List<KeyValuePair<Entry, string>>();
            List<KeyValuePair<Entry, string>> extractedFolders = new List<KeyValuePair<Entry, string>>();
            Dictionary<int, FileStream> openedStreams = new Dictionary<int, FileStream>();

            try
            {
                for (int i = 0; i < count; i++)
                {
                    Entry entry = allEntries[i];
                    string outputPath = getOutputPath(entry);
                    if (outputPath == null)
                    {
                        continue;
                    }

                    outputPaths[i] = outputPath;

                    if (entry.IsAlternateDataStream && options.ExtractAlternateDataStreams)
                    {
                        adsIndices.Add((uint) i);
                        continue;
                    }

                    if (entry.IsSymLink && options.CreateSymbolicLinks)
                    {
                        links.Add(new KeyValuePair<Entry, string>(entry, outputPath));
                        continue;
                    }

                    if (entry.IsHardLink && options.CreateHardLinks)
                    {
                        links.Add(new KeyValuePair<Entry, string>(entry, outputPath));
                        continue;
                    }

                    if (entry.IsFolder)
                    {
                        Directory.CreateDirectory(outputPath);
                        extractedFolders.Add(new KeyValuePair<Entry, string>(entry, outputPath));
                        continue;
                    }

                    if (entry.IsAnti)
                    {
                        continue;
                    }

                    string directoryName = Path.GetDirectoryName(outputPath);
                    if (!string.IsNullOrWhiteSpace(directoryName))
                    {
                        Directory.CreateDirectory(directoryName);
                    }

                    if (!options.Overwrite && File.Exists(outputPath))
                    {
                        continue;
                    }

                    FileStream fileStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
                    openedStreams[i] = fileStream;
                    streams[i] = fileStream;
                    mainIndices.Add((uint) i);
                    extractedFiles.Add(new KeyValuePair<Entry, string>(entry, outputPath));
                }

                if (mainIndices.Count > 0)
                {
                    this.ExtractSelectedIndices(mainIndices, streams, password, options);
                }

                CloseStreams(openedStreams);

                if (adsIndices.Count > 0 && outputRoot != null)
                {
                    List<Stream> adsStreams = new List<Stream>(count);
                    for (int i = 0; i < count; i++)
                    {
                        adsStreams.Add(null);
                    }

                    Dictionary<int, FileStream> openedAdsStreams = new Dictionary<int, FileStream>();
                    try
                    {
                        foreach (uint index in adsIndices)
                        {
                            string adsPath = outputPaths[(int) index];
                            if (string.IsNullOrEmpty(adsPath))
                            {
                                continue;
                            }

                            string directoryName = Path.GetDirectoryName(adsPath);
                            if (!string.IsNullOrWhiteSpace(directoryName))
                            {
                                Directory.CreateDirectory(directoryName);
                            }

                            FileStream adsStream = new FileStream(adsPath, FileMode.Create, FileAccess.Write, FileShare.None);
                            openedAdsStreams[(int) index] = adsStream;
                            adsStreams[(int) index] = adsStream;
                        }

                        if (openedAdsStreams.Count > 0)
                        {
                            this.ExtractSelectedIndices(adsIndices, adsStreams, password, options);
                        }
                    }
                    finally
                    {
                        CloseStreams(openedAdsStreams);
                    }
                }

                // Create links only after all regular files exist.
                foreach (KeyValuePair<Entry, string> link in links)
                {
                    Entry entry = link.Key;
                    string linkPath = link.Value;
                    string directoryName = Path.GetDirectoryName(linkPath);
                    if (!string.IsNullOrWhiteSpace(directoryName))
                    {
                        Directory.CreateDirectory(directoryName);
                    }

                    LinkResult linkResult;
                    if (outputRoot == null)
                    {
                        linkResult = LinkResult.Failed;
                    }
                    else if (entry.IsSymLink)
                    {
                        linkResult = this.TryCreateSymbolicLink(entry, linkPath, outputRoot);
                    }
                    else
                    {
                        linkResult = this.TryCreateHardLink(entry, linkPath, outputRoot);
                    }

                    if (linkResult == LinkResult.Failed && outputRoot != null)
                    {
                        // Fallback: materialize the entry as a regular file so the
                        // content is still available when link creation is not allowed.
                        try
                        {
                            if (entry.IsSymLink)
                            {
                                File.WriteAllText(linkPath, entry.SymLink ?? string.Empty);
                            }
                            else if (!string.IsNullOrEmpty(entry.HardLink) && outputRoot != null)
                            {
                                string targetPath = this.ResolveLinkTarget(linkPath, entry.HardLink, outputRoot);
                                if (targetPath != null && File.Exists(targetPath))
                                {
                                    File.Copy(targetPath, linkPath, true);
                                }
                            }
                        }
                        catch
                        {
                            // Ignore fallback failures; the link target may be invalid.
                        }
                    }
                }

                this.ApplyMetadata(extractedFiles, extractedFolders, options);
            }
            finally
            {
                CloseStreams(openedStreams);
                foreach (Stream stream in streams)
                {
                    if (stream != null)
                    {
                        try
                        {
                            stream.Dispose();
                        }
                        catch
                        {
                            // Ignore cleanup failures.
                        }
                    }
                }
            }
        }

        private static void CloseStreams(Dictionary<int, FileStream> openedStreams)
        {
            foreach (FileStream stream in openedStreams.Values)
            {
                try
                {
                    stream.Dispose();
                }
                catch
                {
                    // Ignore cleanup failures.
                }
            }

            openedStreams.Clear();
        }

        private void ExtractSelectedIndices(IList<uint> indices, IList<Stream> streams, string password, ArchiveOptions options)
        {
            ArchiveStreamsCallback callback = new ArchiveStreamsCallback(streams, password, options, this.ReportProgress);
            uint[] indexArray = indices.ToArray();
            int result = this.archive.Extract(indexArray, (uint) indexArray.Length, 0, callback);
            this.lastErrors = this.BuildErrors(callback);
            this.CheckOperationResult(result, callback, "extraction");
        }

        /// <summary>
        /// Verifies all entries (CRC and data) without writing extracted files.
        /// Throws SevenZipException when the archive reports errors.
        /// </summary>
        public void Test(string password = null)
        {
            ArchiveOptions options = new ArchiveOptions();
            options.Password = password;
            this.Test(options);
        }

        public void Test(ArchiveOptions options)
        {
            if (options == null)
            {
                options = new ArchiveOptions();
            }

            string password = !string.IsNullOrEmpty(options.Password) ? options.Password : this.defaultPassword;
            this.EnsureOpened();

            ArchiveTestCallback callback = new ArchiveTestCallback(password, options, this.ReportProgress);
            int result = this.archive.Extract(null, 0xFFFFFFFF, 1, callback);
            this.lastErrors = this.BuildErrors(callback);
            this.CheckOperationResult(result, callback, "test");
        }

        private IList<ArchiveItemError> BuildErrors(ExtractCallbackBase callback)
        {
            IList<ArchiveItemError> errors = callback.Errors;
            List<ArchiveItemError> result = new List<ArchiveItemError>(errors.Count);
            for (int i = 0; i < errors.Count; i++)
            {
                ArchiveItemError error = errors[i];
                ArchiveItemError item = new ArchiveItemError();
                item.Index = error.Index;
                item.Message = error.Message;
                IList<Entry> list = this.entries;
                if (list != null && error.Index < (uint) list.Count)
                {
                    item.FileName = list[(int) error.Index].FileName;
                }

                result.Add(item);
            }

            return result;
        }

        private void CheckOperationResult(int result, ExtractCallbackBase callback, string operationName)
        {
            if (callback != null && callback.IsCancelledForCheck)
            {
                throw new OperationCanceledException("The archive " + operationName + " operation was cancelled.");
            }

            IList<ArchiveItemError> errors = this.lastErrors;
            if (result != 0 || (errors != null && errors.Count > 0))
            {
                string message = "7z.dll " + operationName + " failed";
                if (result != 0)
                {
                    message += " with HRESULT 0x" + result.ToString("X8", CultureInfo.InvariantCulture);
                }

                if (errors != null && errors.Count > 0)
                {
                    message += ": " + string.Join("; ", errors.Select(error =>
                    {
                        string label = string.IsNullOrEmpty(error.FileName) ? ("item " + error.Index) : error.FileName;
                        return label + " (" + DescribeResult(error.Message) + ")";
                    }));
                }

                throw new SevenZipException(message + ".");
            }
        }

        private static string DescribeResult(string result)
        {
            if (string.Equals(result, OperationResult.kWrongPassword.ToString(), StringComparison.Ordinal))
            {
                return "wrong password";
            }

            return result;
        }

        private static string GetSafeOutputPath(string outputRoot, Entry entry, ExtractOptions options)
        {
            string entryPath = entry.FileName;
            if (string.IsNullOrWhiteSpace(entryPath))
            {
                throw new SevenZipException("Archive entry has an empty path.");
            }

            bool isAds = entry.IsAlternateDataStream && options.ExtractAlternateDataStreams;
            if (isAds)
            {
                int separator = entryPath.LastIndexOf(':');
                if (separator <= 0 || separator == entryPath.Length - 1)
                {
                    throw new SevenZipException("Archive alternate stream has an invalid path: " + entryPath);
                }

                string basePath = entryPath.Substring(0, separator);
                string streamName = entryPath.Substring(separator + 1);
                if (streamName.IndexOf(':') >= 0 || streamName.IndexOf('/') >= 0 || streamName.IndexOf('\\') >= 0 ||
                    streamName == "." || streamName == "..")
                {
                    throw new SevenZipException("Archive alternate stream has an invalid stream name: " + entryPath);
                }

                string fullBasePath = GetSafeRelativePath(outputRoot, basePath, entryPath);
                return fullBasePath + ":" + streamName;
            }

            return GetSafeRelativePath(outputRoot, entryPath, entryPath);
        }

        private static string GetSafeRelativePath(string outputRoot, string entryPath, string originalEntryPath)
        {
            if (string.IsNullOrWhiteSpace(entryPath))
            {
                throw new SevenZipException("Archive entry has an empty path.");
            }

            // Windows alternate data streams and drive-qualified paths are not valid
            // archive-relative names for regular entries.
            if (entryPath.IndexOf(':') >= 0)
            {
                throw new SevenZipException("Archive entry contains a drive or alternate-stream separator: " + originalEntryPath);
            }

            string relativePath = entryPath
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);

            if (Path.IsPathRooted(relativePath))
            {
                throw new SevenZipException("Archive entry contains a rooted path: " + originalEntryPath);
            }

            string fullRoot = Path.GetFullPath(outputRoot);
            string fullPath = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
            string rootPrefix = fullRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? fullRoot
                : fullRoot + Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(fullPath, fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new SevenZipException("Archive entry resolves outside the extraction directory: " + originalEntryPath);
            }

            return fullPath;
        }

        private enum LinkResult
        {
            Created,
            Failed,
            Unsafe
        }

        private string ResolveLinkTarget(string linkPath, string target, string outputRoot)
        {
            if (string.IsNullOrEmpty(target))
            {
                return null;
            }

            string normalized = target.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(normalized))
            {
                return null;
            }

            string linkDirectory = Path.GetDirectoryName(Path.GetFullPath(linkPath));
            if (string.IsNullOrEmpty(linkDirectory))
            {
                return null;
            }

            string fullRoot = Path.GetFullPath(outputRoot);
            if (!fullRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                fullRoot += Path.DirectorySeparatorChar;
            }

            string resolved = Path.GetFullPath(Path.Combine(linkDirectory, normalized));
            if (!resolved.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return resolved;
        }

        private LinkResult TryCreateSymbolicLink(Entry entry, string linkPath, string outputRoot)
        {
            string target = entry.SymLink;
            if (string.IsNullOrEmpty(target))
            {
                return LinkResult.Unsafe;
            }

            string resolved = this.ResolveLinkTarget(linkPath, target, outputRoot);
            if (resolved == null)
            {
                return LinkResult.Unsafe;
            }

            // Avoid creating a link over an existing file.
            if (File.Exists(linkPath))
            {
                File.Delete(linkPath);
            }
            else if (Directory.Exists(linkPath))
            {
                return LinkResult.Unsafe;
            }

            string winTarget = target.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            bool isDirectory = entry.IsFolder || Directory.Exists(resolved);
            uint flags = isDirectory ? 1u : 0u;
            const uint allowUnprivileged = 0x2u;

            bool created = NativeMethods.CreateSymbolicLink(linkPath, winTarget, flags | allowUnprivileged);
            if (!created)
            {
                created = NativeMethods.CreateSymbolicLink(linkPath, winTarget, flags);
            }

            return created ? LinkResult.Created : LinkResult.Failed;
        }

        private LinkResult TryCreateHardLink(Entry entry, string linkPath, string outputRoot)
        {
            string target = entry.HardLink;
            if (string.IsNullOrEmpty(target))
            {
                return LinkResult.Unsafe;
            }

            string resolved = this.ResolveLinkTarget(linkPath, target, outputRoot);
            if (resolved == null)
            {
                return LinkResult.Unsafe;
            }

            if (!File.Exists(resolved))
            {
                return LinkResult.Failed;
            }

            if (File.Exists(linkPath))
            {
                File.Delete(linkPath);
            }

            bool created = NativeMethods.CreateHardLink(linkPath, resolved, IntPtr.Zero);
            return created ? LinkResult.Created : LinkResult.Failed;
        }

        private void ApplyMetadata(IList<KeyValuePair<Entry, string>> files, IList<KeyValuePair<Entry, string>> folders, ExtractOptions options)
        {
            if (!options.PreserveTimestamps && !options.PreserveAttributes)
            {
                return;
            }

            foreach (KeyValuePair<Entry, string> item in files)
            {
                this.ApplyEntryMetadata(item.Key, item.Value, options);
            }

            // Directories last: child files may add entries to read-only folders.
            for (int i = folders.Count - 1; i >= 0; i--)
            {
                this.ApplyEntryMetadata(folders[i].Key, folders[i].Value, options);
            }
        }

        private void ApplyEntryMetadata(Entry entry, string path, ExtractOptions options)
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path))
                {
                    return;
                }

                FileAttributes existing = File.GetAttributes(path);
                if ((existing & FileAttributes.ReparsePoint) != 0)
                {
                    return;
                }

                if (options.PreserveTimestamps)
                {
                    if (entry.CreationTime.Year > 1900)
                    {
                        File.SetCreationTime(path, entry.CreationTime);
                    }

                    if (entry.LastWriteTime.Year > 1900)
                    {
                        File.SetLastWriteTime(path, entry.LastWriteTime);
                    }

                    if (entry.LastAccessTime.Year > 1900)
                    {
                        File.SetLastAccessTime(path, entry.LastAccessTime);
                    }
                }

                if (options.PreserveAttributes && entry.Attributes != 0)
                {
                    FileAttributes attributes = (FileAttributes) entry.Attributes;
                    attributes &= FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System |
                                  FileAttributes.Archive | FileAttributes.NotContentIndexed | FileAttributes.Temporary;
                    if (attributes != 0)
                    {
                        FileAttributes finalAttributes = attributes;
                        if ((existing & FileAttributes.Directory) != 0)
                        {
                            finalAttributes |= FileAttributes.Directory;
                        }

                        File.SetAttributes(path, finalAttributes);
                    }
                }
            }
            catch
            {
                // Metadata restore is best-effort; extraction already succeeded.
            }
        }
    }
}
