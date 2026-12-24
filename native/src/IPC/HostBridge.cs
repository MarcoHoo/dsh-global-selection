// HostBridge.cs - UTF-8 NDJSON stdio bridge to the DSH host.
// stdout carries protocol JSON only; all diagnostics go to the log file.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace DshScreenKit
{
    internal sealed partial class HostBridge : IDisposable
    {
        public const string Version = PluginIdentity.Version;

        private readonly Stream _input;
        private readonly Stream _output;
        private readonly StreamWriter _writer;
        private readonly Action<Dictionary<string, object>> _onMessage;
        private readonly Action _onEof;
        private readonly object _writeLock = new object();
        private Thread _reader;
        private volatile bool _closed;
        private volatile bool _eofRaised;
        private bool _disposed;

        public HostBridge(Stream input, Stream output, Action<Dictionary<string, object>> onMessage, Action onEof)
        {
            _input = input;
            _output = output;
            _writer = new StreamWriter(output, new UTF8Encoding(false), 8192, true);
            _writer.AutoFlush = true;
            _writer.NewLine = "\n";
            _onMessage = onMessage;
            _onEof = onEof;
        }

        public void Start()
        {
            _reader = new Thread(ReadLoop);
            _reader.IsBackground = true;
            _reader.Name = "stdin-reader";
            _reader.Start();
        }

        private void ReadLoop()
        {
            try
            {
                using (StreamReader rd = new StreamReader(_input, new UTF8Encoding(false), true, 8192, true))
                {
                    string line;
                    while (!_closed && (line = rd.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        string trimmed = line.Trim();
                        if (trimmed.Length == 0) continue;
                        Dictionary<string, object> msg = Json.ParseObject(trimmed);
                        if (msg == null)
                        {
                            Log.Warn("stdin: malformed JSON line ignored (" + trimmed.Length + " chars)");
                            continue;
                        }
                        try { _onMessage(msg); }
                        catch (Exception ex) { Log.Exception("message dispatch", ex); }
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_closed) Log.Exception("stdin reader", ex);
            }
            if (!_eofRaised)
            {
                _eofRaised = true;
                try { _onEof(); }
                catch (Exception ex) { Log.Exception("eof handler", ex); }
            }
        }

        private bool WriteLine(string json)
        {
            if (_closed || json == null) return false;
            lock (_writeLock)
            {
                try
                {
                    _writer.Write(json);
                    _writer.Write('\n');
                    _writer.Flush();
                    return true;
                }
                catch (Exception)
                {
                    // Host pipe closed: stdin EOF will normally also arrive and trigger exit.
                    _closed = true;
                    return false;
                }
            }
        }

        private bool Send(Dictionary<string, object> msg)
        {
            string json = Json.Serialize(msg);
            if (json == null) return false;
            return WriteLine(json);
        }

        internal static bool AcceptsInit(Dictionary<string, object> init)
        {
            object version;
            if (!init.TryGetValue("protocol", out version)) return true;
            return version is int && ((int)version == 1 || (int)version == BridgeProtocol.Version);
        }

        public bool SendReady()
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["type"] = "ready";
            m["version"] = Version;
            m["protocol"] = BridgeProtocol.Version;
            m["capabilities"] = BridgeProtocol.Capabilities;
            m["pid"] = Process.GetCurrentProcess().Id;
            return Send(m);
        }

        public bool SendTranslate(string id, string text, string targetLanguage)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["type"] = "translate";
            m["id"] = id;
            m["text"] = text ?? "";
            // "auto" or an explicit target language chosen in the card's dropdown.
            // The Host validates the code and resolves the actual target for auto.
            m["targetLanguage"] = string.IsNullOrEmpty(targetLanguage) ? "auto" : targetLanguage;
            return Send(m);
        }

        public bool SendCancel(string id)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["type"] = "cancel";
            m["id"] = id ?? "";
            return Send(m);
        }

        public bool SendLog(string level, string message)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["type"] = "log";
            m["level"] = level ?? "info";
            m["message"] = message ?? "";
            return Send(m);
        }

        public bool SendRecordingState(string state)
        {
            return Send(new Dictionary<string, object> { { "type", "recording-state" }, { "state", state } });
        }

        public bool SendHotkeys(HotkeyBinding[] entries, int revision, string requestId)
        {
            return Send(new Dictionary<string, object> {
                { "type", "hotkey-status" }, { "revision", revision }, { "requestId", requestId },
                { "items", entries.Select(k => k.Snapshot()).ToArray() }
            });
        }

        public bool SendCapturedHotkey(string token, string spec)
        {
            return Send(new Dictionary<string, object> {
                { "type", "hotkey-captured" }, { "token", token }, { "spec", spec }
            });
        }

        public bool SendSuspended(bool suspended)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["type"] = "suspended";
            m["suspended"] = suspended;
            return Send(m);
        }

        public bool SendRunningPrograms(string requestId, string[] programs)
        {
            return Send(new Dictionary<string, object> {
                { "type", "selection-policy" }, { "requestId", requestId }, { "programs", programs }
            });
        }

        public bool SendSelectionPolicy(string requestId, string error, CapturePolicy policy)
        {
            return Send(new Dictionary<string, object> {
                { "type", "selection-policy" }, { "requestId", requestId },
                { "error", error }, { "state", policy.Snapshot() }
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _closed = true;
            try { _writer.Flush(); } catch { }
            try { _input.Dispose(); } catch { }
            try { _writer.Dispose(); } catch { }
        }
    }
}
