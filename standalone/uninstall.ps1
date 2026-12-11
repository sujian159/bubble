# 冒泡 Bubble · 独立版卸载
# 双击同目录「卸载.cmd」即可

$ErrorActionPreference = "Continue"
$appDir = Join-Path $env:LOCALAPPDATA "Programs\冒泡"
$dataDir = Join-Path $env:LOCALAPPDATA "冒泡"

Write-Host "== 卸载 冒泡 Bubble（独立版） ==" -ForegroundColor Cyan

Write-Host "[1/4] 停止进程"
Stop-Process -Name "冒泡" -Force -ErrorAction SilentlyContinue
Stop-Process -Name "信息提醒" -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 600

Write-Host "[2/4] 删除开机启动与快捷方式"
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "冒泡" -ErrorAction SilentlyContinue
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "InfoAlert" -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\冒泡.lnk") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\信息提醒.lnk") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath("Desktop")) "冒泡.lnk") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath("Desktop")) "信息提醒.lnk") -Force -ErrorAction SilentlyContinue

Write-Host "[3/4] 删除程序目录"
Remove-Item -LiteralPath $appDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $env:LOCALAPPDATA "Programs\InfoAlert") -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "[4/4] 处理数据目录"
Write-Host "    配置和历史保留在：$dataDir"
Write-Host "    想彻底清空就手动删掉这个文件夹。"
Write-Host ""
Write-Host "卸载完成。" -ForegroundColor Green