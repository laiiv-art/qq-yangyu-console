# Saber 控制台

> 把 QQ 机器人（SnowLuma）、GPT-SoVITS、voxd、SurfCore 桥接、DeepSeek Harness 五个本地服务的
> 启动、停止、自检和日志，收进一个 Windows 窗口。

![主界面](assets/shot-main.png)

## 这是什么

SnowLuma（QQ 协议端）、GPT-SoVITS（语音合成）、voxd（语音前端）、SurfCore（桥接）、
DeepSeek Harness（DSH）各自都要手动开终端、等端口、看日志、排查残留锁。这个控制台把它们
合并成一个原生 WinForms 小工具：一个「一键启动」按依赖顺序拉起全部服务，并等端口真正就绪再走下一步；
一个「全部停止」安全地停掉它们；出问题时「自检」直接告诉你哪里不对。

- 语言 / 平台：C#（.NET Framework 4.x WinForms），仅 Windows 10 / 11 x64
- 依赖：系统自带的 .NET Framework 4.x（用 `csc.exe` 编译，**无需安装 .NET SDK**）
- 体积：单 exe，无第三方 NuGet 依赖，无联网行为（只访问 127.0.0.1）

## 功能

- **一键启动 / 全部停止 / 重启后端**：按 SnowLuma → GPT-SoVITS → voxd → 桥接 的顺序启动，
  每一步都轮询端口就绪，而不是 `timeout /t 8` 硬等。
- **停止不误杀**：停止桥接前用「端口 → PID → 进程名 + 命令行包含 `bridge.js`」三重校验；
  先停守护 `cmd` 再结束进程树；确认端口释放后才删 `bridge.lock`。校验不通过就拒绝结束并写明原因。
- **单实例**：重复双击快捷方式会把已有窗口（包括藏在托盘里的）叫到前台。
- **自检 14 项**：Node 版本、组件文件、五个服务端口、桥接锁、DSH 探活、磁盘空间、旧脚本、目录可写性……
  带「处理」按钮的项目可一键修复（同步 DSH、清理残留锁、归档旧脚本）。
- **DSH 端口同步**：扫描本机 127.0.0.1 监听端口，用 `/api/status` 识别 DSH，把地址写回
  `surfcore\config.json`（原文件自动备份为 `config.json.bak`）。
- **日志查看**：应用 / 桥接 / SnowLuma / GPT-SoVITS / voxd 五个来源，只读尾部 240 行，支持刷新与打开目录。
- **托盘与窗口**：关闭即退出（默认）或最小化到托盘，可在设置里切换；窗口跑丢可「重置窗口位置」。
- **Saber 互动**（可关）：背景插画、点左上角头像摸头（羁绊值持久化）、情境台词。

| 设置 | 自检 |
| --- | --- |
| ![设置](assets/shot-settings.png) | ![自检](assets/shot-check.png) |

## 它不管什么

本程序只负责**本地进程托管**，不包含也不打包以下外部组件，需要你先自行装好：

| 组件 | 作用 | 默认端口 |
| --- | --- | --- |
| [SnowLuma](https://github.com/SnowLuma/SnowLuma) | QQ 协议端（OneBot） | 3000 / 3001（WebUI 5099） |
| SurfCore | QQ / B 站桥接（`bridge.js`） | 3100 |
| GPT-SoVITS | 语音合成 API | 9880 |
| voxd | 语音前端 | 8765 |
| DeepSeek Harness（DSH） | 本地 Agent 运行时（Web / 桌面端） | 自动发现 |

路径默认值见 `settings.example.json`，首次运行后可在「设置」里改成你的实际路径。
详见 [使用说明.md](使用说明.md)。

## 编译与运行

```bat
build.bat
```

需要 Windows 自带的 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（.NET Framework 4.x）。
编译产物为 `SaberConsole.exe`，直接双击运行。也可以把源码放进任意目录用 Visual Studio / `dotnet` 之外的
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
| `--shot <路径>` / `--shot-demo` / `--shot-settings` / `--shot-check` | 截图，用于文档 |

## 目录结构

```
Saber控制台\
├─ SaberConsole.exe        主程序
├─ build.bat               一键编译（系统自带 csc）
├─ src\                    C# 源码：Core / Widgets / MainForm / Dialogs / Program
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

## 许可

代码以 [MIT License](LICENSE) 发布。外部组件（SnowLuma、SurfCore、DSH、GPT-SoVITS 等）
遵循它们各自的许可；本仓库不包含它们的代码与模型。
