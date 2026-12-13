param([switch]$NoPublish, [string]$IsccPath)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$version = & (Join-Path $PSScriptRoot 'Get-ReleaseVersion.ps1')
$publishDirectory = Join-Path $projectRoot "artifacts\release\CleanPdf-$version"
$outputDirectory = Join-Path $projectRoot 'artifacts\dist'

if (-not $NoPublish) {
    & (Join-Path $projectRoot 'publish.ps1')
}
foreach ($relativePath in @('CleanPdf.exe', 'CleanPdf.runtimeconfig.json', 'Assets\CleanPdf.ico',
    'ShellExtension\CleanPdf.ShellExtension.comhost.dll', 'ModernMenu\CleanPdf.Identity.msix')) {
    if (-not (Test-Path -LiteralPath (Join-Path $publishDirectory $relativePath) -PathType Leaf)) {
        throw "Published app is incomplete: $relativePath. Run publish.ps1 first."
    }
}
if (-not $IsccPath) {
    $compiler = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($compiler) { $IsccPath = $compiler.Source }
    else {
        $IsccPath = @(
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
            (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
        ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    }
}
if (-not $IsccPath -or -not (Test-Path -LiteralPath $IsccPath -PathType Leaf)) {
    throw 'Inno Setup 6.3 or later is required. Pass -IsccPath or use the GitHub Actions Windows build.'
}

New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
& $IsccPath "/DAppVersion=$version" "/DSourceDir=$publishDirectory" "/DOutputDir=$outputDirectory" (Join-Path $PSScriptRoot 'portable.iss')
if ($LASTEXITCODE -ne 0) { throw 'Portable installer compilation failed.' }
$setupPath = Join-Path $outputDirectory "CleanPdf-$version-windows-x64-portable-setup.exe"
if (-not (Test-Path -LiteralPath $setupPath -PathType Leaf)) { throw 'The installer compiler did not produce the expected executable.' }
$archivePath = Join-Path $outputDirectory "CleanPdf-$version-windows-x64-portable.zip"
Compress-Archive -Path (Join-Path $publishDirectory '*') -DestinationPath $archivePath -Force
$checksums = foreach ($path in @($setupPath, $archivePath)) {
    $hash = Get-FileHash -LiteralPath $path -Algorithm SHA256
    '{0} *{1}' -f $hash.Hash.ToLowerInvariant(), [IO.Path]::GetFileName($path)
}
$checksums | Set-Content -LiteralPath (Join-Path $outputDirectory 'SHA256SUMS.txt') -Encoding ascii
Write-Output "Portable installer: $setupPath"
Write-Output "Portable ZIP: $archivePath"
