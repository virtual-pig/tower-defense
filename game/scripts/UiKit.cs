using Godot;

namespace TowerDefense.Game;

public static class Palette
{
    // Pixel-art palette: deep pine surroundings, parchment panels and warm brass.
    public static readonly Color Background = Hex("0D2018");
    public static readonly Color BackgroundSoft = Hex("173528");
    public static readonly Color Panel = Hex("E8D7AF");
    public static readonly Color PanelWhite = Hex("F5E8C5");
    public static readonly Color Ink = Hex("2D2922");
    public static readonly Color Muted = Hex("75684E");
    public static readonly Color Navy = Hex("172B36");
    public static readonly Color Teal = Hex("3C7D55");
    public static readonly Color TealLight = Hex("D9E3C5");
    public static readonly Color Gold = Hex("D5A348");
    public static readonly Color GoldLight = Hex("F5E3A7");
    public static readonly Color Coral = Hex("B74736");
    public static readonly Color CoralLight = Hex("F0CFC1");
    public static readonly Color Line = Hex("6E5635");
    public static readonly Color Wood = Hex("A56D3F");
    public static readonly Color Stone = Hex("7D859E");
    public static readonly Color Iron = Hex("3E556C");
    public static readonly Color Enemy = Hex("B95547");
    public static readonly Color EnemyDark = Hex("6D2D27");
    public static readonly Color BoardLight = Hex("9FB139");
    public static readonly Color BoardDark = Hex("8E9E32");
    public static readonly Color BorderCell = Hex("7A8D2B");
    public static readonly Color BaseCell = Hex("394C78");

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
            // Hard squares and two-pixel borders are the base of the pixel UI.
            BorderWidthLeft = border.HasValue ? Mathf.Max(2, borderWidth) : 0,
            BorderWidthTop = border.HasValue ? Mathf.Max(2, borderWidth) : 0,
            BorderWidthRight = border.HasValue ? Mathf.Max(2, borderWidth) : 0,
            BorderWidthBottom = border.HasValue ? Mathf.Max(3, borderWidth) : 0,
            CornerRadiusTopLeft = 0,
            CornerRadiusTopRight = 0,
            CornerRadiusBottomLeft = 0,
            CornerRadiusBottomRight = 0,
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
        label.AddThemeFontSizeOverride("font_size", PixelFontSize(fontSize));
        return label;
    }

    public static void ApplyButtonTheme(Button button, bool primary, int fontSize = 14, float minHeight = 42, float marginH = 10)
    {
        button.CustomMinimumSize = new Vector2(0, minHeight);
        button.AddThemeFontSizeOverride("font_size", PixelFontSize(fontSize));

        var normalBg = primary ? Palette.Gold : Palette.PanelWhite;
        var normalBorder = primary ? Palette.Gold : Palette.Line;
        var hoverBg = primary ? Hex("D8A54F") : Hex("F2ECDF");
        var hoverBorder = primary ? Hex("E0B261") : Palette.Gold;
        var pressedBg = primary ? Hex("A97B32") : Palette.Teal;
        var pressedBorder = primary ? Hex("A97B32") : Palette.Teal;
        var hoverPressedBg = primary ? Hex("B78A3E") : Hex("2D7F86");
        var hoverPressedBorder = primary ? Hex("B78A3E") : Hex("2D7F86");

        button.AddThemeStyleboxOverride("normal", Flat(normalBg, normalBorder, 9, 1, marginH, 5));
        button.AddThemeStyleboxOverride("hover", Flat(hoverBg, hoverBorder, 9, 1, marginH, 5));
        button.AddThemeStyleboxOverride("pressed", Flat(pressedBg, pressedBorder, 9, 2, marginH, 5));
        button.AddThemeStyleboxOverride("hover_pressed", Flat(hoverPressedBg, hoverPressedBorder, 9, 2, marginH, 5));
        button.AddThemeStyleboxOverride("disabled", Flat(Hex("E8E2D7"), Hex("DCD4C7"), 9, 1, marginH, 5));
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        var normalText = primary ? Palette.Navy : Palette.Ink;
        button.AddThemeColorOverride("font_color", normalText);
        button.AddThemeColorOverride("font_hover_color", normalText);
        button.AddThemeColorOverride("font_focus_color", normalText);
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_disabled_color", Hex("9E978B"));
    }

    /// <summary>
    /// The bundled CJK pixel font is designed on a 12 px grid.  Snapping text to
    /// 12, 18, 24 or 36 keeps headings readable without turning small HUD copy
    /// into a wall of oversized glyphs.
    /// </summary>
    public static int PixelFontSize(int requested) =>
        requested >= 26 ? 36 : requested >= 19 ? 24 : requested >= 14 ? 18 : 12;

    public static TextureRect MakeIcon(Texture2D? texture, float size)
    {
        var icon = new TextureRect
        {
            Texture = texture,
            CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        return icon;
    }

    public static void AddSectionHeading(VBoxContainer parent, string text)
    {
        var label = MakeLabel(text, 11, Palette.Gold);
        parent.AddChild(label);
    }
}
