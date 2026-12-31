using Godot;
using TowerDefense.Sim.Core;

namespace TowerDefense.Game;

/// <summary>
/// Searchable-at-a-glance codex for every defendable piece and every attacker.
/// Cards are generated from BalanceConfig rather than hand-typed tables, and
/// each one carries the same runtime icon used by the battlefield.
/// </summary>
public partial class Codex : Control
{
    private const float WindowWidth = 1400f;
    private const float WindowHeight = 944f;

    private static readonly string[] DefenderOrder =
    {
        "wall_wood", "wall_stone", "wall_iron",
        "spear_wood", "spear_stone", "spear_iron",
        "bow_wood", "bow_stone", "bow_iron",
    };

    private static readonly string[] AttackerOrder =
    {
        "raider", "shield", "torch", "engineer",
        "catapult", "ram", "standard_bearer", "boss_vanguard",
    };

    private BalanceConfig _config = null!;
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
            _config = BalanceConfig.Load(Path.Combine(dataDir, "balance.v0.2.json"));
            BuildUi();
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
        var label = UiKit.MakeLabel("无法加载图鉴数据：\n" + message, 18, Colors.White, true);
        label.Position = new Vector2(60, 60);
        label.Size = new Vector2(1200, 300);
        AddChild(label);
    }

    private void BuildUi()
    {
        var background = new BackdropView
        {
            Position = Vector2.Zero,
            Size = new Vector2(WindowWidth, WindowHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Art = _art,
        };
        AddChild(background);

        var headerStripe = new ColorRect
        {
            Color = new Color(0.04f, 0.11f, 0.08f, 0.86f),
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
        var kicker = UiKit.MakeLabel("TOWER DEFENSE  /  UNIT CODEX", 10, Palette.Gold);
        kicker.Position = new Vector2(58, 6);
        AddChild(kicker);
        var title = UiKit.MakeLabel("城防纪元", 29, Palette.Hex("F5EFE2"));
        title.Position = new Vector2(58, 20);
        AddChild(title);
        var headerSubtitle = UiKit.MakeLabel("兵种图鉴 · 全部攻守兵种、城墙与基地 · 每张卡片附图标与完整数据", 13, Palette.Hex("B9CBB0"));
        headerSubtitle.Position = new Vector2(222, 49);
        AddChild(headerSubtitle);

        var homeButton = new Button
        {
            Text = "返回首页",
            Position = new Vector2(1248, 22),
            Size = new Vector2(130, 38),
        };
        UiKit.ApplyButtonTheme(homeButton, primary: false, fontSize: 13, minHeight: 38);
        homeButton.Pressed += () => GetTree().ChangeSceneToFile("res://Home.tscn");
        AddChild(homeButton);

        var scroll = new ScrollContainer
        {
            Position = new Vector2(24, 104),
            Size = new Vector2(1352, 816),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        AddChild(scroll);

        var page = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1310, 0),
        };
        page.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(page);

        // Intro summary card.
        var summary = new PanelContainer();
        UiKit.ApplyPanel(summary, Palette.Panel, Palette.Gold, 0, 2);
        page.AddChild(summary);
        var summaryMargin = new MarginContainer();
        SetMargins(summaryMargin, 20, 12, 20, 12);
        summary.AddChild(summaryMargin);
        var summaryColumn = new VBoxContainer();
        summaryColumn.AddThemeConstantOverride("separation", 4);
        summaryMargin.AddChild(summaryColumn);
        summaryColumn.AddChild(UiKit.MakeLabel(
            "18 张图鉴卡：守城方 9 张蓝图 + 1 座基地，攻方 8 种攻城单位。",
            18, Palette.Navy));
        summaryColumn.AddChild(UiKit.MakeLabel(
            "攻击频率 = 每秒攻击次数 = 配置节拍率 20 Hz ÷ 攻击间隔 tick 数；攻击间隔以秒显示。城墙与基地不主动攻击，以 — 表示。",
            12, Palette.Muted, true));

        // Defenders.
        page.AddChild(MakeSectionHeading("守城方  /  9 张蓝图 + 基地", Palette.Teal, "护甲减伤公式见下方说明"));
        var defenderGrid = MakeGrid();
        page.AddChild(defenderGrid);
        foreach (var id in DefenderOrder)
        {
            if (!_config.Builds.TryGetValue(id, out var def))
                continue;
            defenderGrid.AddChild(MakeCard(
                _art.IconFor(id),
                def.Name,
                $"{UnitInfoText.TierName(def.Tier)}系 · {KindName(def.Kind)}",
                $"{def.DeploymentCost} 部署点",
                DefenderStats(def),
                UnitInfoText.DefenderMechanic(_config, def),
                Palette.Teal));
        }
        var core = _config.Core;
        defenderGrid.AddChild(MakeCard(
            _art.Crystal,
            core.Name,
            "城镇核心 · 基地",
            "不可建造",
            new[]
            {
                $"耐久 {core.MaxHp}   护甲 {core.Armor}   火焰受伤 {UnitInfoText.Multiplier(core.FireMultiplierBp)}",
                "攻击伤害 —   攻击间隔 —   攻击频率 —   射程 —",
            },
            "中心基地占 5×5 格，不能在上方建造。守城方的基地被摧毁即失败；进攻方的目标是把它打到 0 耐久。",
            Palette.Gold));

        page.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2) });

        // Attackers.
        page.AddChild(MakeSectionHeading("攻方  /  8 种攻城单位", Palette.Coral, "攻城点用于进攻关卡的编队预算"));
        var attackerGrid = MakeGrid();
        page.AddChild(attackerGrid);
        foreach (var id in AttackerOrder)
        {
            if (!_config.EnemiesById.TryGetValue(id, out var def))
                continue;
            attackerGrid.AddChild(MakeCard(
                _art.IconFor(id),
                def.Name,
                def.Role,
                $"{def.ThreatCost} 攻城点",
                AttackerStats(def),
                UnitInfoText.AttackerMechanic(_config, def),
                Palette.Coral));
        }

        var notePanel = new PanelContainer();
        UiKit.ApplyPanel(notePanel, Palette.TealLight, Palette.Line, 0, 1);
        page.AddChild(notePanel);
        var noteMargin = new MarginContainer();
        SetMargins(noteMargin, 16, 10, 16, 10);
        notePanel.AddChild(noteMargin);
        noteMargin.AddChild(UiKit.MakeLabel(
            "结算说明：物理每击最终伤害 = floor(每击基础伤害 × (1 − 护甲减伤))；有效护甲 = 护甲 × (1 − 破甲)，减伤率上限 75%。" +
            "火焰伤害按火焰倍率结算，不经过护甲。所有数值均直接读取 config/balance.v0.2.json。",
            12, Palette.Ink, true));

        // Keep a little breathing room at the bottom of the scroll page.
        page.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });
    }

    private static GridContainer MakeGrid() => new()
    {
        Columns = 2,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
    };

    private static Control MakeSectionHeading(string text, Color color, string hint)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(UiKit.MakeLabel(text, 18, color));
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        row.AddChild(UiKit.MakeLabel(hint, 12, Palette.Hex("B9CBB0")));
        return row;
    }

    private static string KindName(BuildKind kind) => kind switch
    {
        BuildKind.Wall => "城墙",
        BuildKind.Spear => "矛兵",
        _ => "弓弩台",
    };

    private string[] DefenderStats(BuildDef def)
    {
        var attack = def.CanAttack
            ? $"每击伤害 {def.DamagePerHit}   攻击间隔 {UnitInfoText.Seconds(_config, def.AttackIntervalTicks)} 秒   " +
              $"攻击频率 {UnitInfoText.Frequency(_config, def.AttackIntervalTicks)}   射程 {UnitInfoText.Cells(def.RangeMilliCells)} 格"
            : "攻击伤害 —   攻击间隔 —   攻击频率 —   射程 —";
        if (def.Kind == BuildKind.Wall)
        {
            return new[]
            {
                $"耐久 {def.MaxHp}   护甲 {def.Armor}   部署费 {def.DeploymentCost}   火焰受伤 {UnitInfoText.Multiplier(def.FireMultiplierBp)}",
                attack,
            };
        }
        return new[]
        {
            $"耐久 {def.MaxHp}   护甲 {def.Armor}   部署费 {def.DeploymentCost}   破甲 {UnitInfoText.Percent(def.ArmorPenBp)}",
            attack,
        };
    }

    private string[] AttackerStats(EnemyDef def)
    {
        return new[]
        {
            $"耐久 {def.MaxHp}   护甲 {def.Armor}   移速 {UnitInfoText.Cells(def.MoveSpeedMilliCellsPerSec)} 格/秒   攻城点 {def.ThreatCost}",
            $"每击伤害 {def.DamagePerHit}   攻击间隔 {UnitInfoText.Seconds(_config, def.AttackIntervalTicks)} 秒   " +
            $"攻击频率 {UnitInfoText.Frequency(_config, def.AttackIntervalTicks)}   射程 {UnitInfoText.Cells(def.RangeMilliCells)} 格",
            $"伤害类型 {UnitInfoText.DamageType(def.DamageType)}   破甲 {UnitInfoText.Percent(def.ArmorPenBp)}   " +
            $"对结构 {UnitInfoText.Multiplier(def.StructureDamageMultiplierBp)}   {UnitInfoText.PrimaryTargets(def)}",
        };
    }

    private PanelContainer MakeCard(
        Texture2D? icon,
        string name,
        string badge,
        string cost,
        string[] stats,
        string mechanic,
        Color accent)
    {
        var card = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(644, 0),
        };
        UiKit.ApplyPanel(card, Palette.PanelWhite, Palette.Line, 0, 1);
        var margin = new MarginContainer();
        SetMargins(margin, 12, 10, 12, 11);
        card.AddChild(margin);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        margin.AddChild(row);

        var iconFrame = new PanelContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
        };
        UiKit.ApplyPanel(iconFrame, Palette.Panel, accent, 0, 2, 6, 6);
        row.AddChild(iconFrame);
        if (icon is not null)
            iconFrame.AddChild(UiKit.MakeIcon(icon, 58f));
        else
            iconFrame.AddChild(UiKit.MakeLabel("?", 24, accent));

        var column = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        column.AddThemeConstantOverride("separation", 3);
        row.AddChild(column);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        column.AddChild(header);
        header.AddChild(UiKit.MakeLabel(name, 18, Palette.Navy));
        header.AddChild(UiKit.MakeLabel(badge, 12, accent));
        header.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        header.AddChild(UiKit.MakeLabel(cost, 12, Palette.Muted));

        foreach (var line in stats)
            column.AddChild(UiKit.MakeLabel(line, 12, Palette.Ink, true));
        column.AddChild(UiKit.MakeLabel(mechanic, 12, Palette.Muted, true));
        return card;
    }

    private static void SetMargins(MarginContainer container, int left, int top, int right, int bottom)
    {
        container.AddThemeConstantOverride("margin_left", left);
        container.AddThemeConstantOverride("margin_top", top);
        container.AddThemeConstantOverride("margin_right", right);
        container.AddThemeConstantOverride("margin_bottom", bottom);
    }
}
