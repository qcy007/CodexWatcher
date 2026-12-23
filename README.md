# CodexWatcher

**Windows 上，Codex 能正常聊天，Skydive 却要打开 TUN 才能用？**

如果你碰到过 Skydive 打开后一直没反应、语音连不上，而开启全局 TUN 又会影响内网访问，可以试试给 Skydive 单独走代理。

CodexWatcher 让你继续使用一个桌面入口。打开 Codex 时，监听器在后台等待。启动 Skydive 时，它调用 [EasyAgentProxy（EasyProxy）](https://github.com/wh054/EasyAgentProxy) 为 Skydive 启动进程级代理。用完 Skydive，代理自动停止，Codex 可以继续聊天。

| 使用场景 | 监听器做什么 |
| --- | --- |
| 只打开 Codex | 等待 Skydive，无需启动 EasyProxy |
| 首次打开 Skydive | 识别本地 SOCKS5 端口，启动 EasyProxy，按提示确认 UAC |
| 退出 Skydive | 等待约 4 秒，停止本轮启动的代理 |
| 再次打开 Skydive | 重新读取配置并检测端口 |
| 完全退出 Codex | 等待自己启动的代理退出，然后结束监听 |

## 为什么系统代理可能不够

Skydive 的实时语音和画面可能使用 UDP。浏览器或 Codex 聊天能通过系统 HTTP 代理联网，无法保证这些实时流量也走同一路径。TUN 在一些网络环境下能解决问题，但也可能影响其他应用的路由。

[EasyAgentProxy](https://github.com/wh054/EasyAgentProxy#readme) 提供基于 WinDivert 的 Skydive 转发功能。CodexWatcher 负责按需启停。**使用这套方案可以尝试关闭全局 TUN，仍然需要本地代理客户端、支持 UDP 的节点和 WinDivert 驱动。** 如果 Skydive 原本就能工作，无需额外安装。

监听器只为它启动的 EasyProxy 子进程设置代理环境变量，不写入 Codex 的 `.env`，也不更改系统代理、v2rayN / Clash 规则或开机启动项。WinDivert 会在系统网络层处理数据包，存在与其他网络软件冲突的可能。

## 快速开始

适用于 Windows x64、.NET Framework 4.8 和包含 Skydive 的 Codex 桌面客户端。请先启动本地代理客户端，确认其 SOCKS5 或混合端口支持免认证的 UDP 转发。

1. 从 **[EasyProxy 官方 Releases](https://github.com/wh054/EasyAgentProxy/releases)** 获取程序并安装，或按[上游构建说明](https://github.com/wh054/EasyAgentProxy#从源码构建)自行编译。请使用实际的 `EasyProxy.exe`，不要把安装器改名。
2. 如从源码使用 CodexWatcher，在项目根目录运行 `.\Build.ps1`，得到 `bin\CodexWatcher.exe`。若已取得编译好的监听器，可跳过编译。
3. 将监听器放在可信且只有你和管理员可以写入的目录。便携版用户可以把它放在 `EasyProxy.exe` 旁边。已安装 EasyProxy 的用户可以在下方配置它的路径。
4. 双击 `CodexWatcher.exe`，再从 Codex 打开 Skydive。EasyProxy 首次使用可能下载 WinDivert 并弹出 UAC，请核对程序来源。
5. 开始一次语音或实时操作，随后完全退出 Skydive。几秒钟后，EasyProxy 的托盘图标应当消失。

**可选桌面入口**　将 [CreateShortcut.ps1](CreateShortcut.ps1) 放在监听器旁边，使用 Windows PowerShell 运行 `.\CreateShortcut.ps1`。它从本机已安装的客户端复制图标，生成「Codex + Skydive」快捷方式，不覆盖已有同名入口。移动监听器后请重新创建快捷方式。

## 代理端口与 EasyProxy 路径

默认自动识别，同目录已有 `EasyProxy.exe` 时无需创建配置文件。要手动设置，将 [CodexWatcher.example.ini](CodexWatcher.example.ini) 复制到 **CodexWatcher.exe 所在目录**，改名为 `CodexWatcher.ini`，以 UTF-8 保存。

**自动识别端口，使用已安装的 EasyProxy**

```ini
Port=auto
EasyProxyPath=C:\Program Files\EasyProxy\EasyProxy.exe
```

**固定端口，使用同目录下的 EasyProxy**

```ini
Port=10808
```

两个选项可以自由组合。路径包含空格时无需引号。修改配置后，退出 Skydive 并等待约 5 秒，再重新打开即可生效。

- 自动模式依次查看 `ALL_PROXY`、已启用的 Windows 手动代理、`HTTPS_PROXY`、`HTTP_PROXY`，再尝试常见端口 `10808`、`7890`、`7891`、`7897`。只使用本机 `127.0.0.1` 或 `localhost` 的端口，按顺序选择第一个通过 SOCKS5 UDP ASSOCIATE 的端口。不解析 PAC，也不扫描局域网。
- 手动模式接受 `1–65535` 的端口，**只检查指定端口**。未通过时本轮不启动代理。如果同时运行多个代理客户端，建议固定端口。
- 本机协商检查不会发出外网测试数据，无法证明远端节点或整条语音链路可用。

## 常用操作与排查

| 命令 | 行为 |
| --- | --- |
| `.\CodexWatcher.exe` | 启动或激活桌面客户端，同时开始监听 |
| `.\CodexWatcher.exe --attach` | 监听已运行的客户端，找不到时直接退出 |
| `.\CodexWatcher.exe --stop` | 停止监听和本轮管理的代理，保留客户端 |

- **没有托盘图标**　查看监听器目录的 `Watcher.log`。出现 `Selected` 表示已选端口，`No local SOCKS5 UDP proxy` 表示没有可用端口，`Start failed` 表示配置或启动出错。目录不可写时不会产生日志。
- **语音不通或 Slow connection**　检查 EasyProxy 日志、UDP 转发及节点质量。可在 EasyProxy 目录运行 `.\EasyProxy.exe skydive check --proxy socks5://127.0.0.1:10808`，按实际端口替换。此诊断会访问外部网络。
- **关闭窗口后还在监听**　监听器每约 800 毫秒检查当前会话的进程路径。客户端可能留在后台，所有匹配的 `ChatGPT.exe` 消失约 2 秒后才触发清理。
- **已手动开启代理**　监听器检测到已有代理后会跳过本轮管理。请避免同时手动切换代理。取消 UAC 或从托盘停止后，当前会话不会反复请求启动。
- **移除**　运行 `.\CodexWatcher.exe --stop` 并等它退出，删除监听器、配置、日志、快捷方式和本地生成的 `CodexWatcher.local.ico`。EasyProxy 与 WinDivert 按各自说明管理。

## 兼容性与开发

当前匹配 MSIX 标识 `OpenAI.Codex_2p2nqsd0c76g0!App` 和包内的 `app\ChatGPT.exe`、`app\resources\skydive\Skydive.exe`。仅安装 Codex CLI 的环境不适用。

原固定端口版配合 EasyProxy v1.15.0 实测过自动启停和语音。v1.15.1 仅核对了代码差异。监听器调用 `skydive start --proxy … --tray`，并依赖当前版本的 Windows 命名事件识别和停止会话。升级前请看[兼容性检查与回滚说明](UPGRADE.md)。

在项目根目录运行 `.\Test.ps1`。测试使用本机回环模拟 SOCKS5 服务与测试进程，无需真实账号、外网、驱动或提权。测试覆盖端口选择、协议协商、配置重载、重复启停及退出顺序。GitHub Actions 工作流在 Windows 上编译、测试并打包监听器。

## 致谢

感谢 [wh054/EasyAgentProxy](https://github.com/wh054/EasyAgentProxy) 提供 Skydive 进程级代理能力。CodexWatcher 是独立第三方工具，与 OpenAI 和 EasyAgentProxy 作者没有官方隶属关系。项目不包含 EasyProxy 源码、可执行文件、WinDivert 驱动或 OpenAI 图标。

## 许可证

CodexWatcher 的原创代码和文档采用 [MIT 许可证](LICENSE)。EasyAgentProxy、WinDivert 和本机客户端图标的权利归各自权利人，使用时请遵循各自的许可条款。
