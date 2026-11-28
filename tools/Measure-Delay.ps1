<#
.SYNOPSIS
    Measures how long the PC takes to pass the phone's audio on to the AirPods.

.DESCRIPTION
    Run this while AirBridge is connected and the phone is playing audio. It records the
    phone's incoming audio and what the AirPods are being sent, then lines the two up.
    The result is the PC's share of the delay. The two Bluetooth trips come on top of it
    and can't be measured from the PC.

.PARAMETER Seconds
    How long to listen. Longer is more reliable. Default 6.
#>
[CmdletBinding()]
param([ValidateRange(2, 30)][int]$Seconds = 6)

$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'AirBridgeAudio.cs')

$phoneInput = Get-PnpDevice -Class AudioEndpoint -Status OK -ErrorAction SilentlyContinue |
    Where-Object { $_.FriendlyName -like '*A2DP SNK*' } | Select-Object -First 1
if (-not $phoneInput) {
    Write-Host 'No phone audio input found. Start AirBridge and connect the phone first.' -ForegroundColor Yellow
    exit 1
}
$inputId = ($phoneInput.InstanceId -replace '^SWD\\MMDEVAPI\\', '').ToLower()
$renderId = [AirBridgeAudio.Endpoints]::DefaultRenderId()

Write-Host "Listening for $Seconds s. Keep something playing on the phone..."
$result = [AirBridgeAudio.DelayMeter]::Measure($inputId, $renderId, $Seconds, 600)
$parts = $result -split '\|'
if ($parts.Count -lt 4) {
    Write-Host $result -ForegroundColor Yellow
    exit 1
}
Write-Host ("PC's share of the delay: {0}  ({1}, strength {2})" -f $parts[0], $parts[2], $parts[1]) -ForegroundColor Cyan
Write-Host "Formats: $($parts[3])"
