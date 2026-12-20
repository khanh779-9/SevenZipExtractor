using System;
using System.IO;
using System.Linq;

namespace SevenZipExtractor
{
    internal static class SevenZipLibrary
    {
        public static string ResolvePath(string libraryFilePath)
        {
            if (string.IsNullOrWhiteSpace(libraryFilePath))
            {
                string currentArchitecture = IntPtr.Size == 4 ? "x86" : "x64";
                string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;

                string[] candidates =
                {
                    Path.Combine(baseDirectory, "7z-" + currentArchitecture + ".dll"),
                    Path.Combine(baseDirectory, "bin", "7z-" + currentArchitecture + ".dll"),
                    Path.Combine(baseDirectory, "bin", currentArchitecture, "7z.dll"),
                    Path.Combine(baseDirectory, currentArchitecture, "7z.dll"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.dll")
                };

                libraryFilePath = candidates.FirstOrDefault(File.Exists);
            }

            if (string.IsNullOrWhiteSpace(libraryFilePath))
            {
                throw new SevenZipException("libraryFilePath is not set and 7z.dll could not be located.");
            }

            if (!File.Exists(libraryFilePath))
            {
                throw new SevenZipException("7z.dll not found: " + libraryFilePath);
            }

            // Pass an absolute path to LoadLibrary to avoid ambient DLL search
            // order resolving a different 7z.dll from the process working folder.
            return Path.GetFullPath(libraryFilePath);
        }

        public static SevenZipHandle CreateHandle(string libraryFilePath, out string resolvedPath)
        {
            resolvedPath = ResolvePath(libraryFilePath);
            try
            {
                return new SevenZipHandle(resolvedPath);
            }
            catch (Exception exception)
            {
                throw new SevenZipException("Unable to initialize 7z.dll: " + resolvedPath, exception);
            }
        }

        public static Guid GetClassId(SevenZipFormat format)
        {
            Guid classId;
            if (!Formats.FormatGuidMapping.TryGetValue(format, out classId))
            {
                throw new SevenZipException("Unsupported archive format: " + format);
            }

            return classId;
        }
    }
}
