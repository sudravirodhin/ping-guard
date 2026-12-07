[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

Write-Host '=== 1. Build (AnyCPU) ==='
& (Join-Path $root 'build.ps1')
$exe = Join-Path $root 'dist\PingGuard.exe'

$arch = [System.Reflection.AssemblyName]::GetAssemblyName($exe).ProcessorArchitecture.ToString()
if ($arch -ne 'MSIL') {
    throw "Expected ProcessorArchitecture=MSIL (AnyCPU), got $arch"
}
Write-Host "PASS: AnyCPU metadata verified ($arch)"

Write-Host '=== 2. --help ==='
$helpOut = (& $exe --help | Out-String)
if ($LASTEXITCODE -ne 0) { throw "--help failed ($LASTEXITCODE)" }
if ($helpOut -notmatch '--self-test' -or $helpOut -notmatch '--status' -or
    $helpOut -notmatch '--silence-chrome' -or $helpOut -notmatch '--restore-chrome' -or
    $helpOut -notmatch '--clear-chrome-tray') {
    throw '--help output missing expected flags'
}
Write-Host 'PASS: --help'

Write-Host '=== 3. --version ==='
$verOut = (& $exe --version | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw "--version failed ($LASTEXITCODE)" }
if ($verOut -notmatch '^PingGuard 1\.0\.1 \(') {
    throw "Unexpected --version output: $verOut"
}
Write-Host "PASS: --version ($verOut)"

Write-Host '=== 4. --status ==='
$statusOut = (& $exe --status | Out-String)
if ($LASTEXITCODE -ne 0) { throw "--status failed ($LASTEXITCODE)`n$statusOut" }
if ($statusOut -notmatch 'WPN DB Read:\s+OK' -or $statusOut -notmatch 'Chrome') {
    throw "Unexpected --status output:`n$statusOut"
}
Write-Host 'PASS: --status'

Write-Host '=== 5. --self-test ==='
$selfOut = (& $exe --self-test | Out-String)
if ($LASTEXITCODE -ne 0) { throw "--self-test failed ($LASTEXITCODE)`n$selfOut" }
if ($selfOut -notmatch 'ALL SELF-TESTS PASSED\.') {
    throw "Expected ALL SELF-TESTS PASSED., got:`n$selfOut"
}
Write-Host 'PASS: --self-test'

Write-Host '=== 6. Config serialization & reload smoke test (isolated TEMP APPDATA) ==='
$tmpAppData = Join-Path $env:TEMP ("pingguard-test-" + [guid]::NewGuid().ToString('N'))
New-Item -Path $tmpAppData -ItemType Directory -Force | Out-Null
$origAppData = $env:APPDATA
try {
    $env:APPDATA = $tmpAppData
    $null = (& $exe --check-config | Out-String)
    if ($LASTEXITCODE -ne 0) { throw "--check-config (create) failed in isolated APPDATA ($LASTEXITCODE)" }
    $cfgPath = Join-Path $tmpAppData 'PingGuard\config.json'
    if (-not (Test-Path -LiteralPath $cfgPath -PathType Leaf)) {
        throw "Expected config.json at $cfgPath"
    }
    $rawCfg = Get-Content -LiteralPath $cfgPath -Raw
    if (($rawCfg -split "\r?\n").Count -lt 10 -or $rawCfg -notmatch '"AllowedOrigins": \[\]' -or
        $rawCfg -notmatch '"AllowAllChromeSites": true' -or $rawCfg -notmatch '"AutoClearWindowsNotification": true') {
        throw "Expected indented public default config.json, got:`n$rawCfg"
    }
    $cfg = $rawCfg | ConvertFrom-Json
    if (-not $cfg.AllowAllChromeSites -or $cfg.AllowedOrigins.Count -ne 0 -or
        -not $cfg.AutoClearWindowsNotification -or
        $cfg.CoalesceWindowSec -ne 10 -or $cfg.PromptRepeatIntervalSec -ne 90) {
        throw "Unexpected config defaults: AllowAll=$($cfg.AllowAllChromeSites) Coalesce=$($cfg.CoalesceWindowSec) PromptRepeat=$($cfg.PromptRepeatIntervalSec)"
    }
    $null = (& $exe --check-config | Out-String)
    if ($LASTEXITCODE -ne 0) { throw "--check-config (reload) failed in isolated APPDATA ($LASTEXITCODE)" }
    Write-Host 'PASS: config write & reload round-trip'
}
finally {
    $env:APPDATA = $origAppData
    Remove-Item -LiteralPath $tmpAppData -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host '=== 7. 32-bit (x86 WOW64) build & smoke test ==='
$tmpX86Dir = Join-Path $env:TEMP ("pingguard-x86-" + [guid]::NewGuid().ToString('N'))
$tmpX86AppData = Join-Path $tmpX86Dir 'appdata'
$tmpX86Exe = Join-Path $tmpX86Dir 'PingGuard.x86.exe'
New-Item -Path $tmpX86AppData -ItemType Directory -Force | Out-Null
$origAppData = $env:APPDATA
try {
    & (Join-Path $root 'build.ps1') -Platform x86 -OutPath $tmpX86Exe
    $x86Arch = [System.Reflection.AssemblyName]::GetAssemblyName($tmpX86Exe).ProcessorArchitecture.ToString()
    if ($x86Arch -ne 'X86') {
        throw "Expected X86 build architecture, got $x86Arch"
    }

    $x86VerOut = (& $tmpX86Exe --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { throw "x86 --version failed ($LASTEXITCODE)" }
    if ($x86VerOut -notmatch '32-bit') {
        throw "Expected 32-bit in x86 --version output, got: $x86VerOut"
    }

    $x86StatusOut = (& $tmpX86Exe --status | Out-String)
    if ($LASTEXITCODE -ne 0 -or $x86StatusOut -notmatch 'WPN DB Read:\s+OK') {
        throw "x86 --status failed ($LASTEXITCODE)`n$x86StatusOut"
    }

    $x86SelfOut = (& $tmpX86Exe --self-test | Out-String)
    if ($LASTEXITCODE -ne 0 -or $x86SelfOut -notmatch 'ALL SELF-TESTS PASSED\.') {
        throw "x86 --self-test failed ($LASTEXITCODE)`n$x86SelfOut"
    }

    $env:APPDATA = $tmpX86AppData
    $null = (& $tmpX86Exe --check-config | Out-String)
    if ($LASTEXITCODE -ne 0) { throw "x86 --check-config failed ($LASTEXITCODE)" }
    Write-Host "PASS: 32-bit WOW64 smoke test ($x86VerOut)"
}
finally {
    $env:APPDATA = $origAppData
    Remove-Item -LiteralPath $tmpX86Dir -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host 'ALL SMOKE TESTS PASSED.'
