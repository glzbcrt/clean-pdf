using System.Diagnostics;
using System.Text.Json;

namespace CleanPdf.App;

internal static class ModernExplorerIntegration
{
    public static bool IsAvailable => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
        && Environment.Is64BitProcess && File.Exists(ScriptPath);

    private static string ScriptPath => Path.Combine(AppContext.BaseDirectory, "ModernMenu", "Manage-ModernMenu.ps1");

    public static async Task<ModernMenuStatus> RunAsync(string action)
    {
        if (!IsAvailable)
        {
            if (action is "Status" or "Uninstall")
                return new ModernMenuStatus(false, "Explorer menus removed.");
            throw new InvalidOperationException("Use the complete published app on Windows 11 x64 to set up the modern Explorer menu.");
        }
        // Windows PowerShell 5.1 supports the OS Appx module. Pass separate arguments;
        // no script fragments, user file paths, or interpolated command strings.
        var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
        var startInfo = new ProcessStartInfo(powershell)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        // This applies only to the bundled helper process, as in Microsoft's
        // sparse-package installer guidance. No persistent policy is changed.
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", ScriptPath, "-Action", action })
            startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Windows menu setup could not be started.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await outputTask;
        var error = await errorTask;
        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? "Windows rejected the menu registration." : error.Trim());
        var result = JsonSerializer.Deserialize<ModernMenuStatus>(output.Trim())
            ?? throw new InvalidOperationException("Windows menu setup returned an unexpected result.");
        if (action != "Status")
            ExplorerIntegration.NotifyExplorer();
        return result;
    }
}

internal sealed record ModernMenuStatus(bool Installed, string Message);
