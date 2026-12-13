#requires -Version 5.1
param(
    [ValidateSet('Install', 'Uninstall', 'Status')]
    [string]$Action = 'Install'
)

$ErrorActionPreference = 'Stop'
$packageName = 'CleanPdf.DesktopIntegration'
$publisher = 'CN=CleanPdf'
$appDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$manifestPath = Join-Path $PSScriptRoot 'AppxManifest.xml'
$msixPath = Join-Path $PSScriptRoot 'CleanPdf.Identity.msix'

try {
    if (-not [Environment]::Is64BitProcess -or [Environment]::OSVersion.Version.Build -lt 22000) {
        throw 'The modern Explorer menu requires Windows 11 x64 and 64-bit Windows PowerShell.'
    }
    Import-Module Appx -ErrorAction Stop
    $packages = @(Get-AppxPackage -Name $packageName | Where-Object { $_.Publisher -eq $publisher })

    if ($Action -eq 'Status') {
        [pscustomobject]@{ Installed = ($packages.Count -gt 0); Message = '' } | ConvertTo-Json -Compress
        exit 0
    }
    if ($Action -eq 'Uninstall') {
        foreach ($package in $packages) { Remove-AppxPackage -Package $package.PackageFullName }
        [pscustomobject]@{ Installed = $false; Message = 'Modern Explorer menu removed.' } | ConvertTo-Json -Compress
        exit 0
    }

    foreach ($required in @('CleanPdf.exe', 'ShellExtension\CleanPdf.ShellExtension.comhost.dll',
        'ShellExtension\CleanPdf.ShellExtension.dll', 'ShellExtension\CleanPdf.ShellExtension.runtimeconfig.json',
        'Assets\StoreLogo.png', 'Assets\Square44x44Logo.png', 'Assets\Square150x150Logo.png')) {
        if (-not (Test-Path -LiteralPath (Join-Path $appDirectory $required) -PathType Leaf)) {
            throw "The app package is incomplete: $required is missing. Extract the entire release ZIP first."
        }
    }
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw 'The package manifest is missing.' }
    [xml]$manifest = Get-Content -LiteralPath $manifestPath -Raw
    if ($manifest.Package.Identity.Name -ne $packageName -or $manifest.Package.Identity.Publisher -ne $publisher) {
        throw 'The package identity does not match this installer.'
    }

    # Prefer a signed identity package for deployment. Development registration does
    # not create certificates, change trust stores, or enable Developer Mode.
    $useSignedPackage = $false
    if (Test-Path -LiteralPath $msixPath -PathType Leaf) {
        $signature = Get-AuthenticodeSignature -LiteralPath $msixPath
        if ($signature.Status -eq 'Valid') { $useSignedPackage = $true }
        elseif ($signature.Status -ne 'NotSigned') {
            throw "The identity package signature is not trusted or valid ($($signature.Status)). Use a correctly signed package trusted by Windows."
        }
    }
    if (-not $useSignedPackage) {
        $developerMode = Get-ItemPropertyValue -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' `
            -Name AllowDevelopmentWithoutDevLicense -ErrorAction SilentlyContinue
        if ($developerMode -ne 1) {
            throw 'Local registration requires Developer Mode already enabled in Windows Settings, or a signed identity package trusted by Windows. This installer does not change Developer Mode or certificate trust.'
        }
    }

    $sameLocation = $packages.Count -eq 1 -and $packages[0].IsDevelopmentMode -and
        $packages[0].Version -eq [version]$manifest.Package.Identity.Version -and
        [string]::Equals([IO.Path]::GetFullPath($packages[0].InstallLocation).TrimEnd('\'),
            [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)
    # Signed packages are upgraded by the deployment service. Loose development
    # registrations must be removed first when moving to a different app folder.
    $removedPackages = @()
    if (-not $useSignedPackage -and -not $sameLocation) {
        foreach ($package in $packages) {
            Remove-AppxPackage -Package $package.PackageFullName
            $removedPackages += $package
        }
    }
    try {
        if ($useSignedPackage) {
            Add-AppxPackage -Path $msixPath -ExternalLocation $appDirectory
        }
        elseif (-not $sameLocation) {
            Add-AppxPackage -Register -Path $manifestPath -ExternalLocation $appDirectory
        }
    }
    catch {
        $deploymentError = $_
        # Restore a previous loose registration if deployment from the new location fails.
        foreach ($previous in $removedPackages) {
            $previousManifest = Join-Path $previous.InstallLocation 'AppxManifest.xml'
            if ($previous.IsDevelopmentMode -and (Test-Path -LiteralPath $previousManifest)) {
                try {
                    Add-AppxPackage -Register -Path $previousManifest -ExternalLocation ([IO.Path]::GetFullPath((Join-Path $previous.InstallLocation '..')))
                }
                catch { [Console]::Error.WriteLine("Previous registration could not be restored: $($_.Exception.Message)") }
            }
        }
        throw $deploymentError
    }
    $registered = @(Get-AppxPackage -Name $packageName | Where-Object { $_.Publisher -eq $publisher })
    if ($registered.Count -eq 0) { throw 'Windows did not confirm the package registration.' }

    # Avoid showing both the old registry verb and the new packaged verb.
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree('Software\Classes\SystemFileAssociations\.pdf\shell\CleanPdf', $false)
    [pscustomobject]@{
        Installed = $true
        Message = 'Modern Explorer menu added. Select one or more PDFs and choose Clean PDF annotations to clean them in one window. If Windows caches the old menu, sign out and back in. Keep this app folder in place.'
    } | ConvertTo-Json -Compress
}
catch {
    $message = $_.Exception.Message
    if ($message -match '80073D19|type of current user.s profile') {
        $message = 'Windows could not access the signed-in user profile. Open CleanPdf.exe from Explorer in your normal Windows desktop session and try again.' + [Environment]::NewLine + $message
    }
    [Console]::Error.WriteLine($message)
    exit 1
}
