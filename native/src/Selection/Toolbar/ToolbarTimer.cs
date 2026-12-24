using System;
using System.Diagnostics;
using System.Windows.Threading;

namespace DshScreenKit
{
    // The normal lifetime and the copy confirmation share one UI-thread timer.
    // A running stopwatch means an ordinary selection, including a never-expiring one.
    internal sealed class ToolbarTimer
    {
        private readonly DispatcherTimer _timer = new DispatcherTimer();
        private readonly Stopwatch _age = new Stopwatch();

        public ToolbarTimer(Action hide)
        {
            _timer.Tick += delegate { Stop(); hide(); };
        }

        public void Show(int seconds)
        {
            _age.Restart();
            UpdateTimeout(seconds);
        }

        public void UpdateTimeout(int seconds)
        {
            if (!_age.IsRunning) return;
            _timer.Stop();
            if (seconds == 0) return;
            // Apply live changes from the original show time, not the config update.
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1L, seconds * 1000L - _age.ElapsedMilliseconds));
            _timer.Start();
        }

        public void ShowCopyFeedback(bool success)
        {
            Stop();
            _timer.Interval = TimeSpan.FromMilliseconds(success ? 950 : 1500);
            _timer.Start();
        }

        public void Stop()
        {
            _timer.Stop();
            _age.Reset();
        }
    }
}
