using System.Reflection;

namespace Unitoy.Core;

public static class AppInfo
{
    /// <summary>Product version in Major.Minor.Build form, e.g. "1.1.0".</summary>
    public static string Version
    {
        get
        {
            var v = typeof(AppInfo).Assembly.GetName().Version ?? new Version(1, 1, 0);
            return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }
}
