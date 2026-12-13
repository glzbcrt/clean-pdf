using System.Diagnostics;
using System.Runtime.InteropServices;
using CleanPdf.Shared;

namespace CleanPdf.ShellExtension;

[ComVisible(true)]
[Guid(ClassId)]
[ClassInterface(ClassInterfaceType.None)]
[ComDefaultInterface(typeof(IExplorerCommand))]
public sealed class CleanPdfExplorerCommand : IExplorerCommand
{
    public const string ClassId = SelectionRequestFile.CommandClassId;
    private const int InvalidArgument = unchecked((int)0x80070057);
    private const uint FileSystemPath = 0x80058000; // SIGDN_FILESYSPATH
    private readonly string appPath;
    private readonly Action<ProcessStartInfo> launch;

    // .NET's native COM host requires a public parameterless constructor.
    public CleanPdfExplorerCommand() : this(
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(CleanPdfExplorerCommand).Assembly.Location)!, "..", "CleanPdf.exe")),
        startInfo => Process.Start(startInfo)?.Dispose()) { }

    internal CleanPdfExplorerCommand(string appPath, Action<ProcessStartInfo> launch)
    {
        this.appPath = appPath;
        this.launch = launch;
    }

    public int GetTitle(IShellItemArray? selection, out string title)
    {
        title = "Clean PDF annotations";
        return 0;
    }

    public int GetIcon(IShellItemArray? selection, out string icon)
    {
        icon = $"{appPath},0";
        return 0;
    }

    public int GetToolTip(IShellItemArray? selection, out string toolTip)
    {
        toolTip = "Clean the selected PDFs in one window. Keep originals, links, and form fields.";
        return 0;
    }

    public int GetCanonicalName(out Guid commandName)
    {
        commandName = new Guid(ClassId);
        return 0;
    }

    public int GetState(IShellItemArray? selection, bool okToBeSlow, out uint state)
    {
        // No disk reads, parsing, network access, or child processes in menu queries.
        state = TryGetPdfPaths(selection, out _) ? 0u : 2u; // ECS_ENABLED / ECS_HIDDEN
        return 0;
    }

    public int Invoke(IShellItemArray? selection, nint bindContext)
    {
        string? requestPath = null;
        try
        {
            if (!TryGetPdfPaths(selection, out var paths))
                return InvalidArgument;
            var startInfo = new ProcessStartInfo(appPath) { UseShellExecute = false };
            startInfo.ArgumentList.Add("--clean");
            // Account conservatively for quoting/escaping and the executable name.
            var length = 2L * appPath.Length + 256 + paths.Sum(path => 2L * path.Length + 3);
            if (length < 24_000)
            {
                foreach (var path in paths)
                    startInfo.ArgumentList.Add(path);
            }
            else
            {
                requestPath = SelectionRequestFile.Create(paths);
                startInfo.ArgumentList.Add("--selection-file");
                startInfo.ArgumentList.Add(requestPath);
            }
            launch(startInfo);
            requestPath = null; // The worker owns cleanup after successful launch.
            return 0;
        }
        catch (Exception exception)
        {
            // Exceptions must never cross the COM boundary into Windows Explorer.
            return Marshal.GetHRForException(exception);
        }
        finally
        {
            if (requestPath is not null)
                SelectionRequestFile.DeleteIfOwned(requestPath);
        }
    }

    public int GetFlags(out uint flags)
    {
        flags = 0; // ECF_DEFAULT: a single command, no submenu.
        return 0;
    }

    public int EnumSubCommands(out nint commands)
    {
        commands = 0;
        return unchecked((int)0x80004001); // E_NOTIMPL
    }

    private static bool TryGetPdfPaths(IShellItemArray? selection, out string[] paths)
    {
        paths = [];
        try
        {
            if (selection is null || selection.GetCount(out var count) < 0 || count == 0)
                return false;
            var selectedPaths = new List<string>();
            for (uint index = 0; index < count; index++)
            {
                IShellItem? item = null;
                nint name = 0;
                try
                {
                    if (selection.GetItemAt(index, out item) < 0 || item is null ||
                        item.GetDisplayName(FileSystemPath, out name) < 0 || name == 0)
                        return false;
                    var path = Marshal.PtrToStringUni(name) ?? "";
                    if (!Path.IsPathFullyQualified(path) ||
                        !string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
                        return false;
                    selectedPaths.Add(path);
                }
                finally
                {
                    if (name != 0) Marshal.FreeCoTaskMem(name);
                    if (item is not null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);
                }
            }
            paths = selectedPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
