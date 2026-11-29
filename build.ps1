<#
.SYNOPSIS
    Builds AirBridge.exe from the files in src\.

.DESCRIPTION
    Uses the C# compiler that ships with Windows (.NET Framework 4.x), so nothing needs to
    be installed. The Bluetooth audio API comes from Windows' own metadata files.
    The first build also creates src\AirBridge.ico by asking the app to draw its icon.
    Pass -Package to also make dist\AirBridge.zip for sharing.
#>
[CmdletBinding()]
param([switch]$Package)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path "$fw\csc.exe")) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$winmd = Join-Path $env:WINDIR 'System32\WinMetadata'

$references = @(
    "$fw\System.Runtime.WindowsRuntime.dll", "$fw\System.Runtime.dll", "$fw\System.Threading.Tasks.dll",
    "$winmd\Windows.Foundation.winmd", "$winmd\Windows.Media.winmd", "$winmd\Windows.Devices.winmd",
    "$fw\WPF\PresentationFramework.dll", "$fw\WPF\PresentationCore.dll", "$fw\WPF\WindowsBase.dll", "$fw\System.Xaml.dll",
    'System.Windows.Forms.dll', 'System.Drawing.dll', 'System.Core.dll'
) | ForEach-Object { "/reference:$_" }
$sources = Get-ChildItem (Join-Path $here 'src\*.cs') | ForEach-Object { $_.FullName }
$exe = Join-Path $here 'AirBridge.exe'
$icon = Join-Path $here 'src\AirBridge.ico'

function Invoke-Compiler([string[]]$Extra) {
    & "$fw\csc.exe" /nologo /target:winexe /optimize+ /warn:0 "/out:$exe" @references @Extra @sources
    if ($LASTEXITCODE -ne 0) { throw 'The build failed (see the errors above).' }
}

# A running AirBridge.exe can't be overwritten (though it can be moved aside first).
if (Test-Path $exe) {
    try { [IO.File]::Open($exe, 'Open', 'ReadWrite', 'None').Close() }
    catch { throw 'AirBridge is running. Quit it from the tray icon first, then build again.' }
}

if (-not (Test-Path $icon)) {
    Write-Host 'Drawing the app icon...'
    Invoke-Compiler @()
    Start-Process $exe -ArgumentList '--write-icon', "`"$icon`"" -Wait
}
Invoke-Compiler @("/win32icon:$icon", "/win32manifest:$(Join-Path $here 'src\app.manifest')")
Write-Host "Built $exe" -ForegroundColor Green

if ($Package) {
    $dist = Join-Path $here 'dist'
    $stage = Join-Path $dist 'AirBridge'
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Copy-Item $exe $stage
    Copy-Item (Join-Path $here 'Start here.txt') $stage
    $zip = Join-Path $dist 'AirBridge.zip'
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
    Remove-Item $stage -Recurse -Force
    Write-Host "Packaged $zip" -ForegroundColor Green

    # The installer, if Inno Setup 6 is installed (winget install JRSoftware.InnoSetup).
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) {
        Write-Host 'Inno Setup 6 not found, so no installer was made (winget install JRSoftware.InnoSetup).' -ForegroundColor Yellow
    }
    else {
        $installer = Join-Path $here 'installer'
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $installer 'make-images.ps1') -Exe $exe -OutDir $installer
        $version = (Get-Item $exe).VersionInfo.ProductVersion
        & $iscc /Q "/DAppVersion=$version" (Join-Path $installer 'AirBridge.iss')
        if ($LASTEXITCODE -ne 0) { throw 'The installer build failed (see the errors above).' }
        Write-Host "Packaged $(Join-Path $dist 'AirBridge-Setup.exe')" -ForegroundColor Green
    }

    Get-ChildItem $dist -File | ForEach-Object {
        Write-Host ("SHA-256  {0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name)
    }
}
