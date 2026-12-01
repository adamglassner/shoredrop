using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace PortHawk.Desktop.Services;

/// <summary>
/// PortHawk's colours: the same teal palette as the Windows app, light and dark, plus the dark Hawkline sidebar.
/// Everything in the window uses these through DynamicResource, so switching theme is instant.
/// </summary>
public static class Theme
{
    public static bool IsDark { get; private set; }

    private static Color C(string hex) => Color.Parse(hex);

    public static bool SystemUsesDark() =>
        Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == Avalonia.Platform.PlatformThemeVariant.Dark;

    public static void Apply(AppSettings s)
    {
        var app = Application.Current!;
        IsDark = s.Theme switch { "dark" => true, "light" => false, _ => SystemUsesDark() };
        app.RequestedThemeVariant = IsDark ? ThemeVariant.Dark : ThemeVariant.Light;

        var r = app.Resources;
        void B(string key, string hex) { var c = C(hex); r[key] = new SolidColorBrush(c); r[key + "Color"] = c; }

        if (!IsDark)
        {
            B("WindowBg", "#F1F3F4"); B("Surface", "#FFFFFF"); B("Surface2", "#F6F7F8"); B("Border", "#DDE2E5"); B("BorderStrong", "#C3CBD0");
            B("Hover", "#EEF3F4"); B("Selection", "#D3EDEE"); B("SelText", "#0E2A2C");
            B("Text", "#1D2327"); B("TextSecondary", "#56616A"); B("TextTertiary", "#626C75"); B("TextDisabled", "#A0A8AE"); B("TitleText", "#2D3236");
            B("Accent", "#02787C"); B("AccentHover", "#026468"); B("AccentText", "#FFFFFF"); B("AccentSoft", "#DFF2F2"); B("AccentInk", "#02777B");
            B("Success", "#13703F"); B("SuccessSoft", "#DDF3E6"); B("Warning", "#995100"); B("WarningSoft", "#FDEBD3");
            B("Danger", "#C0343B"); B("DangerSoft", "#FBE3E4"); B("Info", "#3E5F8A");
            B("Folder", "#F2BE4A"); B("FileLine", "#8C969E"); B("Track", "#E1E6E9");
            B("ControlHoverBg", "#0F000000"); B("ControlPressedBg", "#1A000000"); B("InputBg", "#FFFFFF"); B("InputBorder", "#C3CBD0");
            B("ButtonBg", "#FFFFFF"); B("ButtonHoverBg", "#F3F6F7"); B("MenuBg", "#FCFCFC"); B("DialogBg", "#F7F9F9"); B("CardBg", "#FFFFFF");
            B("HawkSidebar", "#10262B"); B("HawkSidebarHover", "#18343A"); B("HawkSidebarSelected", "#1F424A"); B("HawkSidebarCard", "#18343A");
            B("HawkSidebarText", "#FFFFFF"); B("HawkSidebarMuted", "#AFC8CD"); B("HawkHighlight", "#4FD6CB");
        }
        else
        {
            B("WindowBg", "#141619"); B("Surface", "#1C1F23"); B("Surface2", "#23272C"); B("Border", "#30353B"); B("BorderStrong", "#434A52");
            B("Hover", "#2A2F35"); B("Selection", "#164446"); B("SelText", "#F1FBFB");
            B("Text", "#ECEFF1"); B("TextSecondary", "#AEB7BF"); B("TextTertiary", "#949EA7"); B("TextDisabled", "#6B747C"); B("TitleText", "#F5F7F8");
            B("Accent", "#22C3BC"); B("AccentHover", "#45D3CD"); B("AccentText", "#062A2A"); B("AccentSoft", "#15393A"); B("AccentInk", "#3CCFC8");
            B("Success", "#4CCB86"); B("SuccessSoft", "#173527"); B("Warning", "#F2A649"); B("WarningSoft", "#3D2A12");
            B("Danger", "#F27A7A"); B("DangerSoft", "#3E1E20"); B("Info", "#8DB4E8");
            B("Folder", "#E9B949"); B("FileLine", "#9AA4AD"); B("Track", "#343A41");
            B("ControlHoverBg", "#18FFFFFF"); B("ControlPressedBg", "#26FFFFFF"); B("InputBg", "#121417"); B("InputBorder", "#434A52");
            B("ButtonBg", "#262A30"); B("ButtonHoverBg", "#2E333A"); B("MenuBg", "#23272C"); B("DialogBg", "#1A1D21"); B("CardBg", "#1C1F23");
            B("HawkSidebar", "#0A1619"); B("HawkSidebarHover", "#132429"); B("HawkSidebarSelected", "#1A3238"); B("HawkSidebarCard", "#132429");
            B("HawkSidebarText", "#FFFFFF"); B("HawkSidebarMuted", "#A4BEC3"); B("HawkHighlight", "#4FD6CB");
        }

        // Tint the built-in controls (check boxes, combo boxes, focus) with the same teal.
        var acc = C(IsDark ? "#22C3BC" : "#02787C");
        foreach (var style in app.Styles.OfType<FluentTheme>())
        {
            style.Palettes[ThemeVariant.Light] = new ColorPaletteResources { Accent = C("#02787C") };
            style.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = C("#22C3BC") };
        }
        r["SystemAccentColor"] = acc;
    }
}
