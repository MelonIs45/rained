using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
namespace Rained;

/// <summary>
/// Handles the association of .rwlz files with Rained in the Windows registry.
/// Everything is written to the classes of the current user, so no elevation is needed.
/// </summary>
[SupportedOSPlatform("windows")]
static partial class FileAssociation
{
    private const string Extension = ".rwlz";
    private const string ProgId = "Rained.rwlz";

    /// <summary>
    /// The key, relative to HKEY_CURRENT_USER, where the file classes are.
    /// </summary>
    internal static string ClassesPath = @"Software\Classes";

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(int wEventId, uint uFlags, nint dwItem1, nint dwItem2);

    private static string GetExecutablePath()
        => Environment.ProcessPath ?? throw new Exception("Could not get the path of the executable");

    private static string GetOpenCommand() => $"\"{GetExecutablePath()}\" \"%1\"";

    /// <summary>
    /// Check if .rwlz files are associated with this executable.
    /// </summary>
    public static bool IsRegistered()
    {
        try
        {
            using var extKey = Registry.CurrentUser.OpenSubKey($@"{ClassesPath}\{Extension}");
            using var cmdKey = Registry.CurrentUser.OpenSubKey($@"{ClassesPath}\{ProgId}\shell\open\command");
            return extKey?.GetValue(null) as string == ProgId &&
                string.Equals(cmdKey?.GetValue(null) as string, GetOpenCommand(), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e)
        {
            Log.Warning("Could not read the file association: {Message}", e.Message);
            return false;
        }
    }

    public static void Register()
    {
        using (var progKey = Registry.CurrentUser.CreateSubKey($@"{ClassesPath}\{ProgId}"))
        {
            progKey.SetValue(null, "Rain World Level");

            using var iconKey = progKey.CreateSubKey("DefaultIcon");
            iconKey.SetValue(null, $"\"{GetExecutablePath()}\",0");

            using var cmdKey = progKey.CreateSubKey(@"shell\open\command");
            cmdKey.SetValue(null, GetOpenCommand());
        }

        using (var extKey = Registry.CurrentUser.CreateSubKey($@"{ClassesPath}\{Extension}"))
        {
            extKey.SetValue(null, ProgId);

            using var openWithKey = extKey.CreateSubKey("OpenWithProgids");
            openWithKey.SetValue(ProgId, "");
        }

        NotifyShell();
    }

    public static void Unregister()
    {
        // leave the parts of the extension's key that belong to other programs alone
        using (var extKey = Registry.CurrentUser.OpenSubKey($@"{ClassesPath}\{Extension}", writable: true))
        {
            if (extKey is not null)
            {
                if (extKey.GetValue(null) as string == ProgId)
                    extKey.DeleteValue("", false);

                using var openWithKey = extKey.OpenSubKey("OpenWithProgids", writable: true);
                openWithKey?.DeleteValue(ProgId, false);
            }
        }

        Registry.CurrentUser.DeleteSubKeyTree($@"{ClassesPath}\{ProgId}", false);
        NotifyShell();
    }

    private static void NotifyShell()
    {
        const int SHCNE_ASSOCCHANGED = 0x08000000;
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, 0, 0);
    }
}
