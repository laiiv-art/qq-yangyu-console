using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Saber
{
    internal class ComponentDef
    {
        public string Id = "";
        public string Name = "";
        public string ShortName = "";
        public string Role = "";
        public string Repo = "";
        public string DownloadPage = "";
        public string AssetUrl = "";
        public string Version = "";
        public string FileName = "";
        public string Sha256 = "";
        public string Sha512 = "";
        public string Kind = "archive";
        public string InstallDir = "";
        public string License = "";
        public string Notes = "";
        public long SizeBytes;
        public List<string> ExpectFiles = new List<string>();
        public List<int> Ports = new List<int>();

        public bool IsManual { get { return string.Equals(Kind, "manual", StringComparison.OrdinalIgnoreCase); } }
        public bool IsInstaller { get { return string.Equals(Kind, "installer", StringComparison.OrdinalIgnoreCase); } }

        public string DisplayName
        {
            get
            {
                if (string.IsNullOrEmpty(ShortName)) return Name;
                return Name + "（" + ShortName + "）";
            }
        }
    }

    internal class ComponentState
    {
        public ComponentDef Def;
        public bool Ready;
        public string Dir = "";
        public List<string> Missing = new List<string>();

        public string Badge
        {
            get { return Ready ? "已就绪" : (Def.IsManual ? "需手动" : "未安装"); }
        }
    }

    internal class InstallOutcome
    {
        public bool Success;
        public bool Canceled;
        public bool IsInstaller;
        public string InstallerFile = "";
        public string Dir = "";
        public string Message = "";
    }

    // 外部组件清单 + 下载 / 校验 / 解压。界面只用这里的 Composition；UI 在 Dialogs.cs。
    internal static class Setup
    {
        public const string ResourceName = "SnowLuma.Components.json";

        // ───────────── 清单 ─────────────
        public static List<ComponentDef> LoadCatalog(out string source)
        {
            source = "内置清单";
            string json = null;
            var env = Environment.GetEnvironmentVariable("SNOWLUMA_COMPONENTS_JSON");
            if (string.IsNullOrEmpty(env)) env = Environment.GetEnvironmentVariable("SABER_COMPONENTS_JSON");
            if (!string.IsNullOrEmpty(env) && File.Exists(env))
            {
                try { json = File.ReadAllText(env, Encoding.UTF8); source = env; }
                catch { json = null; }
            }
            if (json == null)
            {
                try
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
                    {
                        if (s != null)
                            using (var r = new StreamReader(s, Encoding.UTF8)) json = r.ReadToEnd();
                    }
                }
                catch { json = null; }
            }
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var list = ParseCatalog(json);
                    if (list.Count > 0) return list;
                }
                catch { }
                source = "备用列表（清单解析失败）";
            }
            else source = "备用列表（未找到清单）";
            return Fallback();
        }

        private static List<ComponentDef> ParseCatalog(string json)
        {
            var list = new List<ComponentDef>();
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) return list;
            object raw;
            if (!root.TryGetValue("components", out raw)) return list;
            object[] arr = raw as object[];
            if (arr == null)
            {
                var al = raw as System.Collections.ArrayList;
                if (al != null) arr = al.ToArray();
            }
            if (arr == null) return list;
            foreach (var item in arr)
            {
                var d = item as Dictionary<string, object>;
                if (d == null) continue;
                var c = new ComponentDef();
                c.Id = Str(d, "id");
                c.Name = Str(d, "name");
                c.ShortName = Str(d, "short");
                c.Role = Str(d, "role");
                c.Repo = Str(d, "repo");
                c.DownloadPage = Str(d, "downloadPage");
                c.AssetUrl = Str(d, "assetUrl");
                c.Version = Str(d, "version");
                c.FileName = Str(d, "fileName");
                c.Sha256 = Str(d, "sha256");
                c.Sha512 = Str(d, "sha512");
                c.Kind = Str(d, "kind");
                c.InstallDir = Str(d, "installDir");
                c.License = Str(d, "license");
                c.Notes = Str(d, "notes");
                c.SizeBytes = Long(d, "sizeBytes");
                c.ExpectFiles = StrList(d, "expectFiles");
                c.Ports = IntList(d, "ports");
                if (c.Id.Length > 0) list.Add(c);
            }
            return list;
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v);
        }

        private static long Long(Dictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToInt64(v); } catch { return 0; }
        }

        private static List<string> StrList(Dictionary<string, object> d, string key)
        {
            var result = new List<string>();
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return result;
            var arr = v as object[];
            if (arr == null)
            {
                var al = v as System.Collections.ArrayList;
                if (al != null) arr = al.ToArray();
            }
            if (arr == null) return result;
            foreach (var o in arr) if (o != null) result.Add(Convert.ToString(o));
            return result;
        }

        private static List<int> IntList(Dictionary<string, object> d, string key)
        {
            var result = new List<int>();
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return result;
            var arr = v as object[];
            if (arr == null)
            {
                var al = v as System.Collections.ArrayList;
                if (al != null) arr = al.ToArray();
            }
            if (arr == null) return result;
            foreach (var o in arr)
            {
                try { result.Add(Convert.ToInt32(o)); } catch { }
            }
            return result;
        }

        private static List<ComponentDef> Fallback()
        {
            var list = new List<ComponentDef>();
            list.Add(Manual("dsh", "DeepSeek Harness", "DSH", "本地 Agent 运行时（桌面端）", "https://github.com/deepseek-ai/deepseek-harness/releases", "%LOCALAPPDATA%\\Programs\\DeepSeek Harness", new[] { "resources\\app.asar" }, 312770288));
            list.Add(Manual("node", "Node.js", "Node", "JavaScript 运行时（桥接依赖，要求 ≥ 22.13）", "https://nodejs.org/en/download", "%USERPROFILE%\\Apps\\nodejs", new[] { "node.exe" }, 35732120));
            list.Add(Manual("snowluma", "SnowLuma", "", "QQ 协议端（OneBot，WebUI 5099）", "https://github.com/TomyJan/SnowLuma/releases/tag/v2.4.2", "%USERPROFILE%\\Apps\\SnowLuma", new[] { "index.mjs", "node.exe" }, 43361462));
            list.Add(Manual("surfcore", "SurfCore", "", "QQ ↔ DSH 消息桥接（:3100）", "https://github.com/Mieksido/surfcore", "%USERPROFILE%\\surfcore", new[] { "src\\bridge.js" }, 13762439));
            list.Add(Manual("voice-pack", "语音包", "SurfVoiceLocal", "voxd + GPT-SoVITS + 模型（约 7.3 GB）", "https://github.com/Mieksido/surfvoicelocal/releases/tag/v0.1.0", "%USERPROFILE%\\surfcore\\state\\voice-packs\\voice-local", new[] { ".venv\\Scripts\\pythonw.exe", ".venv-gsv\\Scripts\\pythonw.exe", "vendor\\GPT-SoVITS\\code\\api_v2.py", "config.toml" }, 0));
            return list;
        }

        private static ComponentDef Manual(string id, string name, string shortName, string role, string page, string dir, string[] expect, long size)
        {
            var c = new ComponentDef();
            c.Id = id; c.Name = name; c.ShortName = shortName; c.Role = role; c.DownloadPage = page;
            c.InstallDir = dir; c.Kind = "manual"; c.ExpectFiles = expect.ToList(); c.SizeBytes = size;
            return c;
        }

        // ───────────── 状态检测 ─────────────
        public static string ExpandDir(ComponentDef def, AppSettings s)
        {
            if (def == null) return "";
            string dir = def.InstallDir ?? "";
            return Environment.ExpandEnvironmentVariables(dir).Trim().TrimEnd('\\');
        }

        public static ComponentState Inspect(ComponentDef def, AppSettings s)
        {
            var st = new ComponentState { Def = def };
            if (def == null) return st;
            string target = ExpandDir(def, s);
            st.Dir = target;

            if (def.Id == "node" && s != null && s.Paths != null && !string.IsNullOrEmpty(s.Paths.Node) && File.Exists(s.Paths.Node))
            {
                st.Ready = true;
                st.Dir = Path.GetDirectoryName(s.Paths.Node);
                return st;
            }
            foreach (var cand in CandidateDirs(def, s))
            {
                if (DirHasAll(cand, def.ExpectFiles)) { st.Ready = true; st.Dir = cand; return st; }
            }
            st.Missing = MissingFiles(target, def.ExpectFiles);
            return st;
        }

        private static List<string> CandidateDirs(ComponentDef def, AppSettings s)
        {
            var raw = new List<string>();
            if (s != null && s.Paths != null)
            {
                string configured = "";
                switch (def.Id)
                {
                    case "dsh": configured = s.Paths.DshDesktop; break;
                    case "snowluma": configured = s.Paths.SnowLuma; break;
                    case "surfcore": configured = s.Paths.SurfCore; break;
                    case "voice-pack": configured = s.Paths.VoicePack; break;
                }
                if (!string.IsNullOrEmpty(configured)) raw.Add(configured.Trim().Trim('"'));
            }
            raw.Add(ExpandDir(def, s));
            if (def.Id == "dsh")
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                raw.Add(Path.Combine(local, @"Programs\DeepSeek Harness"));
                raw.Add(Path.Combine(local, @"Programs\DeepSeekHarness"));
                raw.Add(Path.Combine(local, @"Programs\deepseek-harness"));
                raw.Add(Path.Combine(local, "DeepSeek Harness"));
                raw.Add(Path.Combine(pf, "DeepSeek Harness"));
                raw.Add(@"D:\deepseeek");
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            foreach (var d in raw)
            {
                if (string.IsNullOrEmpty(d)) continue;
                string n = d.TrimEnd('\\');
                if (seen.Add(n)) result.Add(n);
            }
            return result;
        }

        private static bool DirHasAll(string dir, List<string> files)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            if (files == null || files.Count == 0) return true;
            foreach (var f in files)
            {
                try { if (!File.Exists(Path.Combine(dir, f))) return false; }
                catch { return false; }
            }
            return true;
        }

        private static List<string> MissingFiles(string dir, List<string> files)
        {
            var missing = new List<string>();
            if (files == null) return missing;
            foreach (var f in files)
            {
                try { if (!File.Exists(Path.Combine(dir ?? "", f))) missing.Add(f); }
                catch { missing.Add(f); }
            }
            return missing;
        }

        // ───────────── 安装 ─────────────
        public static InstallOutcome Install(ComponentDef def, AppSettings settings,
            Action<string> status, Action<long, long> progress,
            Func<ComponentDef, string, bool> askOpenInstaller, CancellationToken token)
        {
            var res = new InstallOutcome();
            if (def == null) { res.Message = "清单项为空"; return res; }
            if (string.IsNullOrEmpty(def.AssetUrl)) { res.Message = "清单缺少下载地址"; return res; }
            string fileName = string.IsNullOrEmpty(def.FileName) ? SafeFileNameFromUrl(def.AssetUrl) : def.FileName;
            string tempRoot = Path.Combine(Path.GetTempPath(), "snowluma-setup");
            string part = Path.Combine(tempRoot, fileName + ".part");
            string archive = Path.Combine(tempRoot, fileName);
            string extractDir = Path.Combine(tempRoot, def.Id + "-extract");
            try
            {
                Directory.CreateDirectory(tempRoot);
                if (token.IsCancellationRequested) { res.Canceled = true; res.Message = "已取消"; return res; }
                string target = ExpandDir(def, settings);
                if (def.SizeBytes > 0)
                {
                    string reason;
                    if (!HasEnoughSpace(target, tempRoot, def.SizeBytes, out reason)) { res.Message = reason; return res; }
                }
                if (status != null) status("正在下载 " + def.Name + "…");
                long downloaded, total;
                string err;
                if (!Download(def.AssetUrl, part, token, progress, out downloaded, out total, out err))
                {
                    SafeDelete(part);
                    if (token.IsCancellationRequested) { res.Canceled = true; res.Message = "已取消"; return res; }
                    res.Message = "下载失败：" + err;
                    return res;
                }
                if (token.IsCancellationRequested)
                {
                    SafeDelete(part);
                    res.Canceled = true; res.Message = "已取消";
                    return res;
                }
                if (status != null) status("正在校验 " + def.Name + "…");
                if (!VerifyHash(part, def.Sha256, def.Sha512, out err))
                {
                    SafeDelete(part);
                    res.Message = "校验失败：" + err;
                    return res;
                }
                SafeDelete(archive);
                File.Move(part, archive);

                if (def.IsInstaller)
                {
                    res.IsInstaller = true;
                    res.InstallerFile = archive;
                    res.Dir = target;
                    bool open = false;
                    try { if (askOpenInstaller != null) open = askOpenInstaller(def, archive); }
                    catch { open = false; }
                    if (open)
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo(archive) { UseShellExecute = true });
                            res.Message = "已下载并打开安装程序";
                        }
                        catch (Exception ex) { res.Message = "已下载，但打开安装程序失败：" + ex.Message; }
                    }
                    else res.Message = "已下载（未打开安装程序）";
                    res.Success = true;
                    Log.App("[组件] " + def.Name + " " + def.Version + " 下载完成 → " + archive);
                    return res;
                }

                if (status != null) status("正在安装 " + def.Name + "…");
                if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
                Directory.CreateDirectory(extractDir);
                using (var fs = File.OpenRead(archive))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    string rootFull = Path.GetFullPath(extractDir) + Path.DirectorySeparatorChar;
                    foreach (var entry in zip.Entries)
                    {
                        if (token.IsCancellationRequested)
                        {
                            SafeDeleteDir(extractDir); SafeDelete(archive);
                            res.Canceled = true; res.Message = "已取消";
                            return res;
                        }
                        string dest = Path.GetFullPath(Path.Combine(extractDir, entry.FullName.Replace('/', '\\')));
                        if (!dest.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;
                        if (entry.Name == "") { Directory.CreateDirectory(dest); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        entry.ExtractToFile(dest, true);
                    }
                }
                string sourceRoot = extractDir;
                var top = Directory.GetFileSystemEntries(extractDir);
                if (top.Length == 1 && Directory.Exists(top[0])) sourceRoot = top[0];
                CopyTree(sourceRoot, target);
                SafeDeleteDir(extractDir);
                SafeDelete(archive);
                SafeDelete(part);

                string postErr;
                if (!PostInstall(def, target, settings, status, out postErr))
                {
                    res.Dir = target;
                    res.Message = "已解压到 " + target + "，但后续步骤失败：" + postErr;
                    return res;
                }
                res.Success = true;
                res.Dir = target;
                res.Message = "已完成";
                Log.App("[组件] " + def.Name + " " + def.Version + " 安装完成 → " + target);
                return res;
            }
            catch (Exception ex)
            {
                SafeDelete(part);
                SafeDeleteDir(extractDir);
                res.Message = token.IsCancellationRequested ? "已取消" : ("安装失败：" + ex.Message);
                res.Canceled = token.IsCancellationRequested;
                return res;
            }
        }

        public static bool ApplyInstalledPath(ComponentDef def, string dir, AppSettings s)
        {
            if (def == null || s == null || s.Paths == null || string.IsNullOrEmpty(dir)) return false;
            bool changed = false;
            switch (def.Id)
            {
                case "node":
                    {
                        string exe = Path.Combine(dir, "node.exe");
                        if (File.Exists(exe) && !SamePath(s.Paths.Node, exe)) { s.Paths.Node = exe; changed = true; }
                        break;
                    }
                case "snowluma":
                    if (!SamePath(s.Paths.SnowLuma, dir)) { s.Paths.SnowLuma = dir; changed = true; }
                    break;
                case "surfcore":
                    if (!SamePath(s.Paths.SurfCore, dir)) { s.Paths.SurfCore = dir; changed = true; }
                    if (string.IsNullOrEmpty(s.Paths.VoicePack))
                    {
                        s.Paths.VoicePack = Path.Combine(dir, @"state\voice-packs\voice-local");
                        changed = true;
                    }
                    break;
                case "voice-pack":
                    if (!SamePath(s.Paths.VoicePack, dir)) { s.Paths.VoicePack = dir; changed = true; }
                    break;
                case "dsh":
                    if (!SamePath(s.Paths.DshDesktop, dir)) { s.Paths.DshDesktop = dir; changed = true; }
                    break;
            }
            return changed;
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try
            {
                return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
        }

        private static bool Download(string url, string part, CancellationToken token, Action<long, long> progress,
            out long downloaded, out long total, out string error)
        {
            downloaded = 0; total = 0; error = null;
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            catch { }
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SnowLumaConsole/1.3 (+external-component-downloader)";
                req.AllowAutoRedirect = true;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;
                req.KeepAlive = false;
                using (token.Register(delegate { try { req.Abort(); } catch { } }))
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    total = resp.ContentLength;
                    using (var input = resp.GetResponseStream())
                    using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                    {
                        var buffer = new byte[65536];
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            if (token.IsCancellationRequested) { error = "已取消"; return false; }
                            output.Write(buffer, 0, read);
                            downloaded += read;
                            if (progress != null) progress(downloaded, total);
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested) { error = "已取消"; return false; }
                var we = ex as WebException;
                if (we != null && we.Status == WebExceptionStatus.RequestCanceled) { error = "已取消"; return false; }
                error = ex.Message;
                return false;
            }
        }

        private static bool HasEnoughSpace(string targetDir, string tempDir, long bytes, out string reason)
        {
            reason = null;
            long need = bytes > long.MaxValue / 2 ? long.MaxValue : bytes * 2;
            foreach (var p in new[] { targetDir, tempDir })
            {
                try
                {
                    string root = Path.GetPathRoot(Path.GetFullPath(p));
                    if (string.IsNullOrEmpty(root)) continue;
                    var di = new DriveInfo(root);
                    if (di.AvailableFreeSpace < need)
                    {
                        reason = "磁盘空间不足：" + root + " 仅剩 " + FormatSize(di.AvailableFreeSpace) + "，至少需要 " + FormatSize(need);
                        return false;
                    }
                }
                catch { }
            }
            return true;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes <= 0) return "";
            double mb = bytes / 1048576.0;
            if (mb < 1024) return (mb < 10 ? mb.ToString("0.0") : mb.ToString("0")) + " MB";
            return (mb / 1024.0).ToString("0.#") + " GB";
        }

        private static bool VerifyHash(string file, string sha256, string sha512, out string error)
        {
            error = null;
            if (!string.IsNullOrEmpty(sha256))
            {
                using (var sha = SHA256.Create())
                using (var fs = File.OpenRead(file))
                {
                    string hex = ToHex(sha.ComputeHash(fs));
                    if (!string.Equals(hex, sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        error = "SHA-256 不匹配（文件可能损坏，请重试）";
                        return false;
                    }
                }
                return true;
            }
            if (!string.IsNullOrEmpty(sha512))
            {
                using (var sha = SHA512.Create())
                using (var fs = File.OpenRead(file))
                {
                    string actualHex = ToHex(sha.ComputeHash(fs));
                    string expected = sha512.Trim();
                    string expectedHex;
                    if (expected.Length % 2 == 0 && IsHex(expected)) expectedHex = expected.ToLowerInvariant();
                    else
                    {
                        try { expectedHex = ToHex(Convert.FromBase64String(expected)); }
                        catch { error = "清单里的 SHA-512 格式不对"; return false; }
                    }
                    if (!string.Equals(actualHex, expectedHex, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "SHA-512 不匹配（文件可能损坏，请重试）";
                        return false;
                    }
                }
                return true;
            }
            Log.App("[组件] " + Path.GetFileName(file) + " 清单未提供校验值，跳过哈希校验");
            return true;
        }

        private static bool IsHex(string s)
        {
            foreach (char c in s)
                if (!Uri.IsHexDigit(c)) return false;
            return s.Length > 0;
        }

        private static string ToHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        private static void CopyTree(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (var dir in Directory.GetDirectories(sourceDir, "*", SearchOption.AllDirectories))
            {
                string rel = dir.Substring(sourceDir.Length).TrimStart('\\');
                Directory.CreateDirectory(Path.Combine(targetDir, rel));
            }
            foreach (var file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(sourceDir.Length).TrimStart('\\');
                string dest = Path.Combine(targetDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                string name = Path.GetFileName(dest);
                if (File.Exists(dest) && (name.Equals("config.json", StringComparison.OrdinalIgnoreCase) || name.Equals("config.toml", StringComparison.OrdinalIgnoreCase)))
                    continue;
                File.Copy(file, dest, true);
            }
        }

        private static bool PostInstall(ComponentDef def, string targetDir, AppSettings settings, Action<string> status, out string error)
        {
            error = null;
            if (!string.Equals(def.Id, "surfcore", StringComparison.OrdinalIgnoreCase)) return true;
            try
            {
                string example = Path.Combine(targetDir, "config.example.json");
                string config = Path.Combine(targetDir, "config.json");
                if (File.Exists(example) && !File.Exists(config)) File.Copy(example, config);

                string nodeExe = FindNodeExe(settings);
                if (nodeExe == null) { error = "未找到 Node.js，请先安装 Node 组件"; return false; }
                string npmCli = Path.Combine(Path.GetDirectoryName(nodeExe), @"node_modules\npm\bin\npm-cli.js");
                if (File.Exists(npmCli) && File.Exists(Path.Combine(targetDir, "package.json")))
                {
                    if (status != null) status("正在安装 SurfCore 依赖（npm install）…");
                    int code;
                    string output = Proc.Run(nodeExe, "\"" + npmCli + "\" install --no-audit --no-fund", targetDir, 600000, out code, null);
                    Log.App("[组件] SurfCore npm install 退出码 " + code);
                    if (code != 0) { error = "npm install 失败（退出码 " + code + "）：" + LastLine(output); return false; }
                }
                string setup = Path.Combine(targetDir, @"scripts\setup-dsh.mjs");
                if (File.Exists(setup))
                {
                    if (status != null) status("正在初始化 SurfCore（setup-dsh）…");
                    int code2;
                    string output2 = Proc.Run(nodeExe, "\"" + setup + "\"", targetDir, 120000, out code2, null);
                    Log.App("[组件] SurfCore setup-dsh 退出码 " + code2);
                    if (code2 != 0) { error = "scripts/setup-dsh.mjs 失败（退出码 " + code2 + "）：" + LastLine(output2); return false; }
                }
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        private static string FindNodeExe(AppSettings settings)
        {
            var cands = new List<string>();
            if (settings != null && settings.Paths != null && !string.IsNullOrEmpty(settings.Paths.Node)) cands.Add(settings.Paths.Node);
            cands.Add(Path.Combine(Environment.ExpandEnvironmentVariables("%USERPROFILE%\\Apps\\nodejs"), "node.exe"));
            cands.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"nodejs\node.exe"));
            foreach (var c in cands)
            {
                try { if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c; } catch { }
            }
            try
            {
                foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string f = Path.Combine(dir.Trim(), "node.exe");
                    if (File.Exists(f)) return f;
                }
            }
            catch { }
            return null;
        }

        private static string LastLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return "无输出";
            var lines = text.Replace("\r\n", "\n").Split('\n').Where(x => x.Trim().Length > 0).ToList();
            if (lines.Count == 0) return "无输出";
            string line = lines[lines.Count - 1].Trim();
            return line.Length > 160 ? line.Substring(0, 160) + "…" : line;
        }

        private static string SafeFileNameFromUrl(string url)
        {
            try
            {
                var uri = new Uri(url);
                string name = Path.GetFileName(uri.AbsolutePath);
                if (string.IsNullOrEmpty(name)) name = "component.bin";
                foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                return name;
            }
            catch { return "component.bin"; }
        }

        private static void SafeDelete(string file)
        {
            try { if (!string.IsNullOrEmpty(file) && File.Exists(file)) File.Delete(file); } catch { }
        }

        private static void SafeDeleteDir(string dir)
        {
            try { if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }
}
