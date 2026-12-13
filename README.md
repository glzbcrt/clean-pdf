<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/clean-pdf-logo-dark.png">
    <img src="assets/clean-pdf-logo.png" alt="Clean PDF" width="480" height="138">
  </picture>
</p>

A C# / .NET 10 Windows app that removes PDF highlights and review annotations. It runs locally and saves a separate copy beside the original only when it removes an annotation.

To use the built app:

1. Open `artifacts\release\CleanPdf-1.2.1\CleanPdf.exe` (or extract `artifacts\CleanPdf-windows-x64.zip` and open `CleanPdf.exe`). Keep the entire folder together.
2. Click **Add modern Explorer menu**. This registers a sparse identity package for your Windows user on Windows 11 x64. The development package requires Developer Mode already enabled. The installer also supports an identity MSIX signed by a certificate Windows trusts; see [packaging instructions](packaging/README.md).
3. Select one or more PDFs, right-click, and choose **Clean PDF annotations** in the modern menu (or its app extensions group, depending on your Windows version). The whole selection opens in one Clean PDF window. If Windows caches the previous menu, sign out and back in.
4. The app starts cleaning automatically and shows each result. When a copy is saved, click **Show saved file** to locate it. If no removable annotations are found, it shows **No removable annotations. No copy created.**

You can also open the app and choose multiple PDFs, or drop files onto its window. Hover over a result to see its full output path or error message.

Multiple PDFs selected in Explorer open in one batch window. Each PDF with removable annotations gets a cleaned copy; unchanged files produce no new file and count separately from failures. A damaged, locked, or protected PDF is reported without stopping the remaining files. Large selections use a temporary JSON request to avoid Windows' command-line length limit; the worker removes that request after reading it. Mixed selections containing non-PDF files do not show the command. Close the old app and add the menu again from version 1.2.1 to update the registered path. If you use the classic menu, click **Add classic menu** from the new version as well.

Version 1.1.1 adds a teal document-and-sparkle icon to the executable, app window, and package logos. Both Explorer menus use the executable's embedded icon, with dedicated sizes from 16 to 256 pixels. Close the previous version and add the menu again from the updated app to update its path and refresh Explorer's icon. If Windows still shows a cached icon, sign out and back in.

The icon design source is `packaging\create_assets.py`; running it with Python and Pillow regenerates the ICO, PNG preview, and package logos under `packaging\ModernMenu\Assets`. Normal builds use those saved assets and do not require Python.

When at least one annotation is removed, the app creates `document.cleaned.pdf`, then `document.cleaned (1).pdf`, and so on if those names already exist. It writes a temporary file, reopens and checks it, then moves it into place without overwriting an existing file. If nothing is removed, it writes neither a temporary PDF nor a cleaned copy. This includes PDFs containing only preserved hyperlinks or form fields. The source PDF is opened for reading only. Unchanged files return a successful exit code in headless runs.

By default, all page annotations except hyperlinks (`/Link`) and form widgets (`/Widget`) are removed. This includes highlights, sticky notes, free text, drawings, stamps, attachments represented as annotations, and unapplied redaction marks. **Removing a redaction mark does not redact the underlying content.** Select **Also remove hyperlinks and form fields** in the app, or use `--all`, to remove every page annotation and the document's form tree. Explorer uses the default mode.

Flattened marks and marks in scanned images are part of page content and remain. Digitally signed PDFs are skipped rather than invalidating their signatures. Encrypted PDFs, including PDFs requiring a password or editing permission, are skipped; save an unlocked copy in your PDF reader first. This is an annotation cleanup utility, not a metadata remover or a tool for securely sanitizing sensitive documents.

The modern menu uses a C# `IExplorerCommand` COM server, hosted in a Windows COM surrogate, plus `windows.fileExplorerContextMenus` and `windows.comServer` registrations in a sparse identity package. Its menu queries inspect only the selected filesystem paths; PDF processing runs in one `CleanPdf.exe` after invocation. **Add classic menu** registers the same packaged COM command with the `Player` selection model for the traditional **Show more options** menu. Both menu options require the Windows 11 x64 identity package. The old static single-file classic verb is replaced when reinstalling the menus. A successful modern installation removes the classic registry verb to avoid duplicate commands; choose **Add classic menu** if you want both.

Click **Remove Explorer menus** before deleting the app. If you move its folder, open the app from the new location and click **Add modern Explorer menu** again. It does not change your default PDF reader or require a service.

The published package is framework-dependent and requires the **.NET 10 Desktop Runtime for Windows x64**. The development machine already has this installed. Obtain the runtime from [Microsoft](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) on other machines.

For command-line use:

```powershell
.\CleanPdf.exe --clean "C:\Documents\report.pdf"
.\CleanPdf.exe --clean "C:\Documents\report.pdf" --all
.\CleanPdf.exe --install
.\CleanPdf.exe --install-classic
.\CleanPdf.exe --uninstall
```

Add `--quiet` to avoid windows and use the exit code (0 means success, 1 means an error). Multiple PDF paths are accepted. A batch continues after a file fails and returns 1 if any file failed. Because this is a Windows GUI executable, PowerShell should explicitly wait for a headless run:

