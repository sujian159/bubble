# 生成企业微信兜底图标 assets\icons\wecom.png（512×512）
# 用法：pwsh -File tools\MakeWecomIcon.ps1
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $root
$outDir = Join-Path $root "assets\icons"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$out = Join-Path $outDir "wecom.png"

$S = 512
$bmp = New-Object System.Drawing.Bitmap($S, $S, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

function Round($x, $y, $w, $h, $r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

# 底：蓝色圆角方块（企业微信的 #0082EF 系）
$base = Round 0 0 $S $S 96
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.Rectangle(0, 0, $S, $S)),
    [System.Drawing.Color]::FromArgb(255, 51, 163, 255),
    [System.Drawing.Color]::FromArgb(255, 0, 110, 214),
    58.0)
$g.FillPath($brush, $base)

# 后一个气泡（半透明，表示"群"）
$b1 = Round 88 118 250 196 54
$g.FillPath((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(135, 255, 255, 255))), $b1)
$tail1 = New-Object System.Drawing.Drawing2D.GraphicsPath
$tail1.AddPolygon([System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF(122, 300)),
    (New-Object System.Drawing.PointF(122, 366)),
    (New-Object System.Drawing.PointF(196, 300))))
$g.FillPath((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(135, 255, 255, 255))), $tail1)

# 前一个气泡（实白）
$b2 = Round 186 168 238 188 52
$g.FillPath((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)), $b2)
$tail2 = New-Object System.Drawing.Drawing2D.GraphicsPath
$tail2.AddPolygon([System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF(392, 336)),
    (New-Object System.Drawing.PointF(392, 398)),
    (New-Object System.Drawing.PointF(320, 336))))
$g.FillPath((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)), $tail2)

# 前气泡里的两个小点，像"发言中"
$dot = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 0, 130, 239))
$g.FillEllipse($dot, 244, 246, 34, 34)
$g.FillEllipse($dot, 300, 246, 34, 34)
$g.FillEllipse($dot, 356, 246, 34, 34)

$g.Dispose()
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Get-Item -LiteralPath $out | Select-Object FullName, Length