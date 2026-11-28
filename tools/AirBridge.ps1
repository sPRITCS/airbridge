<#
.SYNOPSIS
    AirBridge: hear your phone through the AirPods that are connected to this PC.

.DESCRIPTION
    AirPods stream from only one device at a time. That limit is in their firmware,
    so no app can make them connect to two devices at once. AirBridge works around it:
    the AirPods stay connected to this PC, and the PC becomes a Bluetooth speaker for
    your phone (Windows' A2DP sink, the AudioPlaybackConnection API). The phone's audio
    is mixed with the PC's own sound and both play through the AirPods.

    By default Windows plays the phone's audio (about 35 ms on the PC, measured). With
    -LowLatency, AirBridge plays it itself with a smaller cushion of audio instead. That
    measured 22 ms on a calm link, but the cushion has to grow when the AirPods' Bluetooth
    link gets bursty, so in practice the saving is small.

    Keep this window open while you use it. Press Ctrl+C or close the window to stop.

.PARAMETER List
    Show the paired phones that can send audio to this PC, then exit.

.PARAMETER Device
    Part of the phone's Bluetooth name. Only needed when more than one phone is paired.

.PARAMETER RetrySeconds
    How often to try to reconnect when the phone is out of range.

.PARAMETER LowLatency
    Play the phone's audio with AirBridge's own small, self-adjusting cushion instead of
    letting Windows play it.

.PARAMETER BufferMs
    Starting cushion for -LowLatency: how much audio to keep in hand at the output's
    emptiest moment. Smaller is faster but more likely to crackle. AirBridge raises it by
    itself after a dropout and lowers it again when things are stable.

.PARAMETER CompareDelay
    Once phone audio is playing, measure the PC's share of the delay with AirBridge's
    playback and then with Windows' playback, print both, and carry on with -LowLatency.

.EXAMPLE
    .\AirBridge.ps1 -List

.EXAMPLE
    .\AirBridge.ps1 -LowLatency -BufferMs 20
#>
[CmdletBinding()]
param(
    [switch]$List,
    [string]$Device,
    [ValidateRange(1, 300)][int]$RetrySeconds = 5,
    [switch]$LowLatency,
    [ValidateRange(5, 150)][int]$BufferMs = 30,
    [switch]$CompareDelay
)

$ErrorActionPreference = 'Stop'
if ($CompareDelay) { $LowLatency = $true }   # the comparison needs AirBridge's own playback

# --- WinRT plumbing: Windows PowerShell 5.1 can call WinRT APIs directly -------------
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Media.Audio.AudioPlaybackConnection, Windows.Media.Audio, ContentType = WindowsRuntime]
$null = [Windows.Devices.Enumeration.DeviceInformation, Windows.Devices.Enumeration, ContentType = WindowsRuntime]

$asTaskMethods = [System.WindowsRuntimeSystemExtensions].GetMethods() |
    Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 }
$asTaskOperation = $asTaskMethods |
    Where-Object { $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } |
    Select-Object -First 1
