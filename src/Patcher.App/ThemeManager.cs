using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace GitHubDesktopZhCn
{
    internal static class ThemeManager
    {
        public static bool IsDark { get; private set; }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_20 = 20;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_19 = 19;

        public static bool DetectSystemDarkTheme()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("AppsUseLightTheme");
                        if (v is int iv) return iv == 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void Apply(bool dark, Window window = null)
        {
            IsDark = dark;
            var res = Application.Current?.Resources;
            if (res == null) return;

            if (dark)
            {
                Set(res, "BgCanvas", "#0D1117");
                Set(res, "BgCard", "#161B22");
                Set(res, "BgSubtle", "#1C2128");
                Set(res, "BgInput", "#0D1117");
                Set(res, "BgLog", "#090C10");
                Set(res, "FgLog", "#E6EDF3");
                Set(res, "BorderDefault", "#30363D");
                Set(res, "BorderMuted", "#21262D");
                Set(res, "FgPrimary", "#E6EDF3");
                Set(res, "FgSecondary", "#9198A1");
                Set(res, "FgMuted", "#7D8590");

                Set(res, "AccentPrimary", "#238636");
                Set(res, "AccentPrimaryHover", "#2EA043");
                Set(res, "AccentPrimaryPressed", "#1F7A30");
                Set(res, "AccentPrimaryBorder", "#2EA043");

                Set(res, "BtnSecBg", "#21262D");
                Set(res, "BtnSecHover", "#30363D");
                Set(res, "BtnSecPressed", "#3B424B");

                Set(res, "BadgeGreenBg", "#132E1E");
                Set(res, "BadgeGreenFg", "#3FB950");
                Set(res, "BadgeBlueBg", "#12263F");
                Set(res, "BadgeBlueFg", "#58A6FF");
                Set(res, "BadgePurpleBg", "#271A3C");
                Set(res, "BadgePurpleFg", "#BC8CFF");
                Set(res, "BadgeAmberBg", "#342608");
                Set(res, "BadgeAmberFg", "#D29922");
                Set(res, "BadgeRedBg", "#3C1618");
                Set(res, "BadgeRedFg", "#F85149");
                Set(res, "BadgeNeutralBg", "#21262D");
                Set(res, "BadgeNeutralFg", "#9198A1");

                Set(res, "LinkFg", "#58A6FF");
            }
            else
            {
                Set(res, "BgCanvas", "#F6F8FA");
                Set(res, "BgCard", "#FFFFFF");
                Set(res, "BgSubtle", "#F0F3F6");
                Set(res, "BgInput", "#FFFFFF");
                Set(res, "BgLog", "#0D1117");
                Set(res, "FgLog", "#E6EDF3");
                Set(res, "BorderDefault", "#D0D7DE");
                Set(res, "BorderMuted", "#E1E6EB");
                Set(res, "FgPrimary", "#1F2328");
                Set(res, "FgSecondary", "#59636E");
                Set(res, "FgMuted", "#6E7781");

                Set(res, "AccentPrimary", "#1F883D");
                Set(res, "AccentPrimaryHover", "#1A7F37");
                Set(res, "AccentPrimaryPressed", "#176F2E");
                Set(res, "AccentPrimaryBorder", "#1B7F37");

                Set(res, "BtnSecBg", "#F6F8FA");
                Set(res, "BtnSecHover", "#EAEFF4");
                Set(res, "BtnSecPressed", "#E1E6EC");

                Set(res, "BadgeGreenBg", "#DAFBE1");
                Set(res, "BadgeGreenFg", "#116329");
                Set(res, "BadgeBlueBg", "#DDF4FF");
                Set(res, "BadgeBlueFg", "#0969DA");
                Set(res, "BadgePurpleBg", "#FBEFFF");
                Set(res, "BadgePurpleFg", "#8250DF");
                Set(res, "BadgeAmberBg", "#FFF8C5");
                Set(res, "BadgeAmberFg", "#9A6700");
                Set(res, "BadgeRedBg", "#FFEBE9");
                Set(res, "BadgeRedFg", "#CF222E");
                Set(res, "BadgeNeutralBg", "#EFF1F3");
                Set(res, "BadgeNeutralFg", "#57606A");

                Set(res, "LinkFg", "#0969DA");
            }

            if (window != null)
                ApplyWindowTitleBar(window, dark);
        }

        public static void ApplyWindowTitleBar(Window window, bool dark)
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                int val = dark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_20, ref val, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_19, ref val, sizeof(int));
            }
            catch { }
        }

        private static void Set(ResourceDictionary res, string key, string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            res[key] = brush;
        }
    }
}
