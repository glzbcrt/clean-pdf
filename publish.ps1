param([switch]$NoRestore, [string]$MakeAppxPath)

$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$version = & (Join-Path $projectRoot 'packaging\Get-ReleaseVersion.ps1')
$publishDirectory = Join-Path $projectRoot "artifacts\release\CleanPdf-$version"
$archivePath = Join-Path $projectRoot 'artifacts\CleanPdf-windows-x64.zip'

Push-Location -LiteralPath $projectRoot
try {
    if (-not $NoRestore) {
        & dotnet restore CleanPdf.sln --configfile NuGet.Config
        if ($LASTEXITCODE -ne 0) { throw 'Package restore failed.' }
    }
    & dotnet publish src/CleanPdf.App/CleanPdf.App.csproj -c Release --no-restore --self-contained false -o $publishDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    & dotnet publish src/CleanPdf.ShellExtension/CleanPdf.ShellExtension.csproj -c Release --no-restore --self-contained false -o (Join-Path $publishDirectory 'ShellExtension')
    if ($LASTEXITCODE -ne 0) { throw 'Shell extension publish failed.' }

    Copy-Item -LiteralPath (Join-Path $projectRoot 'packaging\ModernMenu') -Destination $publishDirectory -Recurse -Force
    # Sparse application logos resolve against ExternalLocation, while the
    # package-level StoreLogo also remains in the identity package itself.
    Copy-Item -LiteralPath (Join-Path $projectRoot 'packaging\ModernMenu\Assets') -Destination $publishDirectory -Recurse -Force
    # Keep the packaged README's relative logo references available as well.
    Copy-Item -LiteralPath (Join-Path $projectRoot 'assets') -Destination $publishDirectory -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $projectRoot 'screenshots') -Destination $publishDirectory -Recurse -Force
    if (-not $MakeAppxPath) {
        $sdkBinDirectory = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
        $MakeAppxPath = Get-ChildItem -LiteralPath $sdkBinDirectory -Directory |
            Where-Object { $_.Name -match '^10\.0\.\d+\.0$' } |
            Sort-Object { [version]$_.Name } -Descending |
            ForEach-Object { Join-Path $_.FullName 'x64\makeappx.exe' } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
            Select-Object -First 1
    }
    if (-not $MakeAppxPath -or -not (Test-Path -LiteralPath $MakeAppxPath -PathType Leaf)) {
        throw 'Windows SDK MakeAppx.exe is required to build and validate the modern menu package. Install the Windows SDK or pass -MakeAppxPath.'
    }
    $stagingDirectory = Join-Path $projectRoot ('tmp\identity-packaging\' + [guid]::NewGuid().ToString('N'))
    $validationDirectory = Join-Path $stagingDirectory 'validation'
    $identityDirectory = Join-Path $stagingDirectory 'identity'
    New-Item -ItemType Directory -Force -Path $validationDirectory, $identityDirectory | Out-Null
    foreach ($directory in @($validationDirectory, $identityDirectory)) {
        Copy-Item -LiteralPath (Join-Path $projectRoot 'packaging\ModernMenu\AppxManifest.xml') -Destination $directory
        Copy-Item -LiteralPath (Join-Path $projectRoot 'packaging\ModernMenu\Assets') -Destination $directory -Recurse
    }
    Copy-Item -LiteralPath (Join-Path $publishDirectory 'CleanPdf.exe') -Destination $validationDirectory
    Copy-Item -LiteralPath (Join-Path $publishDirectory 'ShellExtension') -Destination $validationDirectory -Recurse
    # Validate the complete manifest with all referenced binaries present. The
    # sparse package then omits the binaries, which live at ExternalLocation.
    & $MakeAppxPath pack /o /d $validationDirectory /p (Join-Path $stagingDirectory 'validation.msix')
    if ($LASTEXITCODE -ne 0) { throw 'The identity manifest failed Windows SDK validation.' }
    & $MakeAppxPath pack /o /nv /d $identityDirectory /p (Join-Path $publishDirectory 'ModernMenu\CleanPdf.Identity.msix')
    if ($LASTEXITCODE -ne 0) { throw 'Identity package creation failed.' }

    Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination $publishDirectory
    Copy-Item -LiteralPath (Join-Path $projectRoot 'LICENSE') -Destination $publishDirectory
    Copy-Item -LiteralPath (Join-Path $projectRoot 'THIRD-PARTY-NOTICES.md') -Destination $publishDirectory
    $packagingDocsDirectory = Join-Path $publishDirectory 'packaging'
    New-Item -ItemType Directory -Force -Path $packagingDocsDirectory | Out-Null
    Copy-Item -LiteralPath (Join-Path $projectRoot 'packaging\README.md') -Destination $packagingDocsDirectory
    $licenseDirectory = Join-Path $publishDirectory 'licenses'
    New-Item -ItemType Directory -Force -Path $licenseDirectory | Out-Null
    $packageVersions = @{
        'microsoft.extensions.logging.abstractions' = '8.0.3'
        'microsoft.extensions.dependencyinjection.abstractions' = '8.0.2'
        'system.security.cryptography.pkcs' = '8.0.2'
    }
    foreach ($packageName in $packageVersions.Keys) {
        $packageDirectory = Join-Path $projectRoot ('.packages\' + $packageName + '\' + $packageVersions[$packageName])
        foreach ($noticeName in @('LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')) {
            $noticePath = Join-Path $packageDirectory $noticeName
            if (Test-Path -LiteralPath $noticePath) {
                Copy-Item -LiteralPath $noticePath -Destination (Join-Path $licenseDirectory ($packageName + '-' + $noticeName))
            }
        }
    }
    Copy-Item -LiteralPath (Join-Path $projectRoot 'THIRD-PARTY-NOTICES.md') -Destination (Join-Path $licenseDirectory 'PDFsharp-MIT.md')
    Compress-Archive -Path (Join-Path $publishDirectory '*') -DestinationPath $archivePath -Force
    Write-Output "App: $(Join-Path $publishDirectory 'CleanPdf.exe')"
    Write-Output "ZIP: $archivePath"
}
finally {
    Pop-Location
}
