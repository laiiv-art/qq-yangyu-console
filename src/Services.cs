using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Saber
{
    internal class ServiceDef
    {
        public string Id;
        public string Title;
        public int[] Ports;
        public string[] Names;
        public string[] CmdHints;
        public string Hint;

        public bool MatchesName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var n = name.ToLowerInvariant().Replace(".exe", "");
            return Names != null && Names.Any(x => x.Equals(n, StringComparison.OrdinalIgnoreCase));
        }
    }

    // 服务定义、端口、进程规则集中在这里，新增/调整服务只改这一处。
    internal static class ServiceCatalog
    {
        public static List<ServiceDef> Build(int snowHttpPort, int snowWsPort, int gsvPort, int voxdPort, int consolePort)
        {
            var defs = new List<ServiceDef>();
            defs.Add(new ServiceDef
            {
                Id = "snow", Title = "SnowLuma",
                Ports = new[] { snowHttpPort, snowWsPort },
                Names = new[] { "node", "snowluma" },
                CmdHints = new[] { "index.mjs", "SnowLuma" },
                Hint = "首次使用需扫码登录 QQ"
            });
            defs.Add(new ServiceDef
            {
                Id = "gsv", Title = "GPT-SoVITS",
                Ports = new[] { gsvPort },
                Names = new[] { "python", "pythonw" },
                CmdHints = new[] { "api_v2.py" },
                Hint = "语音合成 · 加载模型需要 1–3 分钟"
            });
            defs.Add(new ServiceDef
            {
                Id = "voxd", Title = "voxd",
                Ports = new[] { voxdPort },
                Names = new[] { "python", "pythonw" },
                CmdHints = new[] { "voxd" },
                Hint = "TTS 前端 · 负责音色与队列"
            });
            defs.Add(new ServiceDef
            {
                Id = "bridge", Title = "SurfCore 桥接",
                Ports = new[] { consolePort },
                Names = new[] { "node" },
                CmdHints = new[] { "bridge.js" },
                Hint = "QQ ↔ DSH 消息桥接"
            });
            defs.Add(new ServiceDef
            {
                Id = "dsh", Title = "DeepSeek Harness",
                Ports = new int[0], Names = new string[0], CmdHints = new string[0],
                Hint = "DSH 未运行"
            });
            return defs;
        }

        public static ServiceDef ById(IList<ServiceDef> defs, string id)
        {
            if (defs == null) return null;
            foreach (var d in defs) if (d.Id == id) return d;
            return null;
        }

        public static string ResolveNode(AppSettings settings)
        {
            var n = settings.Paths.Node;
            if (!string.IsNullOrEmpty(n) && File.Exists(n)) return n;
            if (!string.IsNullOrEmpty(settings.Paths.SnowLuma))
            {
                var s = Path.Combine(settings.Paths.SnowLuma, "node.exe");
                if (File.Exists(s)) return s;
            }
            return "node.exe";
        }
    }
}
