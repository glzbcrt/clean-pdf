using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace CleanPdf.Core;

public sealed class PdfCleaner
{
    public CleanResult Clean(string inputPath, bool removeAllAnnotations = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        inputPath = Path.GetFullPath(inputPath);
        if (!string.Equals(Path.GetExtension(inputPath), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new PdfCleaningException("Choose a file with the .pdf extension.");

        string? temporaryPath = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Never save back to the source. Keep it open for reading only.
            using var source = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var document = OpenDocument(source);
            var pageCount = document.PageCount;
            RejectSignedDocument(document);
            var removedCount = RemoveAnnotations(document, removeAllAnnotations, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (removedCount == 0)
                return new CleanResult(inputPath, null, pageCount, 0);

            if (removeAllAnnotations)
                document.Internals.Catalog.Elements.Remove("/AcroForm");

            cancellationToken.ThrowIfCancellationRequested();
            temporaryPath = Path.Combine(Path.GetDirectoryName(inputPath)!, $".cleanpdf-{Guid.NewGuid():N}.tmp");
            using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                document.Save(output, closeStream: false);
                output.Flush(flushToDisk: true);
            }

            // Verify the saved document before publishing the completed file.
            using (var verification = PdfReader.Open(temporaryPath, PdfDocumentOpenMode.Import))
            {
                if (verification.PageCount != pageCount ||
                    CountRemovableAnnotations(verification, removeAllAnnotations) != 0 ||
                    (removeAllAnnotations && verification.Internals.Catalog.Elements.ContainsKey("/AcroForm")))
                    throw new PdfCleaningException("The cleaned PDF did not pass verification. No output was kept.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            var outputPath = PublishWithoutOverwrite(temporaryPath, inputPath, cancellationToken);
            temporaryPath = null;
            return new CleanResult(inputPath, outputPath, pageCount, removedCount);
        }
        catch (FileNotFoundException exception)
        {
            throw new PdfCleaningException("The PDF could not be found. It may have been moved or renamed.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new PdfCleaningException("Access was denied. Check that you can read the PDF and save files in its folder.", exception);
        }
        catch (PdfReaderException exception)
        {
            throw new PdfCleaningException("This PDF could not be opened. It may be damaged or use unsupported PDF features.", exception);
        }
        catch (IOException exception)
        {
            throw new PdfCleaningException("The PDF could not be read or saved. Close programs locking it and check the folder and available disk space.", exception);
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try { File.Delete(temporaryPath); }
                catch (IOException) { /* A temporary file may remain if another process locks it. */ }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static PdfDocument OpenDocument(Stream source)
    {
        var passwordRequested = false;
        try
        {
            var document = PdfReader.Open(source, PdfDocumentOpenMode.Modify, args =>
            {
                passwordRequested = true;
                args.Abort = true;
            });
            if (document is null)
                throw new PdfCleaningException("This PDF requires a password or permission to edit. Save an unlocked copy in your PDF reader first.");
            if (document.SecuritySettings.IsEncrypted)
            {
                document.Dispose();
                throw new PdfCleaningException("This PDF is encrypted. Save an unlocked copy in your PDF reader first.");
            }
            return document;
        }
        catch (PdfReaderException exception) when (passwordRequested ||
            exception.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new PdfCleaningException("This PDF requires a password or permission to edit. Save an unlocked copy in your PDF reader first.", exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new PdfCleaningException("This file is not a valid, supported PDF document.", exception);
        }
    }

    private static void RejectSignedDocument(PdfDocument document)
    {
        var seen = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);
        foreach (var item in document.Internals.GetAllObjects())
        {
            if (ContainsSignature(item, seen))
                throw new PdfCleaningException("This PDF is digitally signed. Cleaning would invalidate its signature. Use an unsigned copy.");
        }
    }

    private static bool ContainsSignature(PdfItem? item, HashSet<PdfObject> seen)
    {
        if (item is not PdfObject pdfObject || !seen.Add(pdfObject))
            return false;
        if (item is PdfArray array)
            return array.Elements.Any(child => ContainsSignature(child, seen));
        if (item is not PdfDictionary dictionary)
            return false;
        if (dictionary.Elements.GetName("/Type") is "/Sig" or "/DocTimeStamp" ||
            dictionary.Elements.ContainsKey("/ByteRange") ||
            (dictionary.Elements.GetName("/FT") == "/Sig" &&
             dictionary.Elements["/V"] is { } value && value is not PdfNull))
            return true;

        foreach (var child in dictionary.Elements.Values)
        {
            if (ContainsSignature(child, seen))
                return true;
        }
        return false;
    }

    private static bool ShouldRemove(PdfDictionary annotation, bool removeAll)
        => removeAll || annotation.Elements.GetName("/Subtype") is not ("/Link" or "/Widget");

    private static int RemoveAnnotations(PdfDocument document, bool removeAll, CancellationToken cancellationToken)
    {
        var removedCount = 0;
        foreach (var page in document.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var annotations = page.Elements.GetArray("/Annots");
            if (annotations is null)
                continue;
            for (var index = annotations.Elements.Count - 1; index >= 0; index--)
            {
                var annotation = annotations.Elements.GetDictionary(index)
                    ?? throw new PdfCleaningException("This PDF contains a malformed annotation. No cleaned copy was saved.");
                if (!ShouldRemove(annotation, removeAll))
                    continue;
                annotations.Elements.RemoveAt(index);
                removedCount++;
            }
            if (annotations.Elements.Count == 0)
                page.Elements.Remove("/Annots");
        }
        return removedCount;
    }

    private static int CountRemovableAnnotations(PdfDocument document, bool removeAll)
    {
        var count = 0;
        foreach (var page in document.Pages)
        {
            var annotations = page.Elements.GetArray("/Annots");
            if (annotations is null)
                continue;
            for (var index = 0; index < annotations.Elements.Count; index++)
            {
                var annotation = annotations.Elements.GetDictionary(index)
                    ?? throw new PdfCleaningException("The cleaned PDF contains an invalid annotation.");
                if (ShouldRemove(annotation, removeAll))
                    count++;
            }
        }
        return count;
    }

    private static string PublishWithoutOverwrite(string temporaryPath, string inputPath, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(inputPath)!;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        for (var index = 0; ; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var suffix = index == 0 ? ".cleaned.pdf" : $".cleaned ({index}).pdf";
            var outputPath = Path.Combine(directory, stem + suffix);
            try
            {
                File.Move(temporaryPath, outputPath, overwrite: false);
                return outputPath;
            }
            catch (IOException) when (File.Exists(outputPath) || Directory.Exists(outputPath))
            {
                // Another invocation may have claimed the name; try the next one.
            }
        }
    }
}
