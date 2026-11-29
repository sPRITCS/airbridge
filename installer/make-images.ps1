<#
.SYNOPSIS
    Draws the installer's branding images from the logo in AirBridge.exe.

.DESCRIPTION
    Inno Setup wants 24-bit BMPs: a small square for the top-right corner of each page
    (55 px, plus 110 px for high-DPI screens) and a tall panel for the final page
    (164 x 314, plus 328 x 628). build.ps1 runs this before compiling the installer.
#>
param([string]$Exe, [string]$OutDir)

Add-Type -AssemblyName System.Drawing
$asm = [Reflection.Assembly]::LoadFrom($Exe)
$draw = $asm.GetType('AirBridge.Icons').GetMethod('DrawLogo', [Reflection.BindingFlags]'Static,Public,NonPublic')

function Save-Bmp([System.Drawing.Bitmap]$bmp, [string]$name) {
    $flat = New-Object System.Drawing.Bitmap $bmp.Width, $bmp.Height, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [System.Drawing.Graphics]::FromImage($flat)
    $g.DrawImage($bmp, 0, 0, $bmp.Width, $bmp.Height)
    $flat.Save((Join-Path $OutDir $name), [System.Drawing.Imaging.ImageFormat]::Bmp)
}

function New-Small([int]$size, [string]$name) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::White)
    $pad = $size * 0.08
    $box = [System.Drawing.RectangleF]::new($pad, $pad, $size - 2 * $pad, $size - 2 * $pad)
    $draw.Invoke($null, [object[]]@($g, $box, [System.Drawing.Color]::FromArgb(0x1A, 0x1A, 0x1A), [System.Drawing.Color]::FromArgb(0x16, 0xA3, 0x4A))) | Out-Null
    Save-Bmp $bmp $name
}

function New-Panel([int]$w, [int]$h, [string]$name) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::FromArgb(0x18, 0x19, 0x1B))
    $mark = $w * 0.56
    $box = [System.Drawing.RectangleF]::new(($w - $mark) / 2, $h * 0.30, $mark, $mark)
    $draw.Invoke($null, [object[]]@($g, $box, [System.Drawing.Color]::FromArgb(0xF2, 0xF2, 0xF2), [System.Drawing.Color]::FromArgb(0x3D, 0xD6, 0x8C))) | Out-Null
    $font = New-Object System.Drawing.Font 'Segoe UI Semibold', ($w * 0.105), ([System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = 'Center'
    $g.DrawString('AirBridge', $font, (New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0xF2, 0xF2, 0xF2))),
        [System.Drawing.RectangleF]::new(0, $h * 0.30 + $mark + $h * 0.04, $w, $h * 0.2), $format)
    Save-Bmp $bmp $name
}

New-Small 55 'small-55.bmp'
New-Small 110 'small-110.bmp'
New-Panel 164 314 'panel-164.bmp'
New-Panel 328 628 'panel-328.bmp'
