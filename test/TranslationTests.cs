using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace DshScreenKit
{
    // Compile the test accessors only into the isolated test executable.
    internal sealed partial class CardWindow
    {
        internal void VerifyRequests(Action<bool, string> check)
        {
            _open = true;
            _session.Source = "an isolated translation specimen";
            _view.SetSource(_session.Source);
            _view.ShowLoading();
            StartNewRequest();
            string first = _session.Id;
            HandleDelta(Frame(first, "old", 1));
            OnTargetLanguageChanged("ja");
            string second = _session.Id;
            OnTargetLanguageChanged("fr");
            string current = _session.Id;
            check(first != second && second != current && _session.Target == "fr", "switch language twice");
            HandleDone(Frame(first, "old", 0));
            HandleError(Frame(second, "stale error", 0));
            HandleDelta(Frame(second, "late patch", 2));
            check(_session.Active && HistoryStore.All().Count == 0, "late messages after switching");
            HandleDelta(Frame(current, "bon", 1));
            HandleDelta(Frame(current, "jour", 2));
            Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
            check(_view.ResultText == "bonjour", "render a burst");
            HandleDelta(Frame(current, "!", 3));
            Stop();
            HandleDone(Frame(current, "ignored", 0));
            check(_view.ResultText == "bonjour!" && HistoryStore.All().Count == 0, "stop flushes pending frame");
            Retry();
            string retry = _session.Id;
            HandleError(Frame(retry, "", 0));
            HandleDone(Frame(retry, "late", 0));
            check(_session.State == TranslationState.Failed && HistoryStore.All().Count == 0, "error closes the request");
            Retry();
            retry = _session.Id;
            HandleDelta(Frame(retry, "draft", 1));
            HandleDone(Frame(retry, "final result", 0));
            HandleDone(Frame(retry, "duplicate", 0));
            HandleDelta(Frame(retry, "late", 2));
            check(_view.ResultText == "final result" && HistoryStore.All().Count == 1 &&
                HistoryStore.All()[0].Translation == "final result", "authoritative completion saved once");
            Retry();
            retry = _session.Id;
            HandleDelta(Frame(retry, "unrendered", 1));
            Close();
            HandleDone(Frame(retry, "late", 0));
            check(!_session.Active && _pendingFrame == null && HistoryStore.All()[0].Translation == "final result", "close cancels");
        }

        private static Dictionary<string, object> Frame(string id, string text, int seq)
        {
            return new Dictionary<string, object> { { "id", id }, { "text", text }, { "seq", seq }, { "append", seq > 0 } };
        }
    }

    internal static partial class HistoryStore
    {
        internal static bool ProtectInvalidFileForTest(string contents)
        {
            File.WriteAllText(StoragePath, contents);
            _loaded = false;
            _loadFailed = false;
            try
            {
                Record(null, "new", "result", "auto", "en", "test");
                return !Flush(3000) && File.ReadAllText(StoragePath) == contents;
            }
            finally { _loadFailed = false; }
        }
    }

    internal static class TranslationTests
    {
        private static int _count;
        private static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            _count++;
        }

        [STAThread]
        public static int Main()
        {
            string dir = Path.Combine(Path.GetTempPath(), "screenkit-translation-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string log = Path.Combine(dir, "test.log");
                Log.Init(log);
                Check(Path.GetDirectoryName(HistoryStore.StoragePath) == dir, "isolated data");
                Check(HostBridge.AcceptsInit(Json.ParseObject("{}")) &&
                    HostBridge.AcceptsInit(Json.ParseObject("{\"protocol\":1}")) &&
                    HostBridge.AcceptsInit(Json.ParseObject("{\"protocol\":" + BridgeProtocol.Version + "}")), "known host");
                Check(!HostBridge.AcceptsInit(Json.ParseObject("{\"protocol\":999}")) &&
                    !HostBridge.AcceptsInit(Json.ParseObject("{\"protocol\":\"x\"}")), "incompatible host");
                VerifySession();
                VerifyWriter();
                using (var output = new MemoryStream())
                using (var bridge = new HostBridge(new MemoryStream(), output, delegate {}, delegate {}))
                {
                    Check(bridge.SendReady(), "ready");
                    var ready = Json.ParseObject(Encoding.UTF8.GetString(output.ToArray()).Trim());
                    Check(Json.Int(ready, "protocol") == BridgeProtocol.Version &&
                        Array.IndexOf((object[])ready["capabilities"], "translation-patches") >= 0, "ready supports patches");
                    var window = new CardWindow(Theme.Resolve("dark"), new HelperConfig(), bridge);
                    window.VerifyRequests(Check);
                    string messages = Encoding.UTF8.GetString(output.ToArray());
                    Check(messages.Contains("\"type\":\"cancel\"") && messages.Contains("\"targetLanguage\":\"fr\""), "wire commands");
                }
                VerifyHistory();
                Check(HistoryStore.ProtectInvalidFileForTest("{broken"), "preserve corrupted history");
                Check(HistoryStore.ProtectInvalidFileForTest("{\"version\":99,\"entries\":[]}"), "preserve newer history");
                string logs = File.ReadAllText(log);
                Check(!logs.Contains("an isolated translation specimen") && !logs.Contains("final result"), "private logs");
                Console.WriteLine("Translation tests passed: " + _count);
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally
            {
                if (HistoryStore.Flush(3000) && Path.GetDirectoryName(dir) == Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar))
                    Directory.Delete(dir, true);
            }
        }

        private static void VerifySession()
        {
            var s = new TranslationSession();
            s.Begin();
            string id = s.Id;
            Check(!s.Receive("another", "a", true, 1), "different id");
            Check(s.Receive(id, "a", true, 1) && !s.Receive(id, "a", true, 1), "ignore duplicate");
            Check(!s.Receive(id, "c", true, 3) && !s.Receive(id, "b", true, 2) && s.Text == "a", "gap pauses patches");
            Check(s.Complete(id, "abc") && s.Text == "abc" && !s.Complete(id, "d"), "recover on full completion");
            s.Begin();
            Check(s.Receive(s.Id, "partial", true, 1) && s.Complete(s.Id, "") && s.State == TranslationState.Failed, "require terminal text");
            s.Begin();
            Check(s.Receive(s.Id, "old", false, 0) && s.Receive(s.Id, "new", false, 0) &&
                s.Complete(s.Id, null) && s.Text == "new", "legacy snapshots replace");
            s.Begin();
            Check(s.End(TranslationState.Stopped) && !s.Receive(s.Id, "late", true, 1) && !s.Complete(s.Id, "late"), "stopped");
        }

        private static void VerifyWriter()
        {
            int calls = 0;
            string before = null;
            int after = -1;
            using (var started = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                var writer = new HistoryWriter(entries => {
                    if (Interlocked.Increment(ref calls) == 1)
                    {
                        started.Set();
                        if (!release.Wait(4000)) throw new TimeoutException();
                        before = entries[0].Source;
                    }
                    else after = entries.Length;
                });
                var records = new List<HistoryEntry> { new HistoryEntry { Source = "original" } };
                writer.Submit(records);
                try
                {
                    Check(started.Wait(3000), "writer started");
                    records[0].Source = "changed";
                    for (int i = 0; i < 80; ++i) writer.Submit(records);
                    records.Clear();
                    writer.Submit(records);
                    Check(!writer.Flush(10) && calls == 1, "bounded flush and single worker");
                }
                finally { release.Set(); }
                Check(writer.Flush(3000) && calls == 2 && before == "original" && after == 0, "only newest deletion persists");
            }
            int attempts = 0;
            var retry = new HistoryWriter(delegate { if (++attempts < 3) throw new IOException(); });
            retry.Submit(new List<HistoryEntry>());
            Check(retry.Flush(3000) && attempts == 3, "retry transient file lock");
            var failed = new HistoryWriter(delegate { throw new UnauthorizedAccessException(); });
            failed.Submit(new List<HistoryEntry>());
            Check(!failed.Flush(3000), "report failed persistence");
        }

        private static void VerifyHistory()
        {
            HistoryStore.Clear();
            string title = HistoryStore.MakeTitle(new string('x', 39) + "\ud83d\ude00 more words");
            Check(!char.IsHighSurrogate(title[title.Length - 2]), "title boundary");
            for (int i = 0; i < 145; ++i)
                HistoryStore.Record(null, "src" + i, "out" + i, "auto", "en", "test");
            var all = HistoryStore.All();
            Check(all.Count == HistoryStore.MaxEntries && all[0].Source == "src144", "recency and cap");
            var updated = HistoryStore.Record(null, "src144", "replacement", "de", "de", "test");
            Check(updated.Id == all[0].Id && HistoryStore.Delete(all[1].Id), "exact source reuse and delete");
            Check(HistoryStore.Flush(5000), "flush changes");
            var saved = Json.ParseObject(File.ReadAllText(HistoryStore.StoragePath));
            var items = (object[])saved["entries"];
            Check(Json.Int(saved, "version") == 1 && items.Length == HistoryStore.MaxEntries - 1 &&
                Json.Str((Dictionary<string, object>)items[0], "translation") == "replacement" &&
                !File.ReadAllText(HistoryStore.StoragePath).Contains("src143"), "disk snapshot");
            HistoryStore.Clear();
            Check(HistoryStore.Flush(5000) && ((object[])Json.ParseObject(File.ReadAllText(HistoryStore.StoragePath))["entries"]).Length == 0, "persist clear");
            Check(Directory.GetFiles(Log.DataDirectory, "*.tmp").Length == 0, "atomic write cleanup");
        }
    }
}
