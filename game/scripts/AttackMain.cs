using Godot;
using TowerDefense.Sim.Core;

namespace TowerDefense.Game;

/// <summary>
/// Siege campaign screen.  The player picks a force inside an attack-point
/// budget and sends it through one gate against a fixed town defense.  A single
/// BattleSimulation runs the battle: the town's core reaching zero is an attack
/// success, regardless of which side the simulation nominally calls victory.
/// </summary>
public partial class AttackMain : Control
{
    private const float WindowWidth = 1400f;
    private const float WindowHeight = 944f;
    private const float BoardSize = ArenaView.BoardPixels;

    private BalanceConfig _config = null!;
    private IReadOnlyList<AttackStageDef> _attackStages = Array.Empty<AttackStageDef>();
    private AttackStageDef _attackStage = null!;
    private StageDef? _battleStage;
    private GameMap _map = null!;
    private Font _uiFont = null!;
    private PixelArt _art = null!;

    private ArenaView _arena = null!;
    private GridContainer _attackerPalette = null!;
    private readonly Dictionary<string, Button> _attackerButtons = new();
    private readonly Dictionary<string, Button> _stageButtons = new();
    private readonly Dictionary<string, int> _force = new();
    private string _selectedAttackerId = "raider";
    private string _phase = "prep";
    private int _speed = 1;
    private double _accumulator;
    private BattleSimulation? _sim;
    private BattleSnapshot? _snapshot;
    private bool _prepControlsEnabled = true;

    private Label _headerSubtitle = null!;
    private Label _stageTitle = null!;
    private Label _stageDescription = null!;
    private Label _townSummary = null!;
    private Label _budgetValue = null!;
    private Label _budgetRemaining = null!;
    private ProgressBar _budgetBar = null!;
    private Label _selectedInfo = null!;
    private Label _hintLabel = null!;
    private Label _battleCoreLabel = null!;
    private Label _battlePhaseLabel = null!;
    private Label _battleWaveLabel = null!;
    private Label _battleEnemiesLabel = null!;
    private Label _battleTimeLabel = null!;
    private Label _battleNextWaveLabel = null!;
    private ProgressBar _coreBar = null!;
    private Button _startButton = null!;
    private Button _speedButton = null!;
    private Button _recommendButton = null!;
    private Button _clearButton = null!;

    private Control _overlay = null!;
    private Label _resultTitle = null!;
    private Label _resultSubtitle = null!;
    private Label _resultStats = null!;
    private Button _resultPrimary = null!;
    private string? _pendingNextStageId;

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
            _attackStages = AttackStageCatalog.LoadDirectory(Path.Combine(dataDir, "attack_stages"), _config);
            _attackStage = _attackStages[0];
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

    private void ShowFatalError(string message)
    {
        var background = new ColorRect { Color = Palette.Background, Size = new Vector2(WindowWidth, WindowHeight) };
        AddChild(background);
        var label = UiKit.MakeLabel("无法加载进攻关卡数据：\n" + message, 18, Colors.White, true);
        label.Position = new Vector2(60, 60);
        label.Size = new Vector2(1200, 300);
        AddChild(label);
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
        var kicker = UiKit.MakeLabel("TOWER DEFENSE  /  SIEGE CAMPAIGN", 10, Palette.Gold);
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
        homeButton.Pressed += () => GetTree().ChangeSceneToFile("res://Home.tscn");
        AddChild(homeButton);

        _arena = new ArenaView
        {
            Position = new Vector2(24, 104),
            Size = new Vector2(BoardSize, BoardSize),
            Config = _config,
            Map = _map,
            EntryPointName = _attackStage.EntryPoint,
            EntryPointNames = new[] { _attackStage.EntryPoint },
            DeploymentBudget = _config.Core.MaxHp,
            Phase = "prep",
            SelectedBlueprintId = null,
            UiFont = _uiFont,
            PixelArt = _art,
            PrepPlacements = _attackStage.TownDefense,
        };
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
        SetMargins(margin, 20, 16, 20, 14);
        sidebar.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 5);
        margin.AddChild(column);

