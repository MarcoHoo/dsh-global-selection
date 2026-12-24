using System;
using System.Globalization;
using System.Windows.Media;
using Microsoft.Win32;

namespace DshScreenKit
{
    // ---------------------------------------------------------------------
    // Theme palette.
    // ---------------------------------------------------------------------
    internal sealed class Palette
    {
        public string Name;
        public bool IsDark;
        public Brush CardBg, CardBorder, TextPrimary, TextSecondary, TextMuted;
        public Brush Accent, AccentStrong, AccentHover, AccentPressed, OnAccent, AccentSoft, ChipText;
        public Brush AccentGradStart, AccentGradEnd;
        public Brush SurfaceBg, SurfaceBorder, SourceText, SourceLabel;
        public Brush Skeleton, SkeletonHi;
        public Brush ButtonBg, ButtonHover, ButtonPressed, ButtonBorder, ButtonText;
        public Brush ToolbarBg, ToolbarBorder, ToolbarText, ToolbarHover, ToolbarAccent, ToolbarDivider;
        public Brush SuccessText, SuccessBg, SuccessHover, DangerText, DangerBg, DangerHover, DangerSoft, DangerBorder;
        public Brush ChipErrorBg, ChipErrorText, ChipNeutralBg, ChipNeutralText;
        public Brush CloseHover, ScrollThumb, ScrollThumbHover, SelectionBrush;
        public Brush MenuBg, MenuBorder, MenuHover, MenuText, MenuMuted, MenuAccent, MenuSeparator;
        public double ShadowOpacity, ShadowBlur, ShadowDepth;
    }

    internal static class Theme
    {
        public static readonly Palette Dark = BuildDark();
        public static readonly Palette Light = BuildLight();

        public static Palette Resolve(string appearance)
        {
            string a = (appearance ?? SettingDefaults.DefaultAppearance).Trim().ToLowerInvariant();
            if (a == "light") return Light;
            if (a == "system") return SystemPrefersLight() ? Light : Dark;
            return Dark;
        }

