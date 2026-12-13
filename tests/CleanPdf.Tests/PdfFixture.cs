using System.Text;
using PdfSharp.Pdf;

namespace CleanPdf.Tests;

internal static class PdfFixture
{
    public static void Create(string path, string[]? subtypes = null, bool includeForm = false,
        bool signed = false, bool encrypted = false, bool ownerOnly = false, int pageCount = 2)
    {
        using var document = new PdfDocument();
        document.Info.Title = "Clean PDF integration fixture";
        document.Info.Author = "Clean PDF tests";
        var font = new PdfDictionary(document);
        font.Elements.SetName("/Type", "/Font");
        font.Elements.SetName("/Subtype", "/Type1");
        font.Elements.SetName("/BaseFont", "/Helvetica");
        document.Internals.AddObject(font);
        var fonts = new PdfDictionary(document);
        fonts.Elements["/F1"] = font.Reference!;
        var resources = new PdfDictionary(document);
        resources.Elements["/Font"] = fonts;

        for (var number = 0; number < pageCount; number++)
        {
            var page = document.AddPage();
            page.Elements["/Resources"] = resources;
            var content = new PdfDictionary(document);
            content.CreateStream(Encoding.ASCII.GetBytes($"BT /F1 18 Tf 60 705 Td (Original page content {number + 1}) Tj ET\nBT /F1 12 Tf 60 660 Td (A hyperlink and editable name field remain below.) Tj ET\n"));
            document.Internals.AddObject(content);
            page.Elements["/Contents"] = content.Reference!;
            var annotations = new PdfArray(document);
            page.Elements["/Annots"] = annotations;
            foreach (var subtype in subtypes ?? new[] { "/Highlight", "/Text", "/Link" })
            {
                var annotation = Annotation(document, subtype);
                annotation.Elements["/P"] = page.Reference!;
                document.Internals.AddObject(annotation);
                annotations.Elements.Add(annotation.Reference!);
            }

            if (includeForm && number == 0)
            {
                var widget = Annotation(document, "/Widget");
                widget.Elements.SetName("/FT", "/Tx");
                widget.Elements.SetString("/T", "Name");
                widget.Elements.SetString("/V", "Alice");
                widget.Elements.SetString("/DA", "/F1 12 Tf 0 g");
                widget.Elements["/P"] = page.Reference!;
                widget.Elements["/Rect"] = Numbers(document, 60, 610, 260, 640);
                var appearance = new PdfDictionary(document);
                appearance.Elements.SetName("/Type", "/XObject");
                appearance.Elements.SetName("/Subtype", "/Form");
                appearance.Elements["/BBox"] = Numbers(document, 0, 0, 200, 30);
                appearance.Elements["/Resources"] = resources;
                appearance.CreateStream(Encoding.ASCII.GetBytes("0.8 G 0.5 0.5 199 29 re S BT /F1 12 Tf 8 10 Td (Alice) Tj ET"));
                document.Internals.AddObject(appearance);
                var ap = new PdfDictionary(document);
                ap.Elements["/N"] = appearance.Reference!;
                widget.Elements["/AP"] = ap;
                document.Internals.AddObject(widget);
                annotations.Elements.Add(widget.Reference!);
                var form = new PdfDictionary(document);
                form.Elements["/Fields"] = new PdfArray(document, widget.Reference!);
                form.Elements["/DR"] = resources;
                form.Elements.SetString("/DA", "/F1 12 Tf 0 g");
                document.Internals.Catalog.Elements["/AcroForm"] = form;
            }
        }

        if (signed)
        {
            // Signature-shaped fixture: detection, not cryptographic validation, is under test.
            var signature = new PdfDictionary(document);
            signature.Elements.SetName("/Type", "/Sig");
            signature.Elements["/ByteRange"] = Numbers(document, 0, 10, 20, 10);
            signature.Elements.SetString("/Contents", "fixture-signature");
            var field = new PdfDictionary(document);
            field.Elements.SetName("/FT", "/Sig");
            field.Elements.SetString("/T", "Signature");
            field.Elements["/V"] = signature;
            var form = new PdfDictionary(document);
            form.Elements["/Fields"] = new PdfArray(document, field);
            document.Internals.Catalog.Elements["/AcroForm"] = form;
        }
        if (encrypted || ownerOnly)
        {
            if (encrypted)
                document.SecuritySettings.UserPassword = "test-user-password";
            document.SecuritySettings.OwnerPassword = "test-owner-password";
            document.SecuritySettings.PermitModifyDocument = false;
        }
        document.Save(path);
    }

    private static PdfDictionary Annotation(PdfDocument document, string subtype)
    {
        var annotation = new PdfDictionary(document);
        annotation.Elements.SetName("/Type", "/Annot");
        annotation.Elements.SetName("/Subtype", subtype);
        annotation.Elements.SetInteger("/F", 4);
        annotation.Elements["/Rect"] = Numbers(document, 60, 700, 450, 723);
        annotation.Elements.SetString("/Contents", "Review comment to remove");
        if (subtype == "/Highlight")
        {
            annotation.Elements["/C"] = Numbers(document, 1, 1, 0);
            annotation.Elements["/QuadPoints"] = Numbers(document, 60, 723, 450, 723, 60, 700, 450, 700);
        }
        if (subtype == "/Link")
        {
            annotation.Elements["/Rect"] = Numbers(document, 60, 650, 340, 675);
            annotation.Elements["/Border"] = Numbers(document, 0, 0, 0);
            var action = new PdfDictionary(document);
            action.Elements.SetName("/S", "/URI");
            action.Elements.SetString("/URI", "https://example.com");
            annotation.Elements["/A"] = action;
        }
        return annotation;
    }

    private static PdfArray Numbers(PdfDocument document, params double[] numbers)
        => new(document, numbers.Select(number => (PdfItem)new PdfReal(number)).ToArray());
}
