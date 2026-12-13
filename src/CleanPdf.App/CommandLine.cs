using CleanPdf.Shared;

namespace CleanPdf.App;

internal enum AppAction { Open, Clean, Install, InstallClassic, Uninstall }

internal sealed record CommandLine(AppAction Action, string[] Paths, bool RemoveAll, bool Quiet)
{
    public static CommandLine Parse(string[] args)
    {
        var action = AppAction.Open;
        var paths = new List<string>();
        var removeAll = false;
        var quiet = false;
        var pathsOnly = false;
        string? selectionFile = null;
        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];
            if (pathsOnly)
            {
                paths.Add(arg);
                continue;
            }
            switch (arg)
            {
                case "--": pathsOnly = true; break;
                case "--all": removeAll = true; break;
                case "--quiet": quiet = true; break;
                case "--clean": SetAction(AppAction.Clean); break;
                case "--install": SetAction(AppAction.Install); break;
                case "--install-classic": SetAction(AppAction.InstallClassic); break;
                case "--uninstall": SetAction(AppAction.Uninstall); break;
                case "--selection-file":
                    if (selectionFile is not null || index + 1 == args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                        throw new ArgumentException("Provide one Explorer selection file after --selection-file.");
                    selectionFile = args[++index];
                    break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                        throw new ArgumentException($"Unknown option: {arg}");
                    paths.Add(arg);
                    break;
            }
        }
        if (selectionFile is not null)
        {
            if (action is not (AppAction.Open or AppAction.Clean) || paths.Count != 0)
                throw new ArgumentException("An Explorer selection file cannot be combined with setup commands or PDF path arguments.");
            paths.AddRange(SelectionRequestFile.ReadAndDelete(selectionFile));
            action = AppAction.Clean;
        }
        if (action is AppAction.Install or AppAction.InstallClassic or AppAction.Uninstall)
        {
            if (paths.Count != 0 || removeAll)
                throw new ArgumentException("Menu setup cannot be combined with PDF paths or --all.");
        }
        else if ((action == AppAction.Clean || quiet) && paths.Count == 0)
            throw new ArgumentException("Provide a PDF path, for example: CleanPdf.exe --clean \"C:\\Documents\\report.pdf\"");
        return new CommandLine(action, paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), removeAll, quiet);

        void SetAction(AppAction next)
        {
            if (action != AppAction.Open)
                throw new ArgumentException("Choose one command: --clean, --install, --install-classic, or --uninstall.");
            action = next;
        }
    }
}
