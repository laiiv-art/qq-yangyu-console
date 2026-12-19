# QQ养鱼一体化控制台

[English](README.en.md) | **简体中文**

> **QQ养鱼一体化控制台**（QQ 机器人 × 语音合成 × 桥接一体化启动器；原名「SnowLuma 控制台」「Saber 控制台」）：把 QQ 机器人协议端（SnowLuma / OneBot）、
> GPT-SoVITS、voxd、SurfCore 桥接、DeepSeek Harness 五个本地服务的启动、停止、自检和日志，收进一个 Windows 窗口。

![主界面](assets/shot-main.png)

## 这是什么

SnowLuma（QQ 协议端）、GPT-SoVITS（语音合成）、voxd（语音前端）、SurfCore（桥接）、
DeepSeek Harness（DSH）各自都要手动开终端、等端口、看日志、排查残留锁。这个控制台把它们
合并成一个原生 WinForms 小工具：一个「一键启动」按依赖顺序拉起全部服务，并等端口真正就绪再走下一步；
一个「全部停止」安全地停掉它们；出问题时「自检」直接告诉你哪里不对。

- 语言 / 平台：C#（.NET Framework 4.x WinForms），仅 Windows 10 / 11 x64；PerMonitorV2 高 DPI，主要控件提供键盘操作与无障碍名称/角色
- 依赖：系统自带的 .NET Framework 4.x（用 `csc.exe` 编译，**无需安装 .NET SDK**）
- 体积：单 exe（约 220 KB），无第三方 NuGet 依赖；平时只访问 127.0.0.1，
  仅在你主动使用「首次使用 / 外部组件」「检查更新…」或 `获取外部组件.cmd` 时，才会访问清单里的官方地址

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
- **数据目录与便携模式**：`settings.json`、日志、归档和清单缓存默认放在 `%LOCALAPPDATA%\SnowLumaConsole`，
  exe 放只读目录也能正常保存设置；首次运行会从程序目录迁移旧 `settings.json`（原文件保留）。
  需要便携时用 `--portable` 或在 exe 旁放一个 `portable.txt`；`SNOWLUMA_DATA_DIR` 可临时覆盖。
- **DSH 端口同步更稳**：扫描 127.0.0.1 监听端口并按证据分级（`/api/status` 签名确认、401 + 进程名确认、仅端口响应待确认）。
  当前地址可用就不改；只有**唯一确认**的候选才会自动写回 `surfcore\config.json`（原文件备份为 `config.json.bak`）；
  发现多个可确认实例或只有待确认候选时会弹出选择框，不会自动串到别的实例（`--sync-dsh` 返回码 3）。
- **清单刷新与检查更新**：菜单 →「检查更新…」可手动检查 GitHub 最新版本，并可刷新外部组件清单
  （校验格式与校验值、拒绝降级，缓存到数据目录）；下载地址失效时无需等待有人撞上——
  仓库的 [.github/workflows/link-check.yml](.github/workflows/link-check.yml) 会定时巡检清单链接。全程不会自动下载或安装更新。
