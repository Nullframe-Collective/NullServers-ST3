namespace NullServers.Content;

internal static class ContentFolders
{
    internal const string RelativeRoot = "NullFrame/Content";

    internal static string Root(string userData) => Path.GetFullPath(Path.Combine(userData, RelativeRoot));

    internal static string PathFor(string userData, string name) => Path.Combine(Root(userData), name);

    internal static void MoveLegacy(string userData, string relative, Action<string> report)
    {
        string source = Path.GetFullPath(Path.Combine(userData, relative));
        if (!Directory.Exists(source))
        {
            return;
        }

        string name = Path.GetFileName(source);
        string target = PathFor(userData, name);
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string backup = Path.GetFullPath(Path.Combine(userData, "NullFrame", "Replaced", "ContentMigration", name));
        try
        {
            CheckPath(userData, source);
            CheckPath(userData, target);
            Directory.CreateDirectory(Root(userData));
            if (!Directory.Exists(target))
            {
                Directory.Move(source, target);
                return;
            }

            foreach (string entry in Directory.GetFileSystemEntries(source))
            {
                string leaf = Path.GetFileName(entry);
                string destination = Path.Combine(target, leaf);
                if (Exists(destination))
                {
                    CheckPath(userData, backup);
                    Directory.CreateDirectory(backup);
                    destination = Path.Combine(backup, leaf);
                    for (int copy = 2; Exists(destination); copy++)
                    {
                        destination = Path.Combine(backup, copy + "-" + leaf);
                    }
                }

                if (Directory.Exists(entry))
                {
                    Directory.Move(entry, destination);
                }
                else
                {
                    File.Move(entry, destination);
                }

                if (Path.GetDirectoryName(destination) == backup)
                {
                    report("Kept the existing "
                        + name
                        + " entry "
                        + leaf
                        + " in Content. Saved the legacy copy in "
                        + backup
                        + ".");
                }
            }

            Directory.Delete(source);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            report("Could not finish moving " + relative + " to " + RelativeRoot + ": " + exception.Message);
        }
    }

    private static bool Exists(string path) => Directory.Exists(path) || File.Exists(path);

    private static void CheckPath(string userData, string path)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(userData));
        string prefix = root + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("Content path is outside UserData.");
        }

        for (string current = path; !string.Equals(
            current,
            root,
            StringComparison.OrdinalIgnoreCase); current = Path.GetDirectoryName(current))
        {
            if (Exists(current) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Content folder is a link: " + current);
            }
        }
    }
}