        column.AddChild(BuildStageSelector());
        _stageTitle = UiKit.MakeLabel(string.Empty, 24, Palette.Navy);
        column.AddChild(_stageTitle);
        _stageDescription = UiKit.MakeLabel(string.Empty, 12, Palette.Muted, true);
        column.AddChild(_stageDescription);
        _townSummary = UiKit.MakeLabel(string.Empty, 12, Palette.Teal, true);
        column.AddChild(_townSummary);

        // Attack-point budget card.
        var budgetCard = new PanelContainer();
        UiKit.ApplyPanel(budgetCard, Palette.PanelWhite, Palette.Line, 12, 1);
        column.AddChild(budgetCard);
        var budgetMargin = new MarginContainer();
        SetMargins(budgetMargin, 13, 8, 13, 8);
        budgetCard.AddChild(budgetMargin);
        var budgetColumn = new VBoxContainer();
        budgetColumn.AddThemeConstantOverride("separation", 4);
        budgetMargin.AddChild(budgetColumn);
        var budgetRow = new HBoxContainer();
        budgetRow.AddThemeConstantOverride("separation", 6);
        budgetColumn.AddChild(budgetRow);
        budgetRow.AddChild(UiKit.MakeIcon(_art.CoinIcon, 16f));
        budgetRow.AddChild(UiKit.MakeLabel("进攻点", 12, Palette.Muted));
        budgetRow.AddChild(Spacer());
        _budgetValue = UiKit.MakeLabel("0 / 0", 15, Palette.Navy);
        budgetRow.AddChild(_budgetValue);
        _budgetBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = _attackStage.AttackBudget,
            Value = 0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 9),
        };
        _budgetBar.AddThemeStyleboxOverride("background", UiKit.Flat(Palette.Hex("CDBB92"), radius: 0, marginH: 0, marginV: 0));
        _budgetBar.AddThemeStyleboxOverride("fill", UiKit.Flat(Palette.Coral, radius: 0, marginH: 0, marginV: 0));
        budgetColumn.AddChild(_budgetBar);
        _budgetRemaining = UiKit.MakeLabel("剩余 0 进攻点", 11, Palette.Muted);
        budgetColumn.AddChild(_budgetRemaining);

        UiKit.AddSectionHeading(column, "编成攻城军 · 左键 +1 · 右键 -1");
        _attackerPalette = new GridContainer { Columns = 2 };
        _attackerPalette.AddThemeConstantOverride("h_separation", 8);
        _attackerPalette.AddThemeConstantOverride("v_separation", 6);
        _attackerPalette.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        column.AddChild(_attackerPalette);
        RebuildAttackerPalette();

        _selectedInfo = UiKit.MakeLabel(string.Empty, 12, Palette.Muted, true);
        _selectedInfo.CustomMinimumSize = new Vector2(0, 54);
        column.AddChild(_selectedInfo);

        var utilityRow = new HBoxContainer();
        utilityRow.AddThemeConstantOverride("separation", 8);
        column.AddChild(utilityRow);
        _recommendButton = new Button { Text = "推荐编队" };
        UiKit.ApplyButtonTheme(_recommendButton, primary: false, fontSize: 13, minHeight: 34);
        _recommendButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _recommendButton.Pressed += OnRecommendPressed;
        utilityRow.AddChild(_recommendButton);
        _clearButton = new Button { Text = "清空" };
        UiKit.ApplyButtonTheme(_clearButton, primary: false, fontSize: 13, minHeight: 34);
        _clearButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _clearButton.Pressed += OnClearPressed;
        utilityRow.AddChild(_clearButton);

        _startButton = new Button { Text = "开始进攻" };
        UiKit.ApplyButtonTheme(_startButton, primary: true, fontSize: 16, minHeight: 44);
        _startButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _startButton.Pressed += StartBattle;
        column.AddChild(_startButton);

        // Battle status card.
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

        var coreRow = new HBoxContainer();
        coreRow.AddThemeConstantOverride("separation", 6);
        battleColumn.AddChild(coreRow);
        coreRow.AddChild(UiKit.MakeIcon(_art.HeartIcon, 16f));
        coreRow.AddChild(UiKit.MakeLabel("城镇核心", 12, Palette.Muted));
        coreRow.AddChild(Spacer());
        _battleCoreLabel = UiKit.MakeLabel("1000 / 1000", 13, Palette.Navy);
        coreRow.AddChild(_battleCoreLabel);
        _coreBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = _config.Core.MaxHp,
            Value = _config.Core.MaxHp,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 8),
        };
        _coreBar.AddThemeStyleboxOverride("background", UiKit.Flat(Palette.Hex("CDBB92"), radius: 0, marginH: 0, marginV: 0));
        _coreBar.AddThemeStyleboxOverride("fill", UiKit.Flat(Palette.Coral, radius: 0, marginH: 0, marginV: 0));
        battleColumn.AddChild(_coreBar);

        var statusGrid = new GridContainer { Columns = 2 };
        statusGrid.AddThemeConstantOverride("h_separation", 14);
        statusGrid.AddThemeConstantOverride("v_separation", 2);
        battleColumn.AddChild(statusGrid);
        _battlePhaseLabel = AddStatusRow(statusGrid, "阶段", "等待编队");
        _battleWaveLabel = AddStatusRow(statusGrid, "波次", "0 / 0");
        _battleEnemiesLabel = AddStatusRow(statusGrid, "攻方", "待命 0");
        _battleTimeLabel = AddStatusRow(statusGrid, "用时", "0.00 秒");
        _battleNextWaveLabel = AddStatusRow(statusGrid, "下波", "—");

        _hintLabel = UiKit.MakeLabel(string.Empty, 12, Palette.Teal, true);
        _hintLabel.CustomMinimumSize = new Vector2(0, 34);
        column.AddChild(_hintLabel);

        RefreshStageLabels();
    }

    private HBoxContainer BuildStageSelector()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        var label = UiKit.MakeLabel("进攻", 12, Palette.Gold);
        label.CustomMinimumSize = new Vector2(30, 0);
        row.AddChild(label);

        var group = new ButtonGroup { AllowUnpress = false };
        foreach (var stage in _attackStages)
        {
            var button = new Button
            {
                Text = stage.Id,
                ToggleMode = true,
                ButtonGroup = group,
                TooltipText = $"{stage.Id} {stage.Name}",
            };
            UiKit.ApplyButtonTheme(button, primary: false, fontSize: 12, minHeight: 28, marginH: 6);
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
        if (_phase != "prep" || stageId == _attackStage.Id)
            return;
        var stage = _attackStages.FirstOrDefault(candidate => candidate.Id == stageId);
        if (stage is not null)
            LoadAttackStage(stage, loadRecommended: true);
    }

    private void LoadAttackStage(AttackStageDef stage, bool loadRecommended)
    {
        if (_phase != "prep")
            return;
        _attackStage = stage;
        _arena.EntryPointName = _attackStage.EntryPoint;
        _arena.EntryPointNames = new[] { _attackStage.EntryPoint };
        RebuildAttackerPalette();
        RefreshStageLabels();
        ResetToPrep(loadRecommended);
    }

    private void RefreshStageLabels()
    {
        _stageTitle.Text = $"{_attackStage.Id}  {_attackStage.Name}";
        _stageDescription.Text = _attackStage.Description;
        _townSummary.Text = TownDefenseSummary();
        _headerSubtitle.Text =
            $"进攻关卡 {_attackStage.Id} {_attackStage.Name}   ·   入口：{EntryChinese(_attackStage.EntryPoint)}   ·   城镇守军 {_attackStage.TownDefense.Count} 个";
        foreach (var pair in _stageButtons)
        {
            var unlocked = _phase == "prep" && _prepControlsEnabled;
            pair.Value.ButtonPressed = pair.Key == _attackStage.Id;
            pair.Value.Disabled = !unlocked;
        }
    }

    private string TownDefenseSummary()
    {
        var groups = _attackStage.TownDefense
            .Select((placement, index) => (placement, index))
            .GroupBy(item => item.placement.BlueprintId)
            .OrderBy(group => group.Min(item => item.index))
            .Select(group =>
            {
                var name = _config.Builds.TryGetValue(group.Key, out var def) ? def.Name : group.Key;
                return $"{name} ×{group.Count()}";
            });
        return "城镇守军：" + string.Join(" · ", groups);
    }

    // ------------------------------------------------------------------
    // Force preparation
    // ------------------------------------------------------------------
    private void ResetToPrep(bool loadRecommended)
    {
        _overlay.Visible = false;
        _sim = null;
        _snapshot = null;
        _battleStage = null;
        _phase = "prep";
        _speed = 1;
        _accumulator = 0;
        _speedButton.Text = "速度 ×1";
        _speedButton.Disabled = true;
        _startButton.Text = "开始进攻";
        _prepControlsEnabled = true;
        _recommendButton.Disabled = false;
        _clearButton.Disabled = false;

        if (loadRecommended)
            LoadRecommendedForce();
        else
            NormalizeForceKeys();
        if (!_attackStage.AllowedAttackers.Contains(_selectedAttackerId, StringComparer.Ordinal))
            _selectedAttackerId = _attackStage.AllowedAttackers[0];

        _arena.Phase = "prep";
        _arena.SelectedBlueprintId = null;
        _arena.PrepPlacements = _attackStage.TownDefense;
        _arena.Snapshot = null;
        _arena.QueueRedraw();

        RefreshStageLabels();
        RefreshAttackerButtons();
        UpdateBudgetUi();
        UpdateSelectedInfo();
        UpdateBattleUi();
        _hintLabel.Text = loadRecommended
            ? $"已载入推荐编队（{GetSpent()} / {_attackStage.AttackBudget} 点）。左键 +1，右键 -1，调整后点击“开始进攻”。"
            : "调整攻城军编成；左键 +1，右键 -1。预算内至少编入 1 个单位。";
    }

    private void NormalizeForceKeys()
    {
        foreach (var id in _attackStage.AllowedAttackers)
        {
            if (!_force.ContainsKey(id))
                _force[id] = 0;
        }
    }

    private void LoadRecommendedForce()
    {
        _force.Clear();
        foreach (var id in _attackStage.AllowedAttackers)
            _force[id] = 0;
        foreach (var pair in _attackStage.RecommendedForce)
            _force[pair.Key] = pair.Value;
    }

    private void OnRecommendPressed()
    {
        if (_phase != "prep")
            return;
        LoadRecommendedForce();
        RefreshAttackerButtons();
        UpdateBudgetUi();
        UpdateSelectedInfo();
        UpdateBattleUi();
        _hintLabel.Text = $"已重新载入推荐编队（{GetSpent()} / {_attackStage.AttackBudget} 点）。";
    }

    private void OnClearPressed()
    {
        if (_phase != "prep")
            return;
        foreach (var id in _attackStage.AllowedAttackers)
            _force[id] = 0;
        RefreshAttackerButtons();
        UpdateBudgetUi();
        UpdateSelectedInfo();
        UpdateBattleUi();
        _hintLabel.Text = "已清空编队。左键点击兵种卡添加攻城单位，至少编入 1 个单位才能开始进攻。";
    }

    private void OnAttackerButtonGuiInput(InputEvent inputEvent, string attackerId)
    {
        if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
            AdjustAttacker(attackerId, -1);
    }

    private void AdjustAttacker(string attackerId, int delta)
    {
        if (_phase != "prep" || !_prepControlsEnabled)
            return;
        if (!_attackStage.AllowedAttackers.Contains(attackerId, StringComparer.Ordinal))
            return;
        if (!_config.EnemiesById.TryGetValue(attackerId, out var def))
            return;
        _selectedAttackerId = attackerId;
        var current = GetCount(attackerId);
        if (delta > 0)
        {
            var spent = GetSpent();
            if (spent + def.ThreatCost > _attackStage.AttackBudget)
            {
                _hintLabel.Text = $"进攻点不足：{def.Name} 需要 {def.ThreatCost} 点，当前只剩 {_attackStage.AttackBudget - spent} 点。";
                UpdateSelectedInfo();
                UpdateBattleUi();
                return;
            }
            _force[attackerId] = current + 1;
            _hintLabel.Text = $"已加入 {def.Name} ×{current + 1}（{def.ThreatCost} 点 / 个）。";
        }
        else
        {
            if (current <= 0)
            {
                _hintLabel.Text = $"{def.Name} 当前没有编入。";
                UpdateSelectedInfo();
                UpdateBattleUi();
                return;
            }
            _force[attackerId] = current - 1;
            _hintLabel.Text = $"已移除 {def.Name} ×1，剩余 ×{current - 1}。";
        }
        RefreshAttackerButtons();
        UpdateBudgetUi();
        UpdateSelectedInfo();
        UpdateBattleUi();
    }

    private int GetCount(string attackerId) =>
        _force.TryGetValue(attackerId, out var count) ? count : 0;

    private int GetSpent() => _attackStage.GetForceCost(_config, _force);

    private int CurrentUnitTotal() =>
        _attackStage.AllowedAttackers.Sum(GetCount);

    private int CurrentWaveCount() =>
        _attackStage.AllowedAttackers.Count(id => GetCount(id) > 0);

    private void RefreshAttackerButtons()
    {
        foreach (var pair in _attackerButtons)
        {
            if (!_config.EnemiesById.TryGetValue(pair.Key, out var def))
                continue;
            var count = GetCount(pair.Key);
            pair.Value.Text = $"{def.Name}\n{def.ThreatCost} 点 · ×{count}";
            pair.Value.Disabled = !_prepControlsEnabled;
            pair.Value.TooltipText =
                $"{def.Name} · {def.ThreatCost} 攻城点 / 个 · 左键 +1，右键 -1 · 当前 ×{count}";
        }
    }

    private void RebuildAttackerPalette()
    {
        foreach (var child in _attackerPalette.GetChildren())
        {
            _attackerPalette.RemoveChild(child);
            child.QueueFree();
        }
        _attackerButtons.Clear();

        foreach (var attackerId in _attackStage.AllowedAttackers)
        {
            if (!_config.EnemiesById.TryGetValue(attackerId, out var def))
                continue;
            var button = new Button
            {
                Text = $"{def.Name}\n{def.ThreatCost} 点 · ×0",
                CustomMinimumSize = new Vector2(0, 50),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            UiKit.ApplyButtonTheme(button, primary: false, fontSize: 12, minHeight: 50);
            var icon = _art.IconFor(attackerId);
            if (icon is not null)
            {
                button.Icon = icon;
                button.ExpandIcon = false;
                button.AddThemeConstantOverride("icon_max_width", 28);
                button.AddThemeConstantOverride("h_separation", 3);
            }
            var id = attackerId;
            button.Pressed += () => AdjustAttacker(id, +1);
            button.GuiInput += inputEvent => OnAttackerButtonGuiInput(inputEvent, id);
            _attackerPalette.AddChild(button);
            _attackerButtons[id] = button;
        }
    }

    private void UpdateBudgetUi()
    {
        var spent = GetSpent();
        var remaining = _attackStage.AttackBudget - spent;
        _budgetValue.Text = $"{spent} / {_attackStage.AttackBudget}";
        _budgetBar.MaxValue = _attackStage.AttackBudget;
        _budgetBar.Value = spent;
        _budgetRemaining.Text = remaining > 0 ? $"剩余 {remaining} 进攻点" : "进攻点已用尽";
        _budgetRemaining.AddThemeColorOverride("font_color", remaining > 0 ? Palette.Muted : Palette.Coral);
        _startButton.Disabled = spent <= 0;
    }

    private void UpdateSelectedInfo()
    {
        if (!_config.EnemiesById.TryGetValue(_selectedAttackerId, out var def))
            return;
        _selectedInfo.Text =
            $"{def.Name} · {def.ThreatCost} 点 · 耐久 {def.MaxHp} · 每击 {def.DamagePerHit} · 间隔 {UnitInfoText.Seconds(_config, def.AttackIntervalTicks)} 秒 / {UnitInfoText.Frequency(_config, def.AttackIntervalTicks)} · 射程 {UnitInfoText.Cells(def.RangeMilliCells)} 格\n" +
            UnitInfoText.AttackerMechanic(_config, def);
    }

    // ------------------------------------------------------------------
    // Battle flow
    // ------------------------------------------------------------------
    private void StartBattle()
    {
        if (_phase != "prep" || _config is null || _attackStage is null)
            return;
        if (GetSpent() <= 0)
        {
            _hintLabel.Text = "至少编入 1 个攻方单位才能开始进攻。";
            return;
        }
        try
        {
            var battleStage = _attackStage.BuildBattleStage(_config, _force);
            battleStage.Validate(_config);
            var placements = battleStage.RecommendedDefense
                .Select(p => new Placement { BlueprintId = p.BlueprintId, X = p.X, Y = p.Y })
                .ToList();
            _battleStage = battleStage;
            _sim = new BattleSimulation(_config, battleStage, placements);
        }
        catch (Exception exception)
        {
            _hintLabel.Text = "无法开始进攻：" + exception.Message;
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
        _prepControlsEnabled = false;
        RefreshAttackerButtons();
        RefreshStageLabels();
        _recommendButton.Disabled = true;
        _clearButton.Disabled = true;
        _startButton.Disabled = true;
        _startButton.Text = "攻城进行中…";
        _arena.Phase = "battle";
        _arena.SelectedBlueprintId = null;
        _arena.PrepPlacements = Array.Empty<Placement>();
        _arena.Snapshot = _snapshot;
        _arena.QueueRedraw();
        UpdateBattleUi();
        _hintLabel.Text = $"攻城开始：{CurrentWaveCount()} 波攻方依次从{EntryChinese(_attackStage.EntryPoint)}进入，目标是把城镇核心打到 0。";
    }

    private void CycleSpeed()
    {
        _speed = _speed switch { 1 => 2, 2 => 4, _ => 1 };
        _speedButton.Text = $"速度 ×{_speed}";
    }

    private void FinishBattle()
    {
        if (_sim is null || _battleStage is null)
            return;
        _phase = "result";
        _snapshot = _sim.GetSnapshot();
        _arena.Snapshot = _snapshot;
        _arena.Phase = "result";
        _arena.QueueRedraw();
        _speedButton.Disabled = true;
        var success = _snapshot.BaseHp <= 0;
        _startButton.Text = success ? "进攻成功" : "进攻失败";

        var next = NextAttackStage();
        _pendingNextStageId = success && next is not null ? next.Id : null;

        UpdateBattleUi();
        ShowResultOverlay(success, next);
    }

    private AttackStageDef? NextAttackStage()
    {
        for (var i = 0; i + 1 < _attackStages.Count; i++)
        {
            if (_attackStages[i].Id == _attackStage.Id)
                return _attackStages[i + 1];
        }
        return null;
    }

    private void ShowResultOverlay(bool success, AttackStageDef? next)
    {
        var snapshot = _snapshot!;
        var battleStage = _battleStage!;
        var totalAttackers = battleStage.Waves.Sum(w => w.Count);
        _resultTitle.Text = success ? "进攻成功" : "进攻失败";
        _resultTitle.AddThemeColorOverride("font_color", success ? Palette.Teal : Palette.Coral);

        if (success)
        {
            _resultSubtitle.Text =
                $"「{_attackStage.Name}」的城镇核心被摧毁。\n" +
                (next is not null ? $"下一场：{next.Id}「{next.Name}」。" : "你已攻破全部三座城镇，进攻战役完成。");
        }
        else if (snapshot.AliveEnemies == 0)
        {
            _resultSubtitle.Text =
                "攻城军已全部阵亡。\n试试补上盾卫顶前排、用火把兵和工兵先拆墙，再让投石车与攻城锤输出。";
        }
        else
        {
            _resultSubtitle.Text =
                $"进攻超时，城镇核心仍有 {snapshot.BaseHp} 耐久。\n试试提高攻城器械与盾卫的比例，或减少只刮痧的普通士兵。";
        }

        _resultPrimary.Text = _pendingNextStageId is string nextId && next is not null
            ? $"下一关：{nextId} {next.Name}"
            : "再战一次（保留编成）";

        _resultStats.Text =
            $"城镇核心耐久    {snapshot.BaseHp} / {snapshot.BaseMaxHp}\n" +
            $"用时    {snapshot.Tick / (double)_config.TickRateHz:0.00} 秒\n" +
            $"攻方存活    {snapshot.AliveEnemies} / {totalAttackers}        攻方阵亡    {snapshot.EnemiesKilled} / {totalAttackers}\n" +
            $"摧毁城墙    {snapshot.WallsDestroyed}        击败守军    {snapshot.DefendersLost} / {_attackStage.TownDefense.Count}\n" +
            $"动用进攻点    {_attackStage.GetForceCost(_config, _force)} / {_attackStage.AttackBudget}";
        _overlay.Visible = true;
        _overlay.MoveToFront();
    }

    private void OnResultPrimaryPressed()
    {
        if (_phase != "result")
            return;
        if (_pendingNextStageId is string nextId)
        {
            var next = _attackStages.FirstOrDefault(stage => stage.Id == nextId);
            if (next is not null)
            {
                _pendingNextStageId = null;
                _overlay.Visible = false;
                _phase = "prep";
                LoadAttackStage(next, loadRecommended: true);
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
    }

    // ------------------------------------------------------------------
    // Battle HUD
    // ------------------------------------------------------------------
    private Label AddStatusRow(GridContainer grid, string key, string initialValue)
    {
        grid.AddChild(UiKit.MakeLabel(key, 12, Palette.Muted));
        var valueLabel = UiKit.MakeLabel(initialValue, 12, Palette.Ink);
        grid.AddChild(valueLabel);
        return valueLabel;
    }

    private void UpdateBattleUi()
    {
        var snapshot = _snapshot;
        if (snapshot is null)
        {
            _battleCoreLabel.Text = $"{_config.Core.MaxHp} / {_config.Core.MaxHp}";
            _coreBar.MaxValue = _config.Core.MaxHp;
            _coreBar.Value = _config.Core.MaxHp;
            _battlePhaseLabel.Text = "等待编队";
            _battlePhaseLabel.AddThemeColorOverride("font_color", Palette.Ink);
            _battleWaveLabel.Text = $"0 / {CurrentWaveCount()}";
            _battleEnemiesLabel.Text = $"待命 {CurrentUnitTotal()}";
            _battleTimeLabel.Text = "0.00 秒";
            _battleNextWaveLabel.Text = PrepWavePreview();
            return;
        }

        _battleCoreLabel.Text = $"{snapshot.BaseHp} / {snapshot.BaseMaxHp}";
        _coreBar.MaxValue = snapshot.BaseMaxHp;
        _coreBar.Value = snapshot.BaseHp;
        var total = _battleStage?.Waves.Sum(w => w.Count) ?? 0;
        _battleWaveLabel.Text = snapshot.Outcome != BattleOutcome.Ongoing
            ? $"{snapshot.WavesStarted} / {_battleStage?.Waves.Count ?? 0}"
            : snapshot.WavesStarted == 0
                ? $"等待首波 · 0 / {_battleStage?.Waves.Count ?? 0}"
                : $"{snapshot.WavesStarted} / {_battleStage?.Waves.Count ?? 0}";
        _battleEnemiesLabel.Text = $"存活 {snapshot.AliveEnemies} / {total} · 阵亡 {snapshot.EnemiesKilled}";
        _battleTimeLabel.Text = $"{snapshot.Tick / (double)_config.TickRateHz:0.00} 秒";
        _battleNextWaveLabel.Text = _battleStage is not null && snapshot.WavesStarted < _battleStage.Waves.Count
            ? WavePreview(snapshot.WavesStarted)
            : "已全部出场";
        if (snapshot.Outcome != BattleOutcome.Ongoing)
        {
            _battlePhaseLabel.Text = snapshot.BaseHp <= 0 ? "进攻成功" : "进攻失败";
            _battlePhaseLabel.AddThemeColorOverride("font_color", snapshot.BaseHp <= 0 ? Palette.Teal : Palette.Coral);
        }
        else
        {
            _battlePhaseLabel.Text = snapshot.WavesStarted == 0 ? "集结中" : "攻城中";
            _battlePhaseLabel.AddThemeColorOverride("font_color", Palette.Ink);
        }
    }

    private string PrepWavePreview()
    {
        foreach (var id in _attackStage.AllowedAttackers)
        {
            var count = GetCount(id);
            if (count <= 0)
                continue;
            var name = _config.EnemiesById.TryGetValue(id, out var def) ? def.Name : id;
            return $"{name} ×{count} · {EntryChinese(_attackStage.EntryPoint)}";
        }
        return "—";
    }

    private string WavePreview(int index)
    {
        if (_battleStage is null || index < 0 || index >= _battleStage.Waves.Count)
            return "—";
        var wave = _battleStage.Waves[index];
        var name = _config.EnemiesById.TryGetValue(wave.EnemyId, out var enemy) ? enemy.Name : wave.EnemyId;
        return $"{name} ×{wave.Count} · {EntryChinese(_battleStage.GetEffectiveEntryPoint(wave))}";
    }

    private static string EntryChinese(string entry) => entry switch
    {
        "right" => "右侧",
        "left" => "左侧",
        "top" => "上方",
        "bottom" => "下方",
        _ => entry,
    };

    // ------------------------------------------------------------------
    // Result overlay
    // ------------------------------------------------------------------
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
            Position = new Vector2(340, 212),
            Size = new Vector2(720, 492),
        };
        UiKit.ApplyPanel(panel, Palette.Panel, Palette.Gold, 0, 3);
        _overlay.AddChild(panel);
        var margin = new MarginContainer();
        SetMargins(margin, 30, 24, 30, 22);
        panel.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 7);
        margin.AddChild(column);

        var kicker = UiKit.MakeLabel("SIEGE REPORT  /  攻城结算", 11, Palette.Gold);
        kicker.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(kicker);
        _resultTitle = UiKit.MakeLabel("进攻成功", 32, Palette.Teal);
        _resultTitle.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_resultTitle);
        _resultSubtitle = UiKit.MakeLabel(string.Empty, 13, Palette.Muted, true);
        _resultSubtitle.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_resultSubtitle);
        _resultStats = UiKit.MakeLabel(string.Empty, 14, Palette.Ink, true);
        _resultStats.HorizontalAlignment = HorizontalAlignment.Center;
        _resultStats.CustomMinimumSize = new Vector2(0, 150);
        column.AddChild(_resultStats);
        column.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 10);
        column.AddChild(buttons);
        _resultPrimary = new Button { Text = "再战一次（保留编成）" };
        UiKit.ApplyButtonTheme(_resultPrimary, primary: true, fontSize: 14, minHeight: 44);
        _resultPrimary.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _resultPrimary.Pressed += OnResultPrimaryPressed;
        buttons.AddChild(_resultPrimary);
        var rebuild = new Button { Text = "重新编队" };
        UiKit.ApplyButtonTheme(rebuild, primary: false, fontSize: 14, minHeight: 44);
        rebuild.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        rebuild.Pressed += OnRebuildPressed;
        buttons.AddChild(rebuild);
        var home = new Button { Text = "返回首页" };
        UiKit.ApplyButtonTheme(home, primary: false, fontSize: 14, minHeight: 44);
        home.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        home.Pressed += () => GetTree().ChangeSceneToFile("res://Home.tscn");
        buttons.AddChild(home);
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