- **高 DPI 与无障碍**：PerMonitorV2 清单 + WinForms DPI 布局，125% / 150% 不裁切；按钮、卡片、
  状态药丸可用 Tab 聚焦、Enter / Space 触发，并提供 AccessibleName / AccessibleRole 与焦点状态；
  自绘控件的完整 UIA 读屏支持仍在逐步完善。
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
| [SurfCore](https://github.com/Mieksido/surfcore/tree/v0.8.9) | QQ / B 站桥接（`bridge.js`） | Mieksido/surfcore v0.8.9 | 自动（约 13 MB；上游未声明许可，校验值为维护者实测记录） | 3100 |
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

> 小提示：v1.4.0 起配置和日志默认写入 `%LOCALAPPDATA%\SnowLumaConsole`，exe 放在受限目录也能正常使用；
> 需要把数据放回程序目录时加 `--portable` 或在 exe 旁放 `portable.txt`。

首次运行会在数据目录生成 `settings.json`（字段可参考 `settings.example.json`）；旧版在程序目录的 `settings.json` 会自动复制过去。

### 命令行

| 参数 | 作用 |
| --- | --- |
| `--selftest` | 跑一遍自检，结果写到 `logs\selftest.txt` |
| `--selftest --dump` | 同上，附带控件布局树（排错用） |
| `--sync-dsh` | 只做一次 DSH 端口发现并写回配置，结果写数据目录的 `logs\sync-dsh.log`（返回码 0 成功/已可用、2 失败、3 多候选或仅待确认不自动写） |
| `--refresh-catalog` | 刷新外部组件清单到数据目录缓存（成功返回 0，失败返回 2） |
| `--update-check` | 检查 GitHub 最新版本，结果写数据目录的 `logs\update-check.log`（成功 0、失败 2） |
| `--shot <路径>` / `--shot-demo` / `--shot-settings` / `--shot-check` / `--shot-components` / `--shot-update` | 截图，用于文档 |
| `--components-run <计划>` `--components-out <文件>` | 无界面执行组件获取计划（如 `all`、`only:node,snowluma`）并输出结果 |
| `--version` | 打印版本号 |

维护与测试：清单可用环境变量 `SNOWLUMA_COMPONENTS_JSON=<路径>` 临时覆盖（旧的 `SABER_COMPONENTS_JSON` 仍兼容；不改代码、不改内置清单）；
更新检查可用 `SNOWLUMA_UPDATE_API` 指向测试地址；`SNOWLUMA_DATA_DIR` 指定数据目录，`--portable` / exe 旁 `portable.txt` 启用便携模式。
脚本 `scripts/check-links.mjs` 可本地检查清单链接，GitHub Actions 每周巡检并支持手动触发。
自动化测试：`powershell -ExecutionPolicy Bypass -File tests\run.ps1`（本地 HTTP 夹具覆盖组件下载/校验/磁盘不足/取消、清单刷新与降级保护、检查更新、链接巡检、DSH 探测分级、自检与仓库一致性，测试数据只写 `tests\.work`）；推送到 GitHub 后由 `.github\workflows\ci.yml` 在 Linux 与 Windows 上自动执行。

## 目录结构

```
SnowLumaConsole\
├─ SnowLumaConsole.exe        主程序
├─ SnowLumaConsole.exe.config 运行时配置（高 DPI 声明，随 exe 一起分发）
├─ app.manifest / app.config   DPI 感知与运行时清单源文件
├─ build.bat               一键编译（系统自带 csc）
├─ components.json         外部组件清单（内嵌进 exe，脚本共用）
├─ 获取外部组件.cmd          命令行版组件获取（调用 scripts\setup-components.ps1）
├─ scripts\                组件获取脚本，以及 check-links.mjs 链接巡检
├─ .github\workflows\         GitHub Actions（CI 构建测试 + 每周清单链接巡检）
├─ docs\首次使用.md         外部组件获取指南（安装位置、校验、FAQ）
├─ src\                    C# 源码（按职责拆分：Core 基础/配置/HTTP，MainForm 与 MainForm.Ui 主窗口，
│                             各对话框，Supervisor 服务守护，Setup 组件安装，Program/CommandLine/Diagnostics
│                             启动与命令行，SelfCheck 自检等）
├─ tests\                   自动化测试（run.ps1 + 本地 HTTP 夹具 + 一致性检查）
├─ assets\                 图标、头像、背景插画与界面截图
├─ 使用说明.md              完整使用说明
├─ 审查报告.md              旧 .bat 脚本的问题清单与对照
├─ settings.example.json   配置示例
└─ logs\                   旧版本遗留的日志目录（v1.4.0 起日志在数据目录）
```

数据目录默认是 `%LOCALAPPDATA%\SnowLumaConsole`（`settings.json`、`logs`、`archive`、`cache`）；
卸载时删除程序目录与这个数据目录即可。

## 已知限制

- 仅支持 Windows；界面为 WinForms 自绘控件，主要控件已提供 AccessibleName / AccessibleRole 与键盘操作，
  但复杂 UI 自动化仍不如原生控件完善。
- 读不到某些进程信息时需要「以管理员身份运行」；此时停止操作会如实拒绝，不会盲杀。
- 角色头像与背景插画（`assets\saber*.png/jpg`）版权归原作者所有，仅作个人桌面用途；
  不喜欢可在「设置 → 外观与互动」关闭，或替换为自己的图片。
- 外部组件下载只在用户手动点击或运行脚本时发起，不会后台自动检查或安装更新；
  「检查更新…」与刷新清单只在用户手动操作（或命令行 `--update-check` / `--refresh-catalog`）时访问网络；
  语音包体积约 7.3 GB 且涉及 Python 虚拟环境，保持手动安装；
  SurfCore 上游仓库未声明许可证，下载其源码归档前请自行了解。
- 清单里的版本号是写这份说明时的状态；组件发布新版本后可点「检查更新…」刷新清单缓存，
  脚本可用 `-RefreshManifest`，或更新 `components.json` 重新编译；旧版本链接失效时界面会如实报错，不影响已有组件运行。

## 许可

代码以 [MIT License](LICENSE) 发布。外部组件（SnowLuma、SurfCore、DSH、GPT-SoVITS 等）
遵循它们各自的许可；本仓库不包含它们的代码与模型。
