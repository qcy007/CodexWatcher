# 更新自行编译的 EasyProxy

监听器与代理分别构建，独立升级。下面用 v1.15.0 到 v1.15.1 举例。

## 1. 判断是否值得更新

先看[发行说明](https://github.com/wh054/EasyAgentProxy/releases/tag/v1.15.1)和[版本差异](https://github.com/wh054/EasyAgentProxy/compare/v1.15.0...v1.15.1)。本次只改了 Steam 相关实现、测试和版本文件。只用 Skydive 可以保留 v1.15.0。

未来如有 Skydive 相关变动，核对以下内容。

- [SkydiveSession.cs](https://github.com/wh054/EasyAgentProxy/blob/v1.15.1/AppProxyHelper/SkydiveSession.cs) 是否仍提供 `skydive start --proxy … --tray`，启动进程是否在代理会话期间持续运行。
- 启停使用的 Windows 事件名是否仍为 `Local\EasyProxy.Skydive.<当前用户 SID>`。这是内部实现细节。若事件改名，监听器可能认不出已运行的代理，或在退出时一直等待。先适配、测试，再部署。
- 上游是否更换 WinDivert 版本或预期 SHA-256。驱动需求有变时以对应版本的上游说明为准。

## 2. 在独立目录重新编译

从上游 Release 页面获取对应标签的 Source code，解压到新目录。保留旧部署。准备 .NET 10 SDK，可将已有便携 SDK 的目录临时加入当前 PowerShell 的 PATH，或放在源码根目录的 `.dotnet` 下。

在新源码根目录执行以下 PowerShell 命令。构建会访问 NuGet，如需代理请先在当前终端启用。使用自定义 `Set-Proxy` 的环境可先运行该函数。

```powershell
$env:PRODUCT_VERSION = '1.15.1'
$env:NO_PAUSE = '1'
.\build-exe.bat win-x64 Release
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

$exe = Get-Item -LiteralPath '.\dist\EasyProxy-win-x64\EasyProxy.exe'
if ($exe.VersionInfo.ProductVersion -ne $env:PRODUCT_VERSION) {
    throw "Unexpected version $($exe.VersionInfo.ProductVersion)"
}
Get-FileHash -LiteralPath $exe.FullName -Algorithm SHA256
```

建议用单独的 PowerShell 窗口执行，完成后关闭。本次标签内的 [installer/version.txt](https://github.com/wh054/EasyAgentProxy/blob/v1.15.1/installer/version.txt) 已写为 1.15.2，因此需要显式指定标签版本。上游安装器的哈希与本地编译的单文件程序不同。

## 3. 替换与回滚

1. 退出 Skydive，在旧部署目录运行 `.\CodexWatcher.exe --stop`。等监听器及它管理的代理都退出。如果还有手动开启的代理，先通过托盘正常退出。
2. 备份旧 `EasyProxy.exe` 和已有校验清单，记录旧文件的 SHA-256。
3. 对本次版本，只需将新构建的 `dist\EasyProxy-win-x64\EasyProxy.exe` 复制到部署目录，保留原来的监听器、快捷方式、图标和 WinDivert 文件。核对复制前后的哈希，更新本地校验清单中对应的一行。
4. 如果客户端还开着，运行 `.\CodexWatcher.exe --attach`。如果已经退出，直接使用原快捷方式。验证打开 Skydive 后代理启动、语音可用，退出后代理停止，再次打开仍能启动。
5. 如果出现异常，正常停止组件，恢复备份的程序和校验清单，重新启动监听器。
