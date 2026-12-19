using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Saber
{
    // DSH 端口发现、身份分级与 baseUrl 写回。
    internal static class DshDiscovery
    {
        private static DshCandidate NewCandidate(string url, int port, int pid, string name, DshProbeResult pr)
        {
            return new DshCandidate
            {
                Url = url,
                Port = port,
                Pid = pid,
                ProcessName = name ?? "",
                Level = pr.Level,
                Evidence = pr.Evidence ?? ""
            };
        }

        /// <summary>枚举所有 DSH 候选并分级（Strong / Weak），不修改任何配置。</summary>
        public static List<DshCandidate> Scan(IList<ServiceDef> defs)
        {
            var list = new List<DshCandidate>();
            try
            {
                var map = Proc.ListeningByPort();
                var skip = new HashSet<int> { 80, 443, 3128, 5173, 9229, 8080 };
                foreach (var d in defs)
                {
                    if (d.Id == "dsh") continue;
                    foreach (var p in d.Ports) skip.Add(p);
                }
                var seen = new HashSet<int>();
                int lookups = 0;
                int probes = 0;
                foreach (var kv in map)
                {
                    var l = kv.Value;
                    if (!l.Local.StartsWith("127.")) continue;
                    if (skip.Contains(l.Port) || seen.Contains(l.Port)) continue;
                    string name = Proc.Name(l.Pid);
                    bool match = name != null && Regex.IsMatch(name, "harness|dsh|deepseek", RegexOptions.IgnoreCase);
                    ProcDetail det = null;
                    if (!match)
                    {
                        if (name != null && !Regex.IsMatch(name, "node|electron|deepseek|harness|dsh", RegexOptions.IgnoreCase)) continue;
                        if (lookups >= 10) continue;
                        lookups++;
                        det = Proc.Detail(l.Pid);
                        match = det.CommandLine != null && Regex.IsMatch(det.CommandLine, @"harness|dsh|app\.asar", RegexOptions.IgnoreCase);
                    }
                    if (!match) continue;
                    if (probes >= 6) break;
                    probes++;
                    seen.Add(l.Port);
                    string url = "http://127.0.0.1:" + l.Port;
                    if (det == null) det = Proc.Detail(l.Pid);
                    var pr = Http.ProbeDsh(url, 1500, det);
                    if (pr.Level == DshProbeLevel.None) continue;
                    list.Add(NewCandidate(url, l.Port, l.Pid, name, pr));
                }
                int blind = 0;
                foreach (var kv in map)
                {
                    var l = kv.Value;
                    if (!l.Local.StartsWith("127.")) continue;
                    if (l.Port < 1024 || skip.Contains(l.Port) || seen.Contains(l.Port)) continue;
                    if (blind >= 24) break;
                    blind++;
                    seen.Add(l.Port);
                    string url = "http://127.0.0.1:" + l.Port;
                    var pr = Http.ProbeDsh(url, 600, null);
                    if (pr.Level == DshProbeLevel.None) continue;
                    list.Add(NewCandidate(url, l.Port, l.Pid, Proc.Name(l.Pid), pr));
                }
            }
            catch (Exception ex)
            {
                Log.App("扫描 DSH 端口失败：" + ex.Message);
            }
            return list.OrderByDescending(c => (int)c.Level).ThenBy(c => c.Port).ToList();
        }


        /// <summary>把发现的 DSH 地址写回 SurfCore 的 config.json（保留其余格式）。</summary>
        public static bool WriteBaseUrl(AppSettings settings, string url)
        {
            try
            {
                if (string.IsNullOrEmpty(url)) return false;
                var path = Path.Combine(settings.Paths.SurfCore, "config.json");
                if (!File.Exists(path)) return false;
                var text = File.ReadAllText(path, Encoding.UTF8);
                var rx = new Regex("(\"baseUrl\"\\s*:\\s*\")[^\"]*(\")");
                if (!rx.IsMatch(text)) return false;
                var next = rx.Replace(text, "$1" + url + "$2", 1);
                if (next == text) return true;
                File.Copy(path, path + ".bak", true);
                File.WriteAllText(path, next, new UTF8Encoding(false));
                Log.App("config.json 的 dsh.baseUrl 已更新为 " + url);
                return true;
            }
            catch (Exception ex)
            {
                Log.App("写入 config.json 失败：" + ex.Message);
                return false;
            }
        }


        /// <summary>
        /// 同步 DSH：当前地址健康则不动；唯一强候选自动写回；多强/仅弱候选需要用户选择，不自动改配置。
        /// uiThread=false 时不操作界面也不重载配置（调用方在 UI 线程收尾）。
        /// </summary>
        public static DshSyncResult Sync(AppSettings settings, IList<ServiceDef> defs, string currentUrl, Func<List<DshCandidate>, int, DshCandidate> pick)
        {
            var result = new DshSyncResult();
            try
            {
                var current = Http.ProbeDsh(currentUrl, 1500, null);
                if (current.Level != DshProbeLevel.None)
                {
                    result.Ok = true;
                    result.Code = 0;
                    result.Url = currentUrl;
                    result.Message = "当前地址可用，无需修改：" + currentUrl +
                        (current.Level == DshProbeLevel.Weak ? "（" + current.Evidence + "）" : "");
                }
                else
                {
                    var cands = Scan(defs);
                    result.Candidates = cands;
                    var strong = cands.Where(c => c.Level == DshProbeLevel.Strong).ToList();
                    DshCandidate chosen = null;
                    bool auto = false;
                    if (strong.Count == 1)
                    {
                        chosen = strong[0];
                        auto = true;
                    }
                    else if (pick != null && cands.Count > 0)
                    {
                        chosen = pick(cands, strong.Count);
                    }
                    if (chosen != null)
                    {
                        bool wrote = WriteBaseUrl(settings, chosen.Url);
                        if (wrote)
                        {
                            result.Ok = true;
                            result.Code = 0;
                            result.Url = chosen.Url;
                            result.Message = "已" + (auto ? "自动" : "") + "同步 DSH：" + chosen.Url +
                                "\r\n已写回 SurfCore\\config.json 的 dsh.baseUrl（下次启动桥接生效）。" +
                                (chosen.Level == DshProbeLevel.Weak ? "\r\n注意：该候选未完全确认，已按你的选择采用。" : "");
                        }
                        else
                        {
                            result.Ok = false;
                            result.Code = 2;
                            result.Url = currentUrl;
                            result.Message = "发现 DSH 候选 " + chosen.Url + "，但写入 config.json 失败（可能权限不足或未找到 SurfCore 目录）；未修改当前地址。";
                        }
                    }
                    else if (cands.Count == 0)
                    {
                        result.Ok = false;
                        result.Code = 2;
                        result.Url = currentUrl;
                        result.Message = "端口扫描没有发现 DSH Web。请确认 DeepSeek Harness 已启动；若装了多份，可在设置里手动填写地址。";
                    }
                    else if (strong.Count > 1)
                    {
                        result.Ok = false;
                        result.Code = 3;
                        result.Url = currentUrl;
                        result.Message = "发现 " + strong.Count + " 个可确认的 DSH 实例，未自动修改：\r\n" +
                            string.Join("\r\n", strong.Select(c => "  " + c.Describe()).ToArray());
                    }
                    else
                    {
                        result.Ok = false;
                        result.Code = 3;
                        result.Url = currentUrl;
                        result.Message = "只发现待确认的候选（未能确认进程身份），未自动修改：\r\n" +
                            string.Join("\r\n", cands.Select(c => "  " + c.Describe()).ToArray());
                    }
                }
            }
            catch (Exception ex)
            {
                result.Ok = false;
                result.Code = 2;
                result.Url = currentUrl;
                result.Message = "同步 DSH 失败：" + ex.Message;
            }
            Log.App("同步 DSH：" + result.Message.Replace("\r\n", " ").Replace("\n", " "));
            return result;
        }


    }
}
