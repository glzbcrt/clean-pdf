"""Exercise the published executable with a PDF built independently of PDFsharp.

Usage: python tests/smoke_test.py [path/to/CleanPdf.exe] [--render] [--managed-host]
Poppler (pdfinfo, pdftotext, pdftoppm) is required. No Python packages are required.
Files are retained under tmp/pdfs for inspection.
--managed-host uses dotnet CleanPdf.dll for sessions lacking a normal Windows
user profile. This checks worker behavior without testing apphost identity.
"""
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import uuid
from xml.etree import ElementTree


ROOT = Path(__file__).resolve().parents[1]


def stream(data: bytes, attributes: bytes = b"") -> bytes:
    return b"<< /Length " + str(len(data)).encode() + b" " + attributes + b" >>\nstream\n" + data + b"\nendstream"


def fixture(path: Path) -> None:
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R /AcroForm 10 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R /Annots [6 0 R 7 0 R 8 0 R 9 0 R] >>",
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        stream(b"BT /F1 22 Tf 60 765 Td (Clean PDF - independent sample) Tj ET\n"
               b"BT /F1 16 Tf 60 705 Td (This sentence has a yellow highlight.) Tj ET\n"
               b"BT /F1 12 Tf 60 660 Td (This hyperlink should remain clickable.) Tj ET\n"
               b"BT /F1 12 Tf 60 590 Td (The editable field above should keep its value.) Tj ET\n"),
        b"<< /Type /Annot /Subtype /Highlight /Rect [58 700 355 722] /QuadPoints [58 722 355 722 58 700 355 700] /C [1 1 0] /F 4 /Contents (Remove this highlight) /P 3 0 R >>",
        b"<< /Type /Annot /Subtype /Text /Rect [500 700 520 720] /Contents (Remove this review note) /Name /Comment /C [1 0.7 0] /F 4 /P 3 0 R >>",
        b"<< /Type /Annot /Subtype /Link /Rect [60 650 340 675] /Border [0 0 0] /A << /S /URI /URI (https://example.com) >> /P 3 0 R >>",
        b"<< /Type /Annot /Subtype /Widget /FT /Tx /T (Name) /V (Alice) /Rect [60 610 260 640] /F 4 /DA (/F1 12 Tf 0 g) /AP << /N 11 0 R >> /P 3 0 R >>",
        b"<< /Fields [9 0 R] /DR << /Font << /F1 4 0 R >> >> /DA (/F1 12 Tf 0 g) >>",
        stream(b"0.7 G 0.5 0.5 199 29 re S BT /F1 12 Tf 8 10 Td (Alice) Tj ET",
               b"/Type /XObject /Subtype /Form /BBox [0 0 200 30] /Resources << /Font << /F1 4 0 R >> >>"),
    ]
    data = bytearray(b"%PDF-1.7\n%\xe2\xe3\xcf\xd3\n")
    offsets = [0]
    for index, obj in enumerate(objects, 1):
        offsets.append(len(data))
        data += f"{index} 0 obj\n".encode() + obj + b"\nendobj\n"
    startxref = len(data)
    data += f"xref\n0 {len(objects) + 1}\n0000000000 65535 f \n".encode()
    data += b"".join(f"{offset:010} 00000 n \n".encode() for offset in offsets[1:])
    data += f"trailer\n<< /Size {len(objects) + 1} /Root 1 0 R >>\nstartxref\n{startxref}\n%%EOF\n".encode()
    path.write_bytes(data)


def run(*args: str, expected: int = 0) -> str:
    result = subprocess.run(args, capture_output=True, text=True, timeout=60)
    assert result.returncode == expected, (args, result.returncode, result.stdout, result.stderr)
    return result.stdout


