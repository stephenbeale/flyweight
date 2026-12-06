namespace Flyweight.Core.Media;

/// <summary>
/// Finding source files again after they've moved, most often because the project's folder was renamed or moved
/// (owner, 2026-12-06). Pure path logic: the file-exists check is passed in, so it's testable without a disk.
/// </summary>
public static class MediaRelink
{
    static readonly char[] Separators = ['\\', '/'];

    /// <summary>
    /// Where a missing file probably is now, given the folder the project file is in today: the project folder plus
    /// the LONGEST tail of the old path that exists there. Footage kept inside the project folder (or a subfolder
    /// of it) is found again after the folder is renamed or moved, e.g.
    /// <c>D:\Old name\Footage\a.mp4</c> → <c>D:\New name\Footage\a.mp4</c> for a project now in <c>D:\New name</c>.
    /// Null if nothing matches.
    /// </summary>
    public static string? FindNear(string missingPath, string projectFolder, Func<string, bool> exists)
    {
        var parts = missingPath.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        // Longest tail first (but never the whole path, which is the one that's missing): the most specific match wins.
        for (int take = parts.Length - 1; take >= 1; take--)
        {
            // Joined by hand, not Path.Combine: these are Windows paths, and the core tests also run on Linux CI.
            var candidate = projectFolder.TrimEnd(Separators) + '\\' + string.Join('\\', parts[^take..]);
            if (!SamePath(candidate, missingPath) && exists(candidate)) return candidate;
        }
        return null;
    }

    /// <summary>
    /// The folder change implied by one file being found somewhere else: the old and new paths with their shared
    /// tail (same folder names and file name, case ignored) removed. E.g.
    /// <c>D:\Videos\Washer\Footage\a.mp4</c> → <c>E:\Archive\Washer 2\Footage\a.mp4</c> gives
    /// (<c>D:\Videos\Washer</c>, <c>E:\Archive\Washer 2</c>). If the file was renamed too, it's just the two folders.
    /// </summary>
    public static (string OldFolder, string NewFolder)? FolderChange(string oldPath, string newPath)
    {
        var a = oldPath.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var b = newPath.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        int shared = 0;
        while (shared < a.Length - 1 && shared < b.Length - 1 &&
               string.Equals(a[^(shared + 1)], b[^(shared + 1)], StringComparison.OrdinalIgnoreCase))
            shared++;
        if (shared == 0) shared = 1; // the file itself was renamed: compare the folders it's in
        var oldFolder = Join(a[..^shared], oldPath);
        var newFolder = Join(b[..^shared], newPath);
        return SamePath(oldFolder, newFolder) ? null : (oldFolder, newFolder);
    }

    /// <summary><paramref name="path"/> with <paramref name="change"/>'s old folder swapped for the new one, or null if it isn't under it.</summary>
    public static string? Apply((string OldFolder, string NewFolder) change, string path)
    {
        var old = change.OldFolder.TrimEnd(Separators);
        if (path.Length <= old.Length || !path.StartsWith(old, StringComparison.OrdinalIgnoreCase) || !Separators.Contains(path[old.Length]))
            return null;
        return change.NewFolder.TrimEnd(Separators) + path[old.Length..];
    }

    static string Join(string[] parts, string original)
    {
        var joined = string.Join('\\', parts);
        if (original.StartsWith(@"\\")) return @"\\" + joined;              // network share
        if (parts.Length == 1 && joined.EndsWith(':')) return joined + '\\'; // drive root, "D:" → "D:\"
        return joined;
    }

    static bool SamePath(string a, string b) =>
        string.Equals(a.TrimEnd(Separators).Replace('/', '\\'), b.TrimEnd(Separators).Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);
}
