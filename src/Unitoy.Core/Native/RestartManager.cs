using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Unitoy.Core.Native;

public sealed record LockingProcess(int Pid, string Name, string? ExecutablePath, long StartTimeFileTimeUtc = 0);

/// <summary>
/// Finds the processes that currently hold open handles to files, using the Windows Restart Manager API.
/// </summary>
public static class RestartManager
{
    private const int ERROR_SUCCESS = 0;
    private const int ERROR_MORE_DATA = 234;
    private const int CCH_RM_SESSION_KEY = 32;
    private const int CCH_RM_MAX_APP_NAME = 255;
    private const int CCH_RM_MAX_SVC_NAME = 63;

    [StructLayout(LayoutKind.Sequential)]
    private struct RM_UNIQUE_PROCESS
    {
        public uint dwProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RM_PROCESS_INFO
    {
        public RM_UNIQUE_PROCESS Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_APP_NAME + 1)]
        public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_SVC_NAME + 1)]
        public string strServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        [MarshalAs(UnmanagedType.Bool)]
        public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, StringBuilder strSessionKey);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint pSessionHandle);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(
        uint pSessionHandle,
        uint nFiles,
        string[] rgsFilenames,
        uint nApplications,
        RM_UNIQUE_PROCESS[]? rgApplications,
        uint nServices,
        string[]? rgsServiceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(
        uint dwSessionHandle,
        out uint pnProcInfoNeeded,
        ref uint pnProcInfo,
        [In, Out] RM_PROCESS_INFO[]? rgAffectedApps,
        out uint lpdwRebootReasons);

    /// <summary>Returns the distinct processes holding any of the given files open.</summary>
    public static IReadOnlyList<LockingProcess> FindLockingProcesses(IEnumerable<string> files)
    {
        var result = new Dictionary<int, LockingProcess>();
        var existing = files.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        for (int offset = 0; offset < existing.Count; offset += 256)
        {
            var batch = existing.Skip(offset).Take(256).ToArray();
            foreach (var p in QueryBatch(batch))
            {
                result[p.Pid] = p;
            }
        }

        return result.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static IEnumerable<LockingProcess> QueryBatch(string[] files)
    {
        var key = new StringBuilder(CCH_RM_SESSION_KEY + 1);
        if (RmStartSession(out uint session, 0, key) != ERROR_SUCCESS)
        {
            yield break;
        }

        var found = new List<LockingProcess>();
        try
        {
            if (RmRegisterResources(session, (uint)files.Length, files, 0, null, 0, null) != ERROR_SUCCESS)
            {
                yield break;
            }

            uint needed = 0;
            uint count = 0;
            RM_PROCESS_INFO[]? infos = null;

            for (int attempt = 0; attempt < 5; attempt++)
            {
                int rc = RmGetList(session, out needed, ref count, infos, out _);
                if (rc == ERROR_SUCCESS)
                {
                    if (infos is not null)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            found.Add(ToLockingProcess(infos[i]));
                        }
                    }
                    break;
                }

                if (rc != ERROR_MORE_DATA)
                {
                    break;
                }

                count = needed + 4;
                infos = new RM_PROCESS_INFO[count];
            }
        }
        finally
        {
            RmEndSession(session);
        }

        foreach (var p in found)
        {
            yield return p;
        }
    }

    private static LockingProcess ToLockingProcess(RM_PROCESS_INFO info)
    {
        int pid = (int)info.Process.dwProcessId;
        string name = info.strAppName;
        string? path = null;

        try
        {
            using var proc = Process.GetProcessById(pid);
            if (string.IsNullOrWhiteSpace(name)) name = proc.ProcessName;
            try { path = proc.MainModule?.FileName; } catch { /* access denied for elevated processes */ }
        }
        catch
        {
            // Process already exited
        }

        long startFileTime = ((long)(uint)info.Process.ProcessStartTime.dwHighDateTime << 32) |
                             (uint)info.Process.ProcessStartTime.dwLowDateTime;
        return new LockingProcess(pid, string.IsNullOrWhiteSpace(name) ? $"PID {pid}" : name, path, startFileTime);
    }
}
