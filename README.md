# 冒泡 Bubble

> 让 Windows 也有 macOS 的那点温柔。

Windows 的消息提醒一直是个老大难：微信、企业微信、飞书、钉钉、QQ 各自为政，通知不是被系统吞掉，就是弹在角落里看不清，等你想回消息时又得在一堆窗口里找那个聊天框。

冒泡把这件事收进了一个托盘图标里。任何一个 IM 来新消息，右上角就会滑出一张毛玻璃卡片——圆角、细阴影、亮暗跟随系统，最多叠三张，几秒后自己退场。点一下卡片，对应的聊天窗口直接到最前面；不想用鼠标，也可以给每个应用绑一个唤起快捷键，沿用它们自己设置里那个「打开聊天」的键。

屏幕底部是一条 Dock 栏：任务栏上有什么，它就有什么，自己拖进去的应用则永远留着；点一下开、再点一下收，运行中的图标下面一颗白点。开始键、此电脑、回收站也在里面，用一条竖线跟普通应用分开。它还顺手接管了清空回收站这件小事。

单文件 C# WinForms，不需要任何运行库，解压双击就能用。

（本 APP 借鉴了岛仔，纯自己做的玩的，不喜勿喷，谢谢！！！）

## 它能做什么

- **微信 / 企业微信 / 飞书 / 钉钉 / QQ 新消息 → 右上角卡片**：从右侧滑入，圆角 + 阴影，最多叠 3 张，自动消失
- **点卡片直接唤起窗口**：不用在任务栏里翻，点一下就跳到对应聊天窗口
- **亮暗跟随系统**，浅色 / 深色都好看
- **托盘常驻**，右键有设置：宽度、停留秒数、同时显示张数、边距、静音、开机自启、本地调试端口
- **快捷键唤起**：默认 `Ctrl+Alt+W` 叫微信、`Ctrl+O` 叫企业微信、`Ctrl+Alt+Z` 叫 QQ；飞书默认 `Ctrl+Shift+W`、钉钉默认 `Ctrl+Alt+Shift+W`，都可自定义
- **底部 Dock 栏**：屏幕底边一条毛玻璃长条，自己拖进来的应用永远在；从 2.1.0 起整条栏跟着任务栏走——任务栏上固定着的和正在跑的应用都会排上来，任务栏上没了就跟着消失（窗口收起/最小化都算还在）。离屏幕底边的距离可在「设置 → Dock」里调（0–300px，默认 8）。拖 exe / 快捷方式上去就固定，按住图标左右拖可以换位置，右键可移除；图标一律全亮、在跑的下面有白点，没在跑点一下直接启动；拖进来的若是微信/QQ/企业微信/飞书/钉钉，点图标走它自己的打开快捷键，窗口直接弹到前面，不用去翻右下角托盘；再点一下把窗口收回（最小化）
- **一键清空回收站**：右键 Dock 上的回收站图标，最上面一项就是「清空回收站」，确认框会先说清里面有几项，清完再复查一遍；清不掉的残留会如实说明（多半是别的程序删到一半留下的，重启一次自动消失）
- **本地调试接口**：`http://127.0.0.1:8757`，可以 `/demo?app=wecom` 弹一张演示卡片看效果

只监听微信、企业微信、飞书、钉钉和 QQ，其它程序不会弹卡片。

## 怎么装

1. 到 [Releases](https://github.com/sujian159/bubble/releases/latest) 下载 `bubble-2.1.0.zip` 并解压
2. 双击 `冒泡安装程序.exe`，在弹出的窗口里点「安装」——会装到 `%LOCALAPPDATA%\Programs\冒泡`，建好桌面和开始菜单快捷方式，并加开机自启（压缩包要整个解压，程序依赖同目录的 `payload` 文件夹）
3. 装完托盘里就有「冒泡」图标，双击 exe 或点托盘菜单「设置…」可以调参数
4. 不想要了，双击 `冒泡安装程序.exe` 点「卸载」，确认即可（配置默认保留在 `%LOCALAPPDATA%\冒泡`，勾上「卸载时把配置和历史一起删掉」就会一并清掉）

## 从源码编译

只依赖 .NET Framework 4.x 自带的 `csc.exe`，不需要 Visual Studio：

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe `
  /nologo /target:winexe /out:冒泡.exe /win32icon:assets\app.ico `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
  /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" `
  /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" `
  /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" `
  host\InfoAlertHost.cs
```

图标用 `tools\MakeIcon.cs` 生成多尺寸 ico：`MakeIcon.exe <源png> <输出ico> <输出png1024>`

## 目录

| 路径 | 说明 |
| --- | --- |
| `host\InfoAlertHost.cs` | 全部逻辑：托盘、卡片绘制、消息检测、设置窗口 |
| `standalone\` | 安装包内容：`冒泡安装程序.exe`、`使用说明.txt`、`payload\` |
| `tools\BubbleSetup.cs` | 图形化安装/卸载程序源码（WinForms） |
| `assets\` | 应用图标（ico + 1024 png） |
| `tools\` | 图标转换、窗口探测等小工具 |

## 它是怎么知道来消息的

没有做任何 hook 注入，走的是公开路径：

1. 任务栏闪动（`HSHELL_FLASH`）—— 微信/企业微信/飞书/钉钉/QQ 有新消息时任务栏按钮会闪
2. Windows 通知监听（`UserNotificationListener`）兜底
3. QQ 小弹窗出现时辅助判定

拿到事件后按进程名对上微信（`Weixin`/`WeChat`）、企业微信（`WXWork`）、飞书（`Feishu`/`Lark`）、钉钉（`DingTalk`）、QQ（`QQ`/`QQNT`），再决定是否弹卡片、点卡片时唤起哪个窗口。

本地接口只监听 `127.0.0.1`，不往任何地方发数据。

## 已知限制

- 只支持微信（`Weixin` / `WeChat`）、企业微信（`WXWork`）、飞书（`Feishu` / `Lark`）、钉钉（`DingTalk`）和 QQ（`QQ` / `QQNT`）
- 需要 .NET Framework 4.x（Win10/11 自带）
- 开始键、此电脑、回收站也能放进 Dock：开始键点一下弹开始菜单，此电脑 / 回收站点一下开窗口、再点一下最小化（它们和后面的应用之间有一条竖线分隔）
- 「设置 → Dock → 自动加入打开的应用」可开关这个行为（默认开）；自动项点一下直接把它自己的窗口抬到前面，再点一下最小化，右键能「固定在 Dock」变成常驻
- Dock 自动项要求程序有正常的可见主窗口：只活在托盘里、以管理员身份运行（读不到路径）、或者商店版 UWP 应用，可能不会自动出现，把它们拖到 Dock 上固定就行
- 部分独占全屏的游戏里卡片不会显示

## 许可

MIT