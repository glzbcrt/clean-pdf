using System.Runtime.InteropServices;
using Microsoft.Win32;
using CleanPdf.Shared;

namespace CleanPdf.App;

internal static class ExplorerIntegration
{
    private const string MenuKey = @"Software\Classes\SystemFileAssociations\.pdf\shell\CleanPdf";

    public static bool IsInstalled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(MenuKey);
            return key is not null && string.Equals(key.GetValue("ExplorerCommandHandler") as string, CommandClass, StringComparison.OrdinalIgnoreCase)
                && string.Equals(key.GetValue("Icon") as string, IconResource, StringComparison.OrdinalIgnoreCase)
                && key.GetValue("MultiSelectModel") as string == "Player";
        }
    }

    private static string CommandClass => $"{{{SelectionRequestFile.CommandClassId}}}";
    private static string IconResource => $"\"{ExecutablePath}\",0";

    private static string ExecutablePath
    {
        get
        {
            var path = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot find the app executable.");
            if (string.Equals(Path.GetFileNameWithoutExtension(path), "dotnet", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Open CleanPdf.exe directly before adding the Explorer menu.");
            return path;
        }
    }

    public static void Install()
    {
        using var key = Registry.CurrentUser.CreateSubKey(MenuKey);
        key.SetValue(null, "Clean PDF annotations");
        key.SetValue("Icon", IconResource);
        key.SetValue("MultiSelectModel", "Player");
        key.SetValue("ExplorerCommandHandler", CommandClass);
        // The packaged COM command receives the complete IShellItemArray. A
        // legacy %1 command expands just one path and cannot represent the batch.
        key.DeleteSubKeyTree("command", throwOnMissingSubKey: false);
        NotifyExplorer();
    }

    public static void Uninstall()
    {
        Registry.CurrentUser.DeleteSubKeyTree(MenuKey, throwOnMissingSubKey: false);
        NotifyExplorer();
    }

    internal static void NotifyExplorer() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
