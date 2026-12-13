using System.Diagnostics;
using CleanPdf.Core;

namespace CleanPdf.App;

internal sealed class MainForm : Form
{
    private readonly Button chooseButton = new() { Text = "Choose PDFs...", AutoSize = true };
    private readonly Button installButton = new() { Text = "Add modern Explorer menu", AutoSize = true };
    private readonly Button classicButton = new() { Text = "Add classic menu", AutoSize = true };
    private readonly Button uninstallButton = new() { Text = "Remove Explorer menus", AutoSize = true };
    private readonly Button openButton = new() { Text = "Show saved file", AutoSize = true, Enabled = false };
    private readonly CheckBox removeAll = new() { Text = "Also remove hyperlinks and form fields", AutoSize = true };
    private readonly Label status = new() { Text = "Ready. Choose PDFs or drop them here.", AutoSize = true, Dock = DockStyle.Fill };
    private readonly Label menuStatus = new() { AutoSize = true, ForeColor = Color.DimGray };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Fill, Height = 7, Style = ProgressBarStyle.Marquee, Visible = false };
    private readonly ListView results = new()
    {
        View = View.Details, FullRowSelect = true, MultiSelect = false, Dock = DockStyle.Fill,
        HideSelection = false, BorderStyle = BorderStyle.FixedSingle, ShowItemToolTips = true
    };
    private readonly CancellationTokenSource closing = new();
    private bool busy;
    private bool closeRequested;

    public MainForm(string[] initialPaths, bool removeEveryAnnotation)
    {
        Text = "Clean PDF";
        using (var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("CleanPdf.AppIcon.ico")!)
        using (var appIcon = new Icon(iconStream))
            Icon = (Icon)appIcon.Clone();
        Font = new Font("Segoe UI", 10F);
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(790, 570);
        MinimumSize = new Size(700, 530);
        AutoScaleMode = AutoScaleMode.Dpi;
        AllowDrop = true;
        removeAll.Checked = removeEveryAnnotation;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(28), ColumnCount = 1, RowCount = 10
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 10; i++)
            layout.RowStyles.Add(i == 6 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Text = "A fresh copy. Without the markup.", Font = new Font("Segoe UI Semibold", 21F),
            AutoSize = true, Margin = new Padding(0, 0, 0, 8)
        });
        layout.Controls.Add(new Label
        {
            Text = "Remove highlights, notes, drawings, and other review annotations.\nSave a .cleaned.pdf copy only when annotations are removed.",
            AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 0, 0, 16)
        });
        layout.Controls.Add(removeAll);
        layout.Controls.Add(new Label
        {
            Text = "Links and form fields are kept unless selected above. Flattened marks cannot be removed.\nSigned or password-protected PDFs are skipped.",
            AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 5, 0, 12)
        });
        layout.Controls.Add(ButtonRow(chooseButton, openButton));
        status.Margin = new Padding(0, 10, 0, 8);
        layout.Controls.Add(status);
        results.Columns.Add("PDF", 230);
        results.Columns.Add("Result", 470);
        results.SelectedIndexChanged += (_, _) => UpdateOpenButton();
        results.DoubleClick += (_, _) => OpenSelectedOutput();
        layout.Controls.Add(results);
        progress.Margin = new Padding(0, 8, 0, 8);
        layout.Controls.Add(progress);
        layout.Controls.Add(ButtonRow(installButton, classicButton, uninstallButton));
        layout.Controls.Add(menuStatus);
        Controls.Add(layout);

        chooseButton.Click += async (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf", Multiselect = true, Title = "Choose PDFs to clean" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                await CleanFilesAsync(dialog.FileNames);
        };
        installButton.Click += async (_, _) => await ChangeMenuAsync(install: true);
        classicButton.Click += async (_, _) => await ChangeMenuAsync(install: true, classic: true);
        uninstallButton.Click += async (_, _) => await ChangeMenuAsync(install: false);
        openButton.Click += (_, _) => OpenSelectedOutput();
        DragEnter += (_, e) => e.Effect = !busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths)
                await CleanFilesAsync(paths);
        };
        FormClosing += (_, e) =>
        {
            if (!busy)
                return;
            e.Cancel = true;
            closeRequested = true;
            closing.Cancel();
            status.Text = "Finishing the current step before closing...";
        };
        FormClosed += (_, _) => closing.Dispose();
        Shown += async (_, _) =>
        {
            if (initialPaths.Length != 0)
                await CleanFilesAsync(initialPaths);
            if (!IsDisposed)
                await RefreshMenuStatusAsync();
        };
    }

    private static FlowLayoutPanel ButtonRow(params Control[] buttons)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = true };
        foreach (var button in buttons)
        {
            button.Margin = new Padding(0, 4, 12, 4);
            button.Padding = new Padding(10, 5, 10, 5);
            row.Controls.Add(button);
        }
        return row;
    }

    private async Task CleanFilesAsync(string[] paths)
    {
        if (busy)
            return;
        busy = true;
        chooseButton.Enabled = installButton.Enabled = classicButton.Enabled = uninstallButton.Enabled = removeAll.Enabled = false;
        openButton.Enabled = false;
        progress.Visible = true;
        results.Items.Clear();
        var removeEveryAnnotation = removeAll.Checked;
        var saved = 0;
        var unchanged = 0;
        var failed = 0;
        try
        {
            foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (closing.IsCancellationRequested)
                    break;
                status.Text = $"Cleaning {Path.GetFileName(path)}...";
                try
                {
                    var result = await Task.Run(() => new PdfCleaner().Clean(path, removeEveryAnnotation, closing.Token));
                    if (result.OutputPath is { } outputPath)
                    {
                        results.Items.Add(new ListViewItem(new[]
                        {
                            Path.GetFileName(path), $"Removed {result.RemovedCount}; saved {Path.GetFileName(outputPath)}"
                        }) { Tag = outputPath, ToolTipText = outputPath });
                        saved++;
                    }
                    else
                    {
                        const string message = "No removable annotations. No copy created.";
                        results.Items.Add(new ListViewItem(new[] { Path.GetFileName(path), message }) { ToolTipText = message });
                        unchanged++;
                    }
                }
                catch (OperationCanceledException) when (closing.IsCancellationRequested) { break; }
                catch (Exception exception)
                {
                    results.Items.Add(new ListViewItem(new[] { Path.GetFileName(path), exception.Message })
                    { ForeColor = Color.Firebrick, ToolTipText = exception.Message });
                    failed++;
                }
            }
            status.Text = $"{saved} cleaned cop{(saved == 1 ? "y" : "ies")} saved. {unchanged} unchanged. {failed} failed.";
            if (results.Items.Count != 0)
                results.Items[0].Selected = true;
        }
        finally
        {
            busy = false;
            progress.Visible = false;
            chooseButton.Enabled = installButton.Enabled = classicButton.Enabled = uninstallButton.Enabled = removeAll.Enabled = true;
            UpdateOpenButton();
            if (closeRequested)
                Close();
        }
    }

    private async Task ChangeMenuAsync(bool install, bool classic = false)
    {
        if (busy)
            return;
        busy = true;
        chooseButton.Enabled = installButton.Enabled = classicButton.Enabled = uninstallButton.Enabled = removeAll.Enabled = false;
        openButton.Enabled = false;
        status.Text = "Updating Explorer menu...";
        try
        {
            if (install && classic)
            {
                await ModernExplorerIntegration.RunAsync("Install");
                ExplorerIntegration.Install();
                status.Text = "Explorer menus added. Select one or more PDFs to clean them together.";
            }
            else
            {
                var result = await ModernExplorerIntegration.RunAsync(install ? "Install" : "Uninstall");
                if (!install)
                    ExplorerIntegration.Uninstall();
                status.Text = result.Message;
            }
            await RefreshMenuStatusAsync();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Explorer menu", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            busy = false;
            chooseButton.Enabled = installButton.Enabled = classicButton.Enabled = uninstallButton.Enabled = removeAll.Enabled = true;
            UpdateOpenButton();
            if (closeRequested)
                Close();
        }
    }

    private async Task RefreshMenuStatusAsync()
    {
        try
        {
            var modern = await ModernExplorerIntegration.RunAsync("Status");
            var classic = ExplorerIntegration.IsInstalled;
            menuStatus.Text = modern.Installed ? "Modern Explorer menu installed for PDF files."
                : classic ? "Classic menu installed under Show more options. Add the modern menu to upgrade."
                : "Add the modern menu, then right-click one or more PDFs. Classic integration is also available.";
            uninstallButton.Enabled = !busy;
        }
        catch (Exception)
        {
            menuStatus.Text = "Explorer menu status unavailable in this session.";
            uninstallButton.Enabled = !busy;
        }
    }

    private void UpdateOpenButton() => openButton.Enabled = !busy && results.SelectedItems.Count == 1
        && results.SelectedItems[0].Tag is string;

    private void OpenSelectedOutput()
    {
        if (results.SelectedItems.Count != 1 || results.SelectedItems[0].Tag is not string path)
            return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Open folder", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
