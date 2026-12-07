[CmdletBinding()]
param(
    [switch]$Install,
    [string]$InstallDir = (Join-Path $env:USERPROFILE '.local\bin'),
    [ValidateSet('anycpu', 'x64', 'x86')]
    [string]$Platform = 'anycpu',
    [string]$OutPath = '',
    [string]$CscPath = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($CscPath)) {
    $candidates = @(
        'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe',
        'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            $CscPath = $candidate
            break
        }
    }
}

if ([string]::IsNullOrWhiteSpace($CscPath) -or -not (Test-Path -LiteralPath $CscPath -PathType Leaf)) {
    throw 'C# compiler (csc.exe v4.0.30319) not found.'
}

if ([string]::IsNullOrWhiteSpace($OutPath)) {
    $distDir = Join-Path $root 'dist'
    if (-not (Test-Path -LiteralPath $distDir -PathType Container)) {
        New-Item -Path $distDir -ItemType Directory -Force | Out-Null
    }
    $outExe = Join-Path $distDir 'PingGuard.exe'
}
else {
    $outExe = $OutPath
    $outParent = Split-Path -Parent $outExe
    if (-not [string]::IsNullOrWhiteSpace($outParent) -and -not (Test-Path -LiteralPath $outParent -PathType Container)) {
        New-Item -Path $outParent -ItemType Directory -Force | Out-Null
    }
}

$manifest = Join-Path $root 'src\app.manifest'
$sources = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
if (-not $sources -or $sources.Count -eq 0) {
    throw 'No .cs source files found under src\.'
}

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    "/platform:$Platform",
    '/optimize+',
    '/warn:4',
    '/warnaserror+',
    "/win32manifest:$manifest",
    "/out:$outExe",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Xml.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Runtime.Serialization.dll'
) + $sources

& $CscPath @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

$fi = Get-Item -LiteralPath $outExe
Write-Host ("Built {0} [{1}] ({2:N1} KB)" -f $fi.FullName, $Platform, ($fi.Length / 1KB))

if ($Install) {
    if (-not (Test-Path -LiteralPath $InstallDir -PathType Container)) {
        New-Item -Path $InstallDir -ItemType Directory -Force | Out-Null
    }
    $targetExe = Join-Path $InstallDir 'PingGuard.exe'
    Copy-Item -LiteralPath $outExe -Destination $targetExe -Force
    Write-Host "Installed $targetExe"
}
