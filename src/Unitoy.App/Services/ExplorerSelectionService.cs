using System.Runtime.InteropServices;

namespace Unitoy.App.Services;

/// <summary>
/// Reads the current selection of the active tab in an open File Explorer window
/// through the Shell.Application COM object + IShellBrowser tab HWND matching.
/// </summary>
public static class ExplorerSelectionService
{
    private static readonly Guid SID_STopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IID_IShellBrowser = new("000214E2-0000-0000-C000-000000000046");

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowExW(nint hwndParent, nint hwndChildAfter, string? lpszClass, string? lpszWindow);

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid guidService, ref Guid riid, out nint ppvObject);
    }

    [ComImport]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig]
        int GetWindow(out nint phwnd);
    }

    public static IReadOnlyList<string> GetSelectedPaths(nint explorerHwnd)
    {
        var result = new List<string>();
        if (explorerHwnd == 0) return result;

        // On Windows 11 tabbed Explorer, all tabs share the same top-level CabinetWClass HWND.
        // The active tab is the first child ShellTabWindowClass (or legacy TabWindowClass).
        nint activeTabHwnd = FindWindowExW(explorerHwnd, 0, "ShellTabWindowClass", null);
        if (activeTabHwnd == 0)
        {
            activeTabHwnd = FindWindowExW(explorerHwnd, 0, "TabWindowClass", null);
        }

        object? shellObj = null;
        object? windowsObj = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return result;

            shellObj = Activator.CreateInstance(shellType);
            if (shellObj is null) return result;

            dynamic shell = shellObj;
            windowsObj = shell.Windows();
            if (windowsObj is null) return result;

            dynamic windows = windowsObj;
            int windowCount = windows.Count;

            for (int i = 0; i < windowCount; i++)
            {
                object? windowObj = null;
                object? docObj = null;
                object? itemsObj = null;
                try
                {
                    windowObj = windows.Item(i);
                    if (windowObj is null) continue;

                    dynamic window = windowObj;
                    if ((long)window.HWND != (long)explorerHwnd) continue;

                    // When tabbed Explorer is present, verify this ShellWindow belongs to the active tab
                    if (activeTabHwnd != 0)
                    {
                        nint tabHwnd = TryGetShellBrowserHwnd(windowObj);
                        if (tabHwnd != 0 && tabHwnd != activeTabHwnd) continue;
                    }

                    docObj = window.Document;
                    if (docObj is null) continue;

                    dynamic doc = docObj;
                    itemsObj = doc.SelectedItems();
                    if (itemsObj is null) continue;

                    dynamic items = itemsObj;
                    int itemCount = items.Count;
                    var local = new List<string>(itemCount);
                    for (int j = 0; j < itemCount; j++)
                    {
                        object? itemObj = null;
                        try
                        {
                            itemObj = items.Item(j);
                            if (itemObj is null) continue;
                            dynamic item = itemObj;
                            string? path = item.Path;
                            if (!string.IsNullOrWhiteSpace(path) && (File.Exists(path) || Directory.Exists(path)))
                            {
                                local.Add(path);
                            }
                        }
                        finally
                        {
                            ReleaseCom(itemObj);
                        }
                    }

                    // If we matched the exact active tab, stop immediately even if selection is empty
                    // so we NEVER fall through and delete files from an inactive background tab!
                    result.AddRange(local);
                    if (activeTabHwnd != 0 || local.Count > 0)
                    {
                        break;
                    }
                }
                catch
                {
                    // Skip windows that are not file-system views
                }
                finally
                {
                    ReleaseCom(itemsObj);
                    ReleaseCom(docObj);
                    ReleaseCom(windowObj);
                }
            }
        }
        catch
        {
            // COM unavailable
        }
        finally
        {
            ReleaseCom(windowsObj);
            ReleaseCom(shellObj);
        }

        return result;
    }

    private static nint TryGetShellBrowserHwnd(object shellWindow)
    {
        nint browserPtr = 0;
        try
        {
            if (shellWindow is not IServiceProvider sp) return 0;
            Guid sid = SID_STopLevelBrowser;
            Guid iid = IID_IShellBrowser;
            if (sp.QueryService(ref sid, ref iid, out browserPtr) != 0 || browserPtr == 0)
                return 0;

            var browser = (IShellBrowser)Marshal.GetObjectForIUnknown(browserPtr);
            try
            {
                return browser.GetWindow(out nint hwnd) == 0 ? hwnd : 0;
            }
            finally
            {
                ReleaseCom(browser);
            }
        }
        catch
        {
            return 0;
        }
        finally
        {
            if (browserPtr != 0) Marshal.Release(browserPtr);
        }
    }

    private static void ReleaseCom(object? obj)
    {
        if (obj is not null && Marshal.IsComObject(obj))
        {
            try { Marshal.FinalReleaseComObject(obj); } catch { }
        }
    }
}
