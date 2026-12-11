# 编译本机服务 → 部署到 %LOCALAPPDATA% → 注册开机启动 → 打包插件
# 用法：pwsh -File build.ps1   （参数 -SkipPack 可只编译不打包）

param([switch]$SkipPack)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$daozai = "C:\Users\$env:USERNAME\AppData\Local\Programs\Daozai\daozai.exe"
$inst = Join-Path $env:LOCALAPPDATA "DaozaiInfoAlert"

Write-Host "== 编译 InfoAlertHost.exe ==" -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path (Join-Path $root "dist") | Out-Null
$outExe = Join-Path $root "dist\InfoAlertHost.exe"
$srcFile = Join-Path $root "host\InfoAlertHost.cs"
& $csc /nologo /target:winexe "/out:$outExe" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    $srcFile
if ($LASTEXITCODE -ne 0) { throw "编译失败" }

Write-Host "== 部署到 $inst ==" -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $inst | Out-Null
Stop-Process -Name InfoAlertHost -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 400
Copy-Item (Join-Path $root "dist\InfoAlertHost.exe") (Join-Path $inst "InfoAlertHost.exe") -Force

$iconsSrc = Join-Path $root "assets\icons"
if (Test-Path -LiteralPath $iconsSrc) {
    New-Item -ItemType Directory -Force -Path (Join-Path $inst "icons") | Out-Null
    Copy-Item (Join-Path $iconsSrc "*.png") (Join-Path $inst "icons") -Force
}

Write-Host "== 注册开机启动 ==" -ForegroundColor Cyan
$run = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
New-ItemProperty -Path $run -Name "DaozaiInfoAlert" -Value "`"$inst\InfoAlertHost.exe`"" -PropertyType String -Force | Out-Null

Write-Host "== 启动服务 ==" -ForegroundColor Cyan
Start-Process (Join-Path $inst "InfoAlertHost.exe")
Start-Sleep -Seconds 2
try {
    $s = (Invoke-WebRequest -Uri "http://127.0.0.1:8757/status" -UseBasicParsing -TimeoutSec 5).Content
    Write-Host "状态：$s"
} catch {
    Write-Warning "服务没有响应，检查 $inst\host.log"
}

if (-not $SkipPack) {
    Write-Host "== 打包插件 ==" -ForegroundColor Cyan
    $zip = Join-Path $root "信息提醒-1.0.0.zip"
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    Push-Location C:\
    & $daozai --plugin-test (Join-Path $root "plugin\plugin.json") | Out-Null
    & $daozai --plugin-pack (Join-Path $root "plugin\plugin.json") $zip
    Pop-Location
}

Write-Host "完成。" -ForegroundColor Green