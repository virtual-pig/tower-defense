using Godot;
using TowerDefense.Sim.Core;

namespace TowerDefense.Game;

/// <summary>
/// Application entry scene.  Four deliberate choices: attack campaign, defense
/// campaign, codex and quit.  The left side previews the complete 1-10 town
/// defense with the real renderer so the home screen is also an honest look at
/// the game's pixel art.
/// </summary>
public partial class Home : Control
{
    private const float WindowWidth = 1400f;
    private const float WindowHeight = 944f;

    private PixelArt _art = null!;
    private Font _uiFont = null!;

    public override void _Ready()
    {
        _art = new PixelArt();
        _art.EnsureFont();
        var systemFont = new SystemFont
        {
            FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans SC", "Arial" },
        };
        _uiFont = _art.PixelFont ?? systemFont;
        Theme = new Theme { DefaultFont = _uiFont, DefaultFontSize = 12 };

        try
        {
            var dataDir = ProjectSettings.GlobalizePath("res://data");
            var config = BalanceConfig.Load(Path.Combine(dataDir, "balance.v0.2.json"));
            var stages = StageCatalog.LoadDirectory(Path.Combine(dataDir, "stages"), config);
            BuildUi(config, stages);
        }
        catch (Exception exception)
        {
            GD.PushError(exception.ToString());
            ShowFatalError(exception.Message);
        }
    }

    private void ShowFatalError(string message)
    {
        var background = new ColorRect { Color = Palette.Background, Size = new Vector2(WindowWidth, WindowHeight) };
        AddChild(background);
        var label = UiKit.MakeLabel("无法加载游戏数据：\n" + message, 18, Colors.White, true);
        label.Position = new Vector2(60, 60);
        label.Size = new Vector2(1200, 300);
        AddChild(label);
    }

