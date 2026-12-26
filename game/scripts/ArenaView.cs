using Godot;
using TowerDefense.Sim.Core;

namespace TowerDefense.Game;

/// <summary>
/// Renders the 17x17 arena and forwards clicks/hover to Main. All rules live in
/// TowerDefense.Sim.Core; this control only draws a presentation of snapshots.
/// </summary>
public partial class ArenaView : Control
{
    public const int CellSize = 44;
    public const int BoardPixels = 17 * CellSize;

    public event Action<GridPos, MouseButton>? CellClicked;
    public event Action<GridPos?>? HoverChanged;

    public BalanceConfig? Config { get; set; }
    public GameMap? Map { get; set; }
    public IReadOnlyList<Placement> PrepPlacements { get; set; } = Array.Empty<Placement>();
    public BattleSnapshot? Snapshot { get; set; }
    public string Phase { get; set; } = "prep";
    public string EntryPointName { get; set; } = "right";
    /// <summary>All entrances active in the current stage. Falls back to EntryPointName when empty.</summary>
    public IReadOnlyList<string> EntryPointNames { get; set; } = Array.Empty<string>();
    public int DeploymentBudget { get; set; } = 220;
    public string? SelectedBlueprintId { get; set; }
    public Font? UiFont { get; set; }
    public PixelArt? PixelArt { get; set; }
    public GridPos? HoverCell { get; private set; }

