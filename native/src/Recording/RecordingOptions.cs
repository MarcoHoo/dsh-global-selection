using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace DshScreenKit
{
    internal enum RecordingQuality { Standard, High, Original }

    // Per selection only. Empty endpoint IDs resolve to the current default once, at start.
    internal sealed class RecordingOptions
    {
        public bool Gif;
        public RecordingQuality Quality, GifQuality;

        public RecordingOptions(RecordingQuality defaultQuality = SettingDefaults.DefaultRecordingQuality)
        {
            Quality = defaultQuality;
            GifQuality = defaultQuality == RecordingQuality.Original ? RecordingQuality.High : defaultQuality;
        }

        public RecordingQuality CurrentQuality
        {
            get { return Gif ? GifQuality : Quality; }
            set { if (Gif) GifQuality = value; else Quality = value; }
        }
        public bool Speakers = true, Microphone;
        public string SpeakersId = "", MicrophoneId = "";
        public string Folder;

        public bool HasAudio { get { return !Gif && (Speakers || Microphone); } }

        public RecordingOptions ForCapture()
        {
            var capture = (RecordingOptions)MemberwiseClone();
            if (Gif)
            {
                capture.Speakers = capture.Microphone = false;
                capture.SpeakersId = capture.MicrophoneId = "";
            }
            return capture;
        }

        public static string DefaultFolder()
        {
            return Path.Combine(Log.DataDirectory, SettingDefaults.RecordingSaveDirFolder);
        }
    }

    internal sealed class VideoFormat
    {
        public const int Fps = 30;
        public readonly int FrameRate;
        public readonly int ContentWidth, ContentHeight, Width, Height, Bitrate;

        public VideoFormat(int width, int height, RecordingQuality quality, bool gif = false)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException("width");
            double scale = 1;
            FrameRate = Fps;
            if (gif)
            {
                bool high = quality == RecordingQuality.High;
                FrameRate = high ? 15 : 10;
                scale = Math.Min(1, (high ? 1280.0 : 800.0) / Math.Max(width, height));
            }
            else if (quality != RecordingQuality.Original)
            {
                int longEdge = quality == RecordingQuality.High ? 1920 : 1280;
                int shortEdge = quality == RecordingQuality.High ? 1080 : 720;
                scale = Math.Min(scale, Math.Min((double)longEdge / Math.Max(width, height),
                    (double)shortEdge / Math.Min(width, height)));
            }
            ContentWidth = Math.Max(1, (int)Math.Round(width * scale));
            ContentHeight = Math.Max(1, (int)Math.Round(height * scale));
            // Never enlarge the source rectangle to make an encoder happy.
            Width = gif ? ContentWidth : (ContentWidth + 1) & ~1;
            Height = gif ? ContentHeight : (ContentHeight + 1) & ~1;
            Bitrate = (int)Math.Max(500000L, Math.Min(50000000L, (long)Width * Height * 5));
        }

        public string Description { get { return Width + " × " + Height + "  ·  " + FrameRate + " fps"; } }
    }

    internal static class RecordingArea
    {
        public static Rectangle RectangleOf(Native.RECT bounds)
        {
            return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        }

        public static bool MonitorFor(Rectangle region, out Rectangle monitor, out uint dpi)
        {
            Native.RECT work, full;
            bool found = Native.TryGetWorkArea(new Native.POINT(region.Left, region.Top), out work, out full, out dpi);
            monitor = RectangleOf(full);
            return found && monitor.Contains(region.Location) && Monitors(region, monitor) != null;
        }

        public static Rectangle[] Monitors(Rectangle region, Rectangle anchor)
        {
            if (anchor.Contains(region)) return new[] { anchor };
            var bounds = new List<Rectangle>();
            foreach (var screen in System.Windows.Forms.Screen.AllScreens) bounds.Add(screen.Bounds);
            return Cover(region, bounds);
        }

        // Physical pixels only. A virtual desktop bounding box can contain
        // unoccupied space when displays differ in height or are staggered.
        internal static Rectangle[] Cover(Rectangle region, IEnumerable<Rectangle> bounds)
        {
            var monitors = new List<Rectangle>();
            long remaining = (long)region.Width * region.Height;
            foreach (Rectangle monitor in bounds)
            {
                Rectangle tile = Rectangle.Intersect(monitor, region);
                if (tile.Width <= 0 || tile.Height <= 0) continue;
                foreach (Rectangle other in monitors) if (other.IntersectsWith(tile)) return null;
                remaining -= (long)tile.Width * tile.Height;
                monitors.Add(monitor);
            }
            return remaining == 0 && monitors.Count > 0 ? monitors.ToArray() : null;
        }

        // Keep the entire HWND out of the source rectangle, including the shadow.
        public static Rectangle Controls(Rectangle region, Rectangle screen, Size size, int gap)
        {
            if (size.Width > screen.Width || size.Height > screen.Height) return Rectangle.Empty;
            int x = Math.Max(screen.Left, Math.Min(region.Right - size.Width, screen.Right - size.Width));
            int y = Math.Max(screen.Top, Math.Min(region.Top, screen.Bottom - size.Height));
            Rectangle[] candidates = {
                new Rectangle(x, region.Bottom + gap, size.Width, size.Height),
                new Rectangle(x, region.Top - gap - size.Height, size.Width, size.Height),
                new Rectangle(region.Right + gap, y, size.Width, size.Height),
                new Rectangle(region.Left - gap - size.Width, y, size.Width, size.Height)
            };
            foreach (Rectangle r in candidates)
                if (screen.Contains(r) && !r.IntersectsWith(region)) return r;
            return Rectangle.Empty;
        }
    }
}
