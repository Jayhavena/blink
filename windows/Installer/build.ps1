#Requires -Version 5.1
<#
Build both the portable offline ZIP and the per-user Inno Setup installer.
Use on Windows with the .NET 10 SDK and Inno Setup 6.3+ installed.
Output MUST be a new directory; no user data/records are ever read.
#>
[CmdletBinding()]
param(
    [string]$Iscc,
    [string]$PublicCloudDefaults,
    [string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('Blink-release-' + [Guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
$trial = Join-Path $PSScriptRoot '..\Trial\Trial.csproj'
$version = ([xml](Get-Content -LiteralPath $trial -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Trial.csproj must supply a numeric release version.' }

if (-not $Iscc) {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { $Iscc = $cmd.Source }
    else {
        $Iscc = @($env:LOCALAPPDATA, ${env:ProgramFiles(x86)}, $env:ProgramFiles) |
            Where-Object { $_ } | ForEach-Object {
                Join-Path $_ 'Programs\Inno Setup 6\ISCC.exe'
                Join-Path $_ 'Inno Setup 6\ISCC.exe'
                Join-Path $_ 'Programs\Inno Setup 7\ISCC.exe'
                Join-Path $_ 'Inno Setup 7\ISCC.exe'
            } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    }
}
if (-not $Iscc -or -not (Test-Path -LiteralPath $Iscc -PathType Leaf)) {
    throw 'Inno Setup 6.3+ is required. Install it from jrsoftware.org and pass -Iscc if needed.'
}
if (Test-Path -LiteralPath $OutputDirectory) {
    throw 'Choose a new output directory to prevent mixing old files with this release.'
}
$root = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$payload = Join-Path $root 'payload'

& dotnet run --project (Join-Path $PSScriptRoot '..\Checks') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Core checks failed.' }
& dotnet publish $trial -c Release -r win-x64 --self-contained true -p:DebugType=None -o $payload
if ($LASTEXITCODE -ne 0) { throw 'Windows publish failed.' }
# These values are the same public browser client settings, never a service key.
# Omitted by default; the app only reads this file when the user opens account settings.
if ($PublicCloudDefaults) {
    $cfg = Get-Content -LiteralPath $PublicCloudDefaults -Raw | ConvertFrom-Json
    if (@($cfg.PSObject.Properties).Count -ne 2 -or
        $cfg.Project -notmatch '^https://[a-z0-9-]+\.supabase\.co$' -or
        $cfg.PublicKey -cnotmatch '^sb_publishable_[A-Za-z0-9_-]{10,512}$') {
        throw 'Invalid public cloud defaults; never use service keys.'
    }
    @{ Project = $cfg.Project; PublicKey = $cfg.PublicKey } | ConvertTo-Json -Compress |
        Set-Content -LiteralPath (Join-Path $payload 'blink-cloud-defaults.json') -Encoding UTF8
}

$required = @('BlinkTrial.exe', 'BlinkTrial.dll', 'Core.dll', 'BlinkTrial.deps.json', 'BlinkTrial.runtimeconfig.json',
    'PresentationFramework.dll', 'PresentationCore.dll', 'WindowsBase.dll', 'System.Windows.Forms.dll',
    'hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll', 'wpfgfx_cor3.dll', 'README.md', 'SYNC.md', 'Lucide-LICENSE.txt')
foreach ($name in $required) {
    $file = Join-Path $payload $name
    if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -le 0) {
        throw "Missing or empty publish file: $name"
    }
}
$forbidden = Get-ChildItem -LiteralPath $payload -Recurse -File | Where-Object {
    $_.Name -like '*.draft' -or $_.Name -eq 'desktop.json' -or $_.Name -eq 'local.json' -or
    $_.Name -like 'trial-*.json' -or $_.Name -eq 'account.json' -or $_.Name -eq 'session.json' -or
    $_.Name -like '*.pfx' -or $_.Name -like '*.p12' -or $_.Name -like '*.jks' -or
    $_.Name -like '*.keystore' -or $_.Name -like '.env*'
}
if ($forbidden) { throw 'Unexpected user data or secret-like file in publish payload.' }

$zip = Join-Path $root "Blink-$version-Offline-win-x64.zip"
Compress-Archive -Path (Join-Path $payload '*') -DestinationPath $zip
& $Iscc "/DBlinkVersion=$version" "/DPublishDir=$payload" "/DInstallerOutputDir=$root" (Join-Path $PSScriptRoot 'Blink.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
$setup = Join-Path $root "Blink-$version-Setup-win-x64.exe"
if (-not (Test-Path -LiteralPath $setup -PathType Leaf) -or (Get-Item -LiteralPath $setup).Length -le 0) {
    throw 'Installer output missing.'
}
Get-FileHash -Algorithm SHA256 -LiteralPath $setup, $zip
Write-Host "Release candidates: $root (unsigned; test on Windows before distribution)"
