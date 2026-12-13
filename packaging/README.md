# Windows 11 modern Explorer menu

Clean PDF 1.2 uses the approach described in [Microsoft's Windows 11 integration guidance](https://blogs.windows.com/windowsdeveloper/2021/07/19/extending-the-context-menu-and-share-dialog-in-windows-11/): `IExplorerCommand` plus package identity. The registration follows Microsoft's [packaged Explorer extension schema](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/desktop-to-uwp-extensions#specify-a-context-menu-handler-for-a-file-type) and [sparse package guidance](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/grant-identity-to-nonpackaged-apps).

The package identity is `CleanPdf.DesktopIntegration`, publisher `CN=CleanPdf`, application ID `CleanPdf`, architecture x64. The executable's embedded `msix` manifest binds to the same values. The class ID `B917B94B-E29A-4ED3-9B1D-3B54752A5018` identifies the C# Explorer command and appears in both package extensions. The server runs in a COM surrogate; it launches one `CleanPdf.exe --clean <path> <path> ...` with a literal argument list for all selected PDFs. Large selections are passed through `--selection-file` and a temporary JSON file under the current user's temp folder, removed by the worker after reading or by the COM command if launching fails. No `regsvr32`, machine-wide COM registration, or .NET runtime inside Explorer is required.

The classic menu uses an `ExplorerCommandHandler` registry value pointing to the same packaged command and `MultiSelectModel=Player`; it also receives the full selection instead of a static `%1` expansion. Installing the classic menu first ensures that the identity package is registered, so both menu options require Windows 11 x64. Choose only PDF files; mixed selections are hidden rather than partially processed. The worker reports per-file failures and continues cleaning the remaining selected PDFs.

Use the entire published app folder on Windows 11 x64 with the .NET 10 Desktop Runtime installed. Open `CleanPdf.exe` from your normal signed-in desktop session and click **Add modern Explorer menu**. Developer Mode must already be enabled for the supplied unsigned development package. The installer checks this setting; it never changes it, imports certificates, or modifies the default PDF association. After registration, keep the folder in place. If Explorer caches the old commands, sign out and back in when convenient; the installer does not restart Explorer automatically.

To run setup manually from an ordinary PowerShell window in the published app folder:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ModernMenu\Manage-ModernMenu.ps1 -Action Install
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ModernMenu\Manage-ModernMenu.ps1 -Action Status
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ModernMenu\Manage-ModernMenu.ps1 -Action Uninstall
```

The app uses 64-bit Windows PowerShell 5.1 for the OS Appx module. As in Microsoft's installer example, the execution-policy flag applies only to this helper process; it does not change persistent machine/user settings and cannot override Group Policy. [PowerShell policy documentation](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/about/about_execution_policies)

Successful setup replaces the classic Clean PDF registry verb. Removing menus in the app removes the identity package and the classic registry entry. Uninstallation does not delete PDFs or the app folder. If installing from a new folder fails, the script attempts to restore the previous loose development registration. Use the new folder's app to re-register after a move. Before updating to a future release, close Clean PDF and remove its modern menu; a loaded COM surrogate can hold the extension binary open until Windows releases it.

For deployment without Developer Mode, sign `ModernMenu\CleanPdf.Identity.msix` with a certificate whose subject is `CN=CleanPdf` and that Windows already trusts. Use your organization's normal signing process and Windows SDK SignTool, for example:

```powershell
# Select an already provisioned signing certificate by its thumbprint.
signtool.exe sign /fd SHA256 /sha1 YOUR_CERTIFICATE_THUMBPRINT .\ModernMenu\CleanPdf.Identity.msix
```

The installer detects a valid signature and uses `Add-AppxPackage -Path ... -ExternalLocation ...`. It rejects invalid or untrusted signatures. Certificates and private keys are not generated or bundled by this project. To use another publisher, update both `AppxManifest.xml` and the executable's `app.manifest`, plus the installer's publisher check, then rebuild. Package versions must increase for signed upgrades. Re-run ZIP creation after signing; `publish.ps1` creates a fresh unsigned identity package each time.

The Windows SDK validation build includes referenced files so MakeAppx can validate the manifest normally. The delivered identity MSIX contains only identity metadata and logos. Building that sparse package uses `/nv` as Microsoft documents, because its executable and COM DLL are intentionally external. The app ZIP includes those binaries under the root and `ShellExtension` folders, plus an `Assets` folder at the external location for application logos.

If registration fails with 0x80073D19 / "Failed to determine the type of current user's profile", or launching the identity-enabled executable fails with logon-session error 1312, use your normal logged-in Windows session instead of a sandbox, service, or temporary automation profile. Windows may also reject a blocked or remote install location; extract the ZIP into a writable local folder first. Installation errors are surfaced rather than reported as success. See Microsoft's [identity troubleshooting guidance](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/grant-identity-to-nonpackaged-apps#troubleshooting) for certificate, version, and deployment errors.

The GitHub Actions workflow packages this same folder as a portable ZIP and an Inno Setup self-extracting EXE. `portable.iss` uses `PrivilegesRequired=lowest` and `Uninstallable=no`, creates no shortcuts or installation registration, and leaves Explorer setup to the app. Its default destination is a versioned folder under the current user's Local AppData; the extraction wizard allows another location. The EXE does not include the .NET Desktop Runtime or enable Developer Mode. CI runs silent extraction and verifies all extracted file hashes before uploading distribution artifacts or creating a tagged GitHub Release.