```powershell
$process = Start-Process .\CleanPdf.exe -ArgumentList '--clean "C:\Documents\report.pdf" --quiet' -Wait -PassThru
$process.ExitCode
```

Build with the .NET 10 SDK from the repository root:

```powershell
dotnet restore CleanPdf.sln --configfile NuGet.Config
dotnet build CleanPdf.sln -c Release --no-restore
dotnet test CleanPdf.sln -c Release --no-restore
.\publish.ps1 -NoRestore
```

`publish.ps1` requires the Windows SDK (MakeAppx.exe). It publishes the app and x64 COM host, validates the complete manifest with the Windows SDK, builds the sparse identity MSIX, and creates the ZIP in `artifacts`. Pass `-MakeAppxPath` if the SDK is installed outside its usual location. Without `-NoRestore`, it restores first. NuGet packages are stored in the project-local `.packages` directory. NuGet auditing and warnings-as-errors remain enabled. PDFsharp is pinned to the MIT-licensed 6.2.4 release; `System.Security.Cryptography.Pkcs` is explicitly updated to 8.0.2 to fix the [moderate](https://github.com/advisories/GHSA-2fmv-rv2c-59x7) and [high](https://github.com/advisories/GHSA-846f-f764-76mx) advisories affecting its older transitive dependency.

GitHub Actions builds and tests Windows x64 on pushes to `main`, pull requests, and manual runs. Download the `CleanPdf-windows-x64` artifact from a successful run for:

- `CleanPdf-VERSION-windows-x64-portable.zip`: extract the complete folder and open the app.
- `CleanPdf-VERSION-windows-x64-portable-setup.exe`: a single EXE that extracts the same portable files to a folder you choose, without administrator rights, shortcuts, registry registration, or an uninstaller.
- `SHA256SUMS.txt`: hashes for both downloads.

Both packages require the .NET 10 Desktop Runtime. After extraction, add the Explorer menu from inside Clean PDF; the existing Developer Mode or trusted package-signing requirements apply. Before moving or deleting a folder registered with Explorer, remove its menus in the app first. CI verifies the PDF worker, validates the MSIX manifest, and silently extracts the portable EXE to compare every payload file with the published app. Test reports are uploaded separately.

To publish a GitHub Release, commit and push the repository and workflow, then push a matching version tag:

```powershell
git tag v1.2.1
git push origin v1.2.1
```

The tag must match the versions in the app project, shell-extension project, and identity manifest. `packaging\Get-ReleaseVersion.ps1` validates them and supplies versioned output paths, so the workflow and publish script need no hardcoded version changes. Tagged builds publish both downloads and checksums to GitHub Releases after all checks pass, using the built-in `GITHUB_TOKEN`; no release secret is needed. An existing release is not overwritten. Branch, PR, and manual builds upload workflow artifacts only.

To build the portable EXE locally, install Inno Setup 6.3 or later alongside the .NET 10 SDK and Windows SDK:

```powershell
.\packaging\build-installer.ps1
# Or, after publishing:
.\packaging\build-installer.ps1 -NoPublish
.\packaging\verify-installer.ps1
```

Pass `-IsccPath` to `build-installer.ps1` for a compiler outside the usual installation location. Distribution files are written to `artifacts\dist`. The supplied portable packages and identity MSIX are unsigned. Signing is a separate deployment step described in [packaging instructions](packaging/README.md).

The automated tests exercise real PDF save/reopen operations, annotation subtypes, forms and link preservation, all-annotation mode, Unicode paths, collision handling, concurrent output creation, locked/damaged/protected files, cancellation, and source integrity. A separate smoke test builds its input without PDFsharp and runs the published executable:

```powershell
# Python 3 plus Poppler tools (pdfinfo, pdftotext, pdftoppm) on PATH:
python tests/smoke_test.py --render
```

The smoke test retains its generated PDFs and images in `tmp\pdfs` for inspection. It does not require third-party Python packages. Add `--managed-host` to run the published `CleanPdf.dll` through `dotnet` in an automation session without a normal Windows profile; this verifies worker behavior without checking the executable's identity activation. The solution has 32 PDF tests and 28 shell/worker tests, including no-output results for unchanged files, native COM activation, actual Windows shell-item marshalling for two files, a 2,000-file handoff, per-file errors, temporary-request cleanup, argument validation, and consistency between binary and package identities. The manifest passed Windows SDK validation. Live package registration, identity-enabled executable launch, and Explorer-menu appearance remain unverified: the build session's temporary profile was rejected by Appx deployment (0x80073D19) and executable launch (1312), and desktop automation failed before the interactive check. The final worker smoke test uses `--managed-host`. Run menu setup from your normal Windows desktop session.

Source code is in `src\CleanPdf.Core` (PDF processing), `src\CleanPdf.App` (WinForms and menu setup), and `src\CleanPdf.ShellExtension` (the C# COM command). Package identity and deployment files are in `packaging`. See `THIRD-PARTY-NOTICES.md` and the packaged `licenses` folder for dependency notices.