    private readonly Dictionary<string, StyleBoxFlat> _styleCache = new();

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        SetProcess(true);
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public override void _Process(double delta)
    {
        if (Map is null)
            return;
        if (PixelArt is { HasBoardArt: true })
            ProcessPixelFrame(delta);

        var mouse = GetLocalMousePosition();
        GridPos? cell = null;
        if (mouse.X >= 0 && mouse.Y >= 0 && mouse.X < BoardPixels && mouse.Y < BoardPixels)
            cell = new GridPos((int)(mouse.X / CellSize), (int)(mouse.Y / CellSize));
        if (cell == HoverCell)
            return;
        HoverCell = cell;
        HoverChanged?.Invoke(cell);
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton button || !button.Pressed)
            return;
        if (button.ButtonIndex != MouseButton.Left && button.ButtonIndex != MouseButton.Right)
            return;
        var cell = CellAt(button.Position);
        if (cell is GridPos pos)
        {
            CellClicked?.Invoke(pos, button.ButtonIndex);
            AcceptEvent();
        }
    }

    private static GridPos? CellAt(Vector2 localPosition)
    {
        if (localPosition.X < 0 || localPosition.Y < 0 || localPosition.X >= BoardPixels || localPosition.Y >= BoardPixels)
            return null;
        return new GridPos((int)(localPosition.X / CellSize), (int)(localPosition.Y / CellSize));
    }

    public override void _Draw()
    {
        if (Config is null || Map is null)
            return;

        if (PixelArt is { HasBoardArt: true })
        {
            DrawPixelScene();
            return;
        }

        DrawVectorScene();
    }

    private void DrawVectorScene()
    {
        DrawBoardCells();
        DrawRangePreview();
        DrawBase();
        DrawEntryMarker();
        DrawUnits();
    }

    private void DrawBoardCells()
    {
        if (Config is null || Map is null)
            return;
        var entryCells = GetEntryNames()
            .Select(name => Map.GetEntryPoint(name))
            .ToHashSet();
        var prepOccupied = BuildPrepOccupancy();
        var selectedDef = GetSelectedBlueprint();
        var buildMode = Phase == "prep";
        var line = Palette.Hex("D9D0C1");

        for (var y = 0; y < Map.Height; y++)
        {
            for (var x = 0; x < Map.Width; x++)
            {
                var pos = new GridPos(x, y);
                var rect = new Rect2(x * CellSize, y * CellSize, CellSize, CellSize);
                Color fill;
                if (Map.IsBaseCell(pos))
                    fill = Palette.BaseCell;
                else if (Map.IsBorderCell(pos))
                    fill = entryCells.Contains(pos) ? Palette.Hex("F1D8CB") : Palette.BorderCell;
                else
                    fill = (x + y) % 2 == 0 ? Palette.BoardLight : Palette.BoardDark;

                if (buildMode && HoverCell == pos)
                {
                    if (!Map.IsBuildable(pos))
                        fill = fill.Lerp(Palette.Coral, 0.28f);
                    else if (prepOccupied.ContainsKey(pos))
                        fill = fill.Lerp(Palette.Gold, 0.32f);
                    else if (selectedDef is not null && selectedDef.DeploymentCost > GetPrepSpent() + 0)
                        fill = fill.Lerp(Palette.Coral, 0.22f);
                    else
                        fill = fill.Lerp(Palette.Teal, 0.28f);
                }

                DrawRect(rect, fill);
                DrawRect(rect, line, false, 1.0f);
            }
        }
    }

    private void DrawRangePreview()
    {
        if (Phase != "prep" || HoverCell is not GridPos hover || Map is null)
            return;
        var selected = GetSelectedBlueprint();
        if (selected is null || selected.RangeMilliCells <= 0)
            return;
        if (!Map.IsBuildable(hover) || BuildPrepOccupancy().ContainsKey(hover))
            return;

        var center = CellCenter(hover);
        var radius = selected.RangeMilliCells / 1000f * CellSize;
        var fill = new Color(Palette.Teal.R, Palette.Teal.G, Palette.Teal.B, 0.10f);
        var line = new Color(Palette.Teal.R, Palette.Teal.G, Palette.Teal.B, 0.60f);
        DrawCircle(center, radius, fill);
        DrawArc(center, radius, 0, Mathf.Tau, 72, line, 2.0f, true);

        if (selected.MinRangeMilliCells > 0)
        {
            var innerRadius = selected.MinRangeMilliCells / 1000f * CellSize;
            var innerLine = new Color(Palette.Coral.R, Palette.Coral.G, Palette.Coral.B, 0.55f);
            DrawArc(center, innerRadius, 0, Mathf.Tau, 64, innerLine, 1.5f, true);
        }
    }

    private void DrawBase()
    {
        if (Map is null)
            return;
        var x = Map.BaseXMin * CellSize;
        var y = Map.BaseYMin * CellSize;
        var w = (Map.BaseXMax - Map.BaseXMin + 1) * CellSize;
        var h = (Map.BaseYMax - Map.BaseYMin + 1) * CellSize;
        var rect = new Rect2(x + 4, y + 6, w - 8, h - 12);
        DrawStyleBox(GetStyle("base-panel", () => UiKit.Flat(Palette.BaseCell, Palette.Gold, 15, 2, 0, 0)), rect);

        var center = new Vector2(x + w / 2f, y + h / 2f);
        var tower = Palette.Hex("28546A");
        var towerDark = Palette.Hex("19394D");
        var towerLight = Palette.Hex("3A6C83");

        // Three squat keep towers and a gold pennant.
        DrawRect(new Rect2(center.X - 46, center.Y + 12, 92, 10), towerDark);
        DrawRect(new Rect2(center.X - 38, center.Y - 4, 17, 24), tower);
        DrawRect(new Rect2(center.X + 21, center.Y - 4, 17, 24), tower);
        DrawRect(new Rect2(center.X - 18, center.Y - 20, 36, 40), towerLight);
        DrawRect(new Rect2(center.X - 18, center.Y - 20, 36, 5), Palette.Gold);
        for (var i = 0; i < 3; i++)
        {
            DrawRect(new Rect2(center.X - 18 + i * 14, center.Y + 13, 7, 7), towerDark);
        }

        DrawLine(new Vector2(center.X, center.Y - 20), new Vector2(center.X, center.Y - 42), Palette.Gold, 2.5f, true);
        var pennant = new[]
        {
            new Vector2(center.X, center.Y - 42),
            new Vector2(center.X + 21, center.Y - 36),
            new Vector2(center.X, center.Y - 29),
        };
        DrawColoredPolygon(pennant, Palette.Gold);
        DrawRect(new Rect2(center.X - 8, center.Y - 5, 16, 25), Palette.Navy);

        if (UiFont is not null)
        {
            DrawString(UiFont, new Vector2(x, y + h - 9), "基 地", HorizontalAlignment.Center, w, 11, Palette.Hex("F0DCB5"));
        }
    }

    private void DrawEntryMarker()
    {
        if (Map is null)
            return;
        var coral = Palette.Coral;
        foreach (var entryName in GetEntryNames())
        {
            var entry = Map.GetEntryPoint(entryName);
            var center = CellCenter(entry);
            var dir = entry.X == Map.Width - 1
                ? new Vector2(-1, 0)
                : entry.X == 0
                    ? new Vector2(1, 0)
                    : entry.Y == Map.Height - 1
                        ? new Vector2(0, -1)
                        : new Vector2(0, 1);
            var start = center - dir * 16;
            var tip = center + dir * 14;
            DrawLine(start, tip, coral, 3.0f, true);
            var perpendicular = new Vector2(-dir.Y, dir.X);
            var wingA = tip - dir * 9 + perpendicular * 6;
            var wingB = tip - dir * 9 - perpendicular * 6;
            DrawColoredPolygon(new[] { tip + dir * 3, wingA, wingB }, coral);

            if (Phase != "battle" && UiFont is not null)
            {
                var label = EntryLabel(entryName);
                var offsetX = entry.X == 0 ? 28f : entry.X == Map.Width - 1 ? -28f : 0f;
                var textPos = new Vector2(
                    center.X + offsetX - 40f,
                    entry.Y == 0 ? center.Y + 24f : center.Y - 34f);
                DrawString(UiFont, textPos, label, HorizontalAlignment.Center, 80, 12, coral);
            }
        }
    }

    private void DrawUnits()
    {
        if (Config is null || Map is null)
            return;

        if (Phase == "prep")
        {
            foreach (var placement in PrepPlacements)
            {
                if (!Config.Builds.TryGetValue(placement.BlueprintId, out var def))
                    continue;
                DrawDefender(def, new GridPos(placement.X, placement.Y), def.MaxHp, def.MaxHp, false, -9999, 0);
            }
            return;
        }

        var snapshot = Snapshot;
        if (snapshot is null)
            return;

        DrawAttackTracers(snapshot);

        foreach (var defender in snapshot.Defenders)
        {
            if (!Config.Builds.TryGetValue(defender.BlueprintId, out var def))
                continue;
            DrawDefender(def, new GridPos(defender.X, defender.Y), defender.Hp, defender.MaxHp, defender.HasGarrisonBonus, defender.LastAttackTick, snapshot.Tick);
        }

        foreach (var enemy in snapshot.Enemies)
        {
            if (!Config.EnemiesById.TryGetValue(enemy.EnemyId, out var enemyDef))
                continue;
            DrawEnemy(enemy, enemyDef, snapshot.Tick);
        }
    }

    private void DrawAttackTracers(BattleSnapshot snapshot)
    {
        if (UiFont is null)
            return;
        var enemiesById = snapshot.Enemies.ToDictionary(e => e.Id);
        foreach (var defender in snapshot.Defenders)
        {
            if (defender.TargetEnemyId is not int id || !enemiesById.TryGetValue(id, out var target))
                continue;
            if (snapshot.Tick - defender.LastAttackTick > 2)
                continue;
            var from = CellCenter(new GridPos(defender.X, defender.Y));
            var to = EnemyCenter(target);
            var color = defender.Kind == BuildKind.Archer
                ? new Color(Palette.Gold.R, Palette.Gold.G, Palette.Gold.B, 0.72f)
                : new Color(Palette.Teal.R, Palette.Teal.G, Palette.Teal.B, 0.60f);
            DrawLine(from, to, color, defender.Kind == BuildKind.Archer ? 2.0f : 1.6f, true);
            var impact = new Color(color.R, color.G, color.B, 0.28f);
            DrawCircle(to, defender.Kind == BuildKind.Archer ? 8.0f : 5.5f, impact);
        }
    }

    private void DrawDefender(BuildDef def, GridPos cell, int hp, int maxHp, bool garrisonBonus, int lastAttackTick, int snapshotTick)
    {
        var origin = new Vector2(cell.X * CellSize, cell.Y * CellSize);
        var rect = new Rect2(origin.X + 4, origin.Y + 4, CellSize - 8, CellSize - 8);
        if (snapshotTick - lastAttackTick <= 2)
        {
            DrawStyleBox(GetStyle("attack-flash", () => UiKit.Flat(Palette.Hex("F6E3B7"), Palette.Gold, 9, 2, 0, 0)), rect.Grow(1.5f));
        }

        switch (def.Kind)
        {
            case BuildKind.Wall:
                DrawWall(def, rect);
                break;
            case BuildKind.Spear:
                DrawSpear(def, rect, garrisonBonus);
                break;
            case BuildKind.Archer:
                DrawArcher(def, rect);
                break;
        }

        if (Phase == "battle" && hp < maxHp)
            DrawHealthBar(new Vector2(origin.X + 6, origin.Y + CellSize - 6), CellSize - 12, hp, maxHp, Palette.Gold);
    }

    private void DrawWall(BuildDef def, Rect2 rect)
    {
        var fill = def.Id switch
        {
            "wall_stone" => Palette.Stone,
            "wall_iron" => Palette.Iron,
            _ => Palette.Wood,
        };
        var border = def.Id switch
        {
            "wall_stone" => Palette.Hex("4D5C66"),
            "wall_iron" => Palette.Hex("1E3546"),
            _ => Palette.Hex("714B2F"),
        };
        DrawStyleBox(GetStyle("wall-" + def.Id, () => UiKit.Flat(fill, border, 7, 2, 0, 0)), rect);

        if (def.Id == "wall_wood")
        {
            DrawLine(new Vector2(rect.Position.X + rect.Size.X * 0.33f, rect.Position.Y + 5), new Vector2(rect.Position.X + rect.Size.X * 0.33f, rect.End.Y - 5), new Color(0.25f, 0.15f, 0.08f, 0.45f), 1.2f);
            DrawLine(new Vector2(rect.Position.X + rect.Size.X * 0.66f, rect.Position.Y + 5), new Vector2(rect.Position.X + rect.Size.X * 0.66f, rect.End.Y - 5), new Color(0.25f, 0.15f, 0.08f, 0.45f), 1.2f);
            DrawLine(new Vector2(rect.Position.X + 6, rect.Position.Y + rect.Size.Y * 0.45f), new Vector2(rect.End.X - 6, rect.Position.Y + rect.Size.Y * 0.45f), new Color(0.25f, 0.15f, 0.08f, 0.30f), 1.0f);
        }
        else if (def.Id == "wall_stone")
        {
            var mortar = new Color(0.14f, 0.20f, 0.24f, 0.42f);
            DrawLine(new Vector2(rect.Position.X + 5, rect.Position.Y + rect.Size.Y * 0.38f), new Vector2(rect.End.X - 5, rect.Position.Y + rect.Size.Y * 0.38f), mortar, 1.2f);
            DrawLine(new Vector2(rect.Position.X + 5, rect.Position.Y + rect.Size.Y * 0.68f), new Vector2(rect.End.X - 5, rect.Position.Y + rect.Size.Y * 0.68f), mortar, 1.2f);
            DrawLine(new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + 5), new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + rect.Size.Y * 0.38f), mortar, 1.2f);
            DrawLine(new Vector2(rect.Position.X + rect.Size.X * 0.30f, rect.Position.Y + rect.Size.Y * 0.38f), new Vector2(rect.Position.X + rect.Size.X * 0.30f, rect.Position.Y + rect.Size.Y * 0.68f), mortar, 1.2f);
            DrawLine(new Vector2(rect.Position.X + rect.Size.X * 0.70f, rect.Position.Y + rect.Size.Y * 0.38f), new Vector2(rect.Position.X + rect.Size.X * 0.70f, rect.Position.Y + rect.Size.Y * 0.68f), mortar, 1.2f);
        }
        else
        {
            var band = new Color(0.95f, 0.85f, 0.61f, 0.65f);
            DrawLine(new Vector2(rect.Position.X + 6, rect.Position.Y + rect.Size.Y * 0.5f), new Vector2(rect.End.X - 6, rect.Position.Y + rect.Size.Y * 0.5f), band, 1.4f);
            DrawCircle(new Vector2(rect.Position.X + 9, rect.Position.Y + 9), 2.2f, band);
            DrawCircle(new Vector2(rect.End.X - 9, rect.Position.Y + 9), 2.2f, band);
            DrawCircle(new Vector2(rect.Position.X + 9, rect.End.Y - 9), 2.2f, band);
            DrawCircle(new Vector2(rect.End.X - 9, rect.End.Y - 9), 2.2f, band);
        }
    }

    private void DrawSpear(BuildDef def, Rect2 rect, bool garrisonBonus)
    {
        DrawStyleBox(GetStyle("spear-base", () => UiKit.Flat(Palette.TealLight, Palette.Hex("76A9A6"), 8, 1, 0, 0)), rect);
        var center = rect.Position + rect.Size * 0.5f;
        var soldier = Palette.Hex("2B5668");
        var gold = Palette.Gold;
        var offsets = new[]
        {
            new Vector2(-9, 8),
            new Vector2(0, 12),
            new Vector2(9, 7),
        };
        foreach (var offset in offsets)
        {
            var feet = center + offset;
            DrawLine(feet + new Vector2(-2, -15), feet + new Vector2(4, -1), gold, 2.0f, true);
            DrawCircle(feet + new Vector2(3, -17), 2.2f, Palette.Hex("F0D49D"));
            DrawCircle(feet + new Vector2(0, -8), 4.0f, soldier);
            DrawRect(new Rect2(feet.X - 3.5f, feet.Y - 4, 7, 7), soldier);
        }

        if (garrisonBonus)
        {
            var badge = new Vector2(rect.Position.X + 8, rect.Position.Y + 8);
            DrawCircle(badge, 5.5f, Palette.Gold);
            DrawCircle(badge, 2.2f, Palette.PanelWhite);
        }
    }

    private void DrawArcher(BuildDef def, Rect2 rect)
    {
        DrawStyleBox(GetStyle("archer-base", () => UiKit.Flat(Palette.Hex("DDE9F1"), Palette.Hex("9DB7CA"), 8, 1, 0, 0)), rect);
        var center = rect.Position + rect.Size * 0.5f;
        var timber = Palette.Hex("31566A");
        var gold = Palette.Gold;
        // A small mounted crossbow: stock, bow arc and string.
        DrawLine(center + new Vector2(-11, 7), center + new Vector2(10, -7), timber, 3.0f, true);
        DrawArc(center + new Vector2(1, 0), 11.5f, -1.05f, 1.05f, 20, gold, 2.4f, true);
        DrawLine(center + new Vector2(5, -10), center + new Vector2(5, 10), Palette.Hex("A9BBC8"), 1.1f, true);
        DrawLine(center + new Vector2(10, -7), center + new Vector2(15, -9), Palette.Coral, 2.0f, true);
        if (def.SiegeDamageMultiplierBp > 10000)
        {
            DrawCircle(center + new Vector2(-11, -11), 2.6f, Palette.Coral);
        }
    }

    private void DrawEnemy(EnemySnapshot enemy, EnemyDef def, int snapshotTick)
    {
        var center = EnemyCenter(enemy);
        var radius = def.IsBoss ? 16f : 10.5f;
        if (snapshotTick - enemy.LastAttackTick <= 2)
        {
            DrawCircle(center, radius + 5.0f, new Color(Palette.Enemy.R, Palette.Enemy.G, Palette.Enemy.B, 0.22f));
        }
        // Short weapon stroke pointing left (toward the center city).
        DrawLine(center + new Vector2(-radius - 10, -4), center + new Vector2(-radius + 3, 4), Palette.EnemyDark, 2.3f, true);
        DrawCircle(center, radius, Palette.Enemy);
        DrawCircle(center, radius, Palette.EnemyDark, false, 2.0f, true);
        // Helmet crest arc and a tiny eye glint.
        DrawArc(center + new Vector2(0, -2), radius * 0.64f, Mathf.Pi * 0.08f, Mathf.Pi * 0.92f, 16, Palette.Hex("4B1F1B"), 3.0f, true);
        DrawCircle(center + new Vector2(-3.5f, -1), 1.7f, Palette.Hex("F6D7A7"));
        DrawHealthBar(new Vector2(center.X - 13, center.Y - radius - 9), 26, enemy.Hp, enemy.MaxHp, Palette.Hex("F4C36A"));
    }

    private Vector2 EnemyCenter(EnemySnapshot enemy)
    {
        var jitter = new Vector2(
            ((enemy.Id % 4) - 1.5f) * 4.0f,
            ((enemy.Id / 4) % 3 - 1.0f) * 4.5f);
        return new Vector2(
            (float)(enemy.VisualX + 0.5) * CellSize,
            (float)(enemy.VisualY + 0.5) * CellSize) + jitter;
    }

    private void DrawHealthBar(Vector2 topLeft, float width, int hp, int maxHp, Color fill)
    {
        var ratio = maxHp <= 0 ? 0f : Mathf.Clamp((float)hp / maxHp, 0f, 1f);
        DrawRect(new Rect2(topLeft.X - 1, topLeft.Y - 1, width + 2, 6), new Color(0.08f, 0.12f, 0.15f, 0.78f));
        if (ratio > 0)
            DrawRect(new Rect2(topLeft.X, topLeft.Y, width * ratio, 4), fill);
    }

    private Vector2 CellCenter(GridPos cell) =>
        new((cell.X + 0.5f) * CellSize, (cell.Y + 0.5f) * CellSize);

    private Dictionary<GridPos, Placement> BuildPrepOccupancy()
    {
        var result = new Dictionary<GridPos, Placement>();
        foreach (var placement in PrepPlacements)
            result[new GridPos(placement.X, placement.Y)] = placement;
        return result;
    }

    private IReadOnlyList<string> GetEntryNames()
    {
        if (EntryPointNames.Count > 0)
            return EntryPointNames;
        return string.IsNullOrWhiteSpace(EntryPointName)
            ? Array.Empty<string>()
            : new[] { EntryPointName };
    }

    private static string EntryLabel(string name) => name switch
    {
        "right" => "右入口",
        "left" => "左入口",
        "top" => "上入口",
        "bottom" => "下入口",
        _ => "入口",
    };

    private int GetPrepSpent()
    {
        if (Config is null)
            return 0;
        var spent = 0;
        foreach (var placement in PrepPlacements)
        {
            if (Config.Builds.TryGetValue(placement.BlueprintId, out var def))
                spent += def.DeploymentCost;
        }
        return spent;
    }

    private BuildDef? GetSelectedBlueprint()
    {
        if (Config is null || SelectedBlueprintId is null)
            return null;
        return Config.Builds.TryGetValue(SelectedBlueprintId, out var def) ? def : null;
    }

    private StyleBoxFlat GetStyle(string key, Func<StyleBoxFlat> factory)
    {
        if (_styleCache.TryGetValue(key, out var style))
            return style;
        style = factory();
        _styleCache[key] = style;
        return style;
    }
}