def main() -> None:
    args = [arg for arg in sys.argv[1:] if arg not in ("--render", "--managed-host")]
    version = ElementTree.parse(ROOT / "src/CleanPdf.App/CleanPdf.App.csproj").findtext("PropertyGroup/Version")
    assert version, "The app project must declare a release version."
    exe = Path(args[0]).resolve() if args else ROOT / f"artifacts/release/CleanPdf-{version}/CleanPdf.exe"
    assert exe.is_file(), f"Publish the app first: {exe}"
    command = ["dotnet", str(exe.with_suffix(".dll"))] if "--managed-host" in sys.argv else [str(exe)]
    for tool in ("pdfinfo", "pdftotext"):
        assert shutil.which(tool), f"Poppler's {tool} must be on PATH."
    folder = ROOT / "tmp/pdfs"
    folder.mkdir(parents=True, exist_ok=True)
    source = folder / "independent sample.pdf"
    default = folder / "independent sample.cleaned.pdf"
    all_output = folder / "all sample.cleaned.pdf"
    # Remove only these known generated test outputs so assertions are repeatable.
    for path in (default, folder / "independent sample.cleaned (1).pdf", all_output):
        path.unlink(missing_ok=True)
    fixture(source)
    original_hash = hashlib.sha256(source.read_bytes()).digest()

    run(*command, "--clean", str(source), "--quiet")
    assert default.is_file()
    assert hashlib.sha256(source.read_bytes()).digest() == original_hash
    contents = default.read_bytes()
    assert not re.search(rb"/Subtype\s*/(?:Highlight|Text)\b", contents)
    assert re.search(rb"/Subtype\s*/Link\b", contents)
    assert re.search(rb"/Subtype\s*/Widget\b", contents)
    assert "/AcroForm" in contents.decode("latin-1")
    assert "https://example.com" in run("pdfinfo", "-url", str(default))
    assert run("pdftotext", str(source), "-") == run("pdftotext", str(default), "-")
    assert "Alice" in run("pdftotext", str(default), "-")

    # Re-cleaning this file now finds only the links/forms we deliberately keep.
    # It is a successful no-op: report it without creating a nested cleaned copy.
    nested = default.with_name(default.stem + ".cleaned.pdf")
    nested.unlink(missing_ok=True)
    default_hash = hashlib.sha256(default.read_bytes()).digest()
    assert "No copy created" in run(*command, "--clean", str(default), "--quiet")
    assert not nested.exists()
    assert hashlib.sha256(default.read_bytes()).digest() == default_hash

    run(*command, "--clean", str(source), "--quiet")
    assert (folder / "independent sample.cleaned (1).pdf").is_file()
    all_source = folder / "all sample.pdf"
    fixture(all_source)
    run(*command, "--clean", str(all_source), "--all", "--quiet")
    assert all_output.is_file()
    assert not re.search(rb"/Subtype\s*/(?:Link|Widget|Highlight|Text)\b", all_output.read_bytes())
    assert b"/AcroForm" not in all_output.read_bytes()
    assert "Alice" not in run("pdftotext", str(all_output), "-")
    assert "This sentence has a yellow highlight." in run("pdftotext", str(all_output), "-")
    all_nested = all_output.with_name(all_output.stem + ".cleaned.pdf")
    all_nested.unlink(missing_ok=True)
    assert "No copy created" in run(*command, "--clean", str(all_output), "--all", "--quiet")
    assert not all_nested.exists()
    run(*command, "--quiet", "--unknown-option", expected=1)
    run(*command, "--quiet", "--clean", str(folder / "missing.pdf"), expected=1)

    # A damaged file in the middle must not prevent later selected PDFs cleaning.
    first, broken, last = (folder / name for name in ("batch first.pdf", "batch damaged.pdf", "batch last.pdf"))
    fixture(first)
    fixture(last)
    broken.write_text("This is a damaged PDF.")
    originals = {path: hashlib.sha256(path.read_bytes()).digest() for path in (first, broken, last)}
    for path in (first, last):
        for suffix in (".cleaned.pdf", ".cleaned (1).pdf"):
            path.with_name(path.stem + suffix).unlink(missing_ok=True)
    batch_output = run(*command, "--clean", str(first), str(broken), str(default), str(last), "--quiet", expected=1)
    assert "No copy created" in batch_output
    assert not nested.exists()
    for path in (first, last):
        assert path.with_name(path.stem + ".cleaned.pdf").is_file()
    assert not broken.with_name(broken.stem + ".cleaned.pdf").exists()

    # Exercise the same handoff used by the COM command for very large selections.
    requests = Path(tempfile.gettempdir()) / "CleanPdf" / "ExplorerRequests"
    requests.mkdir(parents=True, exist_ok=True)
    request = requests / (uuid.uuid4().hex + ".json")
    request.write_text(json.dumps([str(first), str(broken), str(default), str(last)]), encoding="utf-8")
    try:
        run(*command, "--clean", "--selection-file", str(request), "--quiet", expected=1)
        assert not request.exists(), "The worker must remove a consumed selection request."
    finally:
        request.unlink(missing_ok=True)
    for path in (first, last):
        assert path.with_name(path.stem + ".cleaned (1).pdf").is_file()
    for path, original in originals.items():
        assert hashlib.sha256(path.read_bytes()).digest() == original
    assert not nested.exists()
    assert not list(folder.glob(".cleanpdf-*.tmp"))

    if "--render" in sys.argv:
        for path in (source, default, all_output):
            run("pdftoppm", "-png", "-scale-to", "1100", "-singlefile", str(path), str(path.with_suffix("")))
    host = "Managed-host" if "--managed-host" in sys.argv else "Published executable"
    print(f"{host} smoke test passed: cleaned copies only after removals, unchanged files, batches, request handoff, per-file failures, and original preservation.")


if __name__ == "__main__":
    main()
