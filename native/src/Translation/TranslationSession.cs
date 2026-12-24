using System;
using System.Text;

namespace DshScreenKit
{
    internal enum TranslationState { Idle, Waiting, Streaming, Done, Stopped, Failed }

    // No WPF dependencies. Invalidate the previous request before notifying
    // the host, even if it has already queued another delta or completion.
    internal sealed class TranslationSession
    {
        private StringBuilder _text = new StringBuilder();
        private int _sequence;
        private bool _gap;

        public string Source = "";
        public string Target = "auto";
        public string HistoryId = "";
        public string Id { get; private set; }
        public TranslationState State { get; private set; }
        public bool Active { get { return State == TranslationState.Waiting || State == TranslationState.Streaming; } }
        public string Text { get { return _text.ToString(); } }

        public TranslationSession() { Reset(); }

        public void Reset()
        {
            Id = "";
            State = TranslationState.Idle;
            _text = new StringBuilder();
            _sequence = 0;
            _gap = false;
        }

        public void Begin()
        {
            Reset();
            Id = Guid.NewGuid().ToString("N");
            State = TranslationState.Waiting;
        }

        public bool Matches(string id) { return Active && id == Id; }

        public bool Receive(string id, string value, bool append, int sequence)
        {
            if (!Matches(id) || string.IsNullOrEmpty(value)) return false;
            if (append)
            {
                if (_gap || sequence <= _sequence) return false;
                if (sequence != _sequence + 1) { _gap = true; return false; }
                _sequence = sequence;
            }
            else
            {
                // A legacy host always sends the full snapshot.
                if (_sequence != 0 || _gap) return false;
                _text.Clear();
            }
            _text.Append(value);
            State = TranslationState.Streaming;
            return true;
        }

        public bool Complete(string id, string full)
        {
            if (!Matches(id)) return false;
            // The terminal frame is authoritative even when a delta was lost.
            if (!string.IsNullOrEmpty(full)) _text = new StringBuilder(full);
            else if (_gap || _sequence > 0) _text.Clear();
            State = _text.Length == 0 ? TranslationState.Failed : TranslationState.Done;
            return true;
        }

        public bool End(TranslationState state)
        {
            if (!Active || (state != TranslationState.Stopped && state != TranslationState.Failed)) return false;
            State = state;
            return true;
        }
    }
}
