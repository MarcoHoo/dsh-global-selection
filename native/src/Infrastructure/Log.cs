using System;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace DshScreenKit
{
    // ---------------------------------------------------------------------
    // Logging: bounded file log. Never pass selected/translated text here.
    // ---------------------------------------------------------------------
    internal static class Log
    {
        private static readonly object Sync = new object();
        private static string _path;
        private static bool _ready;
        private const long MaxBytes = 256 * 1024;

        public static string PathName { get { return _path; } }

        // The helper log, screenshot history and recordings share one data root.
        public static string DataDirectory
        {
            get
            {
                if (_ready && !string.IsNullOrEmpty(_path))
                {
                    string parent = Path.GetDirectoryName(_path);
                    if (!string.IsNullOrEmpty(parent)) return parent;
                }
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
                return Path.Combine(root, PluginIdentity.Id);
            }
        }

        public static void Init(string explicitPath)
        {
            lock (Sync)
            {
                try
                {
                    if (!string.IsNullOrEmpty(explicitPath))
                    {
                        _path = explicitPath;
                    }
                    else
                    {
                        _path = Path.Combine(DataDirectory, "helper.log");
                    }
                    string parent = System.IO.Path.GetDirectoryName(_path);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    _ready = true;
                }
                catch { _ready = false; }
            }
            Info("helper process starting (pid=" + Process.GetCurrentProcess().Id + ")");
        }

        public static void Info(string message) { Write("INFO", message); }
        public static void Warn(string message) { Write("WARN", message); }
        public static void Error(string message) { Write("ERROR", message); }

        public static void Exception(string context, Exception ex)
        {
            if (ex == null) { Write("ERROR", context); return; }
            string msg = ex.GetType().Name + ": " + Trim(ex.Message, 240);
            string where = "";
            try
            {
                if (ex.StackTrace != null)
                {
                    string[] lines = ex.StackTrace.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length > 0) where = " @ " + Trim(lines[0].Trim(), 180);
                }
            }
            catch { }
            if (ex.InnerException != null) msg += " <- " + ex.InnerException.GetType().Name;
            Write("ERROR", context + " :: " + msg + where);
        }

        private static string Trim(string s, int max)
        {
            if (s == null) return "";
            s = s.Replace('\r', ' ').Replace('\n', ' ');
            return s.Length <= max ? s : s.Substring(0, max) + "...";
        }

        private static void Write(string level, string message)
        {
            lock (Sync)
            {
                if (!_ready || string.IsNullOrEmpty(_path)) return;
                try
                {
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
                        + " [" + level + "] " + (message ?? "") + "\r\n";
                    FileInfo fi = new FileInfo(_path);
                    if (fi.Exists && fi.Length + line.Length > MaxBytes)
                    {
                        string old = _path + ".1";
                        try { if (File.Exists(old)) File.Delete(old); File.Move(_path, old); } catch { }
                    }
                    byte[] bytes = new UTF8Encoding(false).GetBytes(line);
                    using (FileStream fs = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                    }
                }
                catch { }
            }
        }
    }
}
