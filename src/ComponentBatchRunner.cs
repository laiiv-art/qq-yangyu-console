using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Saber
{
    internal class BatchSummary
    {
        public int Success;
        public int Skipped;
        public int Failed;

        public string Text()
        {
            return "完成：" + Success + " 成功 · " + Skipped + " 跳过 · " + Failed + " 失败";
        }
    }

    // 组件批量下载/安装的后台执行器；界面测试与 CLI 都走同一条 Install 路径。
    internal static class ComponentBatchRunner
    {
        public static List<ComponentDef> SelectItems(CatalogInfo catalog, AppSettings settings, string spec)
        {
            var items = new List<ComponentDef>();
            if (catalog == null) return items;
            string s = (spec ?? "").Trim();
            bool all = string.Equals(s, "all", StringComparison.OrdinalIgnoreCase);
            bool only = s.StartsWith("only:", StringComparison.OrdinalIgnoreCase);
            if (!all && !only && !string.Equals(s, "selected", StringComparison.OrdinalIgnoreCase))
            {
                only = true;
                s = "only:" + s;
            }
            if (string.Equals(s, "selected", StringComparison.OrdinalIgnoreCase))
                return items; // 无界面模式没有“已勾选”状态
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (only)
            {
                foreach (var raw in s.Substring(5).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    wanted.Add(raw.Trim());
            }
            foreach (var def in catalog.Components)
            {
                if (def.IsManual || string.IsNullOrEmpty(def.AssetUrl)) continue;
                if (Setup.Inspect(def, settings).Ready) continue;
                if (!all && !wanted.Contains(def.Id)) continue;
                items.Add(def);
            }
            return items;
        }

        public static BatchSummary Run(List<ComponentDef> items, AppSettings settings,
            CancellationToken token, Action<string> status,
            Action<ComponentDef, long, long, double> progress,
            Action<ComponentDef, InstallOutcome> onItem,
            Func<ComponentDef, string, bool> askOpenInstaller)
        {
            var summary = new BatchSummary();
            long totalBytes = 0;
            foreach (var d in items) if (d.SizeBytes > 0) totalBytes += d.SizeBytes;
            long finishedBytes = 0;
            foreach (var def in items)
            {
                if (token.IsCancellationRequested)
                {
                    summary.Skipped++;
                    break;
                }
                var defLocal = def;
                long defSize = def.SizeBytes;
                long baseBytes = finishedBytes;
                int lastPct = -1;
                Action<string> statusCallback = null;
                if (status != null) statusCallback = status;
                Action<long, long> progressCallback = delegate(long got, long tot)
                {
                    int pct = tot > 0 ? (int)(got * 100 / tot) : 0;
                    if (pct == lastPct) return;
                    lastPct = pct;
                    double overall;
                    if (totalBytes > 0)
                    {
                        overall = (baseBytes + (defSize > 0 ? Math.Min(got, defSize) : got)) / (double)totalBytes;
                        if (overall > 1) overall = 1;
                    }
                    else overall = tot > 0 ? (double)got / tot : 0;
                    if (progress != null) progress(defLocal, got, tot, overall);
                };
                InstallOutcome outcome;
                try
                {
                    outcome = Setup.Install(defLocal, settings, statusCallback, progressCallback, askOpenInstaller, token);
                }
                catch (Exception ex)
                {
                    outcome = new InstallOutcome { Message = "未知错误：" + ex.Message };
                }
                if (outcome.Success) summary.Success++;
                else if (outcome.Canceled) summary.Skipped++;
                else summary.Failed++;
                if (onItem != null) onItem(defLocal, outcome);
                finishedBytes += Math.Max(0, defSize);
                if (outcome.Canceled) break;
            }
            return summary;
        }
    }
}