        public static bool SystemPrefersLight()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AppsUseLightTheme");
                        if (v != null) return Convert.ToInt32(v, CultureInfo.InvariantCulture) != 0;
                    }
                }
            }
            catch { }
            return false;
        }

        private static SolidColorBrush B(uint argb)
        {
            SolidColorBrush b = new SolidColorBrush(Color.FromArgb(
                (byte)((argb >> 24) & 0xFF), (byte)((argb >> 16) & 0xFF), (byte)((argb >> 8) & 0xFF), (byte)(argb & 0xFF)));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush Grad(uint top, uint bottom)
        {
            LinearGradientBrush g = new LinearGradientBrush(
                Color.FromArgb((byte)((top >> 24) & 0xFF), (byte)((top >> 16) & 0xFF), (byte)((top >> 8) & 0xFF), (byte)(top & 0xFF)),
                Color.FromArgb((byte)((bottom >> 24) & 0xFF), (byte)((bottom >> 16) & 0xFF), (byte)((bottom >> 8) & 0xFF), (byte)(bottom & 0xFF)),
                new System.Windows.Point(0, 0), new System.Windows.Point(0.35, 1));
            g.Freeze();
            return g;
        }

        private static Palette BuildDark()
        {
            Palette p = new Palette();
            p.Name = "dark"; p.IsDark = true;
            // Card/toolbar/menu surfaces are deliberately achromatic: the background
            // layers must contain no hue. Colour is reserved for accents, buttons,
            // the badge, status highlights and error/copy feedback.
            p.CardBg = Grad(0xFF202020, 0xFF161616);
            p.CardBorder = B(0x26FFFFFF);
            p.TextPrimary = B(0xFFF4F4F4);
            p.TextSecondary = B(0xFFADADAD);
            p.TextMuted = B(0xFF858585);
            p.Accent = B(0xFF9BAFFF);
            p.AccentStrong = B(0xFF4D6BFE);
            p.AccentHover = B(0xFF607CFF);
            p.AccentPressed = B(0xFF425EEA);
            p.OnAccent = B(0xFFFFFFFF);
            p.AccentSoft = B(0x2A4D6BFE);
            p.ChipText = B(0xFFC3CEFF);
            p.AccentGradStart = B(0xFF6884FF);
            p.AccentGradEnd = B(0xFF4059F3);
            p.SurfaceBg = B(0x12FFFFFF);
            p.SurfaceBorder = B(0x1CFFFFFF);
            p.SourceText = B(0xFFC2C2C2);
            p.SourceLabel = B(0xFF8A8A8A);
            p.Skeleton = B(0x20FFFFFF);
            p.SkeletonHi = B(0x38FFFFFF);
            p.ButtonBg = B(0x14FFFFFF);
            p.ButtonHover = B(0x22FFFFFF);
            p.ButtonPressed = B(0x2DFFFFFF);
            p.ButtonBorder = B(0x24FFFFFF);
            p.ButtonText = B(0xFFEFEFEF);
            p.ToolbarBg = B(0xFF1E1E1E);
            p.ToolbarBorder = B(0xFF3A3A3A);
            p.ToolbarText = B(0xFFF4F4F4);
            p.ToolbarHover = B(0x18FFFFFF);
            p.ToolbarAccent = B(0xFF9BAFFF);
            p.ToolbarDivider = B(0x24FFFFFF);
            p.SuccessText = B(0xFF6EE7B7);
            p.SuccessBg = B(0xFF12946A);
            p.SuccessHover = B(0xFF16A577);
            p.DangerText = B(0xFFFFA0A0);
            p.DangerBg = B(0xFFC94B4B);
            p.DangerHover = B(0xFFD65A5A);
            p.DangerSoft = B(0x22FF6B6B);
            p.DangerBorder = B(0x40FF6B6B);
            p.ChipErrorBg = B(0x2AFF6B6B);
            p.ChipErrorText = B(0xFFFFB4B4);
            p.ChipNeutralBg = B(0x1AFFFFFF);
            p.ChipNeutralText = B(0xFFBDBDBD);
            p.CloseHover = B(0x1CFFFFFF);
            p.ScrollThumb = B(0x38FFFFFF);
            p.ScrollThumbHover = B(0x5CFFFFFF);
            p.SelectionBrush = B(0x704D6BFE);
            p.MenuBg = B(0xFF202020);
            p.MenuBorder = B(0xFF3A3A3A);
            p.MenuHover = B(0x1CFFFFFF);
            p.MenuText = B(0xFFF2F2F2);
            p.MenuMuted = B(0xFF909090);
            p.MenuAccent = B(0xFF9BAFFF);
            p.MenuSeparator = B(0x20FFFFFF);
            // Tighter halo than the original 32/8: enough depth to lift the
            // windows off the desktop without a wide grey cloud around them.
            p.ShadowOpacity = 0.50; p.ShadowBlur = 16; p.ShadowDepth = 4;
            return p;
        }

        private static Palette BuildLight()
        {
            Palette p = new Palette();
            p.Name = "light"; p.IsDark = false;
            p.CardBg = Grad(0xFFFFFFFF, 0xFFF7F7F7);
            p.CardBorder = B(0xFFE2E2E2);
            p.TextPrimary = B(0xFF171717);
            p.TextSecondary = B(0xFF606060);
            p.TextMuted = B(0xFF8A8A8A);
            p.Accent = B(0xFF3557F5);
            p.AccentStrong = B(0xFF3B5BF6);
            p.AccentHover = B(0xFF4B6AFF);
            p.AccentPressed = B(0xFF2E4CE0);
            p.OnAccent = B(0xFFFFFFFF);
            p.AccentSoft = B(0x163B5BF6);
            p.ChipText = B(0xFF2F4FE5);
            p.AccentGradStart = B(0xFF5470FF);
            p.AccentGradEnd = B(0xFF3653F0);
            p.SurfaceBg = B(0xFFF3F3F3);
            p.SurfaceBorder = B(0xFFE6E6E6);
            p.SourceText = B(0xFF4C4C4C);
            p.SourceLabel = B(0xFF888888);
            p.Skeleton = B(0xFFEBEBEB);
            p.SkeletonHi = B(0xFFF7F7F7);
            p.ButtonBg = B(0xFFF1F1F1);
            p.ButtonHover = B(0xFFE8E8E8);
            p.ButtonPressed = B(0xFFDEDEDE);
            p.ButtonBorder = B(0xFFE2E2E2);
            p.ButtonText = B(0xFF202020);
            p.ToolbarBg = B(0xFFFFFFFF);
            p.ToolbarBorder = B(0xFFDCDCDC);
            p.ToolbarText = B(0xFF1C1C1C);
            p.ToolbarHover = B(0xFFF1F1F1);
            p.ToolbarAccent = B(0xFF3557F5);
            p.ToolbarDivider = B(0xFFE6E6E6);
            p.SuccessText = B(0xFF047857);
            p.SuccessBg = B(0xFF0F9D70);
            p.SuccessHover = B(0xFF12AD7D);
            p.DangerText = B(0xFFC0392B);
            p.DangerBg = B(0xFFD14343);
            p.DangerHover = B(0xFFDF5252);
            p.DangerSoft = B(0xFFFFF2F1);
            p.DangerBorder = B(0xFFFFD7D2);
            p.ChipErrorBg = B(0xFFFFF0EF);
            p.ChipErrorText = B(0xFFC43D32);
            p.ChipNeutralBg = B(0xFFF0F0F0);
            p.ChipNeutralText = B(0xFF606060);
            p.CloseHover = B(0xFFEFEFEF);
            p.ScrollThumb = B(0xFFC8C8C8);
            p.ScrollThumbHover = B(0xFFADADAD);
            p.SelectionBrush = B(0x5C3B5BF6);
            p.MenuBg = B(0xFFFFFFFF);
            p.MenuBorder = B(0xFFE2E2E2);
            p.MenuHover = B(0xFFF2F2F2);
            p.MenuText = B(0xFF1C1C1C);
            p.MenuMuted = B(0xFF8A8A8A);
            p.MenuAccent = B(0xFF3557F5);
            p.MenuSeparator = B(0xFFECECEC);
            p.ShadowOpacity = 0.18; p.ShadowBlur = 14; p.ShadowDepth = 3;
            return p;
        }
    }
}
