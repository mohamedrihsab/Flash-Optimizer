using System.Windows;
using System.Windows.Media;

namespace FluidOpt.App;

public static class ThemeManager
{
    public static bool IsDark { get; private set; } = true;

    public static void ApplyTheme(bool dark, Window? activeWindow = null)
    {
        IsDark = dark;
        var res = Application.Current.Resources;

        if (dark)
        {
            SetBrush(res, "BgCanvas", "#FF0B101B");
            SetBrush(res, "GlassPanelBg", "#FF111827");
            SetBrush(res, "GlassCardBg", "#FF161F30");
            SetBrush(res, "GlassCardHover", "#FF1C273B");
            SetBrush(res, "GlassInputBg", "#FF0D131F");
            SetBrush(res, "PopupBg", "#FF141D2E");
            SetBrush(res, "GlassBorderSubtle", "#FF243147");
            SetBrush(res, "GlassSpecularBorder", "#FF26344B");
            SetBrush(res, "TextPrimary", "#FFF3F6FC");
            SetBrush(res, "TextSecondary", "#FF9FB0C9");
            SetBrush(res, "AccentPrimary", "#FF0EA5E9");
            SetBrush(res, "AccentSecondary", "#FF38BDF8");
            SetBrush(res, "AccentHover", "#FF38BDF8");
            SetBrush(res, "AccentSoft", "#FF172B42");
            SetBrush(res, "NavSelectedBg", "#FF1A3452");
        }
        else
        {
            SetBrush(res, "BgCanvas", "#FFF3F6FA");
            SetBrush(res, "GlassPanelBg", "#FFFFFFFF");
            SetBrush(res, "GlassCardBg", "#FFF8FAFC");
            SetBrush(res, "GlassCardHover", "#FFF1F5F9");
            SetBrush(res, "GlassInputBg", "#FFFFFFFF");
            SetBrush(res, "PopupBg", "#FFFFFFFF");
            SetBrush(res, "GlassBorderSubtle", "#FFE2E8F0");
            SetBrush(res, "GlassSpecularBorder", "#FFD8E1EC");
            SetBrush(res, "TextPrimary", "#FF0F172A");
            SetBrush(res, "TextSecondary", "#FF475569");
            SetBrush(res, "AccentPrimary", "#FF0284C7");
            SetBrush(res, "AccentSecondary", "#FF0EA5E9");
            SetBrush(res, "AccentHover", "#FF0369A1");
            SetBrush(res, "AccentSoft", "#FFE0F2FE");
            SetBrush(res, "NavSelectedBg", "#FFD8EEFE");
        }

        if (activeWindow != null)
        {
            DwmHelper.ApplyFluentMica(activeWindow, dark);
        }
    }

    private static void SetBrush(ResourceDictionary res, string key, string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var b = new SolidColorBrush(color);
        b.Freeze();
        res[key] = b;
    }
}
