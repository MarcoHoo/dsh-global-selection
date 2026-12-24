using System;
using System.Collections.Generic;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class CardWindow
    {
        public void OpenForSelection(string text, Native.POINT anchorPx)
        {

            CancelRequest(TranslationState.Stopped);
            _session.Reset();

            _session.Source = text ?? "";

            _view.SetShowSource(_config.ShowSource);
            _view.SetSource(_session.Source);
            _view.SetSourceHeight(_savedSourceHeight);
            string initialTarget = _lastTargetChoice ?? _config.TargetLanguage;
            if (!CardView.IsTargetLanguage(initialTarget)) initialTarget = _config.TargetLanguage;
            if (!CardView.IsTargetLanguage(initialTarget)) initialTarget = "auto";
            _session.Target = initialTarget;
            _session.HistoryId = "";
            _view.RefreshHistory("");
            _view.SetTargetChoice(_session.Target);
            _view.ShowLoading();
            OpenWindow(anchorPx);
            StartNewRequest();
        }

        private void StartNewRequest()
        {
            _session.Begin();
            _timeoutTimer.Stop();
            _timeoutTimer.Start();
            if (!_host.SendTranslate(_session.Id, _session.Source, _session.Target))
            {
                _session.End(TranslationState.Failed);
                _timeoutTimer.Stop();
                _view.ApplyError(null, "failed");
                return;
            }
            Log.Info("translate requested id=" + _session.Id.Substring(0, 8) + " chars=" + _session.Source.Length);
        }

        private void CancelRequest(TranslationState state)
        {
            _timeoutTimer.Stop();
            DiscardFrame();
            if (!_session.End(state)) return;
            try { _host.SendCancel(_session.Id); } catch { }
        }

        private void OnTargetLanguageChanged(string code)
        {
            if (!_open || !CardView.IsTargetLanguage(code)) return;
            // The same auto choice can resolve to a different language on an older result.
            _session.Target = code;
            _lastTargetChoice = code;
            Log.Info("target language selected: " + code);
            if (string.IsNullOrEmpty(_session.Source))
            {
                // History card opened with an empty history: there is nothing to
                // translate yet. Keep the dropdown label/choice for the next card.
                return;
            }

            Retry();
        }

        public void Retry()
        {
            if (!_open || string.IsNullOrEmpty(_session.Source)) return;

            CancelRequest(TranslationState.Stopped);

            _view.ShowLoading();
            StartNewRequest();
            Reposition();
        }

        public void Stop()
        {
            if (!_open) return;

            if (!_session.Active) return;
            FlushFrame();
            CancelRequest(TranslationState.Stopped);

            _view.ShowStopped();
            Reposition();
        }

        private void DiscardFrame()
        {
            if (_pendingFrame != null) _pendingFrame.Abort();
            _pendingFrame = null;
        }

        private void FlushFrame()
        {
            if (_pendingFrame == null) return;
            DiscardFrame();
            if (_session.Active) _view.ApplyDelta(_session.Text);
        }

        private bool IsCurrent(Dictionary<string, object> msg)
        {
            return _session.Matches(Json.Str(msg, "id"));
        }

        public void HandleStatus(Dictionary<string, object> msg)
        {
            if (!IsCurrent(msg)) return;
            _view.ApplyStatus(Json.Str(msg, "phase"), Json.Str(msg, "target"), Json.Str(msg, "targetLabel"), Json.Str(msg, "route"));
        }

        public void HandleDelta(Dictionary<string, object> msg)
        {
            if (!_session.Receive(Json.Str(msg, "id"), Json.Str(msg, "text"),
                Json.Bool(msg, "append") == true, Json.Int(msg, "seq") ?? 0)) return;
            if (_pendingFrame != null) return;
            // Coalesce bursts already in the dispatch queue into one view update.
            string id = _session.Id;
            _pendingFrame = Dispatcher.BeginInvoke(new Action(delegate
            {
                _pendingFrame = null;
                if (_session.Matches(id)) _view.ApplyDelta(_session.Text);
            }), DispatcherPriority.Render);
        }

        public void HandleDone(Dictionary<string, object> msg)
        {
            if (!_session.Complete(Json.Str(msg, "id"), Json.Str(msg, "text"))) return;
            DiscardFrame();
            _timeoutTimer.Stop();
            if (_session.State == TranslationState.Failed) { _view.ApplyError(null, "emptyResult"); return; }
            string text = _session.Text;

            _view.ApplyDone(text, Json.Str(msg, "route"), Json.Str(msg, "targetLabel"));
            bool saved = false;
            if (_view.State == CardView.CardState.Done)
            {
                HistoryEntry entry = HistoryStore.Record(_session.HistoryId, _session.Source, _view.ResultText,
                    _session.Target, _view.TargetLabel, _view.RouteText, _view.ResolvedTarget);
                if (entry != null)
                {
                    _session.HistoryId = entry.Id;
                    _view.RefreshHistory(_session.HistoryId);
                    saved = true;
                }
            }
            Log.Info("translation done id=" + _session.Id.Substring(0, 8) + " chars=" + (text == null ? 0 : text.Length) + " state=" + _view.State + " history=" + (saved ? "queued" : "none"));
        }

        public void HandleError(Dictionary<string, object> msg)
        {
            if (!IsCurrent(msg)) return;

            _session.End(TranslationState.Failed);
            DiscardFrame();

            _timeoutTimer.Stop();
            _view.ApplyError(Json.Str(msg, "message"), Json.Str(msg, "errorKey"));
            Log.Info("translation error id=" + _session.Id.Substring(0, 8) + " (message not logged)");
        }
    }
}
