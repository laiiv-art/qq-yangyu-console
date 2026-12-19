using System;

namespace Saber
{
    // 所有命令行参数集中在这里解析，Program 只负责启动流程。
    internal sealed class CommandOptions
    {
        public string[] Raw = new string[0];
        public string Shot;
        public string ComponentsRun;
        public string ComponentsOut;
        public int HoldUiMs;
        public bool Version;
        public bool ShotSettings;
        public bool ShotCheck;
        public bool ShotDemo;
        public bool SelfTest;
        public bool SyncDsh;
        public bool ShotComponents;
        public bool ShotUpdate;
        public bool ShotDshPick;
        public bool ShotChoice;
        public bool HoldUi;
        public bool RefreshCatalog;
        public bool UpdateCheck;
        public bool CatalogInfo;
        public bool Dump;
        public string ProbeDshUrl;

        public static CommandOptions Parse(string[] args)
        {
            args = args ?? new string[0];
            var o = new CommandOptions { Raw = args };
            o.Shot = ArgValue(args, "--shot");
            o.ComponentsRun = ArgValue(args, "--components-run");
            o.ComponentsOut = ArgValue(args, "--components-out");
            o.Version = Has(args, "--version");
            o.ShotSettings = Has(args, "--shot-settings");
            o.ShotCheck = Has(args, "--shot-check");
            o.ShotDemo = Has(args, "--shot-demo");
            o.SelfTest = Has(args, "--selftest");
            o.SyncDsh = Has(args, "--sync-dsh");
            o.ShotComponents = Has(args, "--shot-components");
            o.ShotUpdate = Has(args, "--shot-update");
            o.ShotDshPick = Has(args, "--shot-dshpick");
            o.ShotChoice = Has(args, "--shot-choice");
            o.HoldUi = Has(args, "--hold-ui");
            o.RefreshCatalog = Has(args, "--refresh-catalog");
            o.UpdateCheck = Has(args, "--update-check");
            o.CatalogInfo = Has(args, "--catalog-info");
            o.Dump = Has(args, "--dump");
            o.ProbeDshUrl = ArgValue(args, "--probe-dsh");
            int ms;
            if (int.TryParse(ArgValue(args, "--hold-ui"), out ms) && ms > 0) o.HoldUiMs = ms;
            if (o.HoldUiMs <= 0) o.HoldUiMs = 8000;
            return o;
        }

        public bool IsQuietErrorMode()
        {
            return SelfTest || ShotCheck || ShotSettings || ShotComponents || !string.IsNullOrEmpty(ComponentsRun) ||
                   ShotUpdate || ShotDshPick || ShotChoice || HoldUi || RefreshCatalog || UpdateCheck || CatalogInfo || !string.IsNullOrEmpty(ProbeDshUrl) ||
                   !string.IsNullOrEmpty(Shot);
        }

        public static bool Has(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string ArgValue(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    return args[i + 1];
            }
            return null;
        }
    }
}
