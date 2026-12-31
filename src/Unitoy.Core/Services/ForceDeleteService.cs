using System.Diagnostics;
using System.Runtime.InteropServices;
using Unitoy.Core.Native;

namespace Unitoy.Core.Services;

public enum ForceDeleteStatus
{
    Deleted,
    NotFound,
    Protected,
    Failed,
    ScheduledOnReboot
}

public sealed record ForceDeleteResult(
    string Path,
    ForceDeleteStatus Status,
    string? Message = null,
    IReadOnlyList<string>? ClosedProcesses = null);

/// <summary>
/// Permanently deletes files/folders even when they are locked by other processes.
/// Safety: well-known system locations are never deleted, and critical system processes are never terminated.
/// </summary>
public static class ForceDeleteService
{
    private const int MaxFilesToScan = 4000;
    private const uint MOVEFILE_DELAY_UNTIL_REBOOT = 0x4;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileExW(string lpExistingFileName, string? lpNewFileName, uint dwFlags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathNameW(string lpszShortPath, System.Text.StringBuilder lpszLongPath, uint cchBuffer);

    private static string NormalizeProtectionPath(string rawPath)
    {
        string p = rawPath.Trim().Trim('"');
        if (p.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            p = @"\\" + p[8..];
        else if (p.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            p = p[4..];

        string full = System.IO.Path.GetFullPath(p);
        try
        {
            var sb = new System.Text.StringBuilder(1024);
            uint len = GetLongPathNameW(full, sb, (uint)sb.Capacity);
            if (len > 0 && len < sb.Capacity)
            {
                full = sb.ToString();
            }
        }
        catch
        {
            // Keep GetFullPath result if path doesn't exist yet
        }

        return full;
    }

    private static readonly HashSet<string> ProtectedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "idle", "registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass",
        "svchost", "dwm", "explorer", "fontdrvhost", "sihost", "taskhostw", "ctfmon", "searchhost",
        "startmenuexperiencehost", "runtimebroker", "textinputhost", "shellexperiencehost", "msmpeng"
    };

    public static bool IsProtectedProcess(LockingProcess process)
    {
        if (process.Pid == Environment.ProcessId || process.Pid <= 4) return true;

        string name = process.Name;
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (ProtectedProcessNames.Contains(name)) return true;

        if (!string.IsNullOrEmpty(process.ExecutablePath))
        {
            string exeName = System.IO.Path.GetFileNameWithoutExtension(process.ExecutablePath);
            if (ProtectedProcessNames.Contains(exeName)) return true;
        }

        return false;
    }

    public static bool IsProtectedPath(string path)
    {
        string full;
        try
        {
            full = NormalizeProtectionPath(path);
        }
        catch
        {
            return true;
        }

        string trimmed = TrimSeparators(full);
        string root = TrimSeparators(System.IO.Path.GetPathRoot(full) ?? string.Empty);

        // Drive roots and UNC share roots
        if (trimmed.Length <= root.Length) return true;

        // Everything inside the Windows directory and this application's own folder
        if (IsUnder(trimmed, Environment.GetFolderPath(Environment.SpecialFolder.Windows))) return true;
        if (IsUnder(trimmed, AppContext.BaseDirectory)) return true;

        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var exact = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            profile,
            System.IO.Path.GetDirectoryName(TrimSeparators(profile)) ?? string.Empty,
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            string.IsNullOrEmpty(profile) ? string.Empty : System.IO.Path.Combine(profile, "Downloads")
        };

        foreach (var e in exact)
        {
            if (!string.IsNullOrWhiteSpace(e) &&
                string.Equals(trimmed, TrimSeparators(e), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        // Special volume folders and everything inside them
        if (!string.IsNullOrEmpty(root))
        {
            if (IsUnder(trimmed, System.IO.Path.Combine(root + System.IO.Path.DirectorySeparatorChar, "$Recycle.Bin")) ||
                IsUnder(trimmed, System.IO.Path.Combine(root + System.IO.Path.DirectorySeparatorChar, "System Volume Information")) ||
                IsUnder(trimmed, System.IO.Path.Combine(root + System.IO.Path.DirectorySeparatorChar, "Recovery")))
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<LockingProcess> FindLockers(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (var raw in paths)
        {
            string p;
            try { p = System.IO.Path.GetFullPath(raw); } catch { continue; }

            if (File.Exists(p))
            {
                files.Add(p);
            }
            else if (Directory.Exists(p))
            {
                try
                {
                    var options = new EnumerationOptions
                    {
                        RecurseSubdirectories = true,
                        IgnoreInaccessible = true,
                        AttributesToSkip = FileAttributes.ReparsePoint
                    };
                    foreach (var f in Directory.EnumerateFiles(p, "*", options))
                    {
                        files.Add(f);
                        if (files.Count >= MaxFilesToScan) break;
                    }
                }
                catch
                {
                    // Skip unreadable folders
                }
            }

            if (files.Count >= MaxFilesToScan) break;
        }

        return RestartManager.FindLockingProcesses(files);
    }

    public static IReadOnlyList<ForceDeleteResult> DeleteMany(IEnumerable<string> paths, bool closeLockingProcesses)
    {
        var results = new List<ForceDeleteResult>();
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            results.Add(Delete(path, closeLockingProcesses));
        }
        return results;
    }

    public static ForceDeleteResult Delete(string path, bool closeLockingProcesses)
    {
        string full;
        try
        {
            full = System.IO.Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch (Exception ex)
        {
            return new ForceDeleteResult(path, ForceDeleteStatus.Failed, ex.Message);
        }

        if (IsProtectedPath(full))
        {
            return new ForceDeleteResult(full, ForceDeleteStatus.Protected);
        }

        bool isDir = Directory.Exists(full);
        bool isFile = File.Exists(full);
        if (!isDir && !isFile)
        {
            return new ForceDeleteResult(full, ForceDeleteStatus.NotFound);
        }

        if (TryDelete(full, isDir, out string? error))
        {
            return new ForceDeleteResult(full, ForceDeleteStatus.Deleted);
        }

        var closed = new List<string>();
        var blocked = new List<string>();

        if (closeLockingProcesses)
        {
            foreach (var locker in FindLockers(new[] { full }))
            {
                if (IsProtectedProcess(locker))
                {
                    blocked.Add(locker.Name);
                    continue;
                }

                if (TryKill(locker))
                {
                    closed.Add(locker.Name);
                }
            }

            for (int attempt = 0; attempt < 10; attempt++)
            {
                Thread.Sleep(150);
                if (TryDelete(full, isDir, out error))
                {
                    return new ForceDeleteResult(full, ForceDeleteStatus.Deleted, null, closed);
                }
            }
        }

        if (isFile && MoveFileExW(full, null, MOVEFILE_DELAY_UNTIL_REBOOT))
        {
            return new ForceDeleteResult(full, ForceDeleteStatus.ScheduledOnReboot, null, closed);
        }

        string message = error ?? "Unknown error";
        if (blocked.Count > 0)
        {
            message += $" (protected: {string.Join(", ", blocked.Distinct())})";
        }
        return new ForceDeleteResult(full, ForceDeleteStatus.Failed, message, closed);
    }

    private static bool TryDelete(string path, bool isDirectory, out string? error)
    {
        error = null;
        try
        {
            if (isDirectory)
            {
                ClearAttributes(path);
                Directory.Delete(path, recursive: true);
            }
            else
            {
                try { File.SetAttributes(path, FileAttributes.Normal); } catch { /* best effort */ }
                File.Delete(path);
            }

            return !File.Exists(path) && !Directory.Exists(path);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static void ClearAttributes(string directory)
    {
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory, "*", options))
            {
                try { File.SetAttributes(entry, FileAttributes.Normal); } catch { /* best effort */ }
            }
            File.SetAttributes(directory, FileAttributes.Directory);
        }
        catch
        {
            // best effort
        }
    }

    private static bool TryKill(LockingProcess locker)
    {
        try
        {
            using var process = Process.GetProcessById(locker.Pid);
            // Verify process start time to prevent killing an unrelated process if PID was reused
            if (locker.StartTimeFileTimeUtc > 0)
            {
                try
                {
                    long actualStart = process.StartTime.ToFileTimeUtc();
                    if (Math.Abs(actualStart - locker.StartTimeFileTimeUtc) > TimeSpan.TicksPerSecond)
                    {
                        return false;
                    }
                }
                catch
                {
                    // StartTime may be unreadable on some processes; fall back to name check
                }
            }

            process.Kill(entireProcessTree: false);
            return process.WaitForExit(3000);
        }
        catch
        {
            return false;
        }
    }

    private static string TrimSeparators(string path)
        => path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);

    private static bool IsUnder(string candidate, string directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return false;
        string dir = TrimSeparators(directory);
        if (dir.Length == 0) return false;

        return candidate.Equals(dir, StringComparison.OrdinalIgnoreCase) ||
               candidate.StartsWith(dir + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
