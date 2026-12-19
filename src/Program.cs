using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.5.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.5.0.0")]
[assembly: System.Reflection.AssemblyProduct("QQ养鱼一体化控制台")]
[assembly: System.Reflection.AssemblyTitle("QQ养鱼一体化控制台")]

namespace Saber
{
    internal static class Program
    {
        private static Mutex _mutex;

        [STAThread]
        private static void Main(string[] args)
        {
            try { SettingsStore.Init(args); } catch { }
            try { Log.Init(); } catch { }
            try
            {
                Run(args);
            }
            catch (Exception ex)
            {
                Crash(ex, args);
            }
            finally
            {
                try { if (_mutex != null) _mutex.ReleaseMutex(); } catch { }
            }
        }

        private static void Run(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e)
            {
                try { Log.App("未处理异常: " + e.Exception); } catch { }
                MessageBox.Show(e.Exception.Message, "QQ养鱼一体化控制台", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            Log.App("QQ养鱼一体化控制台启动，参数：" + string.Join(" ", args));

            if (args.Any(a => string.Equals(a, "--version", StringComparison.OrdinalIgnoreCase)))
            {
                string ver = "QQ养鱼一体化控制台 v" + System.Diagnostics.FileVersionInfo.GetVersionInfo(
                    System.Reflection.Assembly.GetExecutingAssembly().Location).FileVersion;
                if (Console.IsOutputRedirected) Console.WriteLine(ver);
                else MessageBox.Show(ver, "QQ养鱼一体化控制台", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string shot = ArgValue(args, "--shot");
            bool shotSettings = args.Any(a => string.Equals(a, "--shot-settings", StringComparison.OrdinalIgnoreCase));
            bool shotCheck = args.Any(a => string.Equals(a, "--shot-check", StringComparison.OrdinalIgnoreCase));
            bool shotDemo = args.Any(a => string.Equals(a, "--shot-demo", StringComparison.OrdinalIgnoreCase));
            bool selftest = args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase));
            bool syncDsh = args.Any(a => string.Equals(a, "--sync-dsh", StringComparison.OrdinalIgnoreCase));
            bool shotComponents = args.Any(a => string.Equals(a, "--shot-components", StringComparison.OrdinalIgnoreCase));
            bool shotUpdate = args.Any(a => string.Equals(a, "--shot-update", StringComparison.OrdinalIgnoreCase));
            bool shotDshPick = args.Any(a => string.Equals(a, "--shot-dshpick", StringComparison.OrdinalIgnoreCase));
            bool shotChoice = args.Any(a => string.Equals(a, "--shot-choice", StringComparison.OrdinalIgnoreCase));
            bool holdUi = args.Any(a => string.Equals(a, "--hold-ui", StringComparison.OrdinalIgnoreCase));
            bool refreshCatalog = args.Any(a => string.Equals(a, "--refresh-catalog", StringComparison.OrdinalIgnoreCase));
            bool updateCheck = args.Any(a => string.Equals(a, "--update-check", StringComparison.OrdinalIgnoreCase));
            bool catalogInfo = args.Any(a => string.Equals(a, "--catalog-info", StringComparison.OrdinalIgnoreCase));
            string componentsRun = ArgValue(args, "--components-run");

            string warning;
            var settings = SettingsStore.Load(out warning);
            if (!string.IsNullOrEmpty(warning)) Log.App("设置提醒：" + warning);
            if (shotComponents)
            {
                ShotComponents(settings, shot);
                return;
            }
            if (catalogInfo)
            {
                RunCatalogInfo(settings);
                return;
            }
            if (refreshCatalog)
            {
                RunRefreshCatalog(settings);
                return;
            }
            if (updateCheck)
            {
                RunUpdateCheck(settings);
                return;
            }
            if (shotUpdate)
            {
                ShotUpdate(settings, shot);
                return;
            }
            if (shotDshPick)
            {
                ShotDshPick(shot);
                return;
            }
            if (shotChoice)
            {
                ShotChoice(shot);
                return;
            }
            if (!string.IsNullOrEmpty(componentsRun))
            {
                RunComponents(settings, componentsRun, ArgValue(args, "--components-out"));
                return;
            }
            if (!Usable(settings))
            {
                settings.Paths = SettingsStore.DetectAll();
                try { SettingsStore.Save(settings); } catch { }
                Log.App("已自动检测程序路径");
            }

            if (syncDsh)
            {
                SyncDshOnly(settings);
                return;
            }
            if (shotCheck)
            {
                ShotCheck(settings);
                return;
            }
            if (shotSettings)
            {
                ShotSettings(settings, shot);
                return;
            }
            if (selftest)
            {
                RunSelfTest(settings, shot, args);
                return;
            }

            if (holdUi)
            {
                int ms;
                int.TryParse(ArgValue(args, "--hold-ui"), out ms);
                if (ms <= 0) ms = 8000;
                var holdMain = new MainForm(settings, true);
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
                return;
            }

            if (!string.IsNullOrEmpty(shot))
            {
                // 截图/自检模式不参与单实例：控制台开着的时候也要能出图。
                var shotMain = new MainForm(settings, true);
                try { ShotForm(shotMain, shot, true, shotDemo); }
                finally { shotMain.Dispose(); }
                return;
            }

            bool created;
            _mutex = new Mutex(true, "Local\\SnowLumaConsole_7f2c1e36", out created);
            if (!created)
            {
                // 已经有实例在跑：通知它把窗口显示出来，而不是让用户对着“已运行”的提示干瞪眼。
                bool woke = false;
                try
                {
                    using (var ev = EventWaitHandle.OpenExisting("Local\\SnowLumaConsole_Activate_7f2c1e36"))
                    {
                        ev.Set();
                        woke = true;
                    }
                }
                catch { }
                if (!woke)
                {
                    MessageBox.Show("QQ养鱼一体化控制台已经在运行了，但没能唤醒它的窗口。\n\n请打开任务管理器结束 SnowLumaConsole.exe 后重新双击。",
                        "QQ养鱼一体化控制台", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            var main = new MainForm(settings, false);
            Application.Run(main);
        }

        private static void Crash(Exception ex, string[] args)
        {
            try
            {
                Log.AppendRaw(Path.Combine(Log.Dir, "crash.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine);
            }
            catch { }
            bool quiet = args.Any(a =>
                string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--shot-check", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--shot-settings", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--shot-components", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--components-run", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--shot-update", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--shot-dshpick", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--shot-choice", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--hold-ui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--refresh-catalog", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--update-check", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--catalog-info", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--shot", StringComparison.OrdinalIgnoreCase));
            if (quiet) return;
            try
            {
                MessageBox.Show("程序遇到问题：" + ex.Message +
                    "\n\n详细信息已写入 logs\\crash.log，可把它发给维护者。",
                    "QQ养鱼一体化控制台", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }

        private static bool Usable(AppSettings s)
        {
            return s != null && s.Paths != null &&
                   Directory.Exists(s.Paths.SnowLuma) &&
                   Directory.Exists(s.Paths.SurfCore) &&
                   Directory.Exists(s.Paths.VoicePack) &&
                   File.Exists(s.Paths.Node);
        }

        private static string ArgValue(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    return args[i + 1];
            }
            return null;
        }

        internal static void ShotDialog(Form form, string path)
        {
            ShotForm(form, path, false, false);
        }

        private static void ShotForm(Form form, string path, bool prepare, bool demo)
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

        private static void SaveShot(Form form, string full)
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

        private static void ShotSettings(AppSettings settings, string shot)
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

        private static void ShotComponents(AppSettings settings, string shot)
        {
            using (var form = new FirstRunDialog(settings))
            {
                string path = string.IsNullOrEmpty(shot)
                    ? Path.Combine(Log.Dir, "shot-components.png")
                    : shot;
                ShotForm(form, path, true, false);
            }
        }

        private static void ShotDshPick(string shot)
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

        private static void ShotChoice(string shot)
        {
            using (var form = new ChoiceDialog("发现多个 DSH 实例",
                "检测到多个可确认的 DSH 实例：\n· http://127.0.0.1:2042（PID 1234 dsh.exe）\n· http://127.0.0.1:3090（PID 5678 node.exe）\n\n请选择要连接的一个，控制台不会自动切换到其他实例。",
                new[] { "选择", "取消" }, 1))
            {
                string path = string.IsNullOrEmpty(shot) ? Path.Combine(Log.Dir, "shot-choice.png") : shot;
                ShotForm(form, path, false, false);
            }
        }

        private static void ShotUpdate(AppSettings settings, string shot)
        {
            using (var form = new UpdateDialog())
            {
                string path = string.IsNullOrEmpty(shot)
                    ? Path.Combine(Log.Dir, "shot-update.png")
                    : shot;
                ShotForm(form, path, true, false);
            }
        }

        private static void RunCatalogInfo(AppSettings settings)
        {
            CatalogInfo info = Setup.LoadCatalogInfo();
            var sb = new StringBuilder();
            sb.AppendLine("updated=" + info.Updated);
            sb.AppendLine("catalogUrl=" + info.CatalogUrl);
            sb.AppendLine("source=" + info.Source);
            sb.AppendLine("fromCache=" + info.FromCache);
            sb.AppendLine("count=" + info.Components.Count);
            foreach (var c in info.Components) sb.AppendLine("component=" + c.Id + " | " + c.Name + " | " + c.Version + " | " + c.Kind + " | sha=" + (!string.IsNullOrEmpty(c.Sha256) || !string.IsNullOrEmpty(c.Sha512)));
            File.WriteAllText(Path.Combine(Log.Dir, "catalog-info.log"), sb.ToString(), new UTF8Encoding(true));
        }

        private static void RunRefreshCatalog(AppSettings settings)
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

        private static void RunUpdateCheck(AppSettings settings)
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

        private static void RunComponents(AppSettings settings, string spec, string outPath)
        {
            using (var form = new FirstRunDialog(settings))
            {
                form.SetAutomation(spec, outPath);
                Application.Run(form);
            }
        }

        private static void DumpA11y(Control c, StringBuilder sb, int depth)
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

        private static void SyncDshOnly(AppSettings settings)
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

        private static void ShotCheck(AppSettings settings)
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

        private static void RunSelfTest(AppSettings settings, string shot, string[] args)
        {
            bool dump = args.Any(a => string.Equals(a, "--dump", StringComparison.OrdinalIgnoreCase));
            var report = new StringBuilder();
            report.AppendLine("QQ养鱼一体化控制台自检  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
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

        private static string LevelText(string level)
        {
            if (level == "error") return "错误";
            if (level == "warn") return "提醒";
            if (level == "info") return "可选";
            return "正常";
        }
    }

    internal interface IShotReady
    {
        void PrepareForShot();
    }
}
