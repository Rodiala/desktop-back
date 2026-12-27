param(
    [string]$Version = "1.0.0",
    [switch]$Installer
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root "dist"
$outExe = Join-Path $dist "DesktopBack.exe"
$icon = Join-Path $root "assets\desktop-back.ico"
$srcDir = Join-Path $root "src"

New-Item -ItemType Directory -Force -Path $dist | Out-Null

$cscCandidates = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw "csc.exe (.NET Framework 4.x) not found."
}

$sources = Get-ChildItem -Path $srcDir -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }
if (-not $sources) {
    throw "No .cs files found in $srcDir"
}

$numericPart = ($Version -split "-", 2)[0] -split "\+", 2 | Select-Object -First 1
if ($numericPart -notmatch "^\d+(\.\d+){0,3}$") {
    throw "Invalid version '$Version'. Expected semantic or numeric version such as 1.0.0 or 1.2.0-beta.1."
}
$parts = @($numericPart.Split("."))
while ($parts.Count -lt 4) { $parts += "0" }
$winVersion = ($parts[0..3] -join ".")
$infoVersion = $Version.Replace('"', '\"')
$verFile = Join-Path $dist "AssemblyVersion.generated.cs"
$verSource = @"
using System.Reflection;
[assembly: AssemblyVersion("$winVersion")]
[assembly: AssemblyFileVersion("$winVersion")]
[assembly: AssemblyInformationalVersion("$infoVersion")]
"@
Set-Content -Path $verFile -Value $verSource -Encoding UTF8

try {
    $cscArgs = @(
        "/nologo",
        "/target:winexe",
        "/optimize+",
        "/warnaserror+",
        "/win32icon:$icon",
        "/out:$outExe"
    ) + $sources + $verFile

    & $csc $cscArgs
    if ($LASTEXITCODE -ne 0) {
        throw "csc.exe failed with exit code $LASTEXITCODE"
    }
}
finally {
    Remove-Item -Path $verFile -Force -ErrorAction SilentlyContinue
}

Write-Host "Built: $outExe ($((Get-Item $outExe).Length) bytes)"

if ($Installer) {
    $isccCmd = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    $isccCandidates = @(
        $(if ($isccCmd) { $isccCmd.Source }),
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    ) | Where-Object { $_ -and (Test-Path $_) }
    $iscc = $isccCandidates | Select-Object -First 1
    if (-not $iscc) {
        throw "Inno Setup 6 (ISCC.exe) not found."
    }

    $iss = Join-Path $root "installer\desktop-back.iss"
    & $iscc "/DMyAppVersion=$Version" $iss
    if ($LASTEXITCODE -ne 0) {
        throw "ISCC.exe failed with exit code $LASTEXITCODE"
    }

    $setup = Join-Path $dist "DesktopBack-Setup-$Version.exe"
    if (Test-Path $setup) {
        $sha = [System.Security.Cryptography.SHA256]::Create()
        $stream = [System.IO.File]::OpenRead($setup)
        try {
            $hash = [System.BitConverter]::ToString($sha.ComputeHash($stream)).Replace("-", "").ToLower()
        }
        finally {
            $stream.Dispose()
            $sha.Dispose()
        }
        Write-Host "Built: $setup ($((Get-Item $setup).Length) bytes, sha256=$hash)"
    }
}
