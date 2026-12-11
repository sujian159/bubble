# 冒泡 Bubble · 独立版安装
# 双击同目录「安装.cmd」即可

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$payload = Join-Path $root "payload"
$appDir = Join-Path $env:LOCALAPPDATA "Programs\冒泡"
$dataDir = Join-Path $env:LOCALAPPDATA "冒泡"
$exe = Join-Path $appDir "冒泡.exe"
$oldAppDir = Join-Path $env:LOCALAPPDATA "Programs\InfoAlert"
$oldDataDir = Join-Path $env:LOCALAPPDATA "InfoAlert"

function Say($t) { Write-Host $t -ForegroundColor Cyan }

Say "== 冒泡 Bubble 1.1.0 安装 =="

if (-not (Test-Path -LiteralPath (Join-Path $payload "冒泡.exe"))) {
    Write-Host "安装包不完整：找不到 payload\冒泡.exe" -ForegroundColor Red
    exit 1
}

Say "[1/6] 停止旧进程"
Stop-Process -Name "冒泡" -Force -ErrorAction SilentlyContinue
Stop-Process -Name "信息提醒" -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 800

Say "[2/6] 部署到 $appDir"
New-Item -ItemType Directory -Force -Path $appDir | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $appDir "icons") | Out-Null
Copy-Item (Join-Path $payload "冒泡.exe") $exe -Force
if (Test-Path -LiteralPath (Join-Path $payload "icons")) {
    Copy-Item (Join-Path $payload "icons\*.png") (Join-Path $appDir "icons") -Force
}

Say "[3/6] 初始化配置"
# 从旧名字迁移配置（老用户保留设置与热键）
if ((-not (Test-Path -LiteralPath $dataDir)) -and (Test-Path -LiteralPath $oldDataDir)) {
    Move-Item -LiteralPath $oldDataDir -Destination $dataDir -Force
}
New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
$cfgPath = Join-Path $dataDir "config.json"
if (-not (Test-Path -LiteralPath $cfgPath)) {
    $cfg = @"
{
  "port": 8757,
  "card_width": 360,
  "card_seconds": 6,
  "max_visible": 3,
  "margin": 14,
  "gap": 8,
  "muted": false,
  "show_sender": true,
  "http": true,
  "screen": "primary",
  "wechat_hotkey": "Ctrl+Alt+W",
  "qq_hotkey": "Ctrl+Alt+Z",
  "wecom_hotkey": "Ctrl+O",
  "feishu_hotkey": "Ctrl+Shift+W",
  "dingtalk_hotkey": "Ctrl+Alt+Shift+W",
  "toast_watch": true
}
"@
    [IO.File]::WriteAllText($cfgPath, $cfg, (New-Object System.Text.UTF8Encoding($false)))
}

Say "[4/6] 创建快捷方式与开机启动"
$shell = New-Object -ComObject WScript.Shell
$startMenu = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\冒泡.lnk"
$sc = $shell.CreateShortcut($startMenu)
$sc.TargetPath = $exe
$sc.WorkingDirectory = $appDir
$sc.IconLocation = "$exe,0"
$sc.Description = "冒泡 Bubble · 微信/企业微信/飞书/钉钉/QQ 消息提醒"
$sc.Save()
$desktop = [Environment]::GetFolderPath("Desktop")
$lnk = $shell.CreateShortcut((Join-Path $desktop "冒泡.lnk"))
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = $appDir
$lnk.IconLocation = "$exe,0"
$lnk.Save()
# 清掉旧名字留下的快捷方式与开机项
Remove-Item (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\信息提醒.lnk") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $desktop "信息提醒.lnk") -Force -ErrorAction SilentlyContinue
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "InfoAlert" -ErrorAction SilentlyContinue
New-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "冒泡" -Value "`"$exe`"" -PropertyType String -Force | Out-Null

Say "[5/6] 清理旧目录"
if (Test-Path -LiteralPath $oldAppDir) { Remove-Item -LiteralPath $oldAppDir -Recurse -Force -ErrorAction SilentlyContinue }

Say "[6/6] 启动"
Start-Process $exe
Start-Sleep -Seconds 3
try {
    $r = Invoke-WebRequest -Uri "http://127.0.0.1:8757/status" -UseBasicParsing -TimeoutSec 5
    if ($r.StatusCode -eq 200) { Write-Host "    已在运行，监听正常" -ForegroundColor Green }
} catch {
    Write-Host "    没等到状态接口响应（如果关了调试端口属正常），日志：$dataDir\host.log" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "装完了。托盘里（右下角 ^ 里）会出现「冒泡」图标：" -ForegroundColor White
Write-Host "  左键双击 / 菜单「显示演示卡片」  看效果"
Write-Host "  菜单「设置…」                  调宽度、停留时间、快捷键、开机启动"
Write-Host "  菜单「退出」                    关闭"
Write-Host ""
Write-Host "配置和历史在：$dataDir" -ForegroundColor Gray