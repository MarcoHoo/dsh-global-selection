using System;
using System.Windows;

namespace DshScreenKit
{
    internal static class TextTransform
    {
        public const int TextHitNone = 0, TextHitRotate = 1, TextHitClose = 2, TextHitTL = 3, TextHitBL = 4, TextHitBR = 5, TextHitEdge = 6;

        public static int Hit(Point origin, double W, double H, double angle, int px, int py, double scale)
        {
            double cx = origin.X + W / 2.0, cy = origin.Y + H / 2.0;
            double rad = angle * Math.PI / 180.0;
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            double dx = px - cx, dy = py - cy;
            double ux = cos * dx + sin * dy;
            double uy = -sin * dx + cos * dy;
            double radius = 11.0 * scale;
            double best = radius * radius;
            int corner = -1;
            double[] hx = new double[] { -W / 2.0, W / 2.0, -W / 2.0, W / 2.0 };
            double[] hy = new double[] { -H / 2.0, -H / 2.0, H / 2.0, H / 2.0 };
            for (int i = 0; i < 4; i++)
            {
                double ddx = ux - hx[i], ddy = uy - hy[i];
                double d2 = ddx * ddx + ddy * ddy;
                if (d2 <= best) { best = d2; corner = i; }
            }
            if (corner == 0) return TextHitTL;
            if (corner == 1) return TextHitClose;
            if (corner == 2) return TextHitBL;
            if (corner == 3) return TextHitBR;
            // Rotation handle sits above the top-centre; its centre is 19 DIP above the text top edge.
            double rx = 0.0, ry = -H / 2.0 - 19.0 * scale;
            double rdx = ux - rx, rdy = uy - ry;
            double rr = 14.0 * scale;
            if (rdx * rdx + rdy * rdy <= rr * rr) return TextHitRotate;
            // A 6 DIP band just outside the input box (covers the drawn border plus a comfortable grab margin).
            bool insideBox = Math.Abs(ux) <= W / 2.0 && Math.Abs(uy) <= H / 2.0;
            double band = 6.0 * scale;
            if (!insideBox && Math.Abs(ux) <= W / 2.0 + band && Math.Abs(uy) <= H / 2.0 + band) return TextHitEdge;
            return TextHitNone;
        }

        public static double Scale(Point center, int px, int py, double distance, double font, double min, double max)
        {
            double dx = px - center.X, dy = py - center.Y;
            double factor = Math.Max(1.0, Math.Sqrt(dx * dx + dy * dy)) / Math.Max(1.0, distance);
            return Math.Max(min, Math.Min(max, Math.Round(font * factor, 1)));
        }

        public static double Rotate(Point center, int px, int py, double pointerAngle, double angle, bool snap)
        {
            double current = Math.Atan2(py - center.Y, px - center.X) * 180.0 / Math.PI;
            double next = angle + (current - pointerAngle);
            if (snap) next = Math.Round(next / 15.0) * 15.0;
            while (next > 180.0) next -= 360.0;
            while (next < -180.0) next += 360.0;
            return next;
        }
    }
}
