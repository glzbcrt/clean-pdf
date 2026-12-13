param([string]$Tag = '')

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
[xml]$appProject = Get-Content -LiteralPath (Join-Path $projectRoot 'src\CleanPdf.App\CleanPdf.App.csproj') -Raw
[xml]$shellProject = Get-Content -LiteralPath (Join-Path $projectRoot 'src\CleanPdf.ShellExtension\CleanPdf.ShellExtension.csproj') -Raw
[xml]$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ModernMenu\AppxManifest.xml') -Raw
$appVersion = @($appProject.Project.PropertyGroup.Version | Where-Object { $_ })
$shellVersion = @($shellProject.Project.PropertyGroup.Version | Where-Object { $_ })
if ($appVersion.Count -ne 1 -or $appVersion[0] -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') {
    throw 'CleanPdf.App must declare one numeric major.minor.patch Version.'
}
$version = [string]$appVersion[0]
if (@($version.Split('.') | Where-Object { [long]$_ -gt 65535 }).Count) {
    throw 'Version components must be between 0 and 65535 for the Windows package.'
}
if ($shellVersion.Count -ne 1 -or [string]$shellVersion[0] -ne $version -or $manifest.Package.Identity.Version -ne "$version.0") {
    throw 'App, shell extension, and identity package versions must match.'
}
if ($Tag -and $Tag -cne "v$version") {
    throw "Release tag '$Tag' must match the application version: v$version."
}
Write-Output $version
