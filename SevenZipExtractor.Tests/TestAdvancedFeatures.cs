using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32.SafeHandles;

namespace SevenZipExtractor.Tests
{
    [TestClass]
    public class TestAdvancedFeatures
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(
            string fileName,
            uint desiredAccess,
            uint shareMode,
            IntPtr securityAttributes,
            uint creationDisposition,
            uint flagsAndAttributes,
            IntPtr templateFile);

        private string tempRoot;

        [TestInitialize]
        public void Initialize()
        {
            this.tempRoot = Path.Combine(Path.GetTempPath(), "SevenZipExtractorTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(this.tempRoot);
        }

        [TestCleanup]
        public void Cleanup()
        {
            try
            {
                if (Directory.Exists(this.tempRoot))
                {
                    foreach (string file in Directory.GetFiles(this.tempRoot, "*", SearchOption.AllDirectories))
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                    }

                    Directory.Delete(this.tempRoot, true);
                }
            }
            catch
            {
                // Best-effort cleanup.
            }
        }

        private static string ToHex(byte[] data)
        {
            StringBuilder builder = new StringBuilder(data.Length * 2);
            foreach (byte value in data)
            {
                builder.Append(value.ToString("x2"));
            }

            return builder.ToString();
        }

        private static void ExpectException<T>(Action action) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }

            Assert.Fail("Expected exception " + typeof(T).Name + " was not thrown.");
        }

        private static string NormalizePath(string value)
        {
            return (value ?? string.Empty).Replace('\\', '/');
        }

        private string CreateSimpleArchive(string fileName, SevenZipFormat format, string password = null, bool encryptHeaders = false, params string[] entryNamesAndContents)
        {
            string archivePath = Path.Combine(this.tempRoot, fileName);
            List<MemoryStream> streams = new List<MemoryStream>();
            List<ArchiveEntrySource> entries = new List<ArchiveEntrySource>();
            for (int i = 0; i + 1 < entryNamesAndContents.Length; i += 2)
            {
                MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(entryNamesAndContents[i + 1]));
                streams.Add(stream);
                entries.Add(ArchiveEntrySource.FromStream(stream, entryNamesAndContents[i], new DateTime(2025, 1, 2, 3, 4, 6, DateTimeKind.Local)));
            }

            ArchiveCreateOptions options = new ArchiveCreateOptions();
            options.Password = password;
            options.EncryptHeaders = encryptHeaders;
            options.CompressionLevel = 1;
            ArchiveWriter.Create(archivePath, format, entries, options);
            foreach (MemoryStream stream in streams)
            {
                stream.Dispose();
            }

            return archivePath;
        }

        private static byte[] CreateTarWithLinks(byte[] targetData)
        {
            using (MemoryStream tar = new MemoryStream())
            {
                WriteTarEntry(tar, "target.txt", (byte) '0', null, targetData);
                WriteTarEntry(tar, "link.txt", (byte) '2', "target.txt", new byte[0]);
                WriteTarEntry(tar, "hard.txt", (byte) '1', "target.txt", new byte[0]);
                WriteTarEntry(tar, "unsafe-link.txt", (byte) '2', "../outside.txt", new byte[0]);
                tar.Write(new byte[1024], 0, 1024);
                return tar.ToArray();
            }
        }

        private static void WriteTarEntry(Stream tar, string name, byte typeFlag, string linkName, byte[] data)
        {
            byte[] header = new byte[512];
            WriteAscii(header, 0, 100, name);
            WriteAscii(header, 100, 8, "0000644\0");
            WriteAscii(header, 108, 8, "0000000\0");
            WriteAscii(header, 116, 8, "0000000\0");
            WriteAscii(header, 124, 12, Convert.ToString(data.Length, 8).PadLeft(11, '0') + "\0");
            WriteAscii(header, 136, 12, "00000000000\0");
            for (int i = 148; i < 156; i++)
            {
                header[i] = (byte) ' ';
            }

            header[156] = typeFlag;
            if (linkName != null)
            {
                WriteAscii(header, 157, 100, linkName);
            }

            WriteAscii(header, 257, 6, "ustar\0");
            WriteAscii(header, 263, 2, "00");

            int checksum = 0;
            for (int i = 0; i < header.Length; i++)
            {
                checksum += header[i];
            }

            WriteAscii(header, 148, 8, Convert.ToString(checksum, 8).PadLeft(6, '0') + "\0 ");
            tar.Write(header, 0, header.Length);
            if (data.Length > 0)
            {
                tar.Write(data, 0, data.Length);
                int padding = (512 - (data.Length % 512)) % 512;
                if (padding > 0)
                {
                    tar.Write(new byte[padding], 0, padding);
                }
            }
        }

        private static void WriteAscii(byte[] buffer, int offset, int maxLength, string value)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            int length = Math.Min(bytes.Length, maxLength);
            Buffer.BlockCopy(bytes, 0, buffer, offset, length);
        }

        [TestMethod]
        public void OpenEncryptedArchiveWithPassword_OK()
        {
            string archivePath = this.CreateSimpleArchive("encrypted.7z", SevenZipFormat.SevenZip, "secret", true, "secret.txt", "hidden data");

            ExpectException<SevenZipException>(() =>
            {
                using (ArchiveFile archive = new ArchiveFile(archivePath))
                {
                    int count = archive.Entries.Count;
                }
            });

            ExpectException<SevenZipException>(() =>
            {
                using (ArchiveFile archive = new ArchiveFile(archivePath, null, "wrong"))
                {
                    int count = archive.Entries.Count;
                }
            });

            using (ArchiveFile archive = new ArchiveFile(archivePath, null, "secret"))
            {
                Entry entry = archive.Entries.Single(e => e.FileName == "secret.txt");
                Assert.IsTrue(entry.IsEncrypted);
                using (MemoryStream output = new MemoryStream())
                {
                    entry.Extract(output);
                    Assert.AreEqual("hidden data", Encoding.UTF8.GetString(output.ToArray()));
                }

                string extractFolder = Path.Combine(this.tempRoot, "extracted-secret");
                archive.Extract(extractFolder, true, "secret");
                Assert.AreEqual("hidden data", File.ReadAllText(Path.Combine(extractFolder, "secret.txt")));
            }
        }

        [TestMethod]
        public void OpenMultiVolumeArchive_OK()
        {
            string archivePath = this.CreateSimpleArchive("source.7z", SevenZipFormat.SevenZip, null, false, "part.txt", "multi volume content");
            byte[] archiveBytes = File.ReadAllBytes(archivePath);
            int firstLength = archiveBytes.Length / 2;

            string volume1 = Path.Combine(this.tempRoot, "multi.7z.001");
            string volume2 = Path.Combine(this.tempRoot, "multi.7z.002");
            byte[] firstPart = new byte[firstLength];
            byte[] secondPart = new byte[archiveBytes.Length - firstLength];
            Buffer.BlockCopy(archiveBytes, 0, firstPart, 0, firstLength);
            Buffer.BlockCopy(archiveBytes, firstLength, secondPart, 0, secondPart.Length);
            File.WriteAllBytes(volume1, firstPart);
            File.WriteAllBytes(volume2, secondPart);

            using (ArchiveFile archive = new ArchiveFile(volume1))
            {
                Entry entry = archive.Entries.Single(e => e.FileName == "part.txt");
                using (MemoryStream output = new MemoryStream())
                {
                    entry.Extract(output);
                    Assert.AreEqual("multi volume content", Encoding.UTF8.GetString(output.ToArray()));
                }

                archive.Test();
            }
        }

        [TestMethod]
        public void TestArchive_ValidAndCorrupted()
        {
            string archivePath = this.CreateSimpleArchive("test.7z", SevenZipFormat.SevenZip, null, false, "data.bin", new string('A', 4096));

            using (ArchiveFile archive = new ArchiveFile(archivePath))
            {
                int progressEvents = 0;
                archive.Progress += (sender, args) => progressEvents++;
                archive.Test();
                Assert.IsTrue(progressEvents > 0);
                Assert.AreEqual(0, archive.LastErrors.Count);
            }

            string corruptedPath = Path.Combine(this.tempRoot, "corrupted.7z");
            byte[] bytes = File.ReadAllBytes(archivePath);
            int middle = bytes.Length / 2;
            bytes[middle] ^= 0xFF;
            bytes[middle + 1] ^= 0x5A;
            File.WriteAllBytes(corruptedPath, bytes);

            using (ArchiveFile archive = new ArchiveFile(corruptedPath))
            {
                ExpectException<SevenZipException>(() => archive.Test());
            }
        }

        [TestMethod]
        public void CreateAndUpdateArchive_OK()
        {
            string archivePath = Path.Combine(this.tempRoot, "created.7z");
            List<MemoryStream> streams = new List<MemoryStream>();
            streams.Add(new MemoryStream(Encoding.UTF8.GetBytes("original one")));
            streams.Add(new MemoryStream(Encoding.UTF8.GetBytes("original two")));

            ArchiveWriter.Create(
                archivePath,
                SevenZipFormat.SevenZip,
                new[]
                {
                    ArchiveEntrySource.FromStream(streams[0], "one.txt"),
                    ArchiveEntrySource.FromStream(streams[1], "folder/two.txt")
                },
                new ArchiveCreateOptions { CompressionLevel = 1 });

            using (ArchiveFile archive = new ArchiveFile(archivePath))
            {
                Assert.AreEqual(2, archive.Entries.Count);
                using (MemoryStream output = new MemoryStream())
                {
                    archive.Entries.Single(e => NormalizePath(e.FileName) == "one.txt").Extract(output);
                    Assert.AreEqual("original one", Encoding.UTF8.GetString(output.ToArray()));
                }
            }

            MemoryStream replacement = new MemoryStream(Encoding.UTF8.GetBytes("updated one"));
            MemoryStream added = new MemoryStream(Encoding.UTF8.GetBytes("brand new"));
            ArchiveWriter.Update(
                archivePath,
                new[]
                {
                    ArchiveEntrySource.FromStream(replacement, "one.txt"),
                    ArchiveEntrySource.FromStream(added, "three.txt")
                },
                new[] { "folder/two.txt" },
                new ArchiveCreateOptions { CompressionLevel = 1 });

            replacement.Dispose();
            added.Dispose();
            foreach (MemoryStream stream in streams)
            {
                stream.Dispose();
            }

            using (ArchiveFile archive = new ArchiveFile(archivePath))
            {
                Assert.AreEqual(2, archive.Entries.Count);
                Assert.IsNull(archive.Entries.FirstOrDefault(e => NormalizePath(e.FileName) == "folder/two.txt"));
                using (MemoryStream output = new MemoryStream())
                {
                    archive.Entries.Single(e => NormalizePath(e.FileName) == "one.txt").Extract(output);
                    Assert.AreEqual("updated one", Encoding.UTF8.GetString(output.ToArray()));
                }

                using (MemoryStream output = new MemoryStream())
                {
                    archive.Entries.Single(e => NormalizePath(e.FileName) == "three.txt").Extract(output);
                    Assert.AreEqual("brand new", Encoding.UTF8.GetString(output.ToArray()));
                }
            }
        }

        [TestMethod]
        public void ArchiveAndEntryMetadata_OK()
        {
            DateTime timestamp = new DateTime(2024, 5, 6, 7, 8, 10, DateTimeKind.Local);
            string archivePath = Path.Combine(this.tempRoot, "metadata.7z");
            byte[] data = Encoding.UTF8.GetBytes("metadata payload");
            using (MemoryStream input = new MemoryStream(data))
            {
                ArchiveEntrySource source = ArchiveEntrySource.FromStream(input, "meta/data.txt", timestamp);
                ArchiveWriter.Create(archivePath, SevenZipFormat.SevenZip, new[] { source }, new ArchiveCreateOptions { CompressionLevel = 1 });
            }

            using (ArchiveFile archive = new ArchiveFile(archivePath))
            {
                IList<ArchiveProperty> properties = archive.GetArchiveProperties();
                Assert.IsTrue(properties.Count > 0);
                Assert.IsNotNull(archive.GetArchiveProperty(ItemPropId.kpidPhySize));

                Entry entry = archive.Entries.Single(e => NormalizePath(e.FileName) == "meta/data.txt");
                Assert.AreEqual((ulong) data.Length, entry.Size);
                Assert.AreEqual((ulong) data.Length, entry.GetProperty<ulong>(ItemPropId.kpidSize));
                Assert.AreEqual(entry.CRC, entry.GetProperty<uint>(ItemPropId.kpidCRC));
                Assert.IsTrue(Math.Abs((entry.LastWriteTime - timestamp).TotalSeconds) < 2);
            }
        }

        [TestMethod]
        public void SymLinkHardLinkAndAds_OK()
        {
            byte[] tarBytes = CreateTarWithLinks(Encoding.UTF8.GetBytes("link target content"));
            string tarPath = Path.Combine(this.tempRoot, "links.tar");
            File.WriteAllBytes(tarPath, tarBytes);
            string linkOutput = Path.Combine(this.tempRoot, "links-output");

            using (ArchiveFile archive = new ArchiveFile(tarPath))
            {
                Entry linkEntry = archive.Entries.Single(e => NormalizePath(e.FileName) == "link.txt");
                Assert.IsTrue(linkEntry.IsSymLink, "Expected a symbolic link entry in TAR.");
                Assert.AreEqual("target.txt", linkEntry.SymLink);
                Entry hardEntry = archive.Entries.Single(e => NormalizePath(e.FileName) == "hard.txt");
                Assert.IsTrue(hardEntry.IsHardLink, "Expected a hard link entry in TAR.");
                Assert.AreEqual("target.txt", hardEntry.HardLink);
                Entry unsafeEntry = archive.Entries.Single(e => NormalizePath(e.FileName) == "unsafe-link.txt");
                Assert.AreEqual("../outside.txt", unsafeEntry.SymLink);

                ExtractOptions options = new ExtractOptions();
                options.Overwrite = true;
                Assert.IsTrue(options.CreateSymbolicLinks);
                Assert.IsTrue(options.CreateHardLinks);
                Assert.IsTrue(options.ExtractAlternateDataStreams);
                archive.Extract(linkOutput, options);
            }

            Assert.AreEqual("link target content", File.ReadAllText(Path.Combine(linkOutput, "target.txt")));
            Assert.IsTrue(File.Exists(Path.Combine(linkOutput, "link.txt")) || Directory.Exists(Path.Combine(linkOutput, "link.txt")));
            Assert.AreEqual("link target content", File.ReadAllText(Path.Combine(linkOutput, "hard.txt")));
            Assert.IsFalse(File.Exists(Path.Combine(linkOutput, "unsafe-link.txt")));
            Assert.IsFalse(File.Exists(Path.Combine(this.tempRoot, "outside.txt")));

            string adsArchivePath = Path.Combine(this.tempRoot, "ads.wim");
            List<MemoryStream> streams = new List<MemoryStream>();
            MemoryStream baseStream = new MemoryStream(Encoding.UTF8.GetBytes("base content"));
            MemoryStream adsStream = new MemoryStream(Encoding.UTF8.GetBytes("ads secret"));
            streams.Add(baseStream);
            streams.Add(adsStream);
            ArchiveEntrySource baseEntry = ArchiveEntrySource.FromStream(baseStream, "ads-target.txt");
            ArchiveEntrySource adsEntry = ArchiveEntrySource.FromStream(adsStream, "ads-target.txt:secret");
            adsEntry.IsAlternateDataStream = true;
            ArchiveWriter.Create(adsArchivePath, SevenZipFormat.Wim, new[] { baseEntry, adsEntry }, new ArchiveCreateOptions { CompressionLevel = 1 });

            string adsOutput = Path.Combine(this.tempRoot, "ads-output");
            using (ArchiveFile archive = new ArchiveFile(adsArchivePath))
            {
                Entry adsEntryLoaded = archive.Entries.FirstOrDefault(e => e.IsAlternateDataStream);
                Assert.IsNotNull(adsEntryLoaded, "Expected an alternate data stream entry.");
                Assert.AreEqual("ads-target.txt:secret", NormalizePath(adsEntryLoaded.FileName));
                Assert.AreEqual(1u, adsEntryLoaded.StreamId);

                ExtractOptions options = new ExtractOptions();
                options.Overwrite = true;
                options.ExtractAlternateDataStreams = true;
                archive.Extract(adsOutput, options);
            }

            foreach (MemoryStream stream in streams)
            {
                stream.Dispose();
            }

            Assert.AreEqual("base content", File.ReadAllText(Path.Combine(adsOutput, "ads-target.txt")));
            string extractedAdsPath = Path.Combine(adsOutput, "ads-target.txt") + ":secret";
            using (SafeFileHandle adsHandle = CreateFileW(extractedAdsPath, 0x80000000u, 0x1u, IntPtr.Zero, 3u, 0x80u, IntPtr.Zero))
            {
                Assert.IsFalse(adsHandle.IsInvalid, "Could not open extracted alternate data stream.");
                using (FileStream adsFile = new FileStream(adsHandle, FileAccess.Read))
                using (StreamReader reader = new StreamReader(adsFile, Encoding.UTF8))
                {
                    Assert.AreEqual("ads secret", reader.ReadToEnd());
                }
            }
        }

        [TestMethod]
        public void CodecsAndHashers_OK()
        {
            IList<SevenZipCodecInfo> codecs = SevenZipCodecs.GetCodecs();
            Assert.IsTrue(codecs.Any(c => c.Name == "LZMA" && c.CanEncode && c.CanDecode));
            Assert.IsTrue(codecs.Any(c => c.Name == "LZMA2" && c.CanEncode && c.CanDecode));
            Assert.IsTrue(codecs.Any(c => c.Name == "Deflate" && c.CanEncode && c.CanDecode));
            Assert.IsTrue(SevenZipCodecs.GetHashAlgorithms().Any(h => string.Equals(h.Name, "SHA256", StringComparison.OrdinalIgnoreCase)));

            byte[] data = Encoding.UTF8.GetBytes("The quick brown fox jumps over the lazy dog");
            using (MD5 md5 = MD5.Create())
            using (SHA256 sha256 = SHA256.Create())
            {
                Assert.AreEqual(ToHex(md5.ComputeHash(data)), ToHex(SevenZipCodecs.ComputeHash("MD5", data)));
                Assert.AreEqual(ToHex(sha256.ComputeHash(data)), ToHex(SevenZipCodecs.ComputeHash("SHA256", data)));
            }

            Assert.AreEqual(data.CRC32String(), ToHex(SevenZipCodecs.ComputeHash("CRC32", data)).ToUpperInvariant());

            foreach (string method in new[] { "LZMA2", "Deflate", "Copy" })
            {
                using (MemoryStream input = new MemoryStream(data))
                using (MemoryStream compressed = new MemoryStream())
                {
                    CodecSettings settings = method == "Copy" ? null : new CodecSettings { Level = 1 };
                    byte[] properties = SevenZipCodecs.Compress(method, input, compressed, settings);
                    using (MemoryStream compressedInput = new MemoryStream(compressed.ToArray()))
                    using (MemoryStream output = new MemoryStream())
                    {
                        SevenZipCodecs.Decompress(method, compressedInput, output, properties, (ulong) compressed.Length, (ulong) data.Length);
                        CollectionAssert.AreEqual(data, output.ToArray(), "Roundtrip failed for " + method);
                    }
                }
            }
        }

        [TestMethod]
        public void RawLzmaRoundTrip_OK()
        {
            byte[] data = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("raw lzma stream test 0123456789 ", 200)));

            using (MemoryStream input = new MemoryStream(data))
            using (MemoryStream compressed = new MemoryStream())
            {
                byte[] properties = SevenZipCodecs.Compress("LZMA", input, compressed, new CodecSettings { Level = 1 });
                Assert.AreEqual(5, properties.Length, "LZMA properties must be 5 bytes.");

                using (MemoryStream compressedInput = new MemoryStream(compressed.ToArray()))
                using (MemoryStream output = new MemoryStream())
                {
                    SevenZipCodecs.Decompress("LZMA", compressedInput, output, properties, (ulong) compressed.Length, (ulong) data.Length);
                    CollectionAssert.AreEqual(data, output.ToArray());
                }
            }

            using (MemoryStream input = new MemoryStream(data))
            using (MemoryStream compressed = new MemoryStream())
            {
                byte[] properties = SevenZipCodecs.Compress("LZMA", input, compressed, new CodecSettings { Level = 1, EndMarker = true });
                using (MemoryStream compressedInput = new MemoryStream(compressed.ToArray()))
                using (MemoryStream output = new MemoryStream())
                {
                    SevenZipCodecs.Decompress("LZMA", compressedInput, output, properties);
                    CollectionAssert.AreEqual(data, output.ToArray());
                }
            }
        }

        [TestMethod]
        public void ProgressAndCancellation_OK()
        {
            string archivePath = this.CreateSimpleArchive("progress.7z", SevenZipFormat.SevenZip, null, false, "data.txt", new string('B', 8192));

            using (ArchiveFile archive = new ArchiveFile(archivePath))
            {
                int events = 0;
                archive.Progress += (sender, args) =>
                {
                    events++;
                    Assert.IsTrue(args.Completed >= 0);
                };

                ExtractOptions options = new ExtractOptions();
                options.Overwrite = true;
                archive.Extract(Path.Combine(this.tempRoot, "progress-output"), options);
                Assert.IsTrue(events > 0);
            }

            using (ArchiveFile archive = new ArchiveFile(archivePath))
            {
                CancellationTokenSource source = new CancellationTokenSource();
                source.Cancel();
                ExtractOptions options = new ExtractOptions();
                options.CancellationToken = source.Token;
                options.Overwrite = true;

                ExpectException<OperationCanceledException>(() => archive.Extract(Path.Combine(this.tempRoot, "cancelled"), options));
            }
        }
    }
}
