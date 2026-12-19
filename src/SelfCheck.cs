using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Saber
{
    // 环境自检：14 项检查的顺序、文案与修复键保持原样。
    internal static class SelfCheck
    {
        public static List<CheckItem> Build(AppSettings settings, IList<ServiceDef> defs, int consolePort, string dshUrl, string node)
        {
            var list = new List<CheckItem>();
            var nodeVer = VersionUtil.NodeVersion(node);
            if (!File.Exists(node))
                list.Add(CheckItem.Err("Node 运行时", "找不到 node.exe：" + node, "components", "获取"));
            else if (!VersionUtil.NodeAtLeast(nodeVer, 22, 13, 0))
                list.Add(CheckItem.Err("Node 版本", "当前 " + (nodeVer ?? "未知") + "，桥接要求 >= 22.13.0", "settings"));
            else
                list.Add(CheckItem.Ok("Node 运行时", nodeVer + " · " + node));

            var snow = settings.Paths.SnowLuma;
            var snowMissing = new List<string>();
            if (string.IsNullOrEmpty(snow) || !Directory.Exists(snow)) snowMissing.Add("目录不存在");
            else
            {
                if (!File.Exists(Path.Combine(snow, "index.mjs"))) snowMissing.Add("index.mjs");
                if (!File.Exists(Path.Combine(snow, "node.exe"))) snowMissing.Add("node.exe");
                else
                {
                    var v = VersionUtil.NodeVersion(Path.Combine(snow, "node.exe"));
                    if (!VersionUtil.SnowLumaNodeOk(v)) snowMissing.Add("Node 版本 " + (v ?? "未知") + " 不满足 ^24.22.1/>=26.12.1");
                }
            }
            if (snowMissing.Count > 0)
                list.Add(CheckItem.Err("SnowLuma 组件", string.Join("；", snowMissing), "components", "获取"));
            else
                list.Add(CheckItem.Ok("SnowLuma 组件", "index.mjs、node.exe 就绪 · " + snow));

            var surf = settings.Paths.SurfCore;
            var surfMissing = new List<string>();
            if (string.IsNullOrEmpty(surf) || !Directory.Exists(surf)) surfMissing.Add("目录不存在");
            else
            {
                if (!File.Exists(Path.Combine(surf, @"src\bridge.js"))) surfMissing.Add("src\\bridge.js");
                if (!File.Exists(Path.Combine(surf, "config.json"))) surfMissing.Add("config.json");
                if (!Directory.Exists(Path.Combine(surf, "node_modules"))) surfMissing.Add("node_modules（未 npm install）");
            }
            if (surfMissing.Count > 0)
                list.Add(CheckItem.Err("桥接组件", string.Join("；", surfMissing), "components", "获取"));
            else
                list.Add(CheckItem.Ok("桥接组件", "bridge.js、config.json、依赖就绪"));

            var vp = settings.Paths.VoicePack;
            var voiceMissing = new List<string>();
            if (string.IsNullOrEmpty(vp) || !Directory.Exists(vp)) voiceMissing.Add("目录不存在");
            else
            {
                if (!Directory.Exists(Path.Combine(vp, "voxd"))) voiceMissing.Add("voxd 模块");
                if (!File.Exists(Path.Combine(vp, @".venv\Scripts\pythonw.exe"))) voiceMissing.Add(".venv");
                if (!File.Exists(Path.Combine(vp, @".venv-gsv\Scripts\pythonw.exe"))) voiceMissing.Add(".venv-gsv");
                if (!File.Exists(Path.Combine(vp, @"vendor\GPT-SoVITS\code\api_v2.py"))) voiceMissing.Add("api_v2.py");
                if (!File.Exists(Path.Combine(vp, @"logs\gsv\tts_infer.yaml"))) voiceMissing.Add("tts_infer.yaml");
                if (!File.Exists(Path.Combine(vp, "config.toml"))) voiceMissing.Add("config.toml");
            }
            if (voiceMissing.Count > 0)
                list.Add(CheckItem.Err("语音组件", "缺少：" + string.Join("；", voiceMissing), "components", "获取"));
            else
                list.Add(CheckItem.Ok("语音组件", "GPT-SoVITS、voxd、两个虚拟环境就绪"));

            var map = Proc.ListeningByPort();
            foreach (var def in defs)
            {
                if (def.Id == "dsh") continue;
                var occupied = new List<string>();
                string ownerName = null;
                int ownerPid = 0;
                foreach (var port in def.Ports)
                {
                    Listener l;
                    if (map.TryGetValue(port, out l))
                    {
                        var name = Proc.Name(l.Pid);
                        occupied.Add(port + " → " + (name ?? "未知进程") + "（PID " + l.Pid + "）");
                        ownerName = name;
                        ownerPid = l.Pid;
                    }
                }
                if (occupied.Count == 0)
                {
                    list.Add(CheckItem.Ok(def.Title + " 端口", string.Join(" / ", def.Ports) + " 空闲"));
                }
                else if (ownerName == null)
                {
                    list.Add(CheckItem.Warn(def.Title + " 端口",
                        string.Join("；", occupied) + " · 无法读取进程名（可能权限不足），请以管理员身份重试",
                        null, null));
                }
                else if (IsExpectedName(def, ownerName))
                {
                    list.Add(CheckItem.Ok(def.Title + " 端口", string.Join("；", occupied) + " · 运行中"));
                }
                else
                {
                    list.Add(CheckItem.Err(def.Title + " 端口", string.Join("；", occupied) + " 被其他程序占用", null));
                }
            }

            try
            {
                var lockPath = Path.Combine(surf ?? "", @"state\bridge.lock");
                if (File.Exists(lockPath))
                {
                    int lpid;
                    int.TryParse(File.ReadAllText(lockPath).Trim(), out lpid);
                    bool alive = lpid > 0 && Proc.IsAlive(lpid);
                    bool portUp = map.ContainsKey(consolePort);
                    Listener owner = null;
                    map.TryGetValue(consolePort, out owner);
                    if (portUp && alive && owner != null && owner.Pid == lpid)
                        list.Add(CheckItem.Ok("桥接锁", "PID " + lpid + " 与端口 " + consolePort + " 一致"));
                    else if (portUp && !alive)
                        list.Add(CheckItem.Warn("桥接锁",
                            "端口 " + consolePort + " 在监听，但读不到锁里的 PID " + lpid + "（可能权限不足）；请勿手动删除锁",
                            null, null));
                    else if (portUp)
                        list.Add(CheckItem.Warn("桥接锁",
                            "锁 PID " + lpid + " 与端口占用者 PID " + (owner == null ? 0 : owner.Pid) + " 不一致，可能有双实例",
                            null, null));
                    else if (alive)
                        list.Add(CheckItem.Warn("桥接锁", "锁里 PID " + lpid + " 仍存活，但端口空闲；启动时桥接会自行判定", null, null));
                    else
                        list.Add(CheckItem.Warn("桥接锁", "残留锁文件（PID " + lpid + " 已退出），可安全清理", "clean-lock", "清理"));
                }
                else if (map.ContainsKey(consolePort))
                    list.Add(CheckItem.Warn("桥接锁", "端口在监听但缺少 bridge.lock（可能由旧脚本启动）", null, null));
                else
                    list.Add(CheckItem.Ok("桥接锁", "无残留锁"));
            }
            catch (Exception ex)
            {
                list.Add(CheckItem.Warn("桥接锁", "检查失败：" + ex.Message, null, null));
            }

            bool dshNow = Http.LooksLikeDsh(dshUrl, 2000);
            if (dshNow)
                list.Add(CheckItem.Ok("DSH 连接", dshUrl));
            else if (string.IsNullOrEmpty(dshUrl))
                list.Add(CheckItem.Err("DSH 连接", "config.json 里没有 dsh.baseUrl", "sync-dsh", "同步 DSH"));
            else
                list.Add(CheckItem.Warn("DSH 连接", dshUrl + " 不可达；DSH 可能换了端口，点“同步 DSH”自动发现", "sync-dsh", "同步 DSH"));

            try
            {
                var drives = new List<string>();
                foreach (var p in new[] { snow, surf, vp })
                {
                    if (string.IsNullOrEmpty(p)) continue;
                    var root = Path.GetPathRoot(p);
                    if (!string.IsNullOrEmpty(root) && !drives.Contains(root)) drives.Add(root);
                }
                foreach (var d in drives)
                {
                    var di = new DriveInfo(d);
                    var freeGb = di.AvailableFreeSpace / 1024.0 / 1024.0 / 1024.0;
                    if (freeGb < 2)
                        list.Add(CheckItem.Warn("磁盘空间", d + " 仅剩 " + freeGb.ToString("0.0") + " GB", null, null));
                    else
                        list.Add(CheckItem.Ok("磁盘空间", d + " 剩余 " + freeGb.ToString("0.0") + " GB"));
                }
            }
            catch (Exception ex)
            {
                list.Add(CheckItem.Warn("磁盘空间", "检查失败：" + ex.Message, null, null));
            }

            try
            {
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var names = new[] { "启动Saber语音.bat", "启动SnowLuma.bat", "启动桥接.bat", "停止Saber.bat", "yu.bat" };
                var found = names.Count(n => File.Exists(Path.Combine(desktop, n)));
                if (found > 0)
                    list.Add(CheckItem.Info("旧启动脚本", "桌面还有 " + found + " 个旧 .bat，可归档以免误点", "archive", "归档"));
                else
                    list.Add(CheckItem.Ok("旧启动脚本", "桌面已无旧脚本"));
            }
            catch { }

            try
            {
                string writeError;
                if (SettingsStore.TestWritable(out writeError))
                    list.Add(CheckItem.Ok("数据目录", "可读写 · " + SettingsStore.Root + (SettingsStore.Portable ? "（便携模式）" : "")));
                else
                    list.Add(CheckItem.Err("数据目录", writeError, null, null));
            }
            catch (Exception ex)
            {
                list.Add(CheckItem.Err("数据目录", "不可写：" + ex.Message, null, null));
            }

            return list;
        }


        public static bool IsExpectedName(ServiceDef def, string name)
        {
            if (def == null || string.IsNullOrEmpty(name)) return false;
            var n = name.ToLowerInvariant().Replace(".exe", "");
            return def.Names.Any(x => x.Equals(n, StringComparison.OrdinalIgnoreCase));
        }
    }
}
