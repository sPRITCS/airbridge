<#
.SYNOPSIS
    Measures the PC -> AirPods delay with a microphone.

.DESCRIPTION
    Plays short bursts of hiss through the default output (the AirPods) while a desk
    microphone held against one AirPod records them, then lines the two up. The result
    is the Bluetooth trip to the AirPods plus the mic's own small, fixed delay, so it's
    best for comparing settings (like AAC vs SBC) rather than as an exact figure.

    Never pick the AirPods' own mic: using it switches them to low-quality Hands-Free mode.

.PARAMETER Microphone
    Part of the microphone's name. Default: Fifine.

.PARAMETER NoPrompt
    Start measuring immediately instead of waiting for Enter.
#>
[CmdletBinding()]
param(
    [string]$Microphone = 'Fifine',
    [switch]$NoPrompt
)

$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'AirBridgeAudio.cs')

$mic = Get-PnpDevice -Class AudioEndpoint -Status OK -ErrorAction SilentlyContinue |
    Where-Object { $_.FriendlyName -like "*$Microphone*" -and $_.InstanceId -like 'SWD\MMDEVAPI\{0.0.1.*' } |
    Select-Object -First 1
if (-not $mic) {
    Write-Host "No microphone matching '$Microphone' found. Pick one with -Microphone <name>." -ForegroundColor Yellow
    exit 1
}
if ($mic.FriendlyName -match 'Headset|Hands-Free|A2DP') {
    Write-Host "'$($mic.FriendlyName)' is a Bluetooth mic. Use a wired or USB mic instead." -ForegroundColor Yellow
    exit 1
}
$micId = ($mic.InstanceId -replace '^SWD\\MMDEVAPI\\', '').ToLower()
$renderId = [AirBridgeAudio.Endpoints]::DefaultRenderId()
$output = Get-PnpDevice -InstanceId "SWD\MMDEVAPI\$renderId" -ErrorAction SilentlyContinue

Write-Host "Output: $($output.FriendlyName)    Mic: $($mic.FriendlyName)"
if (-not $NoPrompt) {
    Write-Host 'Take both AirPods out of your ears: the test plays loud chirps at 100% volume for 8 s.' -ForegroundColor Cyan
    Write-Host 'Hold one AirPod right against the mic, then press Enter. Volumes go back to normal afterwards.' -ForegroundColor Cyan
    $null = Read-Host
}
Write-Host 'Measuring for 8 s. Keep holding it there...'
$result = [AirBridgeAudio.AirPodsMeter]::Measure($renderId, $micId, 8, 800)
$parts = $result -split '\|'
if ($parts.Count -lt 4) {
    Write-Host $result -ForegroundColor Yellow
    exit 1
}
$heardRatio = [double]$parts[3]
if ($heardRatio -lt 4) {
    Write-Host "The mic barely heard the test sound (its loudest moment was only $($parts[3])x the room level)." -ForegroundColor Yellow
    Write-Host 'Hold the AirPod right on the mic grille. If it still fails, the AirPod may stop playing once it is out of your ear: cover its sensor with a fingertip.' -ForegroundColor Yellow
    exit 1
}
if ($parts[2] -ne 'clear match') {
    Write-Host ("Heard the test sound, but only {0} chirps agreed on the delay. Try again." -f $parts[5]) -ForegroundColor Yellow
    Write-Host 'Pause anything else playing on the PC or phone, keep the room quiet, and hold the AirPod still on the mic.' -ForegroundColor Yellow
    exit 1
}
Write-Host ("PC -> AirPods delay: {0}  ({1} chirps agreed)" -f $parts[0], $parts[5]) -ForegroundColor Green
