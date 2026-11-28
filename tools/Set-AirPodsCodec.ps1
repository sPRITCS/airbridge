<#
.SYNOPSIS
    Switches the Bluetooth audio codec Windows uses between AAC (Windows' default) and SBC.

.DESCRIPTION
    Sets HKLM\SYSTEM\CurrentControlSet\Services\BthA2dp\Parameters\BluetoothAacEnable to 0
    for SBC, or removes it to go back to Windows' default (AAC), then restarts the PC's
    Bluetooth adapter so the change takes effect. Needs administrator rights and asks for
    them. Everything on Bluetooth disconnects for a few seconds; the AirPods reconnect by
    themselves, and AirBridge reconnects the phone.

    This affects every Bluetooth audio device on this PC, not only the AirPods.

.PARAMETER Codec
    AAC (Windows' default) or SBC.

.EXAMPLE
    .\Set-AirPodsCodec.ps1 -Codec AAC     # undo: back to Windows' default
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('AAC', 'SBC')][string]$Codec)

$key = 'HKLM:\SYSTEM\CurrentControlSet\Services\BthA2dp\Parameters'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    Write-Host 'Asking Windows for administrator rights (approve the prompt)...'
    try {
        $child = Start-Process powershell.exe -Verb RunAs -Wait -PassThru -ArgumentList @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Codec', $Codec)
    }
    catch {
        Write-Host 'Administrator rights were not granted, so nothing changed.' -ForegroundColor Yellow
        exit 1
    }
    $value = (Get-ItemProperty -Path $key -Name BluetoothAacEnable -ErrorAction SilentlyContinue).BluetoothAacEnable
    $now = if ($value -eq 0) { 'SBC' } else { 'AAC (Windows default)' }
    Write-Host "Bluetooth codec setting is now: $now" -ForegroundColor Green
    exit $child.ExitCode
}

# --- Running as administrator ---------------------------------------------------------
if ($Codec -eq 'SBC') {
    New-ItemProperty -Path $key -Name BluetoothAacEnable -PropertyType DWord -Value 0 -Force | Out-Null
}
else {
    Remove-ItemProperty -Path $key -Name BluetoothAacEnable -ErrorAction SilentlyContinue
}

$adapter = Get-PnpDevice -Class Bluetooth -Status OK -ErrorAction SilentlyContinue |
    Where-Object { $_.InstanceId -match '^(USB|PCI)\\' } | Select-Object -First 1
if ($adapter) {
    Write-Host "Restarting $($adapter.FriendlyName) so the change takes effect..."
    pnputil /restart-device "$($adapter.InstanceId)" | Out-Host
}
else {
    Write-Host 'Turn Bluetooth off and on again to apply the change.' -ForegroundColor Yellow
}
Start-Sleep -Seconds 2