$asTaskAction = $asTaskMethods |
    Where-Object { $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' } |
    Select-Object -First 1

function Wait-Task($Task) {
    # Short waits in a loop keep Ctrl+C responsive while Windows is busy connecting.
    while (-not $Task.Wait(250)) { }
    $Task.GetAwaiter().GetResult()
}

function Wait-WinRtOperation($Operation, [type]$ResultType) {
    Wait-Task ($asTaskOperation.MakeGenericMethod($ResultType).Invoke($null, @($Operation)))
}

function Wait-WinRtAction($Action) {
    $null = Wait-Task ($asTaskAction.Invoke($null, @($Action)))
}

function Write-Status([string]$Message, [string]$Color = 'Gray') {
    Write-Host ("[{0:HH:mm:ss}] {1}" -f (Get-Date), $Message) -ForegroundColor $Color
}

# --- Low-latency playback (AirBridgeAudio.cs) ------------------------------------------
Add-Type -Path (Join-Path $PSScriptRoot 'AirBridgeAudio.cs')
[AirBridgeAudio.Endpoints]::InstallCloseGuard()

$script:player = $null
$script:playerRenderId = $null
$script:playerFailures = 0
$script:nextPlayerTry = [datetime]::MinValue
$script:shownTarget = 0

function Get-PhoneInputId([string]$PhoneName) {
    # Windows shows the phone's incoming audio as a hidden "Microphone (<phone> A2DP SNK)".
    $inputs = @(Get-PnpDevice -Class AudioEndpoint -Status OK -ErrorAction SilentlyContinue |
            Where-Object { $_.FriendlyName -like '*A2DP SNK*' })
    $match = $inputs | Where-Object { $_.FriendlyName.IndexOf($PhoneName, [StringComparison]::OrdinalIgnoreCase) -ge 0 } |
        Select-Object -First 1
    if (-not $match) { $match = $inputs | Select-Object -First 1 }
    if ($match) { ($match.InstanceId -replace '^SWD\\MMDEVAPI\\', '').ToLower() }
}

function Stop-Player {
    if ($script:player) {
        $script:player.Stop()
        $script:player = $null
    }
    if ($script:playerRenderId) {
        try { $null = [AirBridgeAudio.Endpoints]::SetPhonePlaybackMute($script:playerRenderId, $false) } catch { }
        $script:playerRenderId = $null
    }
}

function Start-Player {
    $inputId = Get-PhoneInputId $source.Name
    if (-not $inputId) { throw "can't find the phone's audio input" }
    $renderId = [AirBridgeAudio.Endpoints]::DefaultRenderId()
    $p = New-Object AirBridgeAudio.LowLatencyPlayer($inputId, $renderId, $BufferMs, 150)
    $p.Start()
    Start-Sleep -Milliseconds 400
    if (-not $p.Running) { throw $p.Error }
    $script:player = $p
    $script:playerRenderId = $renderId
    $script:shownTarget = $p.TargetMs
    # Silence Windows' own, slower copy of the phone's audio.
    $null = [AirBridgeAudio.Endpoints]::SetPhonePlaybackMute($renderId, $true)
}

function Update-Player {
    if ($script:player -and -not $script:player.Running) {
        Write-Status "Low-latency playback stopped ($($script:player.Error)). Windows is playing the phone for now." 'Yellow'
        Stop-Player
        $script:nextPlayerTry = (Get-Date).AddSeconds(3)
    }

    if ($script:player) {
        if ([AirBridgeAudio.Endpoints]::DefaultRenderId() -ne $script:playerRenderId) {
            Write-Status 'The default output changed. Moving the phone audio to it.'
            Stop-Player
            $script:nextPlayerTry = Get-Date
        }
        else {
            # Windows can bring its own copy back after a reconnect; keep it muted.
            $null = [AirBridgeAudio.Endpoints]::SetPhonePlaybackMute($script:playerRenderId, $true)
            $target = $script:player.TargetMs
            if ($target -gt $script:shownTarget) {
                Write-Status "Audio dropped out, so the cushion is now $target ms." 'Yellow'
            }
            $script:shownTarget = $target
        }
    }

    if (-not $script:player -and (Get-Date) -ge $script:nextPlayerTry) {
        # Windows only creates the phone's audio input once the phone picks this PC as its
        # speaker, so a missing input just means "not sending yet". Check again shortly.
        if (-not (Get-PhoneInputId $source.Name)) {
            $script:nextPlayerTry = (Get-Date).AddSeconds(3)
        }
        else {
            try {
                Start-Player
                Write-Status "Low-latency playback on ($BufferMs ms cushion)." 'Green'
                $script:playerFailures = 0
            }
            catch {
                $script:playerFailures++
                if ($script:playerFailures -eq 2) {
                    Write-Status "Couldn't start low-latency playback ($($_.Exception.Message)). Windows is playing the phone instead; retrying." 'Yellow'
                }
                $script:nextPlayerTry = (Get-Date).AddSeconds([Math]::Min(30, 3 * $script:playerFailures))
            }
        }
    }

    # Tell the user whether the phone is actually sending sound.
    if (-not $script:heardPhone -and $script:player -and $script:player.MsSinceSound -lt 1000) {
        Write-Status 'Hearing the phone.' 'Green'
        $script:heardPhone = $true
    }
    else {
        Write-SoundHint
    }
}

function Write-SoundHint {
    if (-not $script:heardPhone -and -not $script:hintShown -and
        ((Get-Date) - $script:connectedAt).TotalSeconds -gt 10) {
        Write-Status "Connected, but the phone isn't sending any sound. Press play, and if it still plays on the phone," 'Yellow'
        Write-Status "  open Control Center, tap the AirPlay icon on the music controls, and pick '$env:COMPUTERNAME'." 'Yellow'
        $script:hintShown = $true
    }
}

# With Windows playback, the phone's audio input appearing is the sign that the phone has
# picked this PC as its speaker.
$script:nextHintCheck = Get-Date
function Update-SoundStatus {
    if ($script:heardPhone -or (Get-Date) -lt $script:nextHintCheck) { return }
    $script:nextHintCheck = (Get-Date).AddSeconds(3)
    if (Get-PhoneInputId $source.Name) {
        Write-Status 'The phone is sending its audio to this PC.' 'Green'
        $script:heardPhone = $true
    }
    else {
        Write-SoundHint
    }
}

$script:comparePending = [bool]$CompareDelay
$script:compareFailures = 0
$script:connectedAt = Get-Date
$script:heardPhone = $false
$script:hintShown = $false

function Write-Connected {
    Write-Status "Connected. Audio from '$($source.Name)' now plays through this PC's default output." 'Green'
    $script:connectedAt = Get-Date
    $script:heardPhone = $false
    $script:hintShown = $false
}

function Format-Delay([string]$Result) {
    $parts = $Result -split '\|'
    if ($parts.Count -lt 4) { return $null }
    "{0} ({1}, strength {2})" -f $parts[0], $parts[2], $parts[1]
}

function Invoke-DelayComparison {
    $inputId = Get-PhoneInputId $source.Name
    $renderId = $script:playerRenderId
    Write-Status 'Comparing delays for the next 13 s. Keep the phone playing.' 'Cyan'

    $ours = [AirBridgeAudio.DelayMeter]::Measure($inputId, $renderId, 6, 600)
    if (-not (Format-Delay $ours)) {
        $script:compareFailures++
        Write-Status "Couldn't measure ($ours)." 'Yellow'
        if ($script:compareFailures -ge 3) { $script:comparePending = $false }
        return
    }

    Write-Status 'Now measuring Windows playback (you may hear the delay grow for a few seconds)...'
    $script:player.Muted = $true
    $null = [AirBridgeAudio.Endpoints]::SetPhonePlaybackMute($renderId, $false)
    Start-Sleep -Milliseconds 500
    try {
        $windows = [AirBridgeAudio.DelayMeter]::Measure($inputId, $renderId, 6, 600)
    }
    finally {
        $null = [AirBridgeAudio.Endpoints]::SetPhonePlaybackMute($renderId, $true)
        $script:player.Muted = $false
    }

    Write-Status "PC's share of the delay, AirBridge playback: $(Format-Delay $ours)" 'Green'
    $w = Format-Delay $windows
    if ($w) { Write-Status "PC's share of the delay, Windows playback:   $w" 'Green' }
    else { Write-Status "Windows playback: $windows" 'Yellow' }
    Write-Status "Player: $($script:player.Stats())"
    $script:comparePending = $false
}

# --- Find the phone ---------------------------------------------------------------------
$selector = [Windows.Media.Audio.AudioPlaybackConnection]::GetDeviceSelector()
$sources = @(Wait-WinRtOperation ([Windows.Devices.Enumeration.DeviceInformation]::FindAllAsync($selector)) `
        ([Windows.Devices.Enumeration.DeviceInformationCollection]))

if ($sources.Count -eq 0) {
    Write-Host 'No paired phone can send audio to this PC.' -ForegroundColor Yellow
    Write-Host 'Pair it first: Settings > Bluetooth & devices > Add device > Bluetooth.'
    exit 1
}

if ($List) {
    Write-Host 'Phones that can send audio to this PC:'
    $sources | ForEach-Object { Write-Host "  $($_.Name)" }
    exit 0
}

if ($Device) {
    $source = $sources | Where-Object { $_.Name -like "*$Device*" } | Select-Object -First 1
    if (-not $source) {
        Write-Host "No paired phone matches '$Device'. These can send audio:" -ForegroundColor Yellow
        $sources | ForEach-Object { Write-Host "  $($_.Name)" }
        exit 1
    }
}
else {
    $source = $sources[0]
    if ($sources.Count -gt 1) {
        Write-Host "More than one phone is paired; using '$($source.Name)'. Pick another with -Device <name>."
    }
}

$connection = [Windows.Media.Audio.AudioPlaybackConnection]::TryCreateFromId($source.Id)
if (-not $connection) {
    Write-Host "Windows could not set up an audio link for '$($source.Name)'." -ForegroundColor Red
    exit 1
}

# A previous run that was killed could have left Windows' playback muted.
try { $null = [AirBridgeAudio.Endpoints]::SetPhonePlaybackMute([AirBridgeAudio.Endpoints]::DefaultRenderId(), $false) } catch { }

# --- Keep the bridge up -------------------------------------------------------------------
$opened = [Windows.Media.Audio.AudioPlaybackConnectionState]::Opened
$lastStatus = $null
$nextOpen = Get-Date

try {
    Wait-WinRtAction $connection.StartAsync()
    $mode = if ($LowLatency) { "low-latency playback" } else { "Windows playback" }
    Write-Status "AirBridge is on for '$($source.Name)' ($mode). Press Ctrl+C to stop." 'Cyan'

    while ($true) {
        $isOpen = $connection.State -eq $opened

        # The phone can also connect by itself (for example when you pick this PC on it).
        if ($isOpen -and $lastStatus -ne 'Connected') {
            Write-Connected
            $lastStatus = 'Connected'
        }

        if (-not $isOpen) {
            if ($script:player) { Stop-Player }
            if ($lastStatus -eq 'Connected') {
                Write-Status 'Phone disconnected. Trying to reconnect...' 'Yellow'
                $lastStatus = 'Disconnected'
            }

            if ((Get-Date) -ge $nextOpen) {
                $result = Wait-WinRtOperation $connection.OpenAsync() `
                    ([Windows.Media.Audio.AudioPlaybackConnectionOpenResult])
                $nextOpen = (Get-Date).AddSeconds($RetrySeconds)
                $status = "$($result.Status)"

                if ($status -eq 'Success') {
                    Write-Connected
                    $lastStatus = 'Connected'
                }
                elseif ($status -ne $lastStatus) {
                    switch ($status) {
                        'RequestTimedOut' {
                            Write-Status "Can't reach the phone (Bluetooth off, out of range, or busy). Retrying every $RetrySeconds s." 'Yellow'
                        }
                        'DeniedBySystem' {
                            Write-Status 'Windows refused the connection. Check that Bluetooth is on and the phone is still paired.' 'Red'
                        }
                        default {
                            $code = if ($result.ExtendedError) { ' (0x{0:X8})' -f $result.ExtendedError.HResult } else { '' }
                            Write-Status "Can't connect to the phone ($status$code). Retrying every $RetrySeconds s." 'Yellow'
                            Write-Status "  On the iPhone: unlock it, open Settings > Bluetooth, and tap '$env:COMPUTERNAME'." 'Yellow'
                        }
                    }
                    $lastStatus = $status
                }
            }
        }

        if ($LowLatency -and $connection.State -eq $opened) {
            # Nothing in here may take the bridge down: on any error, fall back to Windows
            # playback and try again shortly.
            try {
                Update-Player
            }
            catch {
                Write-Status "Low-latency playback hit an error ($($_.Exception.Message)). Windows is playing the phone for now." 'Yellow'
                try { Stop-Player } catch { }
                $script:player = $null
                $script:nextPlayerTry = (Get-Date).AddSeconds(3)
            }

            if ($script:comparePending -and $script:player -and $script:player.Running -and
                $script:player.MsSinceSound -lt 500) {
                try {
                    Invoke-DelayComparison
                }
                catch {
                    $script:compareFailures++
                    Write-Status "Couldn't measure the delay ($($_.Exception.Message))." 'Yellow'
                    if ($script:compareFailures -ge 3) { $script:comparePending = $false }
                }
            }
        }
        elseif ($connection.State -eq $opened) {
            try { Update-SoundStatus } catch { }
        }
        Start-Sleep -Seconds 1
    }
}
finally {
    Stop-Player
    try { $connection.Dispose() } catch { }
    Write-Status 'AirBridge stopped. The phone is no longer sending audio to this PC.'
}
