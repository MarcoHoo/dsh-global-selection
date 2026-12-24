using System;
using System.Collections.Generic;

namespace DshScreenKit
{
    internal sealed partial class CardWindow
    {
        /// <summary>
        /// Open the card directly for the History toolbar action, without a
        /// selection or a translation request. Shows the most recent saved
        /// translation, or the empty-history hint when there is none.
        /// </summary>
        public void OpenHistory(Native.POINT anchorPx)
        {

            CancelRequest(TranslationState.Stopped);
            _session.Reset();

            _view.SetShowSource(_config.ShowSource);
            List<HistoryEntry> entries = HistoryStore.All();
            if (entries.Count > 0)
            {
                HistoryEntry latest = entries[0];
                _session.HistoryId = latest.Id;
                _session.Source = latest.Source ?? "";
                _session.Target = CardView.IsTargetLanguage(latest.TargetChoice) ? latest.TargetChoice : "auto";
                _view.SetSource(_session.Source);
                _view.SetSourceHeight(_savedSourceHeight);
                _view.SetTargetChoice(_session.Target);
                _view.ShowHistory(latest, _session.Target);
                _view.RefreshHistory(_session.HistoryId);
                OpenWindow(anchorPx);
                Log.Info("opening history card anchor=" + anchorPx.X + "," + anchorPx.Y + " entries=" + entries.Count
                    + " latest=" + (latest.Id.Length > 8 ? latest.Id.Substring(0, 8) : latest.Id)
                    + " chars=" + _session.Source.Length + " targetChoice=" + _session.Target);
            }
            else
            {
                _session.HistoryId = "";
                _session.Source = "";
                string initialTarget = _lastTargetChoice ?? _config.TargetLanguage;
                _session.Target = CardView.IsTargetLanguage(initialTarget) ? initialTarget : "auto";
                _view.SetSource("");
                _view.SetSourceHeight(_savedSourceHeight);
                _view.SetTargetChoice(_session.Target);
                _view.ShowHistoryEmpty();
                _view.RefreshHistory("");
                OpenWindow(anchorPx);
                Log.Info("opening history card anchor=" + anchorPx.X + "," + anchorPx.Y + " entries=0");
            }
        }

        private void OpenHistoryEntry(HistoryEntry entry)
        {
            if (!_open || entry == null) return;

            bool hadActive = _session.Active;
            CancelRequest(TranslationState.Stopped);
            _session.Reset();

            _session.HistoryId = entry.Id;
            _session.Source = entry.Source ?? "";
            _session.Target = CardView.IsTargetLanguage(entry.TargetChoice) ? entry.TargetChoice : "auto";
            _view.SetSource(_session.Source);
            _view.SetTargetChoice(_session.Target);
            _view.ShowHistory(entry, _session.Target);
            Reposition();
            Log.Info("history opened id=" + (entry.Id.Length > 8 ? entry.Id.Substring(0, 8) : entry.Id)
                + " chars=" + _session.Source.Length + " targetChoice=" + _session.Target + (hadActive ? " cancelled=1" : ""));
        }

        /// <summary>
        /// A single history row was deleted with its hover trash button. If it was
        /// not the selected entry the displayed translation stays as is; if it was
        /// selected, show the next available entry or the empty-history view.
        /// </summary>
        private void OnHistoryEntryDeleted(string id)
        {
            if (string.IsNullOrEmpty(id) || !_open) return;
            if (!string.Equals(id, _session.HistoryId, StringComparison.Ordinal)) return;
            List<HistoryEntry> entries = HistoryStore.All();
            if (entries.Count > 0)
            {
                HistoryEntry next = entries[0];
                _view.RefreshHistory(next.Id);
                OpenHistoryEntry(next);
                return;
            }
            _session.HistoryId = "";
            _session.Source = "";

            CancelRequest(TranslationState.Stopped);
            _session.Reset();

            _view.SetSource("");
            _view.ShowHistoryEmpty();
            _view.RefreshHistory("");
            Reposition();
            Log.Info("history deleted: selected entry removed; history empty");
        }
    }
}
