using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion(Saber.AppInfo.AssemblyVersion)]
[assembly: System.Reflection.AssemblyFileVersion(Saber.AppInfo.AssemblyVersion)]
[assembly: System.Reflection.AssemblyProduct(Saber.AppInfo.ProductName)]
[assembly: System.Reflection.AssemblyTitle(Saber.AppInfo.ProductName)]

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
            try { Run(args); }
            catch (Exception ex) { DiagnosticCli.Crash(ex, args); }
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
                MessageBox.Show(e.Exception.Message, AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            Log.App(AppInfo.ProductName + "启动，参数：" + string.Join(" ", args));

            var o = CommandOptions.Parse(args);
            if (o.Version) { DiagnosticCli.ShowVersion(); return; }

            string warning;
            var settings = SettingsStore.Load(out warning);
            if (!string.IsNullOrEmpty(warning)) Log.App("设置提醒：" + warning);
            if (DiagnosticCli.TryRunEarly(o, settings, args)) return;

            if (!Usable(settings))
            {
                settings.Paths = SettingsStore.DetectAll();
                try { SettingsStore.Save(settings); } catch { }
                Log.App("已自动检测程序路径");
            }
            if (o.SyncDsh) { DiagnosticCli.SyncDshOnly(settings); return; }
            if (DiagnosticCli.TryRunLate(o, settings, args)) return;
            if (o.HoldUi) { DiagnosticCli.HoldUi(o.HoldUiMs); return; }
            if (!string.IsNullOrEmpty(o.Shot)) { DiagnosticCli.ShotMain(settings, o.Shot, o.ShotDemo); return; }

            if (!EnsureSingleInstance()) return;
            var main = new MainForm(settings, false);
            Application.Run(main);
        }

        private static bool Usable(AppSettings s)
        {
            return s != null && s.Paths != null &&
                   Directory.Exists(s.Paths.SnowLuma) &&
                   Directory.Exists(s.Paths.SurfCore) &&
                   Directory.Exists(s.Paths.VoicePack) &&
                   File.Exists(s.Paths.Node);
        }

        private static bool EnsureSingleInstance()
        {
            bool created;
            _mutex = new Mutex(true, AppInfo.MutexName, out created);
            if (created) return true;
            bool woke = false;
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(AppInfo.ActivateEventName))
                {
                    ev.Set();
                    woke = true;
                }
            }
            catch { }
            if (!woke)
            {
                MessageBox.Show(AppInfo.ProductName + "已经在运行了，但没能唤醒它的窗口。\n\n请打开任务管理器结束 " + AppInfo.ExeName + " 后重新双击。",
                    AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return false;
        }
    }

    internal interface IShotReady
    {
        void PrepareForShot();
    }
}
