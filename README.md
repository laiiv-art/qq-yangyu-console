# SnowLuma 控制台

> **SnowLuma QQ 机器人一体化启动器**（原名「Saber 控制台」）：把 QQ 机器人协议端（SnowLuma / OneBot）、
> GPT-SoVITS、voxd、SurfCore 桥接、DeepSeek Harness 五个本地服务的启动、停止、自检和日志，收进一个 Windows 窗口。

![主界面](assets/shot-main.png)

## 这是什么

SnowLuma（QQ 协议端）、GPT-SoVITS（语音合成）、voxd（语音前端）、SurfCore（桥接）、
DeepSeek Harness（DSH）各自都要手动开终端、等端口、看日志、排查残留锁。这个控制台把它们
合并成一个原生 WinForms 小工具：一个「一键启动」按依赖顺序拉起全部服务，并等端口真正就绪再走下一步；
一个「全部停止」安全地停掉它们；出问题时「自检」直接告诉你哪里不对。

- 语言 / 平台：C#（.NET Framework 4.x WinForms），仅 Windows 10 / 11 x64
- 依赖：系统自带的 .NET Framework 4.x（用 `csc.exe` 编译，**无需安装 .NET SDK**）
- 体积：单 exe（约 190 KB），无第三方 NuGet 依赖；平时只访问 127.0.0.1，
  仅在你主动使用「首次使用 / 外部组件」或 `获取外部组件.cmd` 时，才会从清单里的官方地址下载组件

## 功能

- **一键启动 / 全部停止 / 重启后端**：按 SnowLuma → GPT-SoVITS → voxd → 桥接 的顺序启动，
  每一步都轮询端口就绪，而不是 `timeout /t 8` 硬等。
- **停止不误杀**：停止桥接前用「端口 → PID → 进程名 + 命令行包含 `bridge.js`」三重校验；
  先停守护 `cmd` 再结束进程树；确认端口释放后才删 `bridge.lock`。校验不通过就拒绝结束并写明原因。
- **单实例**：重复双击快捷方式会把已有窗口（包括藏在托盘里的）叫到前台。
- **自检 14 项**：Node 版本、组件文件、五个服务端口、桥接锁、DSH 探活、磁盘空间、旧脚本、目录可写性……
  带按钮的项目可一键处理（同步 DSH、清理残留锁、归档旧脚本；缺失的组件显示「获取」）。
- **首次使用 · 按需获取外部组件**：一个界面列出 5 个外部组件的状态（已就绪 / 未安装 / 需手动），
  勾选后「下载所选」或「一键下载全部」；下载前检查磁盘空间、校验 SHA-256 / SHA-512，
  临时文件只放在 `%TEMP%\snowluma-setup` 并自动清理，不覆盖已有配置。
  仓库不打包任何组件，只引用官方发布地址；也可以不用界面，直接跑 `获取外部组件.cmd`。
- **DSH 端口同步**：扫描本机 127.0.0.1 监听端口，用 `/api/status` 识别 DSH，把地址写回
  `surfcore\config.json`（原文件自动备份为 `config.json.bak`）。
- **日志查看**：应用 / 桥接 / SnowLuma / GPT-SoVITS / voxd 五个来源，只读尾部 240 行，支持刷新与打开目录。
- **托盘与窗口**：关闭即退出（默认）或最小化到托盘，可在设置里切换；窗口跑丢可「重置窗口位置」。
- **Saber 看板娘互动**（可关）：背景插画、点左上角头像摸头（羁绊值持久化）、情境台词。

| 设置 | 自检 |
| --- | --- |
| ![设置](assets/shot-settings.png) | ![自检](assets/shot-check.png) |

## 外部组件（不包含在仓库里）

本程序负责**本地进程托管**，不内置也不重新分发以下外部组件。可以首次打开控制台时按需获取，
也可以用脚本或手动下载；各组件遵循各自的许可：

