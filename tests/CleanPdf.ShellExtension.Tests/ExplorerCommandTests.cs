using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using CleanPdf.ShellExtension;
using CleanPdf.App;
using CleanPdf.Shared;

namespace CleanPdf.ShellExtension.Tests;

public sealed class ExplorerCommandTests
{
    [Theory]
    [InlineData(@"C:\Reports\review.pdf", true)]
    [InlineData(@"C:\Reports\Relatório 日本語.PDF", true)]
    [InlineData(@"\\server\share\review.pdf", true)]
    [InlineData(@"C:\Reports\review.pdf.exe", false)]
    [InlineData(@"C:\Reports\review.txt", false)]
    [InlineData("https://example.com/review.pdf", false)]
    [InlineData("relative.pdf", false)]
    public void StateIsEnabledForFilesystemPdfs(string path, bool enabled)
    {
        var command = new CleanPdfExplorerCommand(@"C:\Clean PDF\CleanPdf.exe", _ => throw new InvalidOperationException("A state query must not launch processes."));
        var selection = new Selection(new Item(path));
        Assert.Equal(0, command.GetState(selection, false, out var state));
        Assert.Equal(enabled ? 0u : 2u, state);
    }

    [Fact]
    public void EmptyAndFailedSelectionsAreHidden()
    {
        var command = new CleanPdfExplorerCommand();
        foreach (var selection in new IShellItemArray?[] { null, new Selection(), new Selection { Fail = true } })
        {
            Assert.Equal(0, command.GetState(selection, true, out var state));
            Assert.Equal(2u, state);
        }
    }

    [Fact]
    public void MultiplePdfsKeepTheCommandVisibleAndLaunchOneWorkerWithEveryPath()
    {
        var launches = new List<ProcessStartInfo>();
        var paths = new[] { @"C:\Reports\first.pdf", @"C:\Reports\second & notes 日本語.PDF" };
        var command = new CleanPdfExplorerCommand(@"C:\Clean PDF\CleanPdf.exe", launches.Add);
        var selection = new Selection(paths.Select(path => (IShellItem)new Item(path)).ToArray());
        Assert.Equal(0, command.GetState(selection, false, out var state));
        Assert.Equal(0u, state);
        Assert.Equal(0, command.Invoke(selection, 0));
        var launch = Assert.Single(launches);
        Assert.Equal(new[] { "--clean" }.Concat(paths), launch.ArgumentList);
    }

    [Fact]
    public void LargeSelectionUsesAFileAndTheWorkerReadsEveryPathThenDeletesIt()
    {
        ProcessStartInfo? launch = null;
        var paths = Enumerable.Range(0, 2_000).Select(index => $@"C:\Reports\Review files & 日本語\document {index}.pdf").ToArray();
        var command = new CleanPdfExplorerCommand(@"C:\Clean PDF\CleanPdf.exe", info => launch = info);
        var selection = new Selection(paths.Select(path => (IShellItem)new Item(path)).ToArray());
        Assert.Equal(0, command.GetState(selection, false, out var state));
        Assert.Equal(0u, state);
        Assert.Null(launch);
        Assert.Equal(0, command.Invoke(selection, 0));
        Assert.NotNull(launch);
        Assert.Equal(3, launch.ArgumentList.Count);
        Assert.Equal("--selection-file", launch.ArgumentList[1]);
        var request = launch.ArgumentList[2];
        try
        {
            Assert.True(File.Exists(request));
            var parsed = CommandLine.Parse(launch.ArgumentList.ToArray());
            Assert.Equal(AppAction.Clean, parsed.Action);
            Assert.Equal(paths, parsed.Paths);
            Assert.False(File.Exists(request));
        }
        finally { SelectionRequestFile.DeleteIfOwned(request); }
    }

    [Fact]
    public void FailedLargeBatchLaunchCleansUpItsTemporaryRequest()
    {
        string? request = null;
        var command = new CleanPdfExplorerCommand(@"C:\missing\CleanPdf.exe", info =>
        {
            request = info.ArgumentList[2];
            throw new Win32Exception(2);
        });
        var selection = new Selection(Enumerable.Range(0, 2_000).Select(index => (IShellItem)new Item($@"C:\Reports\document {index}.pdf")).ToArray());
        Assert.True(command.Invoke(selection, 0) < 0);
        Assert.NotNull(request);
        Assert.False(File.Exists(request));
    }

