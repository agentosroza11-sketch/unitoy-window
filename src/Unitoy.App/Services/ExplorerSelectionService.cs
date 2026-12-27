namespace Unitoy.App.Services;

/// <summary>Reads the current selection of an open File Explorer window through the Shell.Application COM object.</summary>
public static class ExplorerSelectionService
{
    public static IReadOnlyList<string> GetSelectedPaths(nint explorerHwnd)
    {
        var result = new List<string>();
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return result;

            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic windows = shell.Windows();
            int windowCount = windows.Count;

            for (int i = 0; i < windowCount; i++)
            {
                try
                {
                    dynamic window = windows.Item(i);
                    if (window is null || (long)window.HWND != (long)explorerHwnd) continue;

                    dynamic items = window.Document.SelectedItems();
                    int itemCount = items.Count;
                    var local = new List<string>();
                    for (int j = 0; j < itemCount; j++)
                    {
                        string? path = items.Item(j).Path;
                        if (!string.IsNullOrWhiteSpace(path) && (File.Exists(path) || Directory.Exists(path)))
                        {
                            local.Add(path);
                        }
                    }

                    if (local.Count > 0)
                    {
                        result.AddRange(local);
                        break; // first window/tab that has a selection
                    }
                }
                catch
                {
                    // Skip windows that are not file-system views
                }
            }
        }
        catch
        {
            // COM unavailable
        }

        return result;
    }
}
