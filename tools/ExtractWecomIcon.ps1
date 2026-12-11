# 从企业微信 WXWork.exe 里取 256×256 图标，另存为 assets\icons\wecom.png
# 用法：pwsh -NoProfile -File tools\ExtractWecomIcon.ps1
Add-Type -AssemblyName System.Drawing

$exe = 'C:\Program Files (x86)\WXWork\WXWork.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "没找到企业微信：$exe" }

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class ExIco {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, int n, uint flags);
    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr h);
}
"@

$h = New-Object IntPtr[] 1
$ids = New-Object int[] 1
$n = [ExIco]::PrivateExtractIcons($exe, 0, 256, 256, $h, $ids, 1, 0)
if ($n -le 0 -or $h[0] -eq [IntPtr]::Zero) { throw '提取图标失败' }

$ico = [System.Drawing.Icon]::FromHandle($h[0])
$bmp = New-Object System.Drawing.Bitmap(256, 256, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.Clear([System.Drawing.Color]::Transparent)
$g.DrawIcon($ico, (New-Object System.Drawing.Rectangle(0, 0, 256, 256)))
$g.Dispose()
$ico.Dispose()
[void][ExIco]::DestroyIcon($h[0])

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$out = Join-Path $root 'assets\icons\wecom.png'
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Get-Item -LiteralPath $out | Select-Object FullName, Length