using Godot;
using TowerDefense.Sim.Core;

namespace TowerDefense.Game;

public partial class Main : Control
{
    private const float WindowWidth = 1400f;
    private const float WindowHeight = 944f;
    private const float BoardSize = ArenaView.BoardPixels;

    private BalanceConfig _config = null!;
    private StageDef _stage = null!;
    private IReadOnlyList<StageDef> _stages = Array.Empty<StageDef>();
    private GameMap _map = null!;
    private Font _uiFont = null!;
    private PixelArt _art = null!;

    private ArenaView _arena = null!;
    private readonly Dictionary<string, Button> _blueprintButtons = new();
    private readonly Dictionary<string, Button> _stageButtons = new();
    private readonly List<Placement> _placements = new();
    private string _selectedBlueprintId = "wall_wood";
    private string _phase = "prep";
    private int _speed = 1;
    private double _accumulator;
    private BattleSimulation? _sim;
    private BattleSnapshot? _snapshot;
    private CampaignProgress _progress = null!;
    private IReadOnlyList<string> _newlyUnlockedBlueprints = Array.Empty<string>();
    private bool _prepControlsEnabled = true;
    private string? _lastSaveError;

    private Label _budgetValue = null!;
    private Label _budgetRemaining = null!;
    private ProgressBar _budgetBar = null!;
    private Label _selectedInfo = null!;
    private Label _hintLabel = null!;
    private Label _footerNote = null!;
    private Label _battleBaseLabel = null!;
    private Label _battlePhaseLabel = null!;
    private Label _battleWaveLabel = null!;
    private Label _battleEnemiesLabel = null!;
    private Label _battleTimeLabel = null!;
    private Label _battleNextWaveLabel = null!;
    private ProgressBar _baseBar = null!;
    private Button _startButton = null!;
    private Button _speedButton = null!;
    private Button _recommendButton = null!;
    private Button _clearButton = null!;

    private Control _overlay = null!;
    private Label _resultTitle = null!;
    private Label _resultStars = null!;
    private Label _resultSubtitle = null!;
    private Label _resultStats = null!;
    private Button _resultPrimary = null!;
    private string? _pendingNextStageId;

    private Label _headerSubtitle = null!;
    private Label _stageTitle = null!;
    private Label _stageDescription = null!;

    private static readonly string[] BlueprintOrder =
    {
        "wall_wood", "wall_stone", "wall_iron",
        "spear_wood", "spear_stone", "spear_iron",
        "bow_wood", "bow_stone", "bow_iron",
    };

    private static string ProgressPath =>
        ProjectSettings.GlobalizePath("user://campaign_progress.json");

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
            _stages = StageCatalog.LoadDirectory(Path.Combine(dataDir, "stages"), _config);
            _progress = CampaignProgressStorage.LoadOrNew(ProgressPath);
            _stage = _stages.FirstOrDefault(stage =>
                stage.Id == _progress.CurrentStageId
                && _progress.IsStageUnlocked(stage.Id, _stages)) ?? _stages[0];
            _map = new GameMap(_config);
            BuildUi();
            ResetToPrep(loadRecommended: true);
        }
        catch (Exception exception)
        {
            GD.PushError(exception.ToString());
            ShowFatalError(exception.Message);
        }
    }

    public override void _Process(double delta)
    {
        if (_phase != "battle" || _sim is null || _config is null)
            return;

        var stepDuration = 1.0 / _config.TickRateHz;
        _accumulator += delta * _speed;
        var steps = 0;
        while (_accumulator >= stepDuration && steps < 24 && _sim.Outcome == BattleOutcome.Ongoing)
        {
            _sim.Step();
            _accumulator -= stepDuration;
            steps++;
        }

        _snapshot = _sim.GetSnapshot();
        _arena.Snapshot = _snapshot;
        _arena.QueueRedraw();
        UpdateBattleUi();

        if (_sim.Outcome != BattleOutcome.Ongoing)
            FinishBattle();
    }

    private void ShowFatalError(string message)
    {
        var background = new ColorRect { Color = Palette.Background, Size = new Vector2(WindowWidth, WindowHeight) };
        AddChild(background);
        var label = UiKit.MakeLabel("无法加载 1-1 原型数据：\n" + message, 18, Colors.White, true);
        label.Position = new Vector2(60, 60);
        label.Size = new Vector2(1200, 300);
        AddChild(label);
    }

    // ------------------------------------------------------------------
    // UI construction
    // ------------------------------------------------------------------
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
            Position = new Vector2(0, 0),
            Size = new Vector2(WindowWidth, 92),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(headerStripe);
        var stripeAccent = new ColorRect
        {
            Color = Palette.Gold,
            Position = new Vector2(58, 91),
            Size = new Vector2(64, 3),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(stripeAccent);

        var brand = UiKit.MakeIcon(_art.Crystal, 42f);
        brand.Position = new Vector2(14, 20);
        brand.Size = new Vector2(42, 42);
        AddChild(brand);

        var kicker = UiKit.MakeLabel("TOWER DEFENSE  /  CAMPAIGN SLICE", 10, Palette.Gold);
        kicker.Position = new Vector2(58, 6);
        AddChild(kicker);
        var title = UiKit.MakeLabel("城防纪元", 29, Palette.Hex("F5EFE2"));
        title.Position = new Vector2(58, 20);
        AddChild(title);
        _headerSubtitle = UiKit.MakeLabel(string.Empty, 13, Palette.Hex("B9CBB0"));
        _headerSubtitle.Position = new Vector2(222, 49);
        AddChild(_headerSubtitle);

        var homeButton = new Button
        {
            Text = "返回首页",
            Position = new Vector2(708, 22),
            Size = new Vector2(140, 38),
        };
        UiKit.ApplyButtonTheme(homeButton, primary: false, fontSize: 13, minHeight: 38);
        homeButton.Pressed += OnHomePressed;
        AddChild(homeButton);

        _arena = new ArenaView
        {
            Position = new Vector2(24, 104),
            Size = new Vector2(BoardSize, BoardSize),
            Config = _config,
            Map = _map,
            EntryPointName = _stage.EntryPoint,
            EntryPointNames = _stage.ActiveEntryPoints(),
            DeploymentBudget = _stage.DeploymentBudget,
            Phase = "prep",
            SelectedBlueprintId = _selectedBlueprintId,
            UiFont = _uiFont,
            PixelArt = _art,
            PrepPlacements = _placements,
        };
        _arena.CellClicked += OnCellClicked;
        _arena.HoverChanged += OnHoverChanged;
        AddChild(_arena);

        BuildSidebar();
        BuildResultOverlay();
    }

    private void BuildSidebar()
    {
        var sidebar = new PanelContainer
        {
            Position = new Vector2(864, 28),
            Size = new Vector2(512, 888),
        };
        UiKit.ApplyPanel(sidebar, Palette.Panel, Palette.Line, 0, 3);
        AddChild(sidebar);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 20);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_right", 20);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        sidebar.AddChild(margin);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 5);
        margin.AddChild(column);

        column.AddChild(BuildStageSelector());
        _stageTitle = UiKit.MakeLabel(string.Empty, 24, Palette.Navy);
        column.AddChild(_stageTitle);
        _stageDescription = UiKit.MakeLabel(string.Empty, 12, Palette.Muted, true);
        column.AddChild(_stageDescription);

        // Budget card
        var budgetCard = new PanelContainer();
        UiKit.ApplyPanel(budgetCard, Palette.PanelWhite, Palette.Line, 12, 1);
        column.AddChild(budgetCard);
        var budgetMargin = new MarginContainer();
        SetMargins(budgetMargin, 13, 9, 13, 9);
        budgetCard.AddChild(budgetMargin);
        var budgetColumn = new VBoxContainer();
        budgetColumn.AddThemeConstantOverride("separation", 5);
        budgetMargin.AddChild(budgetColumn);
        var budgetRow = new HBoxContainer();
        budgetRow.AddThemeConstantOverride("separation", 6);
        budgetColumn.AddChild(budgetRow);
        budgetRow.AddChild(UiKit.MakeIcon(_art.CoinIcon, 16f));
        budgetRow.AddChild(UiKit.MakeLabel("部署点", 12, Palette.Muted));
        budgetRow.AddChild(Spacer());
        _budgetValue = UiKit.MakeLabel("0 / 220", 15, Palette.Navy);
        budgetRow.AddChild(_budgetValue);
        _budgetBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = _stage.DeploymentBudget,
            Value = 0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 9),
        };
        _budgetBar.AddThemeStyleboxOverride("background", UiKit.Flat(Palette.Hex("CDBB92"), radius: 0, marginH: 0, marginV: 0));
        _budgetBar.AddThemeStyleboxOverride("fill", UiKit.Flat(Palette.Teal, radius: 0, marginH: 0, marginV: 0));
        budgetColumn.AddChild(_budgetBar);
        _budgetRemaining = UiKit.MakeLabel("剩余 12 部署点", 11, Palette.Muted);
        budgetColumn.AddChild(_budgetRemaining);

        // Blueprint palette
        UiKit.AddSectionHeading(column, "选择蓝图");
        var palette = new GridContainer { Columns = 3 };
        palette.AddThemeConstantOverride("h_separation", 8);
        palette.AddThemeConstantOverride("v_separation", 6);
        palette.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        column.AddChild(palette);
        foreach (var id in BlueprintOrder)
        {
            if (!_config.Builds.TryGetValue(id, out var def))
                continue;
            var button = new Button
            {
                Text = $"{def.Name}\n{def.DeploymentCost} 点",
                ToggleMode = true,
                ButtonGroup = new ButtonGroup { AllowUnpress = false },
                CustomMinimumSize = new Vector2(0, 44),
            };
            UiKit.ApplyButtonTheme(button, primary: false, fontSize: 12, minHeight: 44);
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var icon = _art.IconFor(id);
            if (icon is not null)
            {
                button.Icon = icon;
                button.ExpandIcon = false;
                button.AddThemeConstantOverride("icon_max_width", 26);
                button.AddThemeConstantOverride("h_separation", 4);
            }
            var blueprintId = id;
            button.Pressed += () => SelectBlueprint(blueprintId);
            palette.AddChild(button);
            _blueprintButtons[id] = button;
        }
        // Reuse one ButtonGroup so the selection is exclusive.
        var exclusiveGroup = new ButtonGroup { AllowUnpress = false };
        foreach (var button in _blueprintButtons.Values)
        {
            button.ButtonGroup = exclusiveGroup;
        }

        _selectedInfo = UiKit.MakeLabel(string.Empty, 12, Palette.Muted, true);
        _selectedInfo.CustomMinimumSize = new Vector2(0, 44);
        column.AddChild(_selectedInfo);

        var utilityRow = new HBoxContainer();
        utilityRow.AddThemeConstantOverride("separation", 8);
        column.AddChild(utilityRow);
        _recommendButton = new Button { Text = "推荐布防" };
        UiKit.ApplyButtonTheme(_recommendButton, primary: false, fontSize: 13, minHeight: 36);
        _recommendButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _recommendButton.Pressed += OnRecommendPressed;
        utilityRow.AddChild(_recommendButton);
        _clearButton = new Button { Text = "清空" };
        UiKit.ApplyButtonTheme(_clearButton, primary: false, fontSize: 13, minHeight: 36);
        _clearButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _clearButton.Pressed += OnClearPressed;
        utilityRow.AddChild(_clearButton);

        _startButton = new Button { Text = "开始战斗" };
        UiKit.ApplyButtonTheme(_startButton, primary: true, fontSize: 16, minHeight: 44);
        _startButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _startButton.Pressed += StartBattle;
        column.AddChild(_startButton);

        // Battle status card
        var battleCard = new PanelContainer();
        UiKit.ApplyPanel(battleCard, Palette.PanelWhite, Palette.Line, 12, 1);
        column.AddChild(battleCard);
        var battleMargin = new MarginContainer();
        SetMargins(battleMargin, 13, 8, 13, 9);
        battleCard.AddChild(battleMargin);
        var battleColumn = new VBoxContainer();
        battleColumn.AddThemeConstantOverride("separation", 4);
        battleMargin.AddChild(battleColumn);

        var battleHeader = new HBoxContainer();
        battleColumn.AddChild(battleHeader);
        battleHeader.AddChild(UiKit.MakeLabel("战况", 11, Palette.Gold));
        battleHeader.AddChild(Spacer());
        _speedButton = new Button { Text = "速度 ×1" };
        UiKit.ApplyButtonTheme(_speedButton, primary: false, fontSize: 11, minHeight: 26);
        _speedButton.CustomMinimumSize = new Vector2(76, 26);
        _speedButton.Pressed += CycleSpeed;
        _speedButton.Disabled = true;
        battleHeader.AddChild(_speedButton);

        var baseRow = new HBoxContainer();
        baseRow.AddThemeConstantOverride("separation", 6);
        battleColumn.AddChild(baseRow);
        baseRow.AddChild(UiKit.MakeIcon(_art.HeartIcon, 16f));
        baseRow.AddChild(UiKit.MakeLabel("基地耐久", 12, Palette.Muted));
        baseRow.AddChild(Spacer());
        _battleBaseLabel = UiKit.MakeLabel("1000 / 1000", 13, Palette.Navy);
        baseRow.AddChild(_battleBaseLabel);
        _baseBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = _config.Core.MaxHp,
            Value = _config.Core.MaxHp,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 8),
        };
        _baseBar.AddThemeStyleboxOverride("background", UiKit.Flat(Palette.Hex("CDBB92"), radius: 0, marginH: 0, marginV: 0));
        _baseBar.AddThemeStyleboxOverride("fill", UiKit.Flat(Palette.Teal, radius: 0, marginH: 0, marginV: 0));
        battleColumn.AddChild(_baseBar);

        var statusGrid = new GridContainer { Columns = 2 };
        statusGrid.AddThemeConstantOverride("h_separation", 14);
        statusGrid.AddThemeConstantOverride("v_separation", 2);
        battleColumn.AddChild(statusGrid);
        _battlePhaseLabel = AddStatusRow(statusGrid, "阶段", "准备布防", out _);
        _battleWaveLabel = AddStatusRow(statusGrid, "波次", "0 / 5", out _);
        _battleEnemiesLabel = AddStatusRow(statusGrid, "敌军", "场上 0 · 已击败 0", out _);
        _battleTimeLabel = AddStatusRow(statusGrid, "用时", "0.00 秒", out _);
        _battleNextWaveLabel = AddStatusRow(statusGrid, "下波", "—", out _);

        _hintLabel = UiKit.MakeLabel(string.Empty, 12, Palette.Teal, true);
        _hintLabel.CustomMinimumSize = new Vector2(0, 30);
        column.AddChild(_hintLabel);

        var tipsCard = new PanelContainer();
        UiKit.ApplyPanel(tipsCard, Palette.PanelWhite, Palette.Line, 0, 1);
        column.AddChild(tipsCard);
        var tipsMargin = new MarginContainer();
        SetMargins(tipsMargin, 13, 8, 13, 9);
        tipsCard.AddChild(tipsMargin);
        var tipsColumn = new VBoxContainer();
        tipsColumn.AddThemeConstantOverride("separation", 3);
        tipsMargin.AddChild(tipsColumn);
        var tipsHeader = new HBoxContainer();
        tipsHeader.AddThemeConstantOverride("separation", 6);
        tipsColumn.AddChild(tipsHeader);
        tipsHeader.AddChild(UiKit.MakeIcon(_art.ShieldIcon, 16f));
        tipsHeader.AddChild(UiKit.MakeLabel("操作提示", 12, Palette.Gold));
        tipsColumn.AddChild(UiKit.MakeLabel("左键  选择蓝图后点击空格放置", 12, Palette.Muted));
        tipsColumn.AddChild(UiKit.MakeLabel("右键  拆除守军并返还全部部署点", 12, Palette.Muted));
        tipsColumn.AddChild(UiKit.MakeLabel("悬停  预览木矛 / 弓弩台的攻击范围", 12, Palette.Muted));
        tipsColumn.AddChild(UiKit.MakeLabel("战斗  用速度按钮切换 ×1 / ×2 / ×4", 12, Palette.Muted));

        _footerNote = UiKit.MakeLabel(
            "规则：敌人优先处理可达目标（火把/工兵先拆城墙与器械）；其次走不远的缺口/绕路（≤1.8×直走距离）；最后才打挡路城墙。",
            11, Palette.Muted, true);
        column.AddChild(_footerNote);
        RefreshStageLabels();
    }

    private HBoxContainer BuildStageSelector()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 3);
        var label = UiKit.MakeLabel("关卡", 12, Palette.Gold);
        label.CustomMinimumSize = new Vector2(30, 0);
        row.AddChild(label);

        var group = new ButtonGroup { AllowUnpress = false };
        foreach (var stage in _stages)
        {
            var button = new Button
            {
                Text = stage.Id,
                ToggleMode = true,
                ButtonGroup = group,
                TooltipText = stage.Name,
            };
            UiKit.ApplyButtonTheme(button, primary: false, fontSize: 12, minHeight: 28, marginH: 4);
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var id = stage.Id;
            button.Pressed += () => OnStageButtonPressed(id);
            row.AddChild(button);
            _stageButtons[id] = button;
        }
        return row;
    }

    private void OnStageButtonPressed(string stageId)
    {
        if (_phase != "prep" || stageId == _stage.Id)
            return;
        var stage = _stages.FirstOrDefault(candidate => candidate.Id == stageId);
        if (stage is null)
            return;
        if (!_progress.IsStageUnlocked(stage.Id, _stages))
        {
            var index = _stages.ToList().FindIndex(candidate => candidate.Id == stage.Id);
            var previous = index > 0 ? _stages[index - 1] : null;
            _hintLabel.Text = $"{stage.Id} 尚未解锁：请先通关 {previous?.Id}。";
            return;
        }
        LoadStage(stage, loadRecommended: true);
    }

    private void OnHomePressed() => GetTree().ChangeSceneToFile("res://Home.tscn");

    private void LoadStage(StageDef stage, bool loadRecommended)
    {
        _stage = stage;
        _arena.EntryPointName = _stage.EntryPoint;
        _arena.EntryPointNames = _stage.ActiveEntryPoints();
        RefreshStageLabels();
        ResetToPrep(loadRecommended);
        _progress.CurrentStageId = _stage.Id;
        SaveProgress();
        if (_lastSaveError is not null)
            _hintLabel.Text += "  " + _lastSaveError;
        _arena.QueueRedraw();
    }

    private void RefreshStageLabels()
    {
        var cleared = _progress.IsCleared(_stage.Id);
        _stageTitle.Text = cleared
            ? $"{_stage.Id}  {_stage.Name}  {StarText(_progress.BestStars(_stage.Id))}"
            : $"{_stage.Id}  {_stage.Name}";
        _stageDescription.Text = _stage.Description;
        _headerSubtitle.Text =
            $"{_stage.Id} {_stage.Name}   ·   入口：{EntryChineseSummary()}   ·   {_stage.Waves.Count} 波";
        RefreshStageButtons();
    }

    private void RefreshStageButtons()
    {
        foreach (var pair in _stageButtons)
        {
            var stage = _stages.FirstOrDefault(candidate => candidate.Id == pair.Key);
            if (stage is null)
                continue;
            var unlocked = _progress.IsStageUnlocked(stage.Id, _stages);
            pair.Value.ButtonPressed = pair.Key == _stage.Id;
            pair.Value.Disabled = !(_prepControlsEnabled && unlocked);
            pair.Value.TooltipText = StageTooltip(stage);
        }
    }

    private string StageTooltip(StageDef stage)
    {
        var index = _stages.ToList().FindIndex(candidate => candidate.Id == stage.Id);
        if (!_progress.IsStageUnlocked(stage.Id, _stages))
        {
            var previous = index > 0 ? _stages[index - 1] : null;
            return $"{stage.Id} {stage.Name} · 未解锁（通关 {previous?.Id} 后开放）";
        }
        if (_progress.IsCleared(stage.Id))
        {
            return $"{stage.Id} {stage.Name} · 最佳 {StarText(_progress.BestStars(stage.Id))} · 基地 {_progress.BestBaseHp(stage.Id)} / {_config.Core.MaxHp}";
        }
        return $"{stage.Id} {stage.Name} · 尚未通关";
    }

    private void RefreshBlueprintButtons()
    {
        var unlocked = _progress.UnlockedBlueprints(_config, _stages);
        foreach (var pair in _blueprintButtons)
        {
            if (!_config.Builds.TryGetValue(pair.Key, out var def))
                continue;
            var button = pair.Value;
            var isUnlocked = unlocked.Contains(pair.Key);
            button.Disabled = !(_prepControlsEnabled && isUnlocked);
            button.Text = isUnlocked
                ? $"{def.Name}\n{def.DeploymentCost} 点"
                : $"{def.Name}\n未解锁";
            button.Modulate = isUnlocked ? Colors.White : new Color(1f, 1f, 1f, 0.68f);
            if (isUnlocked)
            {
                button.TooltipText = $"{def.Name} · {def.DeploymentCost} 部署点";
            }
            else
            {
                var source = _progress.UnlockSourceForBlueprint(pair.Key, _stages);
                button.TooltipText = source is null
                    ? $"{def.Name} · 尚未解锁"
                    : $"{def.Name} · 通关 {source.Id} {source.Name} 解锁";
            }
        }
    }

    private static string StarText(int stars)
    {
        var clamped = Math.Clamp(stars, 0, 3);
        return new string('★', clamped) + new string('☆', 3 - clamped);
    }

    private string EntryChineseSummary() =>
        string.Join(" / ", _stage.ActiveEntryPoints().Select(EntryChinese));

    private static string EntryChinese(string entry) => entry switch
    {
        "right" => "右侧",
        "left" => "左侧",
        "top" => "上方",
        "bottom" => "下方",
        _ => entry,
    };

    private Label AddStatusRow(GridContainer grid, string key, string initialValue, out Label keyLabel)
    {
        keyLabel = UiKit.MakeLabel(key, 12, Palette.Muted);
        var valueLabel = UiKit.MakeLabel(initialValue, 12, Palette.Ink);
        grid.AddChild(keyLabel);
        grid.AddChild(valueLabel);
        return valueLabel;
    }

    private void BuildResultOverlay()
    {
        _overlay = new Control
        {
            Position = Vector2.Zero,
            Size = new Vector2(WindowWidth, WindowHeight),
            MouseFilter = Control.MouseFilterEnum.Stop,
            Visible = false,
        };
        AddChild(_overlay);

        var dim = new ColorRect
        {
            Color = new Color(0.02f, 0.06f, 0.04f, 0.78f),
            Position = Vector2.Zero,
            Size = new Vector2(WindowWidth, WindowHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _overlay.AddChild(dim);

        var panel = new PanelContainer
        {
            Position = new Vector2(340, 252),
            Size = new Vector2(720, 440),
        };
        UiKit.ApplyPanel(panel, Palette.Panel, Palette.Gold, 0, 3);
        _overlay.AddChild(panel);
        var margin = new MarginContainer();
        SetMargins(margin, 30, 24, 30, 22);
        panel.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 7);
        margin.AddChild(column);

        var kicker = UiKit.MakeLabel("BATTLE REPORT  /  战斗结算", 11, Palette.Gold);
        kicker.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(kicker);
        _resultTitle = UiKit.MakeLabel("守城成功", 32, Palette.Teal);
        _resultTitle.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_resultTitle);
        _resultStars = UiKit.MakeLabel("★★★", 22, Palette.Gold);
        _resultStars.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_resultStars);
        _resultSubtitle = UiKit.MakeLabel(string.Empty, 13, Palette.Muted, true);
        _resultSubtitle.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_resultSubtitle);
        _resultStats = UiKit.MakeLabel(string.Empty, 14, Palette.Ink, true);
        _resultStats.HorizontalAlignment = HorizontalAlignment.Center;
        _resultStats.CustomMinimumSize = new Vector2(0, 138);
        column.AddChild(_resultStats);
        var filler = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        column.AddChild(filler);
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        column.AddChild(buttons);
        _resultPrimary = new Button { Text = "再战一次（保留布防）" };
        UiKit.ApplyButtonTheme(_resultPrimary, primary: true, fontSize: 14, minHeight: 44);
        _resultPrimary.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _resultPrimary.Pressed += OnResultPrimaryPressed;
        buttons.AddChild(_resultPrimary);
        var rebuild = new Button { Text = "重新布防" };
        UiKit.ApplyButtonTheme(rebuild, primary: false, fontSize: 14, minHeight: 44);
        rebuild.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        rebuild.Pressed += OnRebuildPressed;
        buttons.AddChild(rebuild);
        var home = new Button { Text = "返回首页" };
        UiKit.ApplyButtonTheme(home, primary: false, fontSize: 14, minHeight: 44);
        home.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        home.Pressed += OnHomePressed;
        buttons.AddChild(home);
    }

    // ------------------------------------------------------------------
    // Preparation flow
    // ------------------------------------------------------------------
    private void ResetToPrep(bool loadRecommended)
    {
        _overlay.Visible = false;
        _sim = null;
        _snapshot = null;
        _phase = "prep";
        _speed = 1;
        _accumulator = 0;
        _speedButton.Text = "速度 ×1";
        _speedButton.Disabled = true;
        _startButton.Disabled = false;
        _startButton.Text = "开始战斗";
        if (loadRecommended)
            LoadRecommendedPlacements();
        SetPrepControlsEnabled(true);
        _selectedBlueprintId = "wall_wood";
        foreach (var pair in _blueprintButtons)
            pair.Value.ButtonPressed = pair.Key == _selectedBlueprintId;

        _arena.Phase = "prep";
        _arena.SelectedBlueprintId = _selectedBlueprintId;
        _arena.PrepPlacements = _placements;
        _arena.Snapshot = null;
        _arena.QueueRedraw();
        UpdateBudgetUi();
        UpdateSelectedInfo();
        _hintLabel.Text = loadRecommended
            ? $"已载入推荐布防（{GetSpent()} / {_stage.DeploymentBudget} 点）。可右键拆除、左键改造，然后点击“开始战斗”；进度会自动保存。"
            : "左键点击空格放置守军；右键点击已放单位可拆除并返还部署点。进度会自动保存。";
        UpdateBattleUi();
    }

    private void LoadRecommendedPlacements()
    {
        _placements.Clear();
        foreach (var placement in _stage.RecommendedDefense)
            _placements.Add(new Placement { BlueprintId = placement.BlueprintId, X = placement.X, Y = placement.Y });
    }

    private void SelectBlueprint(string blueprintId)
    {
        if (_phase != "prep" || !_prepControlsEnabled)
            return;
        if (!_progress.UnlockedBlueprints(_config, _stages).Contains(blueprintId))
            return;
        _selectedBlueprintId = blueprintId;
        _arena.SelectedBlueprintId = blueprintId;
        UpdateSelectedInfo();
        UpdateHintForCell(_arena.HoverCell);
        _arena.QueueRedraw();
    }

    private void OnRecommendPressed()
    {
        if (_phase != "prep")
            return;
        LoadRecommendedPlacements();
        _selectedBlueprintId = "wall_wood";
        foreach (var pair in _blueprintButtons)
            pair.Value.ButtonPressed = pair.Key == _selectedBlueprintId;
        _arena.SelectedBlueprintId = _selectedBlueprintId;
        UpdateBudgetUi();
        UpdateSelectedInfo();
        _hintLabel.Text = $"已重新载入推荐布防（{GetSpent()} / {_stage.DeploymentBudget} 点）。";
        _arena.QueueRedraw();
    }

    private void OnClearPressed()
    {
        if (_phase != "prep")
            return;
        _placements.Clear();
        UpdateBudgetUi();
        _hintLabel.Text = "已清空棋盘。试试只放 3 格短墙，再开战观察敌人如何绕路和攻击附近守军。";
        _arena.QueueRedraw();
    }

    private void OnCellClicked(GridPos pos, MouseButton button)
    {
        if (_phase != "prep" || _map is null)
            return;
        var existingIndex = _placements.FindIndex(p => p.X == pos.X && p.Y == pos.Y);
        if (button == MouseButton.Right)
        {
            if (existingIndex >= 0)
            {
                _placements.RemoveAt(existingIndex);
                UpdateBudgetUi();
                UpdateHintForCell(pos);
                _arena.QueueRedraw();
            }
            return;
        }
        if (button != MouseButton.Left)
            return;
        if (existingIndex >= 0)
        {
            _hintLabel.Text = "这里已经有守军。右键点击可以拆除。";
            return;
        }
        if (!_map.IsBuildable(pos))
        {
            _hintLabel.Text = "这里不可建造：基地与最外圈边界格不能放单位。";
            return;
        }
        if (!_config.Builds.TryGetValue(_selectedBlueprintId, out var def))
            return;
        if (!_progress.UnlockedBlueprints(_config, _stages).Contains(_selectedBlueprintId))
        {
            _hintLabel.Text = $"{def.Name} 尚未解锁；通关对应关卡后即可在本关部署。";
            return;
        }
        var spent = GetSpent();
        if (spent + def.DeploymentCost > _stage.DeploymentBudget)
        {
            _hintLabel.Text = $"部署点不足：{def.Name} 需要 {def.DeploymentCost} 点，当前只剩 {_stage.DeploymentBudget - spent} 点。";
            return;
        }
        _placements.Add(new Placement { BlueprintId = _selectedBlueprintId, X = pos.X, Y = pos.Y });
        UpdateBudgetUi();
        UpdateHintForCell(pos);
        _arena.QueueRedraw();
    }

    private void OnHoverChanged(GridPos? cell)
    {
        if (_phase != "prep")
            return;
        UpdateHintForCell(cell);
        _arena.QueueRedraw();
    }

    // ------------------------------------------------------------------
    // Battle flow
    // ------------------------------------------------------------------
    private void StartBattle()
    {
        if (_phase != "prep" || _config is null || _stage is null)
            return;
        try
        {
            _sim = new BattleSimulation(_config, _stage, _placements);
        }
        catch (Exception exception)
        {
            _hintLabel.Text = "无法开始战斗：" + exception.Message;
            GD.PushWarning(exception.ToString());
            return;
        }

        _phase = "battle";
        _overlay.Visible = false;
        _accumulator = 0;
        _speed = 1;
        _speedButton.Text = "速度 ×1";
        _speedButton.Disabled = false;
        _snapshot = _sim.GetSnapshot();
        SetPrepControlsEnabled(false);
        _startButton.Disabled = true;
        _startButton.Text = "战斗进行中…";
        _arena.Phase = "battle";
        _arena.SelectedBlueprintId = null;
        _arena.PrepPlacements = Array.Empty<Placement>();
        _arena.Snapshot = _snapshot;
        _arena.QueueRedraw();
        UpdateBattleUi();
        _hintLabel.Text = "战斗开始：守卫自动索敌；火把兵与工兵会优先拆城墙和弓弩台，其他敌人则优先追击附近守军。";
    }

    private void CycleSpeed()
    {
        _speed = _speed switch { 1 => 2, 2 => 4, _ => 1 };
        _speedButton.Text = $"速度 ×{_speed}";
    }

    private void FinishBattle()
    {
        if (_sim is null)
            return;
        _phase = "result";
        _snapshot = _sim.GetSnapshot();
        _arena.Snapshot = _snapshot;
        _arena.Phase = "result";
        _arena.QueueRedraw();
        _speedButton.Disabled = true;
        var victory = _snapshot.Outcome == BattleOutcome.Victory;
        if (victory)
        {
            var recorded = false;
            try
            {
                _newlyUnlockedBlueprints = _progress.RecordVictory(
                    _stage.Id, _snapshot.BaseHp, _snapshot.Tick, _config, _stages);
                recorded = true;
            }
            catch (Exception exception)
            {
                _newlyUnlockedBlueprints = Array.Empty<string>();
                _lastSaveError = "进度记录失败：" + exception.Message;
                GD.PushWarning(exception.ToString());
            }
            if (recorded)
            {
                _progress.CurrentStageId = _stage.Id;
                SaveProgress();
            }
        }
        else
        {
            _newlyUnlockedBlueprints = Array.Empty<string>();
        }
        RefreshStageLabels();
        RefreshBlueprintButtons();
        _startButton.Text = victory ? "守城成功" : "守城失败";
        UpdateBattleUi();
        ShowResultOverlay(_snapshot);
    }

    private void ShowResultOverlay(BattleSnapshot snapshot)
    {
        var victory = snapshot.Outcome == BattleOutcome.Victory;
        _resultTitle.Text = victory ? "守城成功" : "守城失败";
        _resultTitle.AddThemeColorOverride("font_color", victory ? Palette.Teal : Palette.Coral);
        _resultSubtitle.Text = victory
            ? $"敌军全部清除，{_stage.Id}「{_stage.Name}」通过。本关的城门防线经受住了考验。"
            : "基地被攻破或超时。试试把墙连得更长、补足弓弩台，或调整城墙位置。";
        if (victory)
        {
            var bestStars = _progress.BestStars(_stage.Id);
            _resultSubtitle.Text +=
                $"\n最佳记录：{StarText(bestStars)} · 基地 {_progress.BestBaseHp(_stage.Id)} / {_config.Core.MaxHp}";
            if (_newlyUnlockedBlueprints.Count > 0)
            {
                var names = _newlyUnlockedBlueprints
                    .Select(id => _config.Builds.TryGetValue(id, out var def) ? def.Name : id);
                _resultSubtitle.Text += $"\n首通解锁：{string.Join("、", names)}";
            }
            _resultSubtitle.Text += _lastSaveError is null ? "\n进度已自动保存" : $"\n{_lastSaveError}";
        }
        else if (_lastSaveError is not null)
        {
            _resultSubtitle.Text += $"\n{_lastSaveError}";
        }

        StageDef? nextStage = null;
        for (var i = 0; i + 1 < _stages.Count; i++)
        {
            if (_stages[i].Id == _stage.Id)
            {
                nextStage = _stages[i + 1];
                break;
            }
        }
        _pendingNextStageId = victory && nextStage is not null
            && _progress.IsStageUnlocked(nextStage.Id, _stages)
            ? nextStage.Id
            : null;
        _resultPrimary.Text = _pendingNextStageId is not null
            ? $"下一关：{nextStage!.Id} {nextStage.Name}"
            : "再战一次（保留布防）";
        if (victory)
        {
            var stars = CampaignProgress.StarsFor(snapshot.BaseHp, snapshot.BaseMaxHp);
            _resultStars.Text = StarText(stars);
            _resultStars.AddThemeColorOverride("font_color", Palette.Gold);
        }
        else
        {
            _resultStars.Text = "基地已失守";
            _resultStars.AddThemeColorOverride("font_color", Palette.Coral);
        }

        _resultStats.Text =
            $"基地耐久    {snapshot.BaseHp} / {snapshot.BaseMaxHp}\n" +
            $"用时    {snapshot.Tick / (double)_config.TickRateHz:0.00} 秒\n" +
            $"击败敌军    {snapshot.EnemiesKilled} / {_stage.Waves.Sum(w => w.Count)}\n" +
            $"损失城墙    {snapshot.WallsDestroyed}        损失守军    {snapshot.DefendersLost}\n" +
            $"部署点    {snapshot.DeploymentSpent} / {snapshot.DeploymentBudget}";
        _overlay.Visible = true;
        _overlay.MoveToFront();
    }

    private void OnResultPrimaryPressed()
    {
        if (_phase != "result")
            return;
        if (_pendingNextStageId is string nextId)
        {
            var next = _stages.FirstOrDefault(stage => stage.Id == nextId);
            if (next is not null)
            {
                _pendingNextStageId = null;
                LoadStage(next, loadRecommended: true);
                return;
            }
        }
        OnRetryPressed();
    }

    private void OnRetryPressed()
    {
        if (_phase != "result")
            return;
        _pendingNextStageId = null;
        _overlay.Visible = false;
        _phase = "prep";
        StartBattle();
    }

    private void OnRebuildPressed()
    {
        if (_phase != "result")
            return;
        _pendingNextStageId = null;
        _overlay.Visible = false;
        ResetToPrep(loadRecommended: false);
        _hintLabel.Text = "已回到布防阶段。可右键拆除或左键调整，再点击“开始战斗”。";
    }

    // ------------------------------------------------------------------
    // UI refresh helpers
    // ------------------------------------------------------------------
    private void SaveProgress()
    {
        try
        {
            CampaignProgressStorage.Save(ProgressPath, _progress);
            _lastSaveError = null;
        }
        catch (Exception exception)
        {
            _lastSaveError = "存档写入失败：" + exception.Message;
            GD.PushWarning(exception.ToString());
        }
    }

    private int GetSpent()
    {
        var spent = 0;
        foreach (var placement in _placements)
        {
            if (_config.Builds.TryGetValue(placement.BlueprintId, out var def))
                spent += def.DeploymentCost;
        }
        return spent;
    }

    private void UpdateBudgetUi()
    {
        var spent = GetSpent();
        var remaining = _stage.DeploymentBudget - spent;
        _budgetValue.Text = $"{spent} / {_stage.DeploymentBudget}";
        _budgetBar.MaxValue = _stage.DeploymentBudget;
        _budgetBar.Value = spent;
        _budgetRemaining.Text = remaining > 0 ? $"剩余 {remaining} 部署点" : "部署点已用尽";
        _budgetRemaining.AddThemeColorOverride("font_color", remaining > 0 ? Palette.Muted : Palette.Coral);
    }

    private void UpdateSelectedInfo()
    {
        if (!_config.Builds.TryGetValue(_selectedBlueprintId, out var def))
            return;
        var fire = def.FireMultiplierBp / 10_000f;
        switch (def.Kind)
        {
            case BuildKind.Wall:
                _selectedInfo.Text =
                    $"{def.Name} · {def.DeploymentCost} 部署点 · 耐久 {def.MaxHp} · 护甲 {def.Armor} · 火焰 ×{fire:0.00}\n" +
                    "单格城墙，阻挡四邻移动；被摧毁后留下可通行缺口。";
                break;
            case BuildKind.Spear:
                _selectedInfo.Text =
                    $"{def.Name} · {def.DeploymentCost} 部署点 · 耐久 {def.MaxHp} · DPS {def.DamagePerHit * _config.TickRateHz / def.AttackIntervalTicks} · 破甲 {def.ArmorPenBp / 100}% · 射程 {def.RangeMilliCells / 1000f:0.0} 格\n" +
                    "贴在完好城墙旁可获得“依托”，物理护甲 +20。";
                break;
            default:
                var siege = def.SiegeDamageMultiplierBp > 10_000 ? $" · 对攻城器械 ×{def.SiegeDamageMultiplierBp / 10_000f:0.00}" : string.Empty;
                var pierce = def.PierceCount > 1
                    ? $" · 贯穿 {def.PierceCount} 个（{string.Join("/", def.PierceFalloffBp.Take(def.PierceCount).Select(bp => bp / 100))}%）"
                    : string.Empty;
                var minRange = def.MinRangeMilliCells > 0
                    ? $"最小射程 {def.MinRangeMilliCells / 1000f:0.0} 格，近身敌人无法攻击。"
                    : "远程攻击暂不判断城墙遮挡。";
                _selectedInfo.Text =
                    $"{def.Name} · {def.DeploymentCost} 部署点 · 耐久 {def.MaxHp} · DPS {def.DamagePerHit * _config.TickRateHz / def.AttackIntervalTicks} · 破甲 {def.ArmorPenBp / 100}% · 射程 {def.RangeMilliCells / 1000f:0.0} 格{siege}{pierce}\n" +
                    $"固定炮台，占格并阻挡移动；{minRange}";
                break;
        }
    }

    private void UpdateHintForCell(GridPos? cell)
    {
        if (_phase != "prep")
            return;
        if (cell is not GridPos pos)
        {
            _hintLabel.Text = "左键点击空格放置守军；右键点击已放单位可拆除并返还部署点。";
            return;
        }
        var existing = _placements.FirstOrDefault(p => p.X == pos.X && p.Y == pos.Y);
        if (existing is not null)
        {
            if (_config.Builds.TryGetValue(existing.BlueprintId, out var existingDef))
                _hintLabel.Text = $"这里已放置「{existingDef.Name}」（{existingDef.DeploymentCost} 部署点）。右键点击可拆除并返还部署点。";
            return;
        }
        if (!_map.IsBuildable(pos))
        {
            _hintLabel.Text = pos.X >= _map.BaseXMin && pos.X <= _map.BaseXMax && pos.Y >= _map.BaseYMin && pos.Y <= _map.BaseYMax
                ? "这里是中心基地，不能建造。"
                : "这里是最外圈边界格（入口区域），不能建造。";
            return;
        }
        if (_config.Builds.TryGetValue(_selectedBlueprintId, out var def))
        {
            var remaining = _stage.DeploymentBudget - GetSpent();
            _hintLabel.Text = remaining >= def.DeploymentCost
                ? $"空格：左键放置「{def.Name}」，需要 {def.DeploymentCost} 点（剩余 {remaining}）。"
                : $"部署点不足：{def.Name} 需要 {def.DeploymentCost} 点，当前只剩 {remaining} 点。";
        }
    }

    private void UpdateBattleUi()
    {
        var snapshot = _snapshot;
        if (snapshot is null)
        {
            _battleBaseLabel.Text = $"{_config.Core.MaxHp} / {_config.Core.MaxHp}";
            _baseBar.MaxValue = _config.Core.MaxHp;
            _baseBar.Value = _config.Core.MaxHp;
            _battlePhaseLabel.Text = "准备布防";
            _battleWaveLabel.Text = $"0 / {_stage.Waves.Count}";
            _battleEnemiesLabel.Text = "场上 0 · 已击败 0";
            _battleTimeLabel.Text = "0.00 秒";
            _battleNextWaveLabel.Text = WavePreview(0);
            return;
        }

        _battleBaseLabel.Text = $"{snapshot.BaseHp} / {snapshot.BaseMaxHp}";
        _baseBar.MaxValue = snapshot.BaseMaxHp;
        _baseBar.Value = snapshot.BaseHp;
        _battleWaveLabel.Text = snapshot.Outcome != BattleOutcome.Ongoing
            ? $"{snapshot.WavesStarted} / {snapshot.TotalWaves}"
            : snapshot.WavesStarted == 0
                ? $"等待首波 · 0 / {snapshot.TotalWaves}"
                : $"{snapshot.WavesStarted} / {snapshot.TotalWaves}";
        _battleEnemiesLabel.Text = $"场上 {snapshot.AliveEnemies} · 已击败 {snapshot.EnemiesKilled}";
        _battleTimeLabel.Text = $"{snapshot.Tick / (double)_config.TickRateHz:0.00} 秒";
        _battleNextWaveLabel.Text = snapshot.WavesStarted < _stage.Waves.Count
            ? WavePreview(snapshot.WavesStarted)
            : "已全部出场";
        _battlePhaseLabel.Text = snapshot.Outcome switch
        {
            BattleOutcome.Victory => "守城成功",
            BattleOutcome.Defeat => "守城失败",
            _ => snapshot.WavesStarted == 0 ? "等待首波" : "守城中",
        };
        _battlePhaseLabel.AddThemeColorOverride("font_color",
            snapshot.Outcome == BattleOutcome.Victory ? Palette.Teal :
            snapshot.Outcome == BattleOutcome.Defeat ? Palette.Coral : Palette.Ink);
    }

    private string WavePreview(int index)
    {
        if (index < 0 || index >= _stage.Waves.Count)
            return "—";
        var wave = _stage.Waves[index];
        var name = _config.EnemiesById.TryGetValue(wave.EnemyId, out var enemy) ? enemy.Name : wave.EnemyId;
        return $"{name} ×{wave.Count} · {EntryChinese(_stage.GetEffectiveEntryPoint(wave))}";
    }

    private void SetPrepControlsEnabled(bool enabled)
    {
        _prepControlsEnabled = enabled;
        RefreshBlueprintButtons();
        RefreshStageButtons();
        _recommendButton.Disabled = !enabled;
        _clearButton.Disabled = !enabled;
    }

    private static void SetMargins(MarginContainer container, int left, int top, int right, int bottom)
    {
        container.AddThemeConstantOverride("margin_left", left);
        container.AddThemeConstantOverride("margin_top", top);
        container.AddThemeConstantOverride("margin_right", right);
        container.AddThemeConstantOverride("margin_bottom", bottom);
    }

    private static Control Spacer() => new()
    {
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };
}
