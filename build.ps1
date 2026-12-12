# 编译冒泡 → 部署到 %LOCALAPPDATA%\Programs\冒泡 → 启动 →（可选）打包到桌面
# 用法：pwsh -File build.ps1            编译 + 部署 + 启动
#       pwsh -File build.ps1 -Pack      另外打一份 zip 到桌面
#       pwsh -File build.ps1 -Pack -SkipDeploy   只编译和打包

param(
    [switch]$Pack,
    [switch]$SkipDeploy
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$ver  = (Select-String -Path (Join-Path $root 'host\InfoAlertHost.cs') -Pattern 'ver\.Text\s*=\s*"v([\d\.]+)"').Matches[0].Groups[1].Value
$desktop = 'D:\桌面'

function Step($t) { Write-Host "== $t ==" -ForegroundColor Cyan }

Step '停止运行中的冒泡'
Get-Process 冒泡 -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 1200

Step "编译 dist\冒泡.exe（$ver）"
New-Item -ItemType Directory -Force -Path (Join-Path $root 'dist') | Out-Null
Push-Location $root
& $csc /nologo /target:winexe "/out:dist\冒泡.exe" "/win32icon:assets\app.ico" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    "/r:$wpf\UIAutomationClient.dll" "/r:$wpf\UIAutomationTypes.dll" "/r:$wpf\WindowsBase.dll" `
    'host\InfoAlertHost.cs'
if ($LASTEXITCODE -ne 0) { Pop-Location; throw '主程序编译失败' }

Step '编译 standalone\冒泡安装程序.exe'
Push-Location (Join-Path $root 'tools')
& $csc /nologo /target:winexe "/out:..\standalone\冒泡安装程序.exe" "/win32icon:..\assets\app.ico" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll 'BubbleSetup.cs'
if ($LASTEXITCODE -ne 0) { Pop-Location; Pop-Location; throw '安装器编译失败' }
Pop-Location
Pop-Location

Copy-Item (Join-Path $root 'dist\冒泡.exe') (Join-Path $root 'standalone\payload\冒泡.exe') -Force

if (-not $SkipDeploy) {
    Step '部署到 %LOCALAPPDATA%\Programs\冒泡'
    $dst = Join-Path $env:LOCALAPPDATA 'Programs\冒泡\冒泡.exe'
    for ($i = 0; $i -lt 6; $i++) {
        try { Copy-Item (Join-Path $root 'dist\冒泡.exe') $dst -Force -ErrorAction Stop; break }
        catch { Start-Sleep -Milliseconds 900 }
    }
    Step '启动'
    Start-Process $dst -ArgumentList '--quiet'
    Start-Sleep -Seconds 3
    Write-Host ('运行中进程数：' + (Get-Process 冒泡 -ErrorAction SilentlyContinue | Measure-Object).Count)
}

if ($Pack) {
    Step "打包到 $desktop"
    $tmp = Join-Path $env:TEMP ("pk-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    $stage = Join-Path $tmp "冒泡-$ver"
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    [IO.File]::Copy((Join-Path $root 'standalone\冒泡安装程序.exe'), (Join-Path $stage '冒泡安装程序.exe'), $true)
    [IO.File]::Copy((Join-Path $root 'standalone\使用说明.txt'), (Join-Path $stage '使用说明.txt'), $true)
    Copy-Item (Join-Path $root 'standalone\payload') (Join-Path $stage 'payload') -Recurse -Force
    foreach ($z in @("$desktop\冒泡-$ver.zip", "$desktop\bubble-$ver.zip")) {
        if ([IO.File]::Exists($z)) { [IO.File]::Delete($z) }
    }
    Compress-Archive -Path $stage -DestinationPath "$desktop\冒泡-$ver.zip" -CompressionLevel Optimal
    [IO.File]::Copy("$desktop\冒泡-$ver.zip", "$desktop\bubble-$ver.zip", $true)
    [IO.Directory]::Delete($tmp, $true)
    $zip = Get-Item "$desktop\冒泡-$ver.zip"
    Write-Host ("$($zip.Name)  $($zip.Length) 字节")
    Write-Host ('SHA256 ' + (Get-FileHash $zip.FullName -Algorithm SHA256).Hash)
}

Write-Host '完成。' -ForegroundColor Green