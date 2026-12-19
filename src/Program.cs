using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.3.0.0")]
[assembly: System.Reflection.AssemblyProduct("SnowLuma 控制台")]
[assembly: System.Reflection.AssemblyTitle("SnowLuma 控制台")]

namespace Saber
{
    internal static class Program
    {
        private static Mutex _mutex;

        [STAThread]
        private static void Main(string[] args)
        {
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
                MessageBox.Show(e.Exception.Message, "SnowLuma 控制台", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            Log.App("SnowLuma 控制台启动，参数：" + string.Join(" ", args));

            if (args.Any(a => string.Equals(a, "--version", StringComparison.OrdinalIgnoreCase)))
            {
                string ver = "SnowLuma 控制台 v" + System.Diagnostics.FileVersionInfo.GetVersionInfo(
                    System.Reflection.Assembly.GetExecutingAssembly().Location).FileVersion;
                if (Console.IsOutputRedirected) Console.WriteLine(ver);
                else MessageBox.Show(ver, "SnowLuma 控制台", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string shot = ArgValue(args, "--shot");
            bool shotSettings = args.Any(a => string.Equals(a, "--shot-settings", StringComparison.OrdinalIgnoreCase));
            bool shotCheck = args.Any(a => string.Equals(a, "--shot-check", StringComparison.OrdinalIgnoreCase));
            bool shotDemo = args.Any(a => string.Equals(a, "--shot-demo", StringComparison.OrdinalIgnoreCase));
            bool selftest = args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase));
            bool syncDsh = args.Any(a => string.Equals(a, "--sync-dsh", StringComparison.OrdinalIgnoreCase));
            bool shotComponents = args.Any(a => string.Equals(a, "--shot-components", StringComparison.OrdinalIgnoreCase));
            string componentsRun = ArgValue(args, "--components-run");

            string warning;
            var settings = SettingsStore.Load(out warning);
            if (!string.IsNullOrEmpty(warning)) Log.App("设置提醒：" + warning);
            if (shotComponents)
            {
                ShotComponents(settings, shot);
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
                    MessageBox.Show("SnowLuma 控制台已经在运行了，但没能唤醒它的窗口。\n\n请打开任务管理器结束 SnowLumaConsole.exe 后重新双击。",
                        "SnowLuma 控制台", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                string.Equals(a, "--shot", StringComparison.OrdinalIgnoreCase));
            if (quiet) return;
            try
            {
                MessageBox.Show("程序遇到问题：" + ex.Message +
                    "\n\n详细信息已写入 logs\\crash.log，可把它发给维护者。",
                    "SnowLuma 控制台", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
                var rect = new Rectangle(0, title, form.ClientSize.Width, form.ClientSize.Height);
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

        private static void RunComponents(AppSettings settings, string spec, string outPath)
        {
            using (var form = new FirstRunDialog(settings))
            {
                form.SetAutomation(spec, outPath);
                Application.Run(form);
            }
        }

        private static void SyncDshOnly(AppSettings settings)
        {
            var main = new MainForm(settings, true);
            try
            {
                string url;
                bool ok = main.SyncDshForTest(out url);
                var path = Path.Combine(Log.Dir, "sync-dsh.log");
                File.WriteAllText(path,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\nok=" + ok + "\r\nurl=" + url,
                    new UTF8Encoding(true));
                Log.App("DSH 同步（--sync-dsh）：ok=" + ok + " url=" + url);
                Environment.ExitCode = ok ? 0 : 2;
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
            report.AppendLine("SnowLuma 控制台自检  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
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
