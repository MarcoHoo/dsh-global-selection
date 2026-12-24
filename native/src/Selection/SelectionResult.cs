using System;

namespace DshScreenKit
{
    internal enum SelectionStatus
    {
        Success, Empty, Unsupported, Blocked, Stale, Busy, Cancelled, Timeout, WorkerCrashed, ProviderError
    }

    // Path is a diagnostic (e.g. "point+ancestor2"). Decisions use Status only.
    // No unsuccessful result carries text, even if a stale provider returned some.
    internal sealed class SelectionResult
    {
        internal const int MaxTextChars = 200000;
        internal readonly SelectionStatus Status;
        internal readonly string Text;
        internal readonly string Path;
        internal long ElapsedMs;

        private SelectionResult(SelectionStatus status, string text, string path)
        {
            Status = status;
            Text = text;
            Path = path;
        }

        internal static SelectionResult FromText(string text, string path)
        {
            if (string.IsNullOrWhiteSpace(text)) return Miss(SelectionStatus.Empty, path);
            if (text.Length > MaxTextChars) return Miss(SelectionStatus.ProviderError, "too-long");
            return new SelectionResult(SelectionStatus.Success, text, path);
        }

        internal static SelectionResult Miss(SelectionStatus status, string path = null)
        {
            if (status == SelectionStatus.Success) throw new ArgumentException("Missing selection text");
            return new SelectionResult(status, "", path ?? status.ToString());
        }
    }
}
