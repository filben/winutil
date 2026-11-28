using System.Diagnostics;

namespace EmptyFolderCleaner;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool console = args.Contains("--console", StringComparer.OrdinalIgnoreCase);
        bool noPrompt = args.Contains("--yes", StringComparer.OrdinalIgnoreCase);
        string? path = args.FirstOrDefault(a => a != "--console" && a != "--yes");
        if (path is null)
        {
            Report("Usage: EmptyFolderCleaner.exe <folder> [--yes] [--console]", console, true);
            return 1;
        }

        try
        {
            path = Path.GetFullPath(path);
            var root = new DirectoryInfo(path);
            if (!root.Exists) throw new DirectoryNotFoundException($"Folder not found: {path}");
            if ((root.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The selected folder is a junction or symbolic link.");

            if (!noPrompt && MessageBox.Show($"Remove empty subfolders in:\n{path}\n\nJunctions and symbolic links are skipped.",
                "Remove empty subfolders", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return 0;

            var watch = Stopwatch.StartNew();
            var pending = new Stack<(string Path, bool Visited)>();
            var errors = new List<string>();
            int removed = 0;
            pending.Push((path, false));
            while (pending.Count > 0)
            {
                var (folder, visited) = pending.Pop();
                if (!visited)
                {
                    pending.Push((folder, true));
                    try
                    {
                        foreach (var child in new DirectoryInfo(folder).EnumerateDirectories())
                        {
                            if ((child.Attributes & FileAttributes.ReparsePoint) == 0)
                                pending.Push((child.FullName, false));
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        errors.Add($"{folder}: {ex.Message}");
                    }
                }
                else if (!string.Equals(folder, path, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        // Delete is non-recursive: Windows refuses if any entry remains.
                        Directory.Delete(folder, false);
                        removed++;
                    }
                    catch (IOException)
                    {
                        // Usually a non-empty folder. Check so other I/O failures are reported.
                        try
                        {
                            if (!Directory.EnumerateFileSystemEntries(folder).Any())
                                errors.Add($"Could not remove: {folder}");
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                        {
                            errors.Add($"{folder}: {ex.Message}");
                        }
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        errors.Add($"{folder}: {ex.Message}");
                    }
                }
            }
            watch.Stop();
            string summary = $"Removed {removed} empty folder(s) in {watch.Elapsed.TotalSeconds:F1} seconds.";
            if (errors.Count > 0)
                summary += $"\n\n{errors.Count} issue(s):\n" + string.Join("\n", errors.Take(10)) + (errors.Count > 10 ? "\n..." : "");
            Report(summary, console, errors.Count > 0);
            return errors.Count == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Report(ex.Message, console, true);
            return 1;
        }
    }

    private static void Report(string message, bool console, bool error)
    {
        if (console) Console.WriteLine(message);
        else MessageBox.Show(message, "Remove empty subfolders", MessageBoxButtons.OK,
            error ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }
}
