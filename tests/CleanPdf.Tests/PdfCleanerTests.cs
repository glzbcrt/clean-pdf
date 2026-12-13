using System.Security.Cryptography;
using CleanPdf.Core;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace CleanPdf.Tests;

public sealed class PdfCleanerTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "CleanPdfTests", Guid.NewGuid().ToString("N"));

    public PdfCleanerTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void DefaultCleaningRemovesReviewMarkupAndPreservesPageContentLinksAndForms()
    {
        var input = Path.Combine(directory, "document.pdf");
        PdfFixture.Create(input, includeForm: true);
        var originalHash = Hash(input);
        using var before = PdfReader.Open(input, PdfDocumentOpenMode.Import);

        var result = new PdfCleaner().Clean(input);

        Assert.Equal(4, result.RemovedCount);
        Assert.Equal(2, result.PageCount);
        Assert.Equal(Path.Combine(directory, "document.cleaned.pdf"), result.OutputPath);
        Assert.Equal(originalHash, Hash(input));
        Assert.NotNull(result.OutputPath);
        using var after = PdfReader.Open(result.OutputPath, PdfDocumentOpenMode.Import);
        Assert.Equal(before.PageCount, after.PageCount);
        Assert.Equal(before.Info.Title, after.Info.Title);
        for (var index = 0; index < before.PageCount; index++)
        {
            Assert.Equal(before.Pages[index].Contents.CreateSingleContent().Stream.Value,
                after.Pages[index].Contents.CreateSingleContent().Stream.Value);
            var annotations = GetAnnotations(after.Pages[index]);
            Assert.All(annotations, annotation => Assert.Contains(annotation.Elements.GetName("/Subtype"), new[] { "/Link", "/Widget" }));
            var link = Assert.Single(annotations, annotation => annotation.Elements.GetName("/Subtype") == "/Link");
            Assert.Equal("https://example.com", link.Elements.GetDictionary("/A")!.Elements.GetString("/URI"));
        }
        var form = after.Internals.Catalog.Elements.GetDictionary("/AcroForm")!;
        var field = form.Elements.GetArray("/Fields")!.Elements.GetDictionary(0)!;
        var widget = Assert.Single(GetAnnotations(after.Pages[0]), annotation => annotation.Elements.GetName("/Subtype") == "/Widget");
        Assert.Equal("Alice", field.Elements.GetString("/V"));
        Assert.Equal("Alice", widget.Elements.GetString("/V"));
        Assert.NotNull(widget.Elements.GetDictionary("/AP")!.Elements.GetDictionary("/N")!.Stream);
    }

    [Fact]
    public void AllModeRemovesLinksWidgetsAndTheFormTree()
    {
        var input = Path.Combine(directory, "all.pdf");
        PdfFixture.Create(input, includeForm: true);
        var result = new PdfCleaner().Clean(input, removeAllAnnotations: true);
        Assert.Equal(7, result.RemovedCount);
        Assert.NotNull(result.OutputPath);
        using var document = PdfReader.Open(result.OutputPath, PdfDocumentOpenMode.Import);
        Assert.All(document.Pages.Cast<PdfPage>(), page => Assert.Empty(GetAnnotations(page)));
        Assert.False(document.Internals.Catalog.Elements.ContainsKey("/AcroForm"));
    }

    [Theory]
    [InlineData("/Highlight")]
    [InlineData("/Text")]
    [InlineData("/FreeText")]
    [InlineData("/Ink")]
    [InlineData("/Underline")]
    [InlineData("/StrikeOut")]
    [InlineData("/Squiggly")]
    [InlineData("/Stamp")]
    [InlineData("/Popup")]
    [InlineData("/FileAttachment")]
    [InlineData("/Redact")]
    [InlineData("/Square")]
    [InlineData("/Circle")]
    [InlineData("/Line")]
    [InlineData("/Polygon")]
    [InlineData("/PolyLine")]
    [InlineData("/UnknownFutureAnnotation")]
    public void RemovesReviewAnnotationSubtypes(string subtype)
    {
        var input = Path.Combine(directory, "subtype.pdf");
        PdfFixture.Create(input, new[] { subtype }, pageCount: 1);
        var result = new PdfCleaner().Clean(input);
        Assert.Equal(1, result.RemovedCount);
        Assert.NotNull(result.OutputPath);
        using var document = PdfReader.Open(result.OutputPath, PdfDocumentOpenMode.Import);
        Assert.Empty(GetAnnotations(document.Pages[0]));
    }

    [Fact]
    public void DuplicateNamesNeverOverwriteExistingFiles()
    {
        var input = Path.Combine(directory, "report.PDF");
        PdfFixture.Create(input);
        var first = new PdfCleaner().Clean(input);
        Assert.NotNull(first.OutputPath);
        var hash = Hash(first.OutputPath);
        var second = new PdfCleaner().Clean(input);
        Assert.Equal(Path.Combine(directory, "report.cleaned (1).pdf"), second.OutputPath);
        Assert.Equal(hash, Hash(first.OutputPath));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task ConcurrentInvocationsPublishDistinctCompleteFiles()
    {
        var input = Path.Combine(directory, "concurrent.pdf");
        PdfFixture.Create(input);
        var outputs = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => new PdfCleaner().Clean(input))));
        Assert.Equal(4, outputs.Select(result => result.OutputPath).Distinct().Count());
        foreach (var result in outputs)
        {
            Assert.NotNull(result.OutputPath);
            using var document = PdfReader.Open(result.OutputPath, PdfDocumentOpenMode.Import);
            Assert.Equal(2, document.PageCount);
        }
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnnotationFreePdfDoesNotCreateACopy(bool removeAll)
    {
        var input = Path.Combine(directory, "plain.pdf");
        PdfFixture.Create(input, Array.Empty<string>());
        var originalHash = Hash(input);
        var result = new PdfCleaner().Clean(input, removeAllAnnotations: removeAll);
        Assert.Equal(0, result.RemovedCount);
        Assert.Null(result.OutputPath);
        Assert.Equal(2, result.PageCount);
        Assert.Equal(originalHash, Hash(input));
        Assert.Single(Directory.GetFiles(directory));
    }

    [Fact]
    public void PreservedLinksAndFormFieldsDoNotCreateACopy()
    {
        var input = Path.Combine(directory, "links-and-forms.pdf");
        PdfFixture.Create(input, ["/Link"], includeForm: true);
        var originalHash = Hash(input);
        var result = new PdfCleaner().Clean(input);
        Assert.Equal(0, result.RemovedCount);
        Assert.Null(result.OutputPath);
        Assert.Equal(originalHash, Hash(input));
        Assert.Single(Directory.GetFiles(directory));
    }

    [Fact]
    public void LinksAndFormFieldsCreateACopyWhenAllAnnotationsAreRequested()
    {
        var input = Path.Combine(directory, "links-and-forms.pdf");
        PdfFixture.Create(input, ["/Link"], includeForm: true);
        var result = new PdfCleaner().Clean(input, removeAllAnnotations: true);
        Assert.Equal(3, result.RemovedCount);
        Assert.NotNull(result.OutputPath);
        using var document = PdfReader.Open(result.OutputPath, PdfDocumentOpenMode.Import);
        Assert.All(document.Pages.Cast<PdfPage>(), page => Assert.Empty(GetAnnotations(page)));
        Assert.False(document.Internals.Catalog.Elements.ContainsKey("/AcroForm"));
    }

    [Fact]
    public void UnicodeAndSpacesInPathsAreSupported()
    {
        var input = Path.Combine(directory, "Relatório de revisão 日本語.pdf");
        PdfFixture.Create(input);
        Assert.True(File.Exists(new PdfCleaner().Clean(input).OutputPath));
    }

    [Theory]
    [InlineData(true, false, false, "signed")]
    [InlineData(false, true, false, "password")]
    [InlineData(false, false, true, "password")]
    public void ProtectedPdfsAreRejectedWithoutChangingTheOriginal(bool signed, bool encrypted, bool ownerOnly, string expected)
    {
        var input = Path.Combine(directory, "protected.pdf");
        PdfFixture.Create(input, signed: signed, encrypted: encrypted, ownerOnly: ownerOnly);
        var hash = Hash(input);
        var exception = Assert.Throws<PdfCleaningException>(() => new PdfCleaner().Clean(input));
        Assert.Contains(expected, exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(hash, Hash(input));
        Assert.Single(Directory.GetFiles(directory));
    }

    [Fact]
    public void MalformedPdfHasAClearErrorAndCreatesNoOutput()
    {
        var input = Path.Combine(directory, "broken.pdf");
        File.WriteAllText(input, "This is not a PDF.");
        Assert.Throws<PdfCleaningException>(() => new PdfCleaner().Clean(input));
        Assert.Single(Directory.GetFiles(directory));
    }

    [Fact]
    public void LockedPdfHasAClearErrorAndCreatesNoOutput()
    {
        var input = Path.Combine(directory, "locked.pdf");
        PdfFixture.Create(input);
        using var file = new FileStream(input, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Throws<PdfCleaningException>(() => new PdfCleaner().Clean(input));
        Assert.Single(Directory.GetFiles(directory));
    }

    [Fact]
    public void CancellationCreatesNoOutput()
    {
        var input = Path.Combine(directory, "cancel.pdf");
        PdfFixture.Create(input);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => new PdfCleaner().Clean(input, cancellationToken: cancellation.Token));
        Assert.Single(Directory.GetFiles(directory));
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static List<PdfDictionary> GetAnnotations(PdfPage page)
    {
        var array = page.Elements.GetArray("/Annots");
        return array is null ? new List<PdfDictionary>() : Enumerable.Range(0, array.Elements.Count)
            .Select(index => array.Elements.GetDictionary(index)!).ToList();
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
