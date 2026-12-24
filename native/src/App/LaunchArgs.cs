using System;

namespace DshScreenKit
{
    internal sealed class LaunchArgs
    {
        public string IconPath = "";
        public string DshExe = "";
        public string LogPath = "";
        public string RenderPreviewsDir = "";
        public bool Dev;

        public static LaunchArgs Parse(string[] args)
        {
            LaunchArgs a = new LaunchArgs();
            if (args == null) return a;
            for (int i = 0; i < args.Length; i++)
            {
                string raw = args[i] ?? "";
                string key = raw;
                string val = null;
                int eq = raw.IndexOf('=');
                if (raw.StartsWith("--", StringComparison.Ordinal) && eq > 2)
                {
                    key = raw.Substring(0, eq);
                    val = raw.Substring(eq + 1);
                }
                switch (key)
                {
                    case "--icon":
                        a.IconPath = val ?? Next(args, ref i);
                        break;
                    case "--dsh-exe":
                        a.DshExe = val ?? Next(args, ref i);
                        break;
                    case "--log":
                        a.LogPath = val ?? Next(args, ref i);
                        break;
                    case "--render-previews":
                        a.RenderPreviewsDir = val ?? Next(args, ref i);
                        break;
                    case "--dev":
                        a.Dev = true;
                        break;
                    default:
                        break;
                }
            }
            return a;
        }

        private static string Next(string[] args, ref int i)
        {
            if (i + 1 < args.Length) { i++; return args[i] ?? ""; }
            return "";
        }
    }
}
