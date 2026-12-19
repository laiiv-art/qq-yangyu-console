using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Saber
{
    // ───────────────────────────── 主题 ─────────────────────────────
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(243, 246, 251);
        public static readonly Color Card = Color.White;
        public static readonly Color Border = Color.FromArgb(226, 232, 240);
        public static readonly Color Text = Color.FromArgb(15, 23, 42);
        public static readonly Color Muted = Color.FromArgb(100, 116, 139);
        public static readonly Color Primary = Color.FromArgb(37, 99, 235);
        public static readonly Color PrimaryDark = Color.FromArgb(29, 78, 216);
        public static readonly Color PrimaryDeep = Color.FromArgb(30, 64, 175);
        public static readonly Color Green = Color.FromArgb(16, 185, 129);
        public static readonly Color Red = Color.FromArgb(239, 68, 68);
        public static readonly Color Amber = Color.FromArgb(245, 158, 11);
        public static readonly Color Slate = Color.FromArgb(148, 163, 184);
        public static readonly Color LogBg = Color.FromArgb(11, 18, 32);
        public static readonly Color LogText = Color.FromArgb(203, 213, 225);

        public static readonly Font F8 = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font F85 = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font F9 = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font F9B = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font F10B = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font F105B = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font F16B = new Font("Microsoft YaHei UI", 16.0f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font F22B = new Font("Microsoft YaHei UI", 22.0f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Mono = new Font("Consolas", 9.0f, FontStyle.Regular, GraphicsUnit.Point);

        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr hdc, int index);

        private static readonly float _testScale = ReadTestScale();

        // 仅用于测试：SNOWLUMA_TEST_SCALE=1.5 时模拟 150% 缩放（同时让布局辅助函数按该比例计算）。
        private static float ReadTestScale()
        {
            try
            {
                float f;
                string v = Environment.GetEnvironmentVariable("SNOWLUMA_TEST_SCALE");
                if (!string.IsNullOrEmpty(v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f) && f >= 1f && f <= 3f)
                    return f;
            }
            catch { }
            return 0f;
        }

        public static float TestScale { get { return _testScale; } }

        public static float DpiFactor(Control c)
        {
            if (_testScale > 0f) return _testScale;
            try
            {
                if (c != null && c.IsHandleCreated)
                {
                    try
                    {
                        uint dpi = GetDpiForWindow(c.Handle);
                        if (dpi > 0) return dpi / 96f;
                    }
                    catch { }
                }
                IntPtr screen = GetDC(IntPtr.Zero);
                if (screen != IntPtr.Zero)
                {
                    try
                    {
                        int dpi = GetDeviceCaps(screen, 88); // LOGPIXELSX
                        if (dpi > 0) return dpi / 96f;
                    }
                    finally { ReleaseDC(IntPtr.Zero, screen); }
                }
            }
            catch { }
            return 1f;
        }

        public static int S(Control c, int px)
        {
            return (int)Math.Round(px * DpiFactor(c));
        }

        public static float SF(Control c, float px)
        {
            return (float)(px * DpiFactor(c));
        }

        // 所有窗体统一开启 DPI 感知布局；测试缩放时在构造末尾手工 Scale 一次模拟高 DPI。
        public static void SetupForm(Form f)
        {
            f.AutoScaleMode = AutoScaleMode.Dpi;
            f.AutoScaleDimensions = new SizeF(96f, 96f);
            f.Shown += delegate { NotifyResizeTree(f); };
        }

        // 统一按实际 DPI（或测试缩放）对整窗做一次 Scale；窗体内容都按 96 DPI 设计值编写。
        public static void ApplyTestScale(Form f)
        {
            float factor = _testScale > 0f ? _testScale : DpiFactor(f);
            if (Math.Abs(factor - 1f) > 0.001f)
            {
                f.Scale(new SizeF(factor, factor));
                NotifyResizeTree(f);
            }
        }

        private static readonly System.Reflection.MethodInfo OnResizeMethod =
            typeof(Control).GetMethod("OnResize", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        // DPI 缩放完成后按最终尺寸重新触发一次 Resize，修正缩放过程中过早计算的对齐坐标。
        public static void NotifyResizeTree(Control c)
        {
            if (c == null) return;
            try
            {
                if (OnResizeMethod != null) OnResizeMethod.Invoke(c, new object[] { EventArgs.Empty });
            }
            catch { }
            foreach (Control child in c.Controls) NotifyResizeTree(child);
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Max(1f, radius * 2f);
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // ───────────────────────────── 背景插画 ─────────────────────────────
    internal static class Backdrop
    {
        public const float Wash = 0.30f;

        private static Image _master;
        private static Image _hero;
        private static Image _face;
        private static bool _masterTried;
        private static bool _heroTried;
        private static bool _faceTried;

        public static Image Master
        {
            get
            {
                if (!_masterTried) { _masterTried = true; _master = Load("saber.jpg"); }
                return _master;
            }
        }

        public static Image Hero
        {
            get
            {
                if (!_heroTried) { _heroTried = true; _hero = Load("saber-hero.png"); }
                return _hero;
            }
        }

        public static Image Face
        {
            get
            {
                if (!_faceTried) { _faceTried = true; _face = Load("saber-face.png"); }
                return _face;
            }
        }

        public static bool Available
        {
            get { return Master != null; }
        }

        private static Image Load(string name)
        {
            try
            {
                string p = Path.Combine(SettingsStore.AppDir, "assets", name);
                if (!File.Exists(p)) return null;
                using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var img = Image.FromStream(fs))
                {
                    var bmp = new Bitmap(img);
                    // 只有整窗背景做水平镜像：让她的脸落在右上角，标题区用白色渐隐盖住原来的文字。
                    if (string.Equals(name, "saber.jpg", StringComparison.OrdinalIgnoreCase))
                        bmp.RotateFlip(RotateFlipType.RotateNoneFlipX);
                    return bmp;
                }
            }
            catch { return null; }
        }

        /// <summary>白底 + 0.16 透明度的封面插画，作为窗体背景。</summary>
        public static Bitmap Compose(Size size)
        {
            int w = Math.Max(1, size.Width);
            int h = Math.Max(1, size.Height);
            var bmp = new Bitmap(w, h);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                var img = Master;
                if (img == null) return bmp;
                // 封面式铺满：居中裁切，四周用白色衬底，避免任何硬边。
                float scale = Math.Max((float)w / img.Width, (float)h / img.Height);
                int dw = (int)Math.Ceiling(img.Width * scale);
                int dh = (int)Math.Ceiling(img.Height * scale);
                var dest = new Rectangle((w - dw) / 2, (h - dh) / 2, dw, dh);
                using (var ia = new ImageAttributes())
                {
                    var cm = new ColorMatrix();
                    cm.Matrix33 = Wash;
                    ia.SetColorMatrix(cm);
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(img, dest, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                }
            }
            return bmp;
        }

        /// <summary>给自绘圆角控件铺底：父容器是纯色就用父色，是透明就画出窗体背景的对应区域。</summary>
        public static void Clear(Graphics g, Control c)
        {
            var parent = c.Parent;
            if (parent != null && parent.BackColor != Color.Transparent)
            {
                g.Clear(parent.BackColor);
                return;
            }
            var f = c.FindForm();
            Image bg = f == null ? null : f.BackgroundImage;
            if (f == null || bg == null)
            {
                g.Clear(Theme.Bg);
                return;
            }
            Point abs = f.PointToClient(c.PointToScreen(Point.Empty));
            g.DrawImage(bg, new Rectangle(-abs.X, -abs.Y, f.ClientSize.Width, f.ClientSize.Height));
        }
    }

    internal static class Native
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hwnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hwnd, int cmd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hwnd);
    }

    // ───────────────────────────── 设置 ─────────────────────────────
    public class AppPaths
    {
        public string SnowLuma { get; set; }
        public string SurfCore { get; set; }
        public string VoicePack { get; set; }
        public string Node { get; set; }
        public string DshDesktop { get; set; }
    }

    public class AppSettings
    {
        public AppPaths Paths { get; set; }
        public bool OpenQQOnStart { get; set; }
        public bool AutoRestartBridge { get; set; }
        public bool CloseToTray { get; set; }
        public bool MinimizeToTray { get; set; }
        public string LastDshUrl { get; set; }
        public int Version { get; set; }
        public bool ShowArt { get; set; }
        public bool SaberChatter { get; set; }
        public int Bond { get; set; }

        public AppSettings()
        {
            Paths = new AppPaths();
            OpenQQOnStart = false;
            AutoRestartBridge = true;
            CloseToTray = false;
            MinimizeToTray = true;
            LastDshUrl = "";
            Version = 2;
            ShowArt = true;
            SaberChatter = true;
            Bond = 0;
        }
    }

    internal static class SettingsStore
    {
        private static bool _initialized;
        private static string _root;
        private static bool _portable;
        private static string _initNotice;
        private static readonly object InitGate = new object();

        /// <summary>程序所在目录（只存放 exe、assets 等只读资源）。</summary>
        public static string AppDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); }
        }

        /// <summary>数据目录（settings.json、logs、archive、cache）。默认在 LocalAppData，便携模式下跟随程序目录。</summary>
        public static string Root
        {
            get
            {
                EnsureInitialized();
                return _root;
            }
        }

        public static bool Portable
        {
            get
            {
                EnsureInitialized();
                return _portable;
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(Root, "settings.json"); }
        }

        public static string CacheDir
        {
            get { return Path.Combine(Root, "cache"); }
        }

        public static bool TestWritable(out string error)
        {
            error = null;
            if (TryWritable(Root)) return true;
            error = "数据目录不可写：" + Root;
            return false;
        }

        private static void EnsureInitialized()
        {
            if (_initialized) return;
            Init(new string[0]);
        }

        private static string FullDir(string dir)
        {
            string f = Path.GetFullPath(dir);
            if (f.Length > 3) f = f.TrimEnd('\\');
            return f;
        }

        private static bool SamePath(string a, string b)
        {
            try { return string.Equals(FullDir(a), FullDir(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private static void AppendNotice(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _initNotice = string.IsNullOrEmpty(_initNotice) ? text : (_initNotice + " " + text);
        }

        private static bool TryWritable(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            string probe = null;
            try
            {
                Directory.CreateDirectory(dir);
                probe = Path.Combine(dir, ".write-test-" + Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok", new UTF8Encoding(false));
                File.Delete(probe);
                return true;
            }
            catch
            {
                try { if (probe != null && File.Exists(probe)) File.Delete(probe); } catch { }
                return false;
            }
        }

        /// <summary>
        /// 解析数据目录。优先级：SNOWLUMA_DATA_DIR → 便携模式（--portable / 程序目录 portable.txt）→
        /// %LOCALAPPDATA%\SnowLumaConsole，并在写入失败时逐级回退。重复调用无效。
        /// </summary>
        public static void Init(string[] args)
        {
            lock (InitGate)
            {
                if (_initialized) return;
                _initialized = true;
                _portable = false;
                _initNotice = "";

                string env = Environment.GetEnvironmentVariable("SNOWLUMA_DATA_DIR");
                if (!string.IsNullOrWhiteSpace(env))
                {
                    string wanted;
                    try { wanted = FullDir(env.Trim().Trim('"')); wanted = Environment.ExpandEnvironmentVariables(wanted); }
                    catch { wanted = env.Trim(); }
                    if (TryWritable(wanted)) { _root = wanted; return; }
                    AppendNotice("数据目录（环境变量 SNOWLUMA_DATA_DIR）不可写：" + wanted + "，已尝试其他位置。");
                }

                bool forcePortable = args != null && args.Any(delegate (string a)
                { return string.Equals(a, "--portable", StringComparison.OrdinalIgnoreCase); });
                bool marker = false;
                try { marker = File.Exists(Path.Combine(AppDir, "portable.txt")); } catch { }
                if (forcePortable || marker)
                {
                    if (TryWritable(AppDir))
                    {
                        _root = AppDir;
                        _portable = true;
                        return;
                    }
                    AppendNotice("便携模式的数据目录不可写：" + AppDir + "，已改用用户数据目录。");
                }

                string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnowLumaConsole");
                try { appData = FullDir(appData); } catch { }
                if (TryWritable(appData))
                {
                    _root = appData;
                    return;
                }
                if (TryWritable(AppDir))
                {
                    AppendNotice("用户数据目录不可写：" + appData + "，已临时改用程序目录。");
                    _root = AppDir;
                    return;
                }
                AppendNotice("数据目录不可写，已进入只读降级：" + appData);
                _root = appData;
            }
        }

        public static AppSettings Load(out string warning)
        {
            warning = null;
            AppendLoadedNotice(ref warning);
            var s = new AppSettings();
            string legacyPath = Path.Combine(AppDir, "settings.json");
            string readPath = SettingsPath;
            bool exists = File.Exists(readPath);
            bool migrated = false;
            bool needSave = !exists;
            if (!exists && !SamePath(Root, AppDir) && File.Exists(legacyPath))
            {
                readPath = legacyPath;
                exists = true;
                migrated = true;
                needSave = true;
            }
            bool legacy = false;
            if (exists)
            {
                try
                {
                    var json = File.ReadAllText(readPath, Encoding.UTF8);
                    legacy = json.IndexOf("\"Version\"", StringComparison.Ordinal) < 0;
                    var d = new JavaScriptSerializer().Deserialize<AppSettings>(json);
                    if (d != null)
                    {
                        s = d;
                        if (s.Paths == null) s.Paths = new AppPaths();
                    }
                }
                catch (Exception ex)
                {
                    warning = AppendText(warning, "settings.json 读取失败，已使用默认设置：" + ex.Message);
                    try { File.Copy(readPath, readPath + ".bad", true); } catch { }
                    s = new AppSettings();
                    needSave = true;
                }
            }
            if (migrated)
            {
                warning = AppendText(warning, "已把旧版设置从程序目录迁移到数据目录：" + SettingsPath + "（原文件保留）");
            }

            var detected = DetectAll();
            if (string.IsNullOrEmpty(s.Paths.SnowLuma)) s.Paths.SnowLuma = detected.SnowLuma;
            if (string.IsNullOrEmpty(s.Paths.SurfCore)) s.Paths.SurfCore = detected.SurfCore;
            if (string.IsNullOrEmpty(s.Paths.VoicePack)) s.Paths.VoicePack = detected.VoicePack;
            if (string.IsNullOrEmpty(s.Paths.Node)) s.Paths.Node = detected.Node;
            if (string.IsNullOrEmpty(s.Paths.DshDesktop)) s.Paths.DshDesktop = detected.DshDesktop;

            // v1 默认“点关闭就藏进托盘”，不少人找不到托盘图标，以为程序没开起来。
            // v2 起改为：点关闭直接退出（有服务在跑会先问），最小化仍可按用户设置进托盘。
            if (legacy || s.Version < 2)
            {
                s.CloseToTray = false;
                s.Version = 2;
                warning = AppendText(warning, "已把“关闭时最小化到托盘”改为关闭即退出。");
                needSave = true;
            }

            if (needSave)
            {
                try { Save(s); }
                catch (Exception ex)
                {
                    warning = AppendText(warning, "settings.json 写入失败（本次使用内存中的设置）：" + ex.Message);
                }
            }
            return s;
        }

        private static void AppendLoadedNotice(ref string warning)
        {
            if (string.IsNullOrEmpty(_initNotice)) return;
            warning = AppendText(warning, _initNotice);
            _initNotice = "";
        }

        private static string AppendText(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b;
            if (string.IsNullOrEmpty(b)) return a;
            return a + " " + b;
        }

        public static void Save(AppSettings s)
        {
            Directory.CreateDirectory(Root);
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"Paths\": {");
            sb.AppendLine("    \"SnowLuma\": " + JsonStr(s.Paths.SnowLuma) + ",");
            sb.AppendLine("    \"SurfCore\": " + JsonStr(s.Paths.SurfCore) + ",");
            sb.AppendLine("    \"VoicePack\": " + JsonStr(s.Paths.VoicePack) + ",");
            sb.AppendLine("    \"Node\": " + JsonStr(s.Paths.Node) + ",");
            sb.AppendLine("    \"DshDesktop\": " + JsonStr(s.Paths.DshDesktop));
            sb.AppendLine("  },");
            sb.AppendLine("  \"OpenQQOnStart\": " + (s.OpenQQOnStart ? "true" : "false") + ",");
            sb.AppendLine("  \"AutoRestartBridge\": " + (s.AutoRestartBridge ? "true" : "false") + ",");
            sb.AppendLine("  \"CloseToTray\": " + (s.CloseToTray ? "true" : "false") + ",");
            sb.AppendLine("  \"MinimizeToTray\": " + (s.MinimizeToTray ? "true" : "false") + ",");
            sb.AppendLine("  \"LastDshUrl\": " + JsonStr(s.LastDshUrl) + ",");
            sb.AppendLine("  \"ShowArt\": " + (s.ShowArt ? "true" : "false") + ",");
            sb.AppendLine("  \"SaberChatter\": " + (s.SaberChatter ? "true" : "false") + ",");
            sb.AppendLine("  \"Bond\": " + s.Bond + ",");
            sb.AppendLine("  \"Version\": " + s.Version);
            sb.AppendLine("}");
            var tmp = SettingsPath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(SettingsPath))
            {
                try { File.Replace(tmp, SettingsPath, null); }
                catch
                {
                    File.Delete(SettingsPath);
                    File.Move(tmp, SettingsPath);
                }
            }
            else File.Move(tmp, SettingsPath);
        }

        private static string JsonStr(string v)
        {
            if (v == null) v = "";
            var sb = new StringBuilder();
            sb.Append('"');
            foreach (char c in v)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static AppPaths DetectAll()
        {
            var p = new AppPaths();
            p.SnowLuma = FindSnowLuma();
            p.SurfCore = FirstDir(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "surfcore"),
                @"D:\surfcore");
            if (string.IsNullOrEmpty(p.SurfCore) && !string.IsNullOrEmpty(p.SnowLuma)) p.SurfCore = "";
            if (!string.IsNullOrEmpty(p.SurfCore))
                p.VoicePack = Path.Combine(p.SurfCore, @"state\voice-packs\voice-local");
            if (!string.IsNullOrEmpty(p.VoicePack) && !Directory.Exists(p.VoicePack)) p.VoicePack = "";
            string userAppsNode = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"Apps\nodejs\node.exe");
            p.Node = @"C:\Program Files\nodejs\node.exe";
            if (!File.Exists(p.Node) && File.Exists(userAppsNode)) p.Node = userAppsNode;
            if (!File.Exists(p.Node) && !string.IsNullOrEmpty(p.SnowLuma))
                p.Node = Path.Combine(p.SnowLuma, "node.exe");
            if (!File.Exists(p.Node)) p.Node = FindOnPath("node.exe");
            p.DshDesktop = FindDshDesktop();
            return p;
        }

        private static string FirstDir(params string[] candidates)
        {
            foreach (var c in candidates)
            {
                try { if (!string.IsNullOrEmpty(c) && Directory.Exists(c)) return c; }
                catch { }
            }
            return "";
        }

        private static string FindDshDesktop()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var candidates = new[]
            {
                @"D:\deepseeek",
                Path.Combine(local, @"Programs\DeepSeek Harness"),
                Path.Combine(local, @"Programs\DeepSeekHarness"),
                Path.Combine(local, @"Programs\deepseek-harness"),
                Path.Combine(pf, "DeepSeek Harness")
            };
            foreach (var d in candidates)
            {
                try { if (!string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "resources", "app.asar"))) return d; }
                catch { }
            }
            return "";
        }

        private static string FindSnowLuma()
        {
            string apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Apps");
            var defaults = new List<string>
            {
                @"D:\SnowLuma-v2.4.2-win-x64\SnowLuma-v2.4.2-win-x64",
                @"C:\SnowLuma-v2.4.2-win-x64\SnowLuma-v2.4.2-win-x64",
                @"D:\SnowLuma",
                @"C:\SnowLuma",
                Path.Combine(apps, "SnowLuma")
            };
            try
            {
                if (Directory.Exists(apps))
                    foreach (var d in Directory.GetDirectories(apps, "SnowLuma*")) defaults.Add(d);
            }
            catch { }
            foreach (var d in defaults)
            {
                try { if (File.Exists(Path.Combine(d, "index.mjs"))) return d; }
                catch { }
            }
            foreach (var root in new[] { @"D:\", @"C:\", @"E:\" })
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (var d in Directory.GetDirectories(root, "SnowLuma*"))
                    {
                        if (File.Exists(Path.Combine(d, "index.mjs"))) return d;
                        try
                        {
                            foreach (var sub in Directory.GetDirectories(d, "*"))
                                if (File.Exists(Path.Combine(sub, "index.mjs"))) return sub;
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return "";
        }

        private static string FindOnPath(string exe)
        {
            try
            {
                var path = Environment.GetEnvironmentVariable("PATH");
                if (path == null) return "";
                foreach (var dir in path.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    try
                    {
                        var full = Path.Combine(dir.Trim(), exe);
                        if (File.Exists(full)) return full;
                    }
                    catch { }
                }
            }
            catch { }
            return "";
        }
    }

    // ───────────────────────────── 配置读取 ─────────────────────────────
    public class SurfSnowConfig
    {
        public string httpUrl { get; set; }
        public string wsUrl { get; set; }
        public string webuiUrl { get; set; }
        public string accessToken { get; set; }
    }

    public class SurfDshConfig
    {
        public string baseUrl { get; set; }
    }

    public class SurfConfig
    {
        public SurfSnowConfig snowluma { get; set; }
        public SurfDshConfig dsh { get; set; }
        public int consolePort { get; set; }
        public string ownerQQ { get; set; }
        public string consoleToken { get; set; }
    }

    internal static class ConfigStore
    {
        public static T ReadJson<T>(string path)
        {
            try
            {
                if (!File.Exists(path)) return default(T);
                var json = File.ReadAllText(path, Encoding.UTF8);
                return new JavaScriptSerializer().Deserialize<T>(json);
            }
            catch { return default(T); }
        }

        public static SurfConfig ReadSurf(string surfCore)
        {
            if (string.IsNullOrEmpty(surfCore)) return null;
            return ReadJson<SurfConfig>(Path.Combine(surfCore, "config.json"));
        }

        public static void ReadVoicePorts(string voicePack, out int gsvPort, out int voxdPort)
        {
            gsvPort = 9880;
            voxdPort = 8765;
            try
            {
                if (string.IsNullOrEmpty(voicePack)) return;
                var toml = Path.Combine(voicePack, "config.toml");
                if (!File.Exists(toml)) return;
                var text = File.ReadAllText(toml, Encoding.UTF8);
                var server = Regex.Match(text, @"(?ms)^\[server\]\s*(.*?)(?=^\[|\z)");
                if (server.Success)
                {
                    var m = Regex.Match(server.Groups[1].Value, @"(?m)^\s*port\s*=\s*(\d+)");
                    int v;
                    if (m.Success && int.TryParse(m.Groups[1].Value, out v)) voxdPort = v;
                }
                var g = Regex.Match(text, @"(?m)^\s*gsv_url\s*=\s*""http://[^:""\s]+:(\d+)""");
                int gv;
                if (g.Success && int.TryParse(g.Groups[1].Value, out gv)) gsvPort = gv;
            }
            catch { }
        }

        public static int ParsePort(string url, int fallback)
        {
            try
            {
                if (string.IsNullOrEmpty(url)) return fallback;
                var m = Regex.Match(url, @":(\d+)");
                int p;
                if (m.Success && int.TryParse(m.Groups[1].Value, out p)) return p;
            }
            catch { }
            return fallback;
        }
    }

    // ───────────────────────────── HTTP ─────────────────────────────
    internal class HttpResult
    {
        public int Status;
        public string Body;
        public string Server;
        public string Error;
    }

    internal enum DshProbeLevel
    {
        None = 0,
        Weak = 1,
        Strong = 2
    }

    internal class DshProbeResult
    {
        public string Url = "";
        public DshProbeLevel Level = DshProbeLevel.None;
        public string Evidence = "";
    }

    internal class DshSyncResult
    {
        public bool Ok;
        public int Code;
        public string Url = "";
        public string Message = "";
        public List<DshCandidate> Candidates = new List<DshCandidate>();
    }

    internal class DshCandidate
    {
        public string Url = "";
        public int Port;
        public int Pid;
        public string ProcessName = "";
        public DshProbeLevel Level = DshProbeLevel.None;
        public string Evidence = "";

        public string LevelText
        {
            get
            {
                if (Level == DshProbeLevel.Strong) return "确认";
                if (Level == DshProbeLevel.Weak) return "待确认";
                return "无";
            }
        }

        public string Describe()
        {
            string who = Pid > 0
                ? "PID " + Pid + (string.IsNullOrEmpty(ProcessName) ? "" : " " + ProcessName)
                : "未知进程";
            return Url + " · " + LevelText + " · " + who + (string.IsNullOrEmpty(Evidence) ? "" : " · " + Evidence);
        }
    }

    internal static class Http
    {
        public static HttpResult Get(string url, int timeoutMs)
        {
            var r = new HttpResult();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.Proxy = null;
                req.KeepAlive = false;
                req.AllowAutoRedirect = true;
                req.UserAgent = AppInfo.UserAgent;
                try
                {
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    {
                        r.Status = (int)resp.StatusCode;
                        r.Server = resp.Headers["Server"];
                        r.Body = ReadBody(resp);
                    }
                }
                catch (WebException we)
                {
                    var resp = we.Response as HttpWebResponse;
                    if (resp != null)
                    {
                        r.Status = (int)resp.StatusCode;
                        r.Server = resp.Headers["Server"];
                        try { r.Body = ReadBody(resp); } catch { }
                    }
                    else
                    {
                        r.Status = 0;
                        r.Error = we.Message;
                    }
                }
            }
            catch (Exception ex)
            {
                r.Status = 0;
                r.Error = ex.Message;
            }
            return r;
        }

        private static string ReadBody(HttpWebResponse resp)
        {
            using (var stream = resp.GetResponseStream())
            {
                if (stream == null) return "";
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    var body = reader.ReadToEnd();
                    if (body.Length > 300000) body = body.Substring(0, 300000);
                    return body;
                }
            }
        }

        public static bool LooksLikeDsh(string baseUrl, int timeoutMs)
        {
            return ProbeDsh(baseUrl, timeoutMs, null).Level != DshProbeLevel.None;
        }

        /// <summary>
        /// 探测一个地址是否为 DSH 实例，并给出证据等级：
        /// Strong = /api/status 返回 DSH 特征字段，或 401 且进程身份可确认是 DSH；
        /// Weak = 仅 401 或仅 Server 头包含 dsh（没有进程身份佐证）。
        /// </summary>
        public static DshProbeResult ProbeDsh(string baseUrl, int timeoutMs, ProcDetail knownDetail)
        {
            var result = new DshProbeResult();
            if (string.IsNullOrEmpty(baseUrl)) return result;
            string baseTrim = baseUrl.Trim().TrimEnd('/');
            result.Url = baseTrim;
            var status = Get(baseTrim + "/api/status", timeoutMs);
            if (status.Status == 200 && status.Body != null)
            {
                if (status.Body.Contains("modelConnection") ||
                    status.Body.Contains("latestEventCursor") ||
                    status.Body.Contains("sessions"))
                {
                    result.Level = DshProbeLevel.Strong;
                    result.Evidence = "/api/status 返回 DSH 特征字段";
                    return result;
                }
            }
            if (status.Status == 401)
            {
                var detail = knownDetail;
                if (detail == null)
                {
                    try
                    {
                        var uri = new Uri(baseTrim);
                        if (uri.IsLoopback) detail = Proc.DetailForPort(uri.Port);
                    }
                    catch { detail = null; }
                }
                if (Proc.IsDshIdentity(detail))
                {
                    result.Level = DshProbeLevel.Strong;
                    result.Evidence = "/api/status 返回 401，进程身份匹配（" + (detail.Name ?? "dsh") + "）";
                }
                else
                {
                    result.Level = DshProbeLevel.Weak;
                    result.Evidence = "/api/status 返回 401（未确认进程身份）";
                }
                return result;
            }
            if (status.Status == 0 && !string.IsNullOrEmpty(status.Error))
            {
                result.Evidence = "请求失败：" + status.Error;
                return result;
            }
            var root = Get(baseTrim + "/", Math.Min(timeoutMs, 1500));
            if (root.Status == 200 && root.Server != null &&
                root.Server.ToLowerInvariant().Contains("dsh"))
            {
                result.Level = DshProbeLevel.Weak;
                result.Evidence = "Server 头包含 dsh（未确认实例）";
            }
            if (result.Level == DshProbeLevel.None && root.Status == 0 && !string.IsNullOrEmpty(root.Error))
                result.Evidence = "请求失败：" + root.Error;
            return result;
        }
    }

    // ───────────────────────────── 进程 / 端口 ─────────────────────────────
    internal class Listener
    {
        public int Port;
        public string Local;
        public int Pid;
    }

    internal class ProcDetail
    {
        public string Name;
        public string CommandLine;
        public int ParentPid;
        public bool FromWmi;
    }

    internal static class Proc
    {
        /// <summary>按进程名/命令行判断是否像 DSH（DeepSeek Harness）。</summary>
        public static bool IsDshIdentity(ProcDetail d)
        {
            if (d == null) return false;
            string name = (d.Name ?? "").ToLowerInvariant();
            string cmd = (d.CommandLine ?? "").ToLowerInvariant();
            if (name.Contains("snowlumaconsole")) return false;
            bool nameLike = name.Contains("deepseek") || name.Contains("harness") ||
                            name == "dsh" || name == "dsh.exe";
            bool cmdLike = cmd.Contains("harness") || cmd.Contains("app.asar") ||
                           cmd.Contains("deepseek-ai") || cmd.Contains("\\dsh\\") || cmd.Contains(" dsh ");
            if (nameLike && (string.IsNullOrEmpty(cmd) || cmdLike)) return true;
            return cmdLike;
        }

        public static ProcDetail DetailForPort(int port)
        {
            try
            {
                var map = ListeningByPort();
                Listener l;
                if (!map.TryGetValue(port, out l)) return null;
                return Detail(l.Pid);
            }
            catch { return null; }
        }

        public static Dictionary<int, Listener> ListeningByPort()
        {
            var map = new Dictionary<int, Listener>();
            int code;
            var text = Run(Path.Combine(Environment.SystemDirectory, "netstat.exe"), "-ano -p TCP", null, 6000, out code, null);
            if (string.IsNullOrEmpty(text)) return map;
            foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.IndexOf("LISTENING", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 5) continue;
                var local = parts[1];
                int idx = local.LastIndexOf(':');
                if (idx < 0) continue;
                int port, pid;
                if (!int.TryParse(local.Substring(idx + 1), out port)) continue;
                if (!int.TryParse(parts[4], out pid)) continue;
                if (pid <= 0) continue;
                var l = new Listener { Port = port, Local = local, Pid = pid };
                Listener existing;
                if (!map.TryGetValue(port, out existing) ||
                    (!existing.Local.StartsWith("127.") && local.StartsWith("127.")))
                    map[port] = l;
            }
            return map;
        }

        public static string Name(int pid)
        {
            try
            {
                using (var p = Process.GetProcessById(pid)) return p.ProcessName;
            }
            catch { }
            try
            {
                int code;
                var text = Run(Path.Combine(Environment.SystemDirectory, "tasklist.exe"),
                    "/FI \"PID eq " + pid + "\" /FO CSV /NH", null, 4000, out code, null);
                if (!string.IsNullOrEmpty(text))
                {
                    var line = text.Replace("\r\n", "\n").Split('\n').FirstOrDefault(x => x.TrimStart().StartsWith("\""));
                    if (line != null)
                    {
                        var cols = line.Split('"');
                        if (cols.Length >= 2) return Path.GetFileNameWithoutExtension(cols[1]);
                    }
                }
            }
            catch { }
            return null;
        }

        public static ProcDetail Detail(int pid)
        {
            var d = new ProcDetail();
            d.Name = Name(pid);
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name,CommandLine,ParentProcessId FROM Win32_Process WHERE ProcessId=" + pid))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject o in results)
                    {
                        d.Name = Convert.ToString(o["Name"]);
                        d.CommandLine = Convert.ToString(o["CommandLine"]);
                        var pp = o["ParentProcessId"];
                        if (pp != null) d.ParentPid = Convert.ToInt32(pp);
                        d.FromWmi = true;
                        break;
                    }
                }
            }
            catch { }
            return d;
        }

        public static bool IsAlive(int pid)
        {
            if (pid <= 0) return false;
            try
            {
                using (var p = Process.GetProcessById(pid)) return !p.HasExited;
            }
            catch { return false; }
        }

        public static bool Tcp(string host, int port, int timeoutMs)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var task = client.ConnectAsync(host, port);
                    if (!task.Wait(timeoutMs)) return false;
                    return client.Connected;
                }
            }
            catch { return false; }
        }

        public static string Run(string exe, string args, string workDir, int timeoutMs,
            out int exitCode, IDictionary<string, string> env)
        {
            exitCode = -1;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            {
                exitCode = -2;
                return "找不到可执行文件：" + exe;
            }
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    WorkingDirectory = string.IsNullOrEmpty(workDir) ? Environment.CurrentDirectory : workDir
                };
                if (env != null)
                {
                    foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
                }
                using (var p = new Process { StartInfo = psi })
                {
                    var sbOut = new StringBuilder();
                    var sbErr = new StringBuilder();
                    p.OutputDataReceived += delegate (object o, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) sbOut.AppendLine(e.Data);
                    };
                    p.ErrorDataReceived += delegate (object o, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) sbErr.AppendLine(e.Data);
                    };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        try { p.WaitForExit(2000); } catch { }
                        exitCode = -3;
                    }
                    else
                    {
                        p.WaitForExit();
                        exitCode = p.ExitCode;
                    }
                    var all = sbOut.ToString();
                    var err = sbErr.ToString();
                    if (err.Length > 0) all = all + (all.Length > 0 ? "\n" : "") + err;
                    return all.TrimEnd();
                }
            }
            catch (Exception ex)
            {
                exitCode = -4;
                return ex.Message;
            }
        }

        public static Process StartService(string exe, string args, string workDir,
            IDictionary<string, string> env, string logFile, Action<string, bool> onLine)
        {
            if (!File.Exists(exe))
                throw new FileNotFoundException("找不到可执行文件", exe);
            Log.Prepare(logFile);
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = workDir
            };
            if (env != null)
            {
                foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
            }
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var gate = new object();
            DataReceivedEventHandler handler = delegate (object o, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                lock (gate)
                {
                    Log.AppendRaw(logFile, e.Data);
                    if (onLine != null) onLine(e.Data, false);
                }
            };
            p.OutputDataReceived += handler;
            p.ErrorDataReceived += delegate (object o, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                lock (gate)
                {
                    Log.AppendRaw(logFile, "[err] " + e.Data);
                    if (onLine != null) onLine(e.Data, true);
                }
            };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            return p;
        }

        public static bool KillTree(int pid)
        {
            if (pid <= 0) return false;
            try
            {
                int code;
                Run(Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                    "/PID " + pid + " /T /F", null, 8000, out code, null);
            }
            catch { }
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    if (!p.HasExited) p.Kill();
                }
            }
            catch { }
            for (int i = 0; i < 20; i++)
            {
                if (!IsAlive(pid)) return true;
                System.Threading.Thread.Sleep(150);
            }
            return !IsAlive(pid);
        }

        public static bool WaitPortGone(int[] ports, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                var map = ListeningByPort();
                bool any = ports.Any(p => map.ContainsKey(p));
                if (!any) return true;
                System.Threading.Thread.Sleep(250);
            }
            return false;
        }

        public static bool WaitPortUp(int[] ports, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                var map = ListeningByPort();
                if (ports.Any(p => map.ContainsKey(p))) return true;
                System.Threading.Thread.Sleep(250);
            }
            return false;
        }
    }

    // ───────────────────────────── 日志 ─────────────────────────────
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private static readonly Dictionary<string, DateTime> OnceSeen = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        public static string Dir
        {
            get { return Path.Combine(SettingsStore.Root, "logs"); }
        }

        public static string PathOf(string fileName)
        {
            return Path.Combine(Dir, fileName);
        }

        public static void Init()
        {
            try { Directory.CreateDirectory(Dir); } catch { }
        }

        public static void Prepare(string fileName)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var path = PathOf(fileName);
                if (File.Exists(path) && new FileInfo(path).Length > 2 * 1024 * 1024)
                {
                    var prev = Path.Combine(Dir, Path.GetFileNameWithoutExtension(fileName) + ".prev.log");
                    try { if (File.Exists(prev)) File.Delete(prev); } catch { }
                    try { File.Move(path, prev); } catch { }
                }
            }
            catch { }
        }

        public static void AppendRaw(string fileName, string line)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.AppendAllText(PathOf(fileName), line + "\r\n", Utf8);
            }
            catch { }
        }

        public static void App(string message)
        {
            AppendRaw("app.log", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message);
        }

        // 同一类反复出现的非致命错误做节流，避免日志被刷屏（30 秒内只记一次）。
        public static void Once(string key, string message, int suppressSeconds = 30)
        {
            DateTime now = DateTime.Now;
            lock (Gate)
            {
                DateTime last;
                if (OnceSeen.TryGetValue(key ?? "", out last) && (now - last).TotalSeconds < suppressSeconds) return;
                OnceSeen[key ?? ""] = now;
            }
            App(message);
        }

        public static string Tail(string fileName, int maxLines)
        {
            try
            {
                var path = PathOf(fileName);
                if (!File.Exists(path)) return null;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    long len = fs.Length;
                    int take = (int)Math.Min(len, 256 * 1024);
                    fs.Seek(len - take, SeekOrigin.Begin);
                    var buf = new byte[take];
                    int read = 0;
                    while (read < take)
                    {
                        int n = fs.Read(buf, read, take - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    var text = Encoding.UTF8.GetString(buf, 0, read);
                    if (text.IndexOf('\uFFFD') >= 0)
                    {
                        try { text = Encoding.GetEncoding(936).GetString(buf, 0, read); }
                        catch { }
                    }
                    var lines = text.Replace("\r\n", "\n").Split('\n');
                    int skip = Math.Max(0, lines.Length - maxLines);
                    return string.Join("\n", lines, skip, lines.Length - skip);
                }
            }
            catch (Exception ex)
            {
                return "（日志读取失败：" + ex.Message + "）";
            }
        }

        public static string TailPath(string fullPath, int maxLines)
        {
            try
            {
                if (!File.Exists(fullPath)) return null;
                using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    long len = fs.Length;
                    int take = (int)Math.Min(len, 256 * 1024);
                    fs.Seek(len - take, SeekOrigin.Begin);
                    var buf = new byte[take];
                    int read = 0;
                    while (read < take)
                    {
                        int n = fs.Read(buf, read, take - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    var text = Encoding.UTF8.GetString(buf, 0, read);
                    if (text.IndexOf('\uFFFD') >= 0)
                    {
                        try { text = Encoding.GetEncoding(936).GetString(buf, 0, read); }
                        catch { }
                    }
                    var lines = text.Replace("\r\n", "\n").Split('\n');
                    int skip = Math.Max(0, lines.Length - maxLines);
                    return string.Join("\n", lines, skip, lines.Length - skip);
                }
            }
            catch (Exception ex)
            {
                return "（日志读取失败：" + ex.Message + "）";
            }
        }
    }

    internal static class VersionUtil
    {
        public static string NodeVersion(string nodePath)
        {
            try
            {
                if (string.IsNullOrEmpty(nodePath) || !File.Exists(nodePath)) return null;
                int code;
                var text = Proc.Run(nodePath, "-v", null, 6000, out code, null);
                if (code == 0) return text.Trim();
            }
            catch { }
            return null;
        }

        public static bool Parse(string v, out int major, out int minor, out int patch)
        {
            major = minor = patch = 0;
            if (string.IsNullOrEmpty(v)) return false;
            var m = Regex.Match(v.Trim(), @"v?(\d+)\.(\d+)\.(\d+)");
            if (!m.Success) return false;
            int.TryParse(m.Groups[1].Value, out major);
            int.TryParse(m.Groups[2].Value, out minor);
            int.TryParse(m.Groups[3].Value, out patch);
            return true;
        }

        public static bool NodeAtLeast(string v, int minMajor, int minMinor, int minPatch)
        {
            int a, b, c;
            if (!Parse(v, out a, out b, out c)) return false;
            if (a != minMajor) return a > minMajor;
            if (b != minMinor) return b > minMinor;
            return c >= minPatch;
        }

        public static bool SnowLumaNodeOk(string v)
        {
            int a, b, c;
            if (!Parse(v, out a, out b, out c)) return false;
            if (a == 24) return b > 22 || (b == 22 && c >= 1);
            if (a >= 26) return b > 12 || (b == 12 && c >= 1);
            return false;
        }
    }
}
