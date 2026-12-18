using ArchiveForgeExtractor.Exceptions;

namespace ArchiveForgeExtractor.SevenZip.Internal;

internal static class ArchivePathGuard
{
    public static string ResolveInsideRoot(string rootDirectory, string archivePath)
    {
        if (string.IsNullOrWhiteSpace(archivePath))
        {
            throw new ArchiveSafetyException("An archive entry has an empty path.");
        }

        if (archivePath.IndexOf('\0') >= 0)
        {
            throw new ArchiveSafetyException("An archive entry contains a null character in its path.");
        }

        var normalized = archivePath.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal)
            || normalized.StartsWith("//", StringComparison.Ordinal)
            || Path.IsPathRooted(normalized)
            || (normalized.Length >= 2 && char.IsAsciiLetter(normalized[0]) && normalized[1] == ':'))
        {
            throw new ArchiveSafetyException($"Rooted archive path is not allowed: '{archivePath}'.");
        }

        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            throw new ArchiveSafetyException("An archive entry resolves to an empty path.");
        }

        var normalizedSegments = new List<string>(segments.Length);
        foreach (var segment in segments)
        {
            // Leading ./ components are common in TAR archives. They are harmless
            // once removed; parent traversal remains categorically forbidden.
            if (segment == ".")
            {
                continue;
            }
            if (segment == "..")
            {
                throw new ArchiveSafetyException($"Parent traversal segment is not allowed in archive path '{archivePath}'.");
            }

            if (segment.Contains(':'))
            {
                throw new ArchiveSafetyException($"Alternate data stream syntax is not allowed in archive path '{archivePath}'.");
            }

            if (segment.Any(character => character < 32 || character is '<' or '>' or '"' or '|' or '?' or '*'))
            {
                throw new ArchiveSafetyException($"Invalid Windows filename character is not allowed in archive path '{archivePath}'.");
            }

            if (segment.EndsWith(' ') || segment.EndsWith('.'))
            {
                throw new ArchiveSafetyException($"Windows trailing-dot or trailing-space path is not allowed: '{archivePath}'.");
            }

            var deviceName = segment.Split('.')[0].TrimEnd(' ', '.');
            if (IsReservedDeviceName(deviceName))
            {
                throw new ArchiveSafetyException($"Reserved Windows device name is not allowed in archive path '{archivePath}'.");
            }

            normalizedSegments.Add(segment);
        }

        var root = Path.GetFullPath(rootDirectory);
        // An archive may explicitly contain its root directory as "." or "./".
        // Resolve it to the chosen output root; file entries targeting the root
        // are rejected by the caller's existing-directory collision check.
        if (normalizedSegments.Count == 0)
        {
            return root;
        }

        var candidate = Path.GetFullPath(Path.Combine(root, string.Join(Path.DirectorySeparatorChar.ToString(), normalizedSegments)));
        var relative = Path.GetRelativePath(root, candidate);
        if (relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative))
        {
            throw new ArchiveSafetyException($"Archive entry resolves outside the extraction directory: '{archivePath}'.");
        }

        EnsureNoExistingReparsePoint(root, candidate);
        return candidate;
    }

    internal static void EnsureNoExistingReparsePoint(string root, string candidate)
    {
        // Existing reparse points below the chosen output root are rejected to reduce
        // symlink/junction traversal risk. The output root itself is treated as trusted.
        var relative = Path.GetRelativePath(root, candidate);
        var current = root;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            try
            {
                // Query attributes directly instead of checking File.Exists/Directory.Exists
                // first: those predicates can report false for a dangling symbolic link.
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new ArchiveSafetyException($"Extraction through a reparse point is not allowed: '{current}'.");
                }
            }
            catch (FileNotFoundException)
            {
                // The path does not currently exist, or was concurrently deleted.
            }
            catch (DirectoryNotFoundException)
            {
                // The parent path does not currently exist, or was concurrently deleted.
            }
        }
    }

    private static bool IsReservedDeviceName(string name)
    {
        if (name.Equals("CON", StringComparison.OrdinalIgnoreCase)
            || name.Equals("PRN", StringComparison.OrdinalIgnoreCase)
            || name.Equals("AUX", StringComparison.OrdinalIgnoreCase)
            || name.Equals("NUL", StringComparison.OrdinalIgnoreCase)
            || name.Equals("CLOCK$", StringComparison.OrdinalIgnoreCase)
            || name.Equals("CONIN$", StringComparison.OrdinalIgnoreCase)
            || name.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return name.Length == 4
            && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
            && (name[3] is '1' or '2' or '3' or '4' or '5' or '6' or '7' or '8' or '9'
                or '\u00B9' or '\u00B2' or '\u00B3');
    }
}