    private void BuildUi(BalanceConfig config, IReadOnlyList<StageDef> stages)
    {
        var background = new BackdropView
        {
            Position = Vector2.Zero,
            Size = new Vector2(WindowWidth, WindowHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Art = _art,
        };
        AddChild(background);

        // Shared header stripe.
        var headerStripe = new ColorRect
        {
            Color = new Color(0.04f, 0.11f, 0.08f, 0.88f),
            Position = Vector2.Zero,
            Size = new Vector2(WindowWidth, 92),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(headerStripe);
        AddChild(new ColorRect
        {
            Color = Palette.Gold,
            Position = new Vector2(58, 91),
            Size = new Vector2(64, 3),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var brand = UiKit.MakeIcon(_art.Crystal, 42f);
        brand.Position = new Vector2(14, 20);
        brand.Size = new Vector2(42, 42);
        AddChild(brand);
        var kicker = UiKit.MakeLabel("TOWER DEFENSE  /  BASE DEFENSE & SIEGE", 10, Palette.Gold);
        kicker.Position = new Vector2(58, 6);
        AddChild(kicker);
        var title = UiKit.MakeLabel("城防纪元", 29, Palette.Hex("F5EFE2"));
        title.Position = new Vector2(58, 20);
        AddChild(title);
        var headerSubtitle = UiKit.MakeLabel("守城 · 攻城 · 兵种图鉴", 13, Palette.Hex("B9CBB0"));
        headerSubtitle.Position = new Vector2(222, 49);
        AddChild(headerSubtitle);
        var version = UiKit.MakeLabel("基础攻防版  ·  v0.6", 12, Palette.Hex("B9CBB0"));
        version.Position = new Vector2(1214, 40);
        AddChild(version);

        // Left: real renderer preview of the ten-stage campaign's full-roster defense.
        var previewStage = stages.FirstOrDefault(stage => stage.Id == "1-10") ?? stages[^1];
        var heroFrame = new Panel
        {
            Position = new Vector2(48, 114),
            Size = new Vector2(632, 636),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        heroFrame.AddThemeStyleboxOverride("panel", UiKit.Flat(Palette.Hex("122019"), Palette.Gold, 0, 2, 8, 8));
        AddChild(heroFrame);
        var preview = new ArenaView
        {
            Position = new Vector2(64, 130),
            Size = new Vector2(ArenaView.BoardPixels, ArenaView.BoardPixels),
            Scale = new Vector2(0.80f, 0.80f),
            Config = config,
            Map = new GameMap(config),
            EntryPointName = previewStage.EntryPoint,
            EntryPointNames = previewStage.ActiveEntryPoints(),
            DeploymentBudget = previewStage.DeploymentBudget,
            Phase = "prep",
            SelectedBlueprintId = null,
            UiFont = _uiFont,
            PixelArt = _art,
            PrepPlacements = previewStage.RecommendedDefense,
        };
        AddChild(preview);
        preview.MouseFilter = Control.MouseFilterEnum.Ignore;

        var caption = UiKit.MakeLabel("全城守备  ·  九种守城蓝图同场", 18, Palette.GoldLight);
        caption.Position = new Vector2(64, 762);
        AddChild(caption);
        var captionBody = UiKit.MakeLabel(
            "木、石、铁三档城墙、矛兵与弓弩台，抵挡从两门压来的八种攻方单位。\n" +
            "守城方 10 关 · 攻方 3 关 · 18 张带图标的兵种与防线卡",
            12, Palette.Hex("C7D4B8"), true);
        captionBody.Position = new Vector2(64, 794);
        captionBody.Size = new Vector2(630, 60);
        AddChild(captionBody);

        var footer = UiKit.MakeLabel(
            "全部运行时像素素材为 CC0 或项目原创  ·  规则与数值来自版本化配置  ·  基础攻防版",
            11, Palette.Hex("8FA69A"));
        footer.Position = new Vector2(64, 892);
        AddChild(footer);

        // Right: main menu.
        var menu = new PanelContainer
        {
            Position = new Vector2(736, 130),
            Size = new Vector2(604, 708),
        };
        UiKit.ApplyPanel(menu, Palette.Panel, Palette.Gold, 0, 3);
        AddChild(menu);
        var margin = new MarginContainer();
        SetMargins(margin, 30, 24, 30, 22);
        menu.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        margin.AddChild(column);

        column.AddChild(UiKit.MakeLabel("SELECT MODE  /  选择征途", 11, Palette.Gold));
        var menuTitle = UiKit.MakeLabel("今天，守城还是攻城？", 24, Palette.Navy);
        column.AddChild(menuTitle);
        var menuSubtitle = UiKit.MakeLabel(
            "先在进攻关卡率领攻城军，再去防守关卡用全部守城兵种迎敌；兵种介绍里能查到每一项数值。",
            12, Palette.Muted, true);
        column.AddChild(menuSubtitle);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });

        AddMenuEntry(column, "进攻关卡", "编成攻城军，从单一方向进攻有城墙、守军和基地的城镇。",
            _art.IconFor("ram"), primary: true, () => GoTo("res://Attack.tscn"));
        AddMenuEntry(column, "防守关卡", "十关守城战役，挑战逐关解锁与评价；1-10 含全部守城兵种。",
            _art.IconFor("wall_iron"), primary: false, () => GoTo("res://Main.tscn"));
        AddMenuEntry(column, "兵种介绍", "所有攻守兵种、城墙与基地的图标、血量、伤害和攻击频率。",
            _art.IconFor("spear_iron"), primary: false, () => GoTo("res://Codex.tscn"));
        AddMenuEntry(column, "退出游戏", "关闭游戏窗口。",
            null, primary: false, () => GetTree().Quit());

        column.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        var tipPanel = new PanelContainer();
        UiKit.ApplyPanel(tipPanel, Palette.TealLight, Palette.Line, 0, 1);
        column.AddChild(tipPanel);
        var tipMargin = new MarginContainer();
        SetMargins(tipMargin, 14, 10, 14, 10);
        tipPanel.AddChild(tipMargin);
        var tip = UiKit.MakeLabel(
            "首次游玩建议：先打开「兵种介绍」了解图标与机制，再从 A-1「边关试攻」开始进攻；守城方从 1-1「初战·右门」开始。",
            12, Palette.Ink, true);
        tipMargin.AddChild(tip);
    }

    private void AddMenuEntry(
        VBoxContainer column,
        string title,
        string description,
        Texture2D? icon,
        bool primary,
        Action onPressed)
    {
        var button = new Button
        {
            Text = title,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        UiKit.ApplyButtonTheme(button, primary, fontSize: 18, minHeight: 58, marginH: 16);
        if (icon is not null)
        {
            button.Icon = icon;
            button.ExpandIcon = false;
            button.AddThemeConstantOverride("icon_max_width", 40);
            button.AddThemeConstantOverride("h_separation", 14);
        }
        button.Pressed += onPressed;
        column.AddChild(button);
        var caption = UiKit.MakeLabel("  " + description, 12, Palette.Muted, true);
        column.AddChild(caption);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2) });
    }

    private void GoTo(string scenePath)
    {
        var error = GetTree().ChangeSceneToFile(scenePath);
        if (error != Error.Ok)
            GD.PushError($"Could not switch to {scenePath}: {error}");
    }

    private static void SetMargins(MarginContainer container, int left, int top, int right, int bottom)
    {
        container.AddThemeConstantOverride("margin_left", left);
        container.AddThemeConstantOverride("margin_top", top);
        container.AddThemeConstantOverride("margin_right", right);
        container.AddThemeConstantOverride("margin_bottom", bottom);
    }
}
