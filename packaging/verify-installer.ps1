$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$version = & (Join-Path $PSScriptRoot 'Get-ReleaseVersion.ps1')
$payloadDirectory = Join-Path $projectRoot "artifacts\release\CleanPdf-$version"
$installerPath = Join-Path $projectRoot "artifacts\dist\CleanPdf-$version-windows-x64-portable-setup.exe"
$destination = Join-Path $projectRoot ('tmp\installer-check-' + [guid]::NewGuid().ToString('N'))
$logPath = "$destination.log"
if (-not (Test-Path -LiteralPath $installerPath -PathType Leaf)) { throw 'Build the portable installer first.' }

$startInfo = [Diagnostics.ProcessStartInfo]::new($installerPath)
$startInfo.UseShellExecute = $false
foreach ($argument in @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=$destination", "/LOG=$logPath")) {
    $startInfo.ArgumentList.Add($argument)
}
$process = [Diagnostics.Process]::Start($startInfo)
try {
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Silent extraction failed ($($process.ExitCode)). See $logPath" }
}
finally { $process.Dispose() }

$payloadFiles = @(Get-ChildItem -LiteralPath $payloadDirectory -File -Recurse)
$extractedFiles = @(Get-ChildItem -LiteralPath $destination -File -Recurse)
if ($payloadFiles.Count -ne $extractedFiles.Count) { throw 'The extracted payload has unexpected or missing files.' }
foreach ($file in $payloadFiles) {
    $relativePath = [IO.Path]::GetRelativePath($payloadDirectory, $file.FullName)
    $extractedPath = Join-Path $destination $relativePath
    $expected = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    $actual = (Get-FileHash -LiteralPath $extractedPath -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw "Extracted file does not match the published payload: $relativePath" }
}
Write-Output "Portable EXE extracted and verified: $($payloadFiles.Count) files."
