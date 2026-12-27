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

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/warnaserror+",
    "/win32icon:$icon",
    "/out:$outExe"
) + $sources

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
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
