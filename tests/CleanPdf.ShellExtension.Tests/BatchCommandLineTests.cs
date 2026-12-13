using CleanPdf.App;
using CleanPdf.Shared;

namespace CleanPdf.ShellExtension.Tests;

public sealed class BatchCommandLineTests
{
    [Fact]
    public void MultipleLiteralPathsArePreservedAndDuplicatePathsAreCollapsed()
    {
        var command = CommandLine.Parse(["--clean", @"C:\a.pdf", @"C:\review & 日本語.PDF", @"C:\A.pdf", "--quiet"]);
        Assert.Equal(AppAction.Clean, command.Action);
        Assert.True(command.Quiet);
        Assert.Equal(new[] { @"C:\a.pdf", @"C:\review & 日本語.PDF" }, command.Paths);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("[\"relative.pdf\"]")]
    [InlineData("[\"C:\\\\notes.txt\"]")]
    [InlineData("not json")]
    public void InvalidOwnedRequestsFailClearlyAndAreRemoved(string contents)
    {
        var request = SelectionRequestFile.Create([@"C:\a.pdf"]);
        File.WriteAllText(request, contents);
        try
        {
            Assert.Throws<ArgumentException>(() => CommandLine.Parse(["--clean", "--selection-file", request]));
            Assert.False(File.Exists(request));
        }
        finally { SelectionRequestFile.DeleteIfOwned(request); }
    }

    [Fact]
    public void RequestOptionCannotReadOrDeleteAnOriginalPdf()
    {
        var path = Path.Combine(Path.GetTempPath(), $"original-{Guid.NewGuid():N}.pdf");
        File.WriteAllText(path, "Original contents");
        try
        {
            Assert.Throws<ArgumentException>(() => CommandLine.Parse(["--clean", "--selection-file", path]));
            Assert.Equal("Original contents", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("--install")]
    [InlineData("--uninstall")]
    [InlineData("--install-classic")]
    public void SetupOptionsCannotConsumeSelectionRequests(string action)
    {
        var request = SelectionRequestFile.Create([@"C:\a.pdf"]);
        try
        {
            Assert.Throws<ArgumentException>(() => CommandLine.Parse([action, "--selection-file", request]));
            Assert.True(File.Exists(request));
        }
        finally { SelectionRequestFile.DeleteIfOwned(request); }
    }

    [Fact]
    public void SelectionFileOptionRequiresExactlyOneArgumentAndCannotMixWithLiteralPaths()
    {
        Assert.Throws<ArgumentException>(() => CommandLine.Parse(["--clean", "--selection-file"]));
        Assert.Throws<ArgumentException>(() => CommandLine.Parse(["--clean", "--selection-file", "--quiet"]));
        Assert.Throws<ArgumentException>(() => CommandLine.Parse(["--clean", "--selection-file", "a", "--selection-file", "b"]));
        Assert.Throws<ArgumentException>(() => CommandLine.Parse(["--clean", @"C:\a.pdf", "--selection-file", "b"]));
    }
}
