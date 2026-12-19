using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Saber
{
    // 所有诊断 / 截图 / 命令行子模式；与启动流程分离，便于单独维护。
    internal static class DiagnosticCli
    {
        public static void ShowVersion()
        {
            string ver = AppInfo.ProductName + " v" + System.Diagnostics.FileVersionInfo.GetVersionInfo(
                System.Reflection.Assembly.GetExecutingAssembly().Location).FileVersion;
            if (Console.IsOutputRedirected) Console.WriteLine(ver);
            else MessageBox.Show(ver, AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static bool TryRunEarly(CommandOptions o, AppSettings settings, string[] args)
        {
            if (!string.IsNullOrEmpty(o.ProbeDshUrl)) { RunProbeDsh(o.ProbeDshUrl); return true; }
            if (o.ShotComponents) { ShotComponents(settings, o.Shot); return true; }
            if (o.CatalogInfo) { RunCatalogInfo(settings); return true; }
            if (o.RefreshCatalog) { RunRefreshCatalog(settings); return true; }
            if (o.UpdateCheck) { RunUpdateCheck(settings); return true; }
            if (o.ShotUpdate) { ShotUpdate(settings, o.Shot); return true; }
            if (o.ShotDshPick) { ShotDshPick(o.Shot); return true; }
            if (o.ShotChoice) { ShotChoice(o.Shot); return true; }
            if (!string.IsNullOrEmpty(o.ComponentsRun)) { RunComponents(settings, o.ComponentsRun, o.ComponentsOut); return true; }
            return false;
        }

        public static bool TryRunLate(CommandOptions o, AppSettings settings, string[] args)
        {
            if (o.ShotCheck) { ShotCheck(settings); return true; }
            if (o.ShotSettings) { ShotSettings(settings, o.Shot); return true; }
            if (o.SelfTest) { RunSelfTest(settings, o.Shot, args); return true; }
            return false;
        }

        public static void ShotMain(AppSettings settings, string shot, bool demo)
        {
            var shotMain = new MainForm(settings, true);
            try { ShotForm(shotMain, shot, true, demo); }
            finally { shotMain.Dispose(); }
        }

        public static void HoldUi(int ms)
        {
            string holdWarning;
            var holdSettings = SettingsStore.Load(out holdWarning);
            var holdMain = new MainForm(holdSettings, true);
            using (var holdTimer = new System.Windows.Forms.Timer())
            {
                holdTimer.Interval = ms;
                holdTimer.Tick += delegate { holdTimer.Stop(); holdMain.Close(); };
                holdMain.Shown += delegate
                {
                    try
                    {
                        var dump = new StringBuilder();
                        DumpA11y(holdMain, dump, 0);
                        File.WriteAllText(Path.Combine(SettingsStore.Root, "a11y-dump.txt"), dump.ToString(), new UTF8Encoding(false));
                    }
                    catch (Exception ex) { Log.App("a11y dump: " + ex.Message); }
                };
                holdTimer.Start();
                Application.Run(holdMain);
            }
        }

        internal static void Crash(Exception ex, string[] args)
        {
            try
            {
                Log.AppendRaw(Path.Combine(Log.Dir, "crash.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine);
            }
            catch { }
            bool quiet = args.Length == 0 ? false : CommandOptions.Parse(args).IsQuietErrorMode();
            if (quiet) return;
            try
            {
                MessageBox.Show("程序遇到问题：" + ex.Message +
                    "\n\n详细信息已写入 logs\\crash.log，可把它发给维护者。",
                    AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }

        internal static bool Usable(AppSettings s)
        {
            return s != null && s.Paths != null &&
                   Directory.Exists(s.Paths.SnowLuma) &&
                   Directory.Exists(s.Paths.SurfCore) &&
                   Directory.Exists(s.Paths.VoicePack) &&
                   File.Exists(s.Paths.Node);
        }

        internal static void ShotDialog(Form form, string path)
        {
            ShotForm(form, path, false, false);
        }

        internal static void ShotForm(Form form, string path, bool prepare, bool demo)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(0, 0);
            form.Show();
            form.Activate();
            Application.DoEvents();
            Thread.Sleep(1000);
            Application.DoEvents();
            if (prepare)
            {
                var main = form as MainForm;
                if (main != null) main.PrepareForShot();
            }
            else
            {
                var prep = form as IShotReady;
                if (prep != null) prep.PrepareForShot();
            }
            if (demo)
            {
                var mainDemo = form as MainForm;
                if (mainDemo != null) mainDemo.DemoForShot();
                Application.DoEvents();
                Thread.Sleep(500);
                Application.DoEvents();
            }
            Application.DoEvents();
            Thread.Sleep(600);
            Application.DoEvents();
            string full = Path.GetFullPath(path);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            SaveShot(form, full);
            Log.App("截图已保存: " + full + " (" + form.Width + "x" + form.Height + ")");
        }

        internal static void SaveShot(Form form, string full)
        {
            Bitmap bmp = new Bitmap(form.Width, form.Height);
            bool ok = false;
            try
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    try { ok = Native.PrintWindow(form.Handle, hdc, 2u); }
                    finally { g.ReleaseHdc(hdc); }
                }
            }
            catch { ok = false; }
            if (!ok)
            {
                try { form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height)); }
                catch { }
            }
            // PrintWindow 会把客户区画在左上角、并在右侧/底部留出未绘制的边框，这里裁成纯客户区
            try
            {
                int border = (form.Width - form.ClientSize.Width) / 2;
                int title = form.Height - form.ClientSize.Height - border;
                if (title < 0) title = 0;
                if (border < 0) border = 0;
                var rect = new Rectangle(border, title, form.ClientSize.Width, form.ClientSize.Height);
                if (rect.Right <= bmp.Width && rect.Bottom <= bmp.Height)
                {
                    using (var crop = new Bitmap(rect.Width, rect.Height))
                    {
                        using (var g = Graphics.FromImage(crop))
                            g.DrawImage(bmp, new Rectangle(0, 0, rect.Width, rect.Height), rect, GraphicsUnit.Pixel);
                        bmp.Dispose();
                        crop.Save(full, ImageFormat.Png);
                        return;
                    }
                }
            }
            catch { }
            using (bmp) bmp.Save(full, ImageFormat.Png);
        }

        internal static void ShotSettings(AppSettings settings, string shot)
        {
            var portals = "桥接控制台 3100 · GPT-SoVITS 9880 · voxd 8765 · SnowLuma 3000/3001 · QQ 网页 5099";
            using (var form = new SettingsForm(settings, portals))
            {
                string path = string.IsNullOrEmpty(shot)
                    ? Path.Combine(Log.Dir, "shot-settings.png")
                    : shot;
                ShotForm(form, path, false, false);
            }
        }

        internal static void ShotComponents(AppSettings settings, string shot)
        {
            using (var form = new FirstRunDialog(settings))
            {
                string path = string.IsNullOrEmpty(shot)
                    ? Path.Combine(Log.Dir, "shot-components.png")
                    : shot;
                ShotForm(form, path, true, false);
            }
        }

        internal static void ShotDshPick(string shot)
        {
            var list = new List<DshCandidate>
            {
                new DshCandidate { Url = "http://127.0.0.1:2042", Port = 2042, Pid = 1234, ProcessName = "dsh.exe", Level = DshProbeLevel.Strong, Evidence = "/api/status 签名匹配" },
                new DshCandidate { Url = "http://127.0.0.1:3090", Port = 3090, Pid = 5678, ProcessName = "node.exe", Level = DshProbeLevel.Strong, Evidence = "/api/status 签名匹配" },
                new DshCandidate { Url = "http://127.0.0.1:4180", Port = 4180, Pid = 9012, ProcessName = "node.exe", Level = DshProbeLevel.Weak, Evidence = "仅端口响应，无法确认进程" }
            };
            using (var form = DshPickerDialog.CreateForShot(list, true))
            {
                string path = string.IsNullOrEmpty(shot) ? Path.Combine(Log.Dir, "shot-dshpick.png") : shot;
                ShotForm(form, path, false, false);
            }
        }

        internal static void ShotChoice(string shot)
        {
            using (var form = new ChoiceDialog("发现多个 DSH 实例",
                "检测到多个可确认的 DSH 实例：\n· http://127.0.0.1:2042（PID 1234 dsh.exe）\n· http://127.0.0.1:3090（PID 5678 node.exe）\n\n请选择要连接的一个，控制台不会自动切换到其他实例。",
                new[] { "选择", "取消" }, 1))
            {
                string path = string.IsNullOrEmpty(shot) ? Path.Combine(Log.Dir, "shot-choice.png") : shot;
                ShotForm(form, path, false, false);
            }
        }

        internal static void ShotUpdate(AppSettings settings, string shot)
        {
            using (var form = new UpdateDialog())
            {
                string path = string.IsNullOrEmpty(shot)
                    ? Path.Combine(Log.Dir, "shot-update.png")
                    : shot;
                ShotForm(form, path, true, false);
            }
        }

        internal static void RunProbeDsh(string url)
        {
            var result = Http.ProbeDsh(url, 2000, null);
            var sb = new StringBuilder();
            sb.AppendLine("url=" + result.Url);
            sb.AppendLine("level=" + result.Level);
            sb.AppendLine("evidence=" + result.Evidence);
            File.WriteAllText(Path.Combine(Log.Dir, "probe-dsh.log"), sb.ToString(), new UTF8Encoding(true));
            Log.App("DSH 探测（--probe-dsh）：" + result.Url + " " + result.Level + " " + result.Evidence);
            Environment.ExitCode = result.Level == DshProbeLevel.None ? 2 : 0;
        }

        internal static void RunCatalogInfo(AppSettings settings)
        {
            CatalogInfo info = Setup.LoadCatalogInfo();
            var sb = new StringBuilder();
            sb.AppendLine("updated=" + info.Updated);
            sb.AppendLine("catalogUrl=" + info.CatalogUrl);
            sb.AppendLine("source=" + info.Source);
            sb.AppendLine("fromCache=" + info.FromCache);
            sb.AppendLine("error=" + info.Error);
            sb.AppendLine("count=" + info.Components.Count);
            foreach (var c in info.Components) sb.AppendLine("component=" + c.Id + " | " + c.Name + " | " + c.Version + " | " + c.Kind + " | sha=" + (!string.IsNullOrEmpty(c.Sha256) || !string.IsNullOrEmpty(c.Sha512)));
            File.WriteAllText(Path.Combine(Log.Dir, "catalog-info.log"), sb.ToString(), new UTF8Encoding(true));
        }

        internal static void RunRefreshCatalog(AppSettings settings)
        {
            string message;
            bool ok = Setup.RefreshCatalog(out message);
            CatalogInfo info = Setup.LoadCatalogInfo();
            var sb = new StringBuilder();
            sb.AppendLine("ok=" + ok);
            sb.AppendLine("message=" + message);
            sb.AppendLine("updated=" + info.Updated);
            sb.AppendLine("catalogUrl=" + info.CatalogUrl);
            sb.AppendLine("source=" + info.Source);
            sb.AppendLine("fromCache=" + info.FromCache);
            sb.AppendLine("count=" + info.Components.Count);
            File.WriteAllText(Path.Combine(Log.Dir, "catalog-refresh.log"), sb.ToString(), new UTF8Encoding(true));
            Log.App("刷新清单（--refresh-catalog）：" + (ok ? "OK " : "FAIL ") + message);
            Environment.ExitCode = ok ? 0 : 2;
        }

        internal static void RunUpdateCheck(AppSettings settings)
        {
            UpdateInfo info = Setup.CheckForUpdate();
            var sb = new StringBuilder();
            sb.AppendLine("ok=" + info.Ok);
            sb.AppendLine("hasUpdate=" + info.HasUpdate);
            sb.AppendLine("current=" + info.CurrentVersion);
            sb.AppendLine("tag=" + info.Tag);
            sb.AppendLine("version=" + info.Version);
            sb.AppendLine("url=" + info.Url);
            sb.AppendLine("publishedAt=" + info.PublishedAt);
            sb.AppendLine("message=" + info.Message.Replace("\r", " ").Replace("\n", " "));
            string notes = (info.Notes ?? "").Replace("\r\n", "\n").Replace("\n", " | ");
            sb.AppendLine("notes=" + (notes.Length > 300 ? notes.Substring(0, 300) : notes));
            File.WriteAllText(Path.Combine(Log.Dir, "update-check.log"), sb.ToString(), new UTF8Encoding(true));
            Log.App("检查更新（--update-check）：" + info.Message);
            Environment.ExitCode = info.Ok ? 0 : 2;
        }

        internal static void RunComponents(AppSettings settings, string spec, string outPath)
        {
            CatalogInfo catalog = Setup.LoadCatalogInfo();
            var items = ComponentBatchRunner.SelectItems(catalog, settings, spec);
            var cts = new CancellationTokenSource();
            System.Threading.Timer cancelTimer = null;
            int cancelMs;
            if (int.TryParse(Environment.GetEnvironmentVariable("SABER_TEST_CANCEL_MS") ?? "", out cancelMs) && cancelMs > 0)
            {
                cancelTimer = new System.Threading.Timer(delegate { try { cts.Cancel(); } catch { } }, null, cancelMs, Timeout.Infinite);
            }
            var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool settingsChanged = false;
            BatchSummary summary;
            try
            {
                summary = ComponentBatchRunner.Run(items, settings, cts.Token,
                    null, null,
                    delegate (ComponentDef def, InstallOutcome outcome)
                    {
                        if (outcome.Success)
                        {
                            bool changed = Setup.ApplyInstalledPath(def, outcome.Dir, settings);
                            if (changed)
                            {
                                try
                                {
                                    SettingsStore.Save(settings);
                                    settingsChanged = true;
                                }
                                catch (Exception ex)
                                {
                                    errors[def.Id] = "保存路径失败：" + ex.Message;
                                }
                            }
                        }
                        else if (!outcome.Canceled)
                        {
                            errors[def.Id] = outcome.Message ?? "未知错误";
                        }
                    },
                    delegate (ComponentDef def, string file) { return false; });
            }
            finally
            {
                if (cancelTimer != null) cancelTimer.Dispose();
                cts.Dispose();
            }
            var sb = new StringBuilder();
            sb.AppendLine("source=" + catalog.Source);
            sb.AppendLine("spec=" + spec);
            sb.AppendLine("result=" + summary.Text());
            sb.AppendLine("settingsChanged=" + (settingsChanged ? "true" : "false"));
            foreach (var def in catalog.Components)
            {
                ComponentState st = Setup.Inspect(def, settings);
                string err;
                errors.TryGetValue(def.Id, out err);
                sb.AppendLine("row=" + def.Id + "|" + st.Badge + "|" + st.Dir + "|" + (err ?? ""));
            }
            if (!string.IsNullOrEmpty(outPath))
            {
                try { File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false)); }
                catch (Exception ex) { Log.App("写入组件测试结果失败：" + ex.Message); }
            }
            Log.App("组件下载（CLI）：" + summary.Text() + " spec=" + spec);
            if (summary.Failed > 0 && summary.Success == 0 && summary.Skipped == 0)
                Environment.ExitCode = 2;
        }

        internal static void DumpA11y(Control c, StringBuilder sb, int depth)
        {
            string line;
            try
            {
                var o = c.AccessibilityObject;
                line = new string(' ', depth * 2) + c.GetType().Name + " | text=" + (c.Text ?? "").Replace("\r", " ").Replace("\n", " ") + " | roleProp=" + c.AccessibleRole + " | roleObj=" + o.Role + " | state=" + o.State + " | canFocus=" + c.CanFocus + " | tab=" + c.TabStop;
            }
            catch (Exception ex) { line = new string(' ', depth * 2) + c.GetType().Name + " | ERR " + ex.Message; }
            sb.AppendLine(line);
            foreach (Control child in c.Controls) DumpA11y(child, sb, depth + 1);
        }

        internal static void SyncDshOnly(AppSettings settings)
        {
            var main = new MainForm(settings, true);
            try
            {
                var result = main.SyncDshForCli();
                var sb = new StringBuilder();
                sb.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("ok=" + result.Ok);
                sb.AppendLine("code=" + result.Code);
                sb.AppendLine("url=" + result.Url);
                sb.AppendLine("message=" + result.Message.Replace("\r\n", " ").Replace("\n", " "));
                foreach (var c in result.Candidates)
                    sb.AppendLine("candidate=" + c.Url + " | " + c.LevelText + " | pid=" + c.Pid + " | " + c.ProcessName + " | " + c.Evidence);
                var path = Path.Combine(Log.Dir, "sync-dsh.log");
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
                Log.App("DSH 同步（--sync-dsh）：code=" + result.Code + " url=" + result.Url + " " + result.Message);
                Environment.ExitCode = result.Code;
            }
            finally
            {
                main.Dispose();
            }
        }

        internal static void ShotCheck(AppSettings settings)
        {
            var main = new MainForm(settings, true);
            try
            {
                using (var form = new CheckForm(delegate { return main.ChecksForTest(); }, delegate (string fix) { main.FixForTest(fix); }))
                {
                    string path = Path.Combine(Log.Dir, "shot-check.png");
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(0, 0);
                    form.Show();
                    Application.DoEvents();
                    Thread.Sleep(1800);
                    Application.DoEvents();
                    SaveShot(form, path);
                    File.WriteAllText(Path.Combine(Log.Dir, "check-layout.txt"), form.DescribeLayout(), new UTF8Encoding(true));
                    Log.App("截图已保存: " + path);
                }
            }
            finally
            {
                main.Dispose();
            }
        }

        internal static void RunSelfTest(AppSettings settings, string shot, string[] args)
        {
            bool dump = args.Any(a => string.Equals(a, "--dump", StringComparison.OrdinalIgnoreCase));
            var report = new StringBuilder();
            report.AppendLine(AppInfo.ProductName + "自检  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            report.AppendLine(new string('-', 72));
            var main = new MainForm(settings, true);
            try
            {
                foreach (var item in main.ChecksForTest())
                    report.AppendLine("[" + LevelText(item.Level) + "] " + item.Title + "：" + item.Detail);
                report.AppendLine(new string('-', 72));
                report.AppendLine("服务端口状态：");
                report.Append(main.ServiceStatusForTest());
                report.AppendLine("DSH 自动发现：" + main.DiscoverDshForTest());
                if (dump)
                {
                    report.AppendLine(new string('-', 72));
                    report.AppendLine("控件布局：");
                    report.Append(main.DumpLayoutForTest());
                }
            }
            finally
            {
                main.Dispose();
            }
            string path = string.IsNullOrEmpty(shot)
                ? Path.Combine(Log.Dir, "selftest.txt")
                : shot;
            File.WriteAllText(path, report.ToString(), new UTF8Encoding(true));
            Log.App("自检结果已写入: " + path);
        }

        internal static string LevelText(string level)
        {
            if (level == "error") return "错误";
            if (level == "warn") return "提醒";
            if (level == "info") return "可选";
            return "正常";
        }
    }
}
