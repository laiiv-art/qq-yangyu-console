using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saber
{
    internal class StopOutcome
    {
        public bool Ok;
        public bool Refused;
        public bool NotRunning;
        public bool IsDsh;
        public string Reason;
        public int Pid;
        public string Title;
    }

    // 服务启动与停止：所有进程句柄、身份校验和桥接守护只在 ServiceSupervisor 里操作。
    internal class ServiceSupervisor
    {
        private readonly AppSettings _settings;
        private readonly IList<ServiceDef> _defs;
        private readonly Dictionary<string, Process> _procs;
        private readonly Dictionary<string, DateTime> _pending;
        private readonly Dictionary<string, int> _pendingSeconds;
        private readonly Dictionary<string, string> _pendingHint;
        private readonly Action<string, string> _setError;
        private readonly Action<string> _clearError;
        private readonly Func<string> _resolveNode;
        private readonly Func<bool> _syncDsh;

        public bool BridgeWanted;
        public int BridgeRestarts;
        public DateTime LastBridgeExit = DateTime.MinValue;

        public ServiceSupervisor(AppSettings settings, IList<ServiceDef> defs,
            Dictionary<string, Process> procs, Dictionary<string, DateTime> pending,
            Dictionary<string, int> pendingSeconds, Dictionary<string, string> pendingHint,
            Action<string, string> setError, Action<string> clearError,
            Func<string> resolveNode, Func<bool> syncDsh)
        {
            _settings = settings;
            _defs = defs;
            _procs = procs;
            _pending = pending;
            _pendingSeconds = pendingSeconds;
            _pendingHint = pendingHint;
            _setError = setError;
            _clearError = clearError;
            _resolveNode = resolveNode;
            _syncDsh = syncDsh;
        }

        private ServiceDef DefById(string id)
        {
            return _defs.FirstOrDefault(d => d.Id == id);
        }

        private int FirstPort(string id)
        {
            var d = DefById(id);
            return d != null && d.Ports.Length > 0 ? d.Ports[0] : 0;
        }

        private Process ProcFor(string id)
        {
            Process p;
            return _procs.TryGetValue(id, out p) ? p : null;
        }

        public bool ProcHasExited(string id)
        {
            var p = ProcFor(id);
            return p != null && SafeHasExited(p);
        }

        public static bool SafeHasExited(Process p)
        {
            try { return p.HasExited; } catch { return false; }
        }

        public static string ExitCodeSafe(Process p)
        {
            if (p == null) return "?";
            try { return p.ExitCode.ToString(); } catch { return "?"; }
        }

        public void SetPending(string id, int seconds, string hint)
        {
            _pending[id] = DateTime.Now.AddSeconds(seconds);
            _pendingSeconds[id] = seconds;
            _pendingHint[id] = hint;
            if (_clearError != null) _clearError(id);
        }

        public bool Launch(string id, bool skipSync)
        {
            if (_pending.ContainsKey(id)) return false;
            switch (id)
            {
                case "snow": return LaunchSnow();
                case "gsv": return LaunchGsv();
                case "voxd": return LaunchVoxd();
                case "bridge": return LaunchBridge(skipSync);
                default: return false;
            }
        }

        private bool LaunchSnow()
        {
            var dir = _settings.Paths.SnowLuma;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                _setError("snow", "找不到 SnowLuma 目录，请在设置里修改");
                return false;
            }
            if (!File.Exists(Path.Combine(dir, "index.mjs")))
            {
                _setError("snow", "SnowLuma 目录里没有 index.mjs");
                return false;
            }
            var node = Path.Combine(dir, "node.exe");
            if (!File.Exists(node))
            {
                _setError("snow", "SnowLuma 目录里没有 node.exe");
                return false;
            }
            var ver = VersionUtil.NodeVersion(node);
            if (!VersionUtil.SnowLumaNodeOk(ver))
            {
                _setError("snow", "自带 Node 版本不满足要求（需要 ^24.22.1 或 >=26.12.1，当前 " + (ver ?? "未知") + "）");
                return false;
            }
            if (PortBlocked("snow")) return false;
            try
            {
                var p = Proc.StartService(node, "index.mjs", dir, null, "snowluma.log", null);
                _procs["snow"] = p;
                SetPending("snow", 120, "正在启动 QQ 网关…");
                Log.App("启动 SnowLuma（PID " + p.Id + "）");
                return true;
            }
            catch (Exception ex)
            {
                _setError("snow", "启动失败：" + ex.Message);
                return false;
            }
        }

        private bool LaunchGsv()
        {
            var vp = _settings.Paths.VoicePack;
            if (string.IsNullOrEmpty(vp) || !Directory.Exists(vp))
            {
                _setError("gsv", "找不到语音包目录，请在设置里修改");
                return false;
            }
            var py = Path.Combine(vp, @".venv-gsv\Scripts\pythonw.exe");
            var codeDir = Path.Combine(vp, @"vendor\GPT-SoVITS\code");
            var api = Path.Combine(codeDir, "api_v2.py");
            var cfg = Path.Combine(vp, @"logs\gsv\tts_infer.yaml");
            if (!File.Exists(py)) { _setError("gsv", "缺少 .venv-gsv 解释器"); return false; }
            if (!File.Exists(api)) { _setError("gsv", "缺少 vendor\\GPT-SoVITS\\code\\api_v2.py"); return false; }
            if (!File.Exists(cfg)) { _setError("gsv", "缺少 logs\\gsv\\tts_infer.yaml"); return false; }
            if (PortBlocked("gsv")) return false;
            try
            {
                var env = new Dictionary<string, string>();
                env["PYTHONPATH"] = Path.Combine(codeDir, "GPT_SoVITS") + ";" + codeDir;
                env["PYTHONIOENCODING"] = "utf-8";
                env["PYTHONUNBUFFERED"] = "1";
                env["PYTHONUTF8"] = "1";
                var args = "-s \"" + api + "\" -a 127.0.0.1 -p " + FirstPort("gsv") + " -c \"" + cfg + "\"";
                var p = Proc.StartService(py, args, codeDir, env, "gsv.log", null);
                _procs["gsv"] = p;
                SetPending("gsv", 240, "正在加载 GPT-SoVITS 模型…");
                Log.App("启动 GPT-SoVITS（PID " + p.Id + "，端口 " + FirstPort("gsv") + "）");
                return true;
            }
            catch (Exception ex)
            {
                _setError("gsv", "启动失败：" + ex.Message);
                return false;
            }
        }

        private bool LaunchVoxd()
        {
            var vp = _settings.Paths.VoicePack;
            if (string.IsNullOrEmpty(vp) || !Directory.Exists(vp))
            {
                _setError("voxd", "找不到语音包目录，请在设置里修改");
                return false;
            }
            var py = Path.Combine(vp, @".venv\Scripts\pythonw.exe");
            var cfg = Path.Combine(vp, "config.toml");
            if (!File.Exists(py)) { _setError("voxd", "缺少 .venv 解释器"); return false; }
            if (!File.Exists(cfg)) { _setError("voxd", "缺少 config.toml"); return false; }
            if (!Directory.Exists(Path.Combine(vp, "voxd"))) { _setError("voxd", "缺少 voxd 模块目录"); return false; }
            if (PortBlocked("voxd")) return false;
            try
            {
                var env = new Dictionary<string, string>();
                env["PYTHONIOENCODING"] = "utf-8";
                env["PYTHONUNBUFFERED"] = "1";
                env["PYTHONUTF8"] = "1";
                var args = "-m voxd --config \"" + cfg + "\"";
                var p = Proc.StartService(py, args, vp, env, "voxd.log", null);
                _procs["voxd"] = p;
                SetPending("voxd", 90, "正在启动语音服务…");
                Log.App("启动 voxd（PID " + p.Id + "，端口 " + FirstPort("voxd") + "）");
                return true;
            }
            catch (Exception ex)
            {
                _setError("voxd", "启动失败：" + ex.Message);
                return false;
            }
        }

        private bool LaunchBridge(bool skipSync)
        {
            var surf = _settings.Paths.SurfCore;
            if (string.IsNullOrEmpty(surf) || !Directory.Exists(surf))
            {
                _setError("bridge", "找不到 SurfCore 目录，请在设置里修改");
                return false;
            }
            var js = Path.Combine(surf, @"src\bridge.js");
            if (!File.Exists(js))
            {
                _setError("bridge", "缺少 src\\bridge.js");
                return false;
            }
            var node = _resolveNode();
            if (!File.Exists(node))
            {
                _setError("bridge", "找不到 node.exe，请检查设置");
                return false;
            }
            if (!skipSync && _syncDsh != null)
            {
                // 桥接启动前先对齐 DSH 端口（旧端口会导致 401 假死）。
                _syncDsh();
            }
            if (PortBlocked("bridge")) return false;
            CleanDeadLock();
            try
            {
                var p = Proc.StartService(node, "src\\bridge.js", surf, null, "bridge-stdout.log", null);
                _procs["bridge"] = p;
                BridgeWanted = true;
                BridgeRestarts = 0;
                LastBridgeExit = DateTime.MinValue;
                SetPending("bridge", 50, "正在连接 DSH…");
                Log.App("启动 SurfCore 桥接（PID " + p.Id + "）");
                return true;
            }
            catch (Exception ex)
            {
                _setError("bridge", "启动失败：" + ex.Message);
                return false;
            }
        }

        private bool PortBlocked(string id)
        {
            var def = DefById(id);
            if (def == null) return false;
            var map = Proc.ListeningByPort();
            foreach (var port in def.Ports)
            {
                Listener l;
                if (!map.TryGetValue(port, out l)) continue;
                var name = Proc.Name(l.Pid);
                if (SelfCheck.IsExpectedName(def, name))
                {
                    Log.App(def.Title + " 已在运行（PID " + l.Pid + "）");
                    return true;
                }
                _setError(id, "端口 " + port + " 被 " + (name ?? "其他程序") + "（PID " + l.Pid + "）占用");
                return true;
            }
            return false;
        }

        public void CheckBridgeAutoRestart(Func<string, bool> isServiceUp, bool suppress)
        {
            if (!_settings.AutoRestartBridge || !BridgeWanted || suppress) return;
            if (isServiceUp("bridge")) return;
            var p = ProcFor("bridge");
            if (p == null || !ProcHasExited("bridge")) return;
            if (LastBridgeExit == DateTime.MinValue)
            {
                LastBridgeExit = DateTime.Now;
                return;
            }
            if ((DateTime.Now - LastBridgeExit).TotalSeconds < 5) return;
            if (BridgeRestarts >= 5)
            {
                BridgeWanted = false;
                _setError("bridge", "桥接反复退出，已停止自动重启");
                return;
            }
            int code = 0;
            try { code = p.ExitCode; } catch { }
            if (code == 2)
            {
                BridgeWanted = false;
                _setError("bridge", "已有桥接实例在运行");
                return;
            }
            BridgeRestarts++;
            LastBridgeExit = DateTime.MinValue;
            Log.App("桥接退出（退出码 " + code + "），第 " + BridgeRestarts + " 次自动重启");
            Launch("bridge", true);
        }

        public StopOutcome Stop(string id)
        {
            var outcome = new StopOutcome();
            var def = DefById(id);
            if (def == null) { outcome.Ok = true; outcome.NotRunning = true; return outcome; }
            outcome.Title = def.Title;
            if (id == "dsh") { outcome.IsDsh = true; return outcome; }

            _pending.Remove(id);
            var map = Proc.ListeningByPort();
            int pid = FindPid(def, map);
            var own = ProcFor(id);
            if (pid == 0 && own != null && !SafeHasExited(own)) pid = own.Id;
            if (pid == 0)
            {
                if (id == "bridge") CleanDeadLock();
                outcome.Ok = true;
                outcome.NotRunning = true;
                return outcome;
            }

            string reason;
            if (!SafeToKill(def, pid, out reason))
            {
                outcome.Refused = true;
                outcome.Reason = reason;
                return outcome;
            }

            if (id == "bridge") KillGuardParent(pid);
            Proc.KillTree(pid);
            bool gone = Proc.WaitPortGone(def.Ports, 6000);
            if (!gone)
            {
                // 旧守护脚本可能在 5 秒后把桥接拉起来，再补一刀。
                int pid2 = FindPid(def, Proc.ListeningByPort());
                if (pid2 > 0 && pid2 != pid && SafeToKill(def, pid2, out reason))
                {
                    Log.App("检测到服务被旧守护脚本重新拉起，再次停止（PID " + pid2 + "）");
                    Proc.KillTree(pid2);
                    gone = Proc.WaitPortGone(def.Ports, 6000);
                }
            }
            if (!gone)
            {
                outcome.Ok = false;
                outcome.Pid = pid;
                outcome.Reason = "停止失败：端口 " + def.Ports[0] + " 仍被占用";
                return outcome;
            }

            if (own != null)
            {
                try { own.Dispose(); } catch { }
                _procs.Remove(id);
            }
            if (id == "bridge") CleanDeadLock();
            outcome.Ok = true;
            outcome.Pid = pid;
            return outcome;
        }

        private bool SafeToKill(ServiceDef def, int pid, out string reason)
        {
            reason = null;
            var d = Proc.Detail(pid);
            var name = d.Name;
            if (string.IsNullOrEmpty(name))
            {
                var own = ProcFor(def.Id);
                if (own != null && own.Id == pid) return true;
                reason = "无法确认 PID " + pid + " 的进程身份，已拒绝结束。";
                return false;
            }
            if (!def.MatchesName(name))
            {
                reason = "端口 " + (def.Ports.Length > 0 ? def.Ports[0].ToString() : "?") +
                         " 被 " + name + "（PID " + pid + "）占用，它不是控制台托管的组件。";
                return false;
            }
            if (!string.IsNullOrEmpty(d.CommandLine) && def.CmdHints.Length > 0)
            {
                bool ok = def.CmdHints.Any(h => d.CommandLine.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!ok)
                {
                    reason = "进程 " + name + "（PID " + pid + "）的命令行不匹配，已拒绝结束。";
                    return false;
                }
            }
            return true;
        }

        private void KillGuardParent(int pid)
        {
            try
            {
                var d = Proc.Detail(pid);
                if (d.ParentPid <= 0) return;
                var p = Proc.Detail(d.ParentPid);
                var pname = (p.Name ?? "").ToLowerInvariant().Replace(".exe", "");
                var pcmd = p.CommandLine ?? "";
                if (pname == "cmd" || pname == "powershell" || pname == "pwsh")
                {
                    if (Regex.IsMatch(pcmd, "start-with-dsh-port|start\\.bat|启动桥接|npm start", RegexOptions.IgnoreCase))
                    {
                        Log.App("发现旧的桥接守护脚本（PID " + d.ParentPid + "），一并结束");
                        Proc.KillTree(d.ParentPid);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.App("检查桥接父进程失败：" + ex.Message);
            }
        }

        public void CleanDeadLock()
        {
            try
            {
                var path = Path.Combine(_settings.Paths.SurfCore, @"state\bridge.lock");
                if (!File.Exists(path)) return;
                int pid;
                if (!int.TryParse(File.ReadAllText(path).Trim(), out pid)) return;
                if (pid > 0 && Proc.IsAlive(pid)) return;
                // PID 读不到也可能只是权限不足：只要端口还在监听就绝不动锁。
                if (Proc.ListeningByPort().ContainsKey(FirstPort("bridge"))) return;
                File.Delete(path);
                Log.App("清理残留 bridge.lock（PID " + pid + " 已不存在）");
            }
            catch (Exception ex)
            {
                Log.App("清理 bridge.lock 失败：" + ex.Message);
            }
        }

        private static int FindPid(ServiceDef def, Dictionary<int, Listener> map)
        {
            if (def == null) return 0;
            foreach (var port in def.Ports)
            {
                Listener l;
                if (map.TryGetValue(port, out l)) return l.Pid;
            }
            return 0;
        }
    }
}
