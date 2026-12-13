using CleanPdf.Core;

namespace CleanPdf.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var quiet = args.Contains("--quiet", StringComparer.Ordinal);
        try
        {
            var command = CommandLine.Parse(args);
            quiet = command.Quiet;
            if (command.Action is AppAction.Install or AppAction.InstallClassic or AppAction.Uninstall)
            {
                string message;
                if (command.Action == AppAction.InstallClassic)
                {
                    ModernExplorerIntegration.RunAsync("Install").GetAwaiter().GetResult();
                    ExplorerIntegration.Install();
                    message = "Explorer menus added. Select one or more PDFs and choose Clean PDF annotations.";
                }
                else
                {
                    var result = ModernExplorerIntegration.RunAsync(command.Action == AppAction.Install ? "Install" : "Uninstall")
                        .GetAwaiter().GetResult();
                    message = result.Message;
                    if (command.Action == AppAction.Uninstall)
                        ExplorerIntegration.Uninstall();
                }
                if (!quiet)
                    MessageBox.Show(message, "Clean PDF", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            if (quiet)
                return CleanQuietly(command);

            Application.Run(new MainForm(command.Paths, command.RemoveAll));
            return 0;
        }
        catch (Exception exception)
        {
            if (quiet)
                Console.Error.WriteLine(exception.Message);
            else
                MessageBox.Show(exception.Message, "Clean PDF", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static int CleanQuietly(CommandLine command)
    {
        var failures = 0;
        foreach (var path in command.Paths)
        {
            try
            {
                var result = new PdfCleaner().Clean(path, command.RemoveAll);
                Console.WriteLine(result.OutputPath is { } outputPath
                    ? $"{result.RemovedCount} annotation(s) removed: {outputPath}"
                    : $"{result.InputPath}: No removable annotations. No copy created.");
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"{path}: {exception.Message}");
                failures++;
            }
        }
        return failures == 0 ? 0 : 1;
    }
}

