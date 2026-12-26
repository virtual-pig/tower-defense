using Godot;

namespace TowerDefense.Game;

public static class Palette
{
    public static readonly Color Background = Hex("0E2233");
    public static readonly Color BackgroundSoft = Hex("16384C");
    public static readonly Color Panel = Hex("F7F2E8");
    public static readonly Color PanelWhite = Hex("FFFDF8");
    public static readonly Color Ink = Hex("23313D");
    public static readonly Color Muted = Hex("62707C");
    public static readonly Color Navy = Hex("12263A");
    public static readonly Color Teal = Hex("1F6F78");
    public static readonly Color TealLight = Hex("D9ECEA");
    public static readonly Color Gold = Hex("C9953F");
    public static readonly Color GoldLight = Hex("F2E3C7");
    public static readonly Color Coral = Hex("B85745");
    public static readonly Color CoralLight = Hex("F5DED8");
    public static readonly Color Line = Hex("D8CFC0");
    public static readonly Color Wood = Hex("A9774D");
    public static readonly Color Stone = Hex("73838D");
    public static readonly Color Iron = Hex("34566C");
    public static readonly Color Enemy = Hex("B95547");
    public static readonly Color EnemyDark = Hex("6D2D27");
    public static readonly Color BoardLight = Hex("F4EFE5");
    public static readonly Color BoardDark = Hex("EEE7D9");
    public static readonly Color BorderCell = Hex("DAD2C4");
    public static readonly Color BaseCell = Hex("173A4D");

    public static Color Hex(string hex) => Color.FromHtml("#" + hex.TrimStart('#'));
}

public static class UiKit
{
    public static Color Hex(string hex) => Palette.Hex(hex);

    public static StyleBoxFlat Flat(
        Color background,
        Color? border = null,
        int radius = 12,
        int borderWidth = 1,
        float marginH = 0,
        float marginV = 0)
    {
        var style = new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border ?? Colors.Transparent,
            BorderWidthLeft = border.HasValue ? borderWidth : 0,
            BorderWidthTop = border.HasValue ? borderWidth : 0,
            BorderWidthRight = border.HasValue ? borderWidth : 0,
            BorderWidthBottom = border.HasValue ? borderWidth : 0,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = marginH,
            ContentMarginTop = marginV,
            ContentMarginRight = marginH,
            ContentMarginBottom = marginV,
        };
        return style;
    }

    public static void ApplyPanel(PanelContainer panel, Color background, Color? border = null, int radius = 16, int borderWidth = 1, float marginH = 0, float marginV = 0)
    {
        panel.AddThemeStyleboxOverride("panel", Flat(background, border, radius, borderWidth, marginH, marginV));
    }

    public static Label MakeLabel(string text, int fontSize, Color color, bool wrap = false)
    {
        var label = new Label
        {
            Text = text,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
        };
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    public static void ApplyButtonTheme(Button button, bool primary, int fontSize = 14, float minHeight = 42)
    {
        button.CustomMinimumSize = new Vector2(0, minHeight);
        button.AddThemeFontSizeOverride("font_size", fontSize);

        var normalBg = primary ? Palette.Gold : Palette.PanelWhite;
        var normalBorder = primary ? Palette.Gold : Palette.Line;
        var hoverBg = primary ? Hex("D8A54F") : Hex("F2ECDF");
        var hoverBorder = primary ? Hex("E0B261") : Palette.Gold;
        var pressedBg = primary ? Hex("A97B32") : Palette.Teal;
        var pressedBorder = primary ? Hex("A97B32") : Palette.Teal;
        var hoverPressedBg = primary ? Hex("B78A3E") : Hex("2D7F86");
        var hoverPressedBorder = primary ? Hex("B78A3E") : Hex("2D7F86");

        button.AddThemeStyleboxOverride("normal", Flat(normalBg, normalBorder, 9, 1, 10, 5));
        button.AddThemeStyleboxOverride("hover", Flat(hoverBg, hoverBorder, 9, 1, 10, 5));
        button.AddThemeStyleboxOverride("pressed", Flat(pressedBg, pressedBorder, 9, 2, 10, 5));
        button.AddThemeStyleboxOverride("hover_pressed", Flat(hoverPressedBg, hoverPressedBorder, 9, 2, 10, 5));
        button.AddThemeStyleboxOverride("disabled", Flat(Hex("E8E2D7"), Hex("DCD4C7"), 9, 1, 10, 5));
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        var normalText = primary ? Palette.Navy : Palette.Ink;
        button.AddThemeColorOverride("font_color", normalText);
        button.AddThemeColorOverride("font_hover_color", normalText);
        button.AddThemeColorOverride("font_focus_color", normalText);
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_disabled_color", Hex("9E978B"));
    }

    public static void AddSectionHeading(VBoxContainer parent, string text)
    {
        var label = MakeLabel(text, 11, Palette.Gold);
        parent.AddChild(label);
    }
}