    [Fact]
    public void MixedOrPartiallyUnreadableSelectionsDoNotLaunchAPartialBatch()
    {
        var launches = new List<ProcessStartInfo>();
        var command = new CleanPdfExplorerCommand(@"C:\Clean PDF\CleanPdf.exe", launches.Add);
        foreach (var selection in new[]
        {
            new Selection(new Item(@"C:\a.pdf"), new Item(@"C:\notes.txt")),
            new Selection(new Item(@"C:\a.pdf"), new Item(@"C:\b.pdf")) { FailAt = 1 }
        })
        {
            Assert.Equal(0, command.GetState(selection, true, out var state));
            Assert.Equal(2u, state);
            Assert.True(command.Invoke(selection, 0) < 0);
        }
        Assert.Empty(launches);
    }

    [Fact]
    public void InvokePassesOneLiteralPathToTheWorkerWithoutUsingAShell()
    {
        ProcessStartInfo? actual = null;
        var path = @"C:\Reports\review & notes 日本語.pdf";
        var command = new CleanPdfExplorerCommand(@"C:\Clean PDF\CleanPdf.exe", info => actual = info);
        Assert.Equal(0, command.Invoke(new Selection(new Item(path)), 0));
        Assert.NotNull(actual);
        Assert.False(actual.UseShellExecute);
        Assert.Equal(@"C:\Clean PDF\CleanPdf.exe", actual.FileName);
        Assert.Equal(new[] { "--clean", path }, actual.ArgumentList);
    }

    [Fact]
    public void InvalidInvocationsAndLaunchFailuresReturnHresults()
    {
        var command = new CleanPdfExplorerCommand(@"C:\missing\CleanPdf.exe", _ => throw new Win32Exception(2));
        Assert.True(command.Invoke(null, 0) < 0);
        Assert.True(command.Invoke(new Selection(new Item(@"C:\report.pdf")), 0) < 0);
    }

    [Fact]
    public void ManifestClsidAndExecutableIdentityMatchTheCode()
    {
        var root = FindRoot();
        var package = XDocument.Load(Path.Combine(root, "packaging/ModernMenu/AppxManifest.xml"));
        var assembly = XDocument.Load(Path.Combine(root, "src/CleanPdf.App/app.manifest"));
        XNamespace ns = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        XNamespace com = "http://schemas.microsoft.com/appx/manifest/com/windows10";
        XNamespace desktop = "http://schemas.microsoft.com/appx/manifest/desktop/windows10/4";
        XNamespace msix = "urn:schemas-microsoft-com:msix.v1";
        var identity = package.Root!.Element(ns + "Identity")!;
        var application = Assert.Single(package.Descendants(ns + "Application"));
        var binding = assembly.Root!.Element(msix + "msix")!;
        Assert.Equal((string?)identity.Attribute("Name"), (string?)binding.Attribute("packageName"));
        Assert.Equal((string?)identity.Attribute("Publisher"), (string?)binding.Attribute("publisher"));
        Assert.Equal((string?)application.Attribute("Id"), (string?)binding.Attribute("applicationId"));
        var classId = new Guid(CleanPdfExplorerCommand.ClassId);
        Assert.Equal(classId, new Guid(Assert.Single(package.Descendants(com + "Class")).Attribute("Id")!.Value));
        Assert.Equal(classId, new Guid(Assert.Single(package.Descendants(desktop + "Verb")).Attribute("Clsid")!.Value));
        Assert.Equal(".pdf", Assert.Single(package.Descendants(desktop + "ItemType")).Attribute("Type")!.Value);
        Assert.Single(package.Descendants(com + "SurrogateServer"));
    }

    internal static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "CleanPdf.sln")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Cannot find the source root.");
    }

    private sealed class Selection(params IShellItem[] items) : IShellItemArray
    {
        public bool Fail { get; init; }
        public uint? FailAt { get; init; }
        public int GetCount(out uint count) { count = (uint)items.Length; return Fail ? -1 : 0; }
        public int GetItemAt(uint index, out IShellItem item) { item = items[index]; return FailAt == index ? -1 : 0; }
        public int BindToHandler(nint context, in Guid handler, in Guid iid, out nint result) { result = 0; return -1; }
        public int GetPropertyStore(uint flags, in Guid iid, out nint result) { result = 0; return -1; }
        public int GetPropertyDescriptionList(nint key, in Guid iid, out nint result) { result = 0; return -1; }
        public int GetAttributes(uint flags, uint mask, out uint attributes) { attributes = 0; return -1; }
        public int EnumItems(out nint enumerator) { enumerator = 0; return -1; }
    }

    private sealed class Item(string path) : IShellItem
    {
        public int GetDisplayName(uint type, out nint name) { name = Marshal.StringToCoTaskMemUni(path); return 0; }
        public int BindToHandler(nint context, in Guid handler, in Guid iid, out nint result) { result = 0; return -1; }
        public int GetParent(out IShellItem parent) { parent = null!; return -1; }
        public int GetAttributes(uint mask, out uint attributes) { attributes = 0; return -1; }
        public int Compare(IShellItem other, uint hint, out int order) { order = 0; return -1; }
    }
}