| 组件 | 作用 | 官方发布地址 | 获取方式 | 默认端口 |
| --- | --- | --- | --- | --- |
| [SnowLuma](https://github.com/TomyJan/SnowLuma/releases/tag/v2.4.2) | QQ 协议端（OneBot） | TomyJan/SnowLuma v2.4.2 | 自动（约 41 MB） | 3000 / 3001（WebUI 5099） |
| [SurfCore](https://github.com/Mieksido/surfcore/tree/v0.8.9) | QQ / B 站桥接（`bridge.js`） | Mieksido/surfcore v0.8.9 | 自动（约 13 MB，上游未声明许可、无官方校验值） | 3100 |
| [DeepSeek Harness（DSH）](https://github.com/deepseek-ai/deepseek-harness/releases) | 本地 Agent 运行时（桌面端） | DeepSeek 官方 CDN 安装包 0.3.0-rc.4 | 自动下载安装包（约 298 MB），校验后打开安装程序 | 自动发现 |
| [Node.js](https://nodejs.org/dist/v22.24.0/) | JS 运行时（SurfCore 要求 ≥ 22.13） | nodejs.org v22.24.0 | 自动（约 34 MB） | — |
| [语音包（SurfVoiceLocal）](https://github.com/Mieksido/surfvoicelocal/releases/tag/v0.1.0) | voxd + GPT-SoVITS + 模型 | Mieksido/surfvoicelocal v0.1.0 | 手动（约 7.3 GB） | 9880 / 8765 |

路径默认值见 `settings.example.json`，首次运行后可在「设置」里改成你的实际路径。
下载细节、安装位置、校验与常见问题见 [docs/首次使用.md](docs/首次使用.md)；
完整用法见 [使用说明.md](使用说明.md)。

## 编译与运行

```bat
build.bat
```

需要 Windows 自带的 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（.NET Framework 4.x）。
编译产物为 `SnowLumaConsole.exe`，直接双击运行。也可以把源码放进任意目录用 Visual Studio / `dotnet` 之外的
任意 C# 编译器编译（入口 `src\Program.cs`）。

> 小提示：如果 exe 放在被某种策略限制写入的目录（例如某些工具的工作区沙箱），
> 进程对配置文件的写入会被拒绝——把 exe 放到普通目录再运行即可。

首次运行会在 exe 同目录自动生成 `settings.json`（可参考 `settings.example.json` 的字段）。

### 命令行

| 参数 | 作用 |
| --- | --- |
| `--selftest` | 跑一遍自检，结果写到 `logs\selftest.txt` |
| `--selftest --dump` | 同上，附带控件布局树（排错用） |
| `--sync-dsh` | 只做一次 DSH 端口发现并写回配置，结果写 `logs\sync-dsh.log` |
| `--shot <路径>` / `--shot-demo` / `--shot-settings` / `--shot-check` / `--shot-components` | 截图，用于文档 |
| `--components-run <计划>` `--components-out <文件>` | 无界面执行组件获取计划（如 `all`、`only:node,snowluma`）并输出结果 |
| `--version` | 打印版本号 |

维护与测试：清单可用环境变量 `SNOWLUMA_COMPONENTS_JSON=<路径>` 临时覆盖（旧的 `SABER_COMPONENTS_JSON` 仍兼容；不改代码、不改内置清单）。

## 目录结构

```
SnowLumaConsole\
├─ SnowLumaConsole.exe        主程序
├─ build.bat               一键编译（系统自带 csc）
├─ components.json         外部组件清单（内嵌进 exe，脚本共用）
├─ 获取外部组件.cmd          命令行版组件获取（调用 scripts\setup-components.ps1）
├─ scripts\                组件获取脚本
├─ docs\首次使用.md         外部组件获取指南（安装位置、校验、FAQ）
├─ src\                    C# 源码：Core / Widgets / MainForm / Dialogs / Setup / Program
├─ assets\                 图标、头像、背景插画与界面截图
├─ 使用说明.md              完整使用说明
├─ 审查报告.md              旧 .bat 脚本的问题清单与对照
├─ settings.example.json   配置示例
└─ logs\                   运行时日志（自动生成）
```

## 已知限制

- 仅支持 Windows；界面为 WinForms 自绘控件，没有 UIA 自动化接口。
- 读不到某些进程信息时需要「以管理员身份运行」；此时停止操作会如实拒绝，不会盲杀。
- 角色头像与背景插画（`assets\saber*.png/jpg`）版权归原作者所有，仅作个人桌面用途；
  不喜欢可在「设置 → 外观与互动」关闭，或替换为自己的图片。
- 外部组件下载只在用户手动点击或运行脚本时发起，不会后台自动检查更新；
  语音包体积约 7.3 GB 且涉及 Python 虚拟环境，保持手动安装；
  SurfCore 上游仓库未声明许可证，下载其源码归档前请自行了解。
- 清单里的版本号是写这份说明时的状态；组件发布新版本后可更新 `components.json` 重新编译，
  旧版本链接失效时界面会如实报错，不影响已有组件运行。

## 许可

代码以 [MIT License](LICENSE) 发布。外部组件（SnowLuma、SurfCore、DSH、GPT-SoVITS 等）
遵循它们各自的许可；本仓库不包含它们的代码与模型。
