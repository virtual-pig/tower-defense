using Godot;
using TowerDefense.Sim.Core;

namespace TowerDefense.Game;

/// <summary>
/// Presentation-only pixel-art renderer.  It reads the same BattleSnapshot as
/// the original vector view and never mutates simulation state.
/// </summary>
public partial class ArenaView
{
    private sealed class PixelFloater
    {
        public Vector2 Position;
        public string Text = string.Empty;
        public Color Color;
        public float Life;
        public float TotalLife;
        public int FontSize;
    }

    private sealed class PixelParticle
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Life;
        public float TotalLife;
        public float Size;
        public Color Color;
        public float Gravity;
    }

    private enum PixelShotKind
    {
        Arrow,
        Slash,
        Fire,
    }

    private sealed class PixelShot
    {
        public Vector2 From;
        public Vector2 To;
        public float Life;
        public float TotalLife;
        public PixelShotKind Kind;
        public Color Color;
    }

    private readonly List<PixelFloater> _pixelFloaters = new();
    private readonly List<PixelParticle> _pixelParticles = new();
    private readonly List<PixelShot> _pixelShots = new();
    private readonly Dictionary<int, int> _pixelDefenderHp = new();
    private readonly Dictionary<int, GridPos> _pixelDefenderCell = new();
    private readonly Dictionary<int, int> _pixelDefenderLastAttack = new();
    private readonly Dictionary<int, double> _pixelDefenderFlash = new();
    private readonly Dictionary<int, int> _pixelEnemyHp = new();
    private readonly Dictionary<int, int> _pixelEnemyLastAttack = new();
    private readonly Dictionary<int, GridPos> _pixelEnemyCell = new();
    private readonly Dictionary<int, Vector2> _pixelEnemyPosition = new();
    private readonly Dictionary<int, string> _pixelEnemyFacing = new();
    private readonly Dictionary<int, double> _pixelEnemyFlash = new();
    private readonly Random _pixelRandom = new(20261227);

    private double _pixelClock;
    private double _pixelRedrawAccumulator;
    private double _pixelBaseFlashUntil;
    private int _pixelBaseHpBefore = -1;
    private string _pixelLastPhase = string.Empty;
    private bool _pixelBattleBaselineReady;
    private int _pixelLastSnapshotTick = -1;

    private static readonly (int X, int Y, string Texture, float Scale)[] PixelTrees =
    {
        (0, 0, "tree_broad", 1.5f), (0, 1, "tree_small", 1.5f), (1, 0, "tree_pine", 1.5f),
        (15, 0, "tree_round", 1.5f), (16, 0, "tree_pine", 1.5f), (16, 1, "tree_small", 1.5f),
        (0, 15, "tree_broad", 1.5f), (1, 16, "tree_pine", 1.5f), (0, 16, "tree_round", 1.5f),
        (16, 15, "tree_pine", 1.5f), (16, 16, "tree_broad", 1.5f), (15, 16, "tree_small", 1.5f),
        (1, 15, "tree_small", 1.5f), (14, 16, "tree_round", 1.5f),
    };

    private static readonly (int X, int Y)[] PixelRocks =
    {
        (2, 16), (14, 16), (1, 3), (4, 0), (16, 3), (2, 13), (15, 12),
    };

    private static readonly (int X, int Y)[] PixelFlowers =
    {
        (0, 4), (0, 11), (16, 4), (16, 12), (3, 1), (13, 1), (3, 14), (13, 14),
    };

    private static readonly (int X, int Y)[] PixelBarrels =
    {
        (15, 3), (2, 8), (12, 15),
    };

    private static readonly (int X, int Y)[] PixelCrates =
    {
        (15, 4), (2, 9),
    };

    // ------------------------------------------------------------------
    // Per-frame animation and effect bookkeeping
    // ------------------------------------------------------------------
    private void ProcessPixelFrame(double delta)
    {
        _pixelClock += delta;

        if (Phase == "prep")
        {
            if (_pixelLastPhase != "prep")
                ResetPixelEffects();
            _pixelLastPhase = "prep";
            _pixelRedrawAccumulator += delta;
            if (_pixelRedrawAccumulator >= 1.0 / 12.0)
            {
                _pixelRedrawAccumulator = 0;
                QueueRedraw();
            }
            UpdatePixelEffects(delta);
            return;
        }

        if (Phase == "battle")
        {
            if (_pixelLastPhase != "battle")
            {
                ResetPixelEffects();
                _pixelLastPhase = "battle";
            }

            var snapshot = Snapshot;
            if (snapshot is not null && snapshot.Tick != _pixelLastSnapshotTick)
            {
                if (_pixelBattleBaselineReady)
                    DetectPixelEvents(snapshot);
                else
                {
                    SeedPixelBaseline(snapshot);
                    _pixelBattleBaselineReady = true;
                }
                _pixelLastSnapshotTick = snapshot.Tick;
            }
        }
        else if (Phase == "result")
        {
            if (_pixelLastPhase != "result")
            {
                _pixelLastPhase = "result";
                var snapshot = Snapshot;
                if (snapshot is not null && _pixelBattleBaselineReady && snapshot.Tick != _pixelLastSnapshotTick)
                {
                    DetectPixelEvents(snapshot);
                    _pixelLastSnapshotTick = snapshot.Tick;
                }
            }
        }

        UpdatePixelEffects(delta);
        if (Phase == "result" && HasPixelEffects)
            QueueRedraw();
    }

    private bool HasPixelEffects =>
        _pixelFloaters.Count > 0 || _pixelParticles.Count > 0 || _pixelShots.Count > 0;

    private void ResetPixelEffects()
    {
        _pixelFloaters.Clear();
        _pixelParticles.Clear();
        _pixelShots.Clear();
        _pixelDefenderHp.Clear();
        _pixelDefenderCell.Clear();
        _pixelDefenderLastAttack.Clear();
        _pixelDefenderFlash.Clear();
        _pixelEnemyHp.Clear();
        _pixelEnemyLastAttack.Clear();
        _pixelEnemyCell.Clear();
        _pixelEnemyPosition.Clear();
        _pixelEnemyFacing.Clear();
        _pixelEnemyFlash.Clear();
        _pixelBaseHpBefore = -1;
        _pixelBaseFlashUntil = 0;
        _pixelBattleBaselineReady = false;
        _pixelLastSnapshotTick = -1;
    }

    private void SeedPixelBaseline(BattleSnapshot snapshot)
    {
        _pixelDefenderHp.Clear();
        _pixelDefenderCell.Clear();
        _pixelDefenderLastAttack.Clear();
        foreach (var defender in snapshot.Defenders)
        {
            _pixelDefenderHp[defender.Id] = defender.Hp;
            _pixelDefenderCell[defender.Id] = new GridPos(defender.X, defender.Y);
            _pixelDefenderLastAttack[defender.Id] = defender.LastAttackTick;
        }

        _pixelEnemyHp.Clear();
        _pixelEnemyLastAttack.Clear();
        _pixelEnemyCell.Clear();
        _pixelEnemyPosition.Clear();
        _pixelEnemyFacing.Clear();
        foreach (var enemy in snapshot.Enemies)
        {
            _pixelEnemyHp[enemy.Id] = enemy.Hp;
            _pixelEnemyLastAttack[enemy.Id] = enemy.LastAttackTick;
            _pixelEnemyCell[enemy.Id] = new GridPos(enemy.X, enemy.Y);
            _pixelEnemyPosition[enemy.Id] = PixelEnemyCenter(enemy);
            _pixelEnemyFacing[enemy.Id] = "S";
        }
        _pixelBaseHpBefore = snapshot.BaseHp;
    }

    private void DetectPixelEvents(BattleSnapshot snapshot)
    {
        var currentDefenders = new HashSet<int>();
        var defenderPositions = new Dictionary<int, GridPos>();
        foreach (var defender in snapshot.Defenders)
        {
            currentDefenders.Add(defender.Id);
            var cell = new GridPos(defender.X, defender.Y);
            defenderPositions[defender.Id] = cell;
            var center = CellCenter(cell);

            if (_pixelDefenderHp.TryGetValue(defender.Id, out var oldHp) && defender.Hp < oldHp)
            {
                var damage = oldHp - defender.Hp;
                SpawnFloater(center + new Vector2(0, -22), $"-{damage}", Palette.Hex("FFE38A"), 12);
                SpawnHitParticles(center + new Vector2(0, 2), damage, Palette.Hex("F4D477"));
                _pixelDefenderFlash[defender.Id] = _pixelClock + 0.13;
            }

            if (_pixelDefenderLastAttack.TryGetValue(defender.Id, out var oldAttack)
                && defender.LastAttackTick > oldAttack
                && defender.LastAttackTick >= 0
                && defender.TargetEnemyId is int targetId)
            {
                var target = FindEnemy(snapshot, targetId);
                if (target is not null)
                    SpawnDefenderAttack(snapshot, defender, target);
            }

            _pixelDefenderHp[defender.Id] = defender.Hp;
            _pixelDefenderCell[defender.Id] = cell;
            _pixelDefenderLastAttack[defender.Id] = defender.LastAttackTick;
        }

        // Defenders removed from the snapshot were destroyed this frame.
        foreach (var id in _pixelDefenderHp.Keys.Where(id => !currentDefenders.Contains(id)).ToArray())
        {
            if (_pixelDefenderCell.TryGetValue(id, out var cell))
            {
                SpawnDestroyedDefenderBurst(CellCenter(cell));
                _pixelDefenderCell.Remove(id);
            }
            _pixelDefenderHp.Remove(id);
            _pixelDefenderLastAttack.Remove(id);
            _pixelDefenderFlash.Remove(id);
        }

        var currentEnemies = new HashSet<int>();
        foreach (var enemy in snapshot.Enemies)
        {
            currentEnemies.Add(enemy.Id);
            var center = PixelEnemyCenter(enemy);
            var cell = new GridPos(enemy.X, enemy.Y);

            if (_pixelEnemyHp.TryGetValue(enemy.Id, out var oldHp) && enemy.Hp < oldHp)
            {
                var damage = oldHp - enemy.Hp;
                SpawnFloater(center + new Vector2(0, -24), $"-{damage}", Palette.Hex("FFE38A"), 12);
                SpawnHitParticles(center + new Vector2(0, 4), damage, Palette.Hex("9DD85A"));
                _pixelEnemyFlash[enemy.Id] = _pixelClock + 0.13;
            }

            if (_pixelEnemyLastAttack.TryGetValue(enemy.Id, out var oldAttack)
                && enemy.LastAttackTick > oldAttack
                && enemy.LastAttackTick >= 0)
            {
                SpawnEnemyAttack(snapshot, enemy, defenderPositions);
            }

            if (_pixelEnemyCell.TryGetValue(enemy.Id, out var oldCell) && oldCell != cell)
            {
                var dx = cell.X - oldCell.X;
                var dy = cell.Y - oldCell.Y;
                if (Math.Abs(dx) >= Math.Abs(dy) && dx != 0)
                    _pixelEnemyFacing[enemy.Id] = "S";
                else if (dy > 0)
                    _pixelEnemyFacing[enemy.Id] = "D";
                else if (dy < 0)
                    _pixelEnemyFacing[enemy.Id] = "U";
            }

            _pixelEnemyHp[enemy.Id] = enemy.Hp;
            _pixelEnemyLastAttack[enemy.Id] = enemy.LastAttackTick;
            _pixelEnemyCell[enemy.Id] = cell;
            _pixelEnemyPosition[enemy.Id] = center;
        }

        foreach (var id in _pixelEnemyHp.Keys.Where(id => !currentEnemies.Contains(id)).ToArray())
        {
            if (_pixelEnemyPosition.TryGetValue(id, out var position))
                SpawnEnemyDeathBurst(position);
            _pixelEnemyHp.Remove(id);
            _pixelEnemyLastAttack.Remove(id);
            _pixelEnemyCell.Remove(id);
            _pixelEnemyPosition.Remove(id);
            _pixelEnemyFacing.Remove(id);
            _pixelEnemyFlash.Remove(id);
        }

        if (snapshot.BaseHp < _pixelBaseHpBefore)
        {
            var damage = _pixelBaseHpBefore - snapshot.BaseHp;
            var baseCenter = BasePixelCenter();
            SpawnFloater(baseCenter + new Vector2(0, -68), $"-{damage}", Palette.Hex("B4F8FF"), 18);
            SpawnHitParticles(baseCenter + new Vector2(0, -10), Mathf.Clamp(damage, 4, 14), Palette.Hex("88E9FF"));
            _pixelBaseFlashUntil = _pixelClock + 0.18;
        }
        _pixelBaseHpBefore = snapshot.BaseHp;
    }

    private static EnemySnapshot? FindEnemy(BattleSnapshot snapshot, int id)
    {
        foreach (var enemy in snapshot.Enemies)
        {
            if (enemy.Id == id)
                return enemy;
        }
        return null;
    }

    private void SpawnDefenderAttack(BattleSnapshot snapshot, DefenderSnapshot defender, EnemySnapshot target)
    {
        var from = new Vector2(
            (defender.X + 0.5f) * CellSize,
            (defender.Y + 1) * CellSize - (defender.Kind == BuildKind.Archer ? 48f : 28f));
        var to = PixelEnemyCenter(target) + new Vector2(0, -4);

        if (defender.Kind == BuildKind.Archer)
        {
            AddPixelShot(from, to, PixelShotKind.Arrow, 0.21f, Palette.Hex("FFE29A"));
        }
        else
        {
            AddPixelShot(to, to, PixelShotKind.Slash, 0.14f, Palette.Hex("FFF0BE"));
        }
    }

    private void SpawnEnemyAttack(
        BattleSnapshot snapshot,
        EnemySnapshot enemy,
        Dictionary<int, GridPos> defenderPositions)
    {
        Vector2 target;
        if (enemy.TargetDefenderId is int defenderId && defenderPositions.TryGetValue(defenderId, out var cell))
            target = CellCenter(cell);
        else if (enemy.AttackingBase)
            target = BasePixelCenter() + new Vector2(0, 6);
        else
            return;

        var isFire = Config is not null
            && Config.EnemiesById.TryGetValue(enemy.EnemyId, out var def)
            && def.DamageType == "fire";
        if (isFire)
            AddPixelShot(PixelEnemyCenter(enemy) + new Vector2(0, -10), target, PixelShotKind.Fire, 0.24f, Palette.Hex("FFB24B"));
        else
            AddPixelShot(target, target, PixelShotKind.Slash, 0.14f, Palette.Hex("FF9A71"));
    }

    private void AddPixelShot(Vector2 from, Vector2 to, PixelShotKind kind, float life, Color color)
    {
        _pixelShots.Add(new PixelShot
        {
            From = from,
            To = to,
            Kind = kind,
            Life = life,
            TotalLife = life,
            Color = color,
        });
    }

    private void SpawnHitParticles(Vector2 center, int damage, Color color)
    {
        var count = Mathf.Clamp(3 + damage / 14, 3, 10);
        for (var i = 0; i < count; i++)
        {
            var angle = (float)(_pixelRandom.NextDouble() * Mathf.Tau);
            var speed = 35f + (float)_pixelRandom.NextDouble() * 95f;
            _pixelParticles.Add(new PixelParticle
            {
                Position = center + new Vector2(
                    (float)(_pixelRandom.NextDouble() - 0.5) * 12f,
                    (float)(_pixelRandom.NextDouble() - 0.5) * 10f),
                Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed + new Vector2(0, -22f),
                Life = 0.28f + (float)_pixelRandom.NextDouble() * 0.30f,
                TotalLife = 0.58f,
                Size = 2f + (float)_pixelRandom.NextDouble() * 2.5f,
                Color = color,
                Gravity = 160f,
            });
        }
    }

    private void SpawnDestroyedDefenderBurst(Vector2 center)
    {
        for (var i = 0; i < 12; i++)
        {
            _pixelParticles.Add(new PixelParticle
            {
                Position = center + new Vector2(
                    (float)(_pixelRandom.NextDouble() - 0.5) * 34f,
                    (float)(_pixelRandom.NextDouble() - 0.5) * 28f),
                Velocity = new Vector2(
                    (float)(_pixelRandom.NextDouble() - 0.5) * 160f,
                    -30f - (float)_pixelRandom.NextDouble() * 120f),
                Life = 0.45f + (float)_pixelRandom.NextDouble() * 0.35f,
                TotalLife = 0.80f,
                Size = 2f + (float)_pixelRandom.NextDouble() * 4f,
                Color = i % 2 == 0 ? Palette.Hex("C3A170") : Palette.Hex("7B8799"),
                Gravity = 240f,
            });
        }
    }

    private void SpawnEnemyDeathBurst(Vector2 center)
    {
        for (var i = 0; i < 9; i++)
        {
            _pixelParticles.Add(new PixelParticle
            {
                Position = center + new Vector2(
                    (float)(_pixelRandom.NextDouble() - 0.5) * 26f,
                    (float)(_pixelRandom.NextDouble() - 0.5) * 22f),
                Velocity = new Vector2(
                    (float)(_pixelRandom.NextDouble() - 0.5) * 120f,
                    -25f - (float)_pixelRandom.NextDouble() * 95f),
                Life = 0.32f + (float)_pixelRandom.NextDouble() * 0.28f,
                TotalLife = 0.60f,
                Size = 2f + (float)_pixelRandom.NextDouble() * 3f,
                Color = i % 3 == 0 ? Palette.Hex("D2703D") : Palette.Hex("99C95A"),
                Gravity = 220f,
            });
        }
    }

    private void SpawnFloater(Vector2 position, string text, Color color, int fontSize)
    {
        if (_pixelFloaters.Count >= 28)
            _pixelFloaters.RemoveAt(0);
        _pixelFloaters.Add(new PixelFloater
        {
            Position = position,
            Text = text,
            Color = color,
            Life = 0.72f,
            TotalLife = 0.72f,
            FontSize = fontSize,
        });
    }

    private void UpdatePixelEffects(double delta)
    {
        for (var i = _pixelParticles.Count - 1; i >= 0; i--)
        {
            var particle = _pixelParticles[i];
            particle.Life -= (float)delta;
            if (particle.Life <= 0)
            {
                _pixelParticles.RemoveAt(i);
                continue;
            }
            particle.Velocity += new Vector2(0, particle.Gravity * (float)delta);
            particle.Position += particle.Velocity * (float)delta;
        }

        for (var i = _pixelFloaters.Count - 1; i >= 0; i--)
        {
            var floater = _pixelFloaters[i];
            floater.Life -= (float)delta;
            if (floater.Life <= 0)
            {
                _pixelFloaters.RemoveAt(i);
                continue;
            }
            floater.Position += new Vector2(0, -24f * (float)delta);
        }

        for (var i = _pixelShots.Count - 1; i >= 0; i--)
        {
            var shot = _pixelShots[i];
            shot.Life -= (float)delta;
            if (shot.Life <= 0)
                _pixelShots.RemoveAt(i);
        }

        if (_pixelDefenderFlash.Count > 0)
        {
            foreach (var pair in _pixelDefenderFlash.ToArray())
                if (pair.Value <= _pixelClock)
                    _pixelDefenderFlash.Remove(pair.Key);
        }
        if (_pixelEnemyFlash.Count > 0)
        {
            foreach (var pair in _pixelEnemyFlash.ToArray())
                if (pair.Value <= _pixelClock)
                    _pixelEnemyFlash.Remove(pair.Key);
        }
    }

    // ------------------------------------------------------------------
    // Board composition
    // ------------------------------------------------------------------
    private void DrawPixelScene()
    {
        if (PixelArt is null || Map is null || Config is null)
            return;

        DrawRect(new Rect2(0, 0, BoardPixels, BoardPixels), Palette.Hex("14251B"));
        var roadCells = BuildPixelRoadCells();
        DrawPixelGround(roadCells);
        if (Phase == "prep")
        {
            DrawPixelGrid();
            DrawPixelRangePreview();
        }
        DrawPixelDecorations(roadCells);
        if (Phase == "prep")
            DrawPixelEntryMarker();
        DrawPixelBase();
        DrawPixelCombatants();
        DrawPixelShots();
        DrawPixelHealthBars();
        DrawPixelParticles();
        DrawPixelFloaters();
        DrawPixelFrame();
        if (Phase == "prep")
            DrawPixelHover();
    }

    private void DrawPixelGround(HashSet<GridPos> roadCells)
    {
        for (var y = 0; y < Map!.Height; y++)
        {
            for (var x = 0; x < Map.Width; x++)
            {
                string tileName;
                if (x >= 6 && x <= 10 && y >= 6 && y <= 10)
                    tileName = "ground_stone_" + ((x * 5 + y * 3) & 3);
                else if (roadCells.Contains(new GridPos(x, y)))
                    tileName = "ground_dirt_" + ((x * 3 + y) & 1);
                else
                {
                    var pick = (x * 37 + y * 17 + x * y * 3) % 11;
                    tileName = pick <= 5 ? "ground_grass_3" : "ground_grass_" + ((x * 2 + y * 3 + pick) % 3);
                }

                var texture = PixelArt!.Get(tileName);
                var rect = new Rect2(x * CellSize, y * CellSize, CellSize, CellSize);
                if (texture is not null)
                    DrawTextureRect(texture, rect, false);
                else
                    DrawRect(rect, Palette.BoardLight);
            }
        }

        // Shaded dirt shoulders wherever a lane touches grass, for every active gate.
        var roadEdge = new Color(0.23f, 0.14f, 0.07f, 0.42f);
        foreach (var cell in roadCells)
        {
            var x = cell.X;
            var y = cell.Y;
            if (!roadCells.Contains(new GridPos(x, y - 1)))
                DrawRect(new Rect2(x * CellSize, y * CellSize, CellSize, 2), roadEdge);
            if (!roadCells.Contains(new GridPos(x, y + 1)))
                DrawRect(new Rect2(x * CellSize, (y + 1) * CellSize - 2, CellSize, 2), roadEdge);
            if (!roadCells.Contains(new GridPos(x - 1, y)))
                DrawRect(new Rect2(x * CellSize, y * CellSize, 2, CellSize), roadEdge);
            if (!roadCells.Contains(new GridPos(x + 1, y)))
                DrawRect(new Rect2((x + 1) * CellSize - 2, y * CellSize, 2, CellSize), roadEdge);
        }

        // The stone courtyard gets a dark, squared-off rim.
        var courtyard = new Rect2(6 * CellSize, 6 * CellSize, 5 * CellSize, 5 * CellSize);
        DrawRect(courtyard, new Color(0.09f, 0.12f, 0.15f, 0.72f), false, 3f);
        DrawRect(courtyard.Grow(-3f), new Color(0.72f, 0.63f, 0.48f, 0.35f), false, 1f);
    }

    /// <summary>
    /// Straight dirt approach for every effective entry of the current stage:
    /// from the border to the edge of the central stone courtyard.
    /// </summary>
    private HashSet<GridPos> BuildPixelRoadCells()
    {
        var roads = new HashSet<GridPos>();
        if (Map is null)
            return roads;

        var minX = Math.Max(0, Map.BaseXMin - 1);
        var maxX = Math.Min(Map.Width - 1, Map.BaseXMax + 1);
        var minY = Math.Max(0, Map.BaseYMin - 1);
        var maxY = Math.Min(Map.Height - 1, Map.BaseYMax + 1);
        foreach (var name in GetEntryNames())
        {
            var entry = Map.GetEntryPoint(name);
            var x = entry.X;
            var y = entry.Y;
            var guard = 0;
            while (guard++ < Map.Width + Map.Height)
            {
                if (x >= minX && x <= maxX && y >= minY && y <= maxY)
                    break;
                if (Map.IsBaseCell(new GridPos(x, y)))
                    break;
                roads.Add(new GridPos(x, y));
                if (x < minX)
                    x++;
                else if (x > maxX)
                    x--;
                else if (y < minY)
                    y++;
                else if (y > maxY)
                    y--;
                else
                    break;
            }
        }
        return roads;
    }

    private void DrawPixelGrid()
    {
        var line = new Color(0.04f, 0.10f, 0.06f, 0.20f);
        for (var i = 0; i <= Map!.Width; i++)
        {
            DrawLine(new Vector2(i * CellSize, 0), new Vector2(i * CellSize, BoardPixels), line, 1f, false);
            DrawLine(new Vector2(0, i * CellSize), new Vector2(BoardPixels, i * CellSize), line, 1f, false);
        }
    }

    private void DrawPixelDecorations(HashSet<GridPos> roadCells)
    {
        foreach (var tree in PixelTrees)
        {
            if (roadCells.Contains(new GridPos(tree.X, tree.Y)))
                continue;
            var texture = PixelArt!.Get(tree.Texture);
            if (texture is null)
                continue;
            var centerX = (tree.X + 0.5f) * CellSize;
            var bottom = Mathf.Min((tree.Y + 1) * CellSize + 20f, BoardPixels - 2f);
            DrawPixelShadow(new Vector2(centerX + 3f, bottom - 8f), 21f * tree.Scale, 7f, 0.44f);
            DrawPixelTexture(texture, centerX, bottom, texture.GetWidth() * tree.Scale, texture.GetHeight() * tree.Scale);
        }

        foreach (var rock in PixelRocks)
        {
            if (roadCells.Contains(new GridPos(rock.X, rock.Y)))
                continue;
            var texture = PixelArt!.Get("rock");
            if (texture is null)
                continue;
            var bottom = Mathf.Min((rock.Y + 1) * CellSize + 18f, BoardPixels - 4f);
            DrawPixelTexture(texture, (rock.X + 0.5f) * CellSize, bottom, 36f, 36f);
        }

        foreach (var flower in PixelFlowers)
        {
            if (roadCells.Contains(new GridPos(flower.X, flower.Y)))
                continue;
            var texture = PixelArt!.Get("flowers");
            if (texture is null)
                continue;
            var center = new Vector2((flower.X + 0.5f) * CellSize, (flower.Y + 0.5f) * CellSize + 8f);
            DrawTextureRect(texture, new Rect2(center.X - 35f, center.Y - 10f, 70f, 18f), false);
        }

        foreach (var barrel in PixelBarrels)
        {
            if (roadCells.Contains(new GridPos(barrel.X, barrel.Y)))
                continue;
            var texture = PixelArt!.Get("barrel");
            if (texture is null)
                continue;
            var bottom = Mathf.Min((barrel.Y + 1) * CellSize + 16f, BoardPixels - 3f);
            DrawPixelShadow(new Vector2((barrel.X + 0.5f) * CellSize + 2f, bottom - 3f), 13f, 4f, 0.35f);
            DrawPixelTexture(texture, (barrel.X + 0.5f) * CellSize, bottom, 26f, 34f);
        }

        foreach (var crate in PixelCrates)
        {
            if (roadCells.Contains(new GridPos(crate.X, crate.Y)))
                continue;
            var texture = PixelArt!.Get("crate");
            if (texture is null)
                continue;
            var bottom = Mathf.Min((crate.Y + 1) * CellSize + 14f, BoardPixels - 3f);
            DrawPixelShadow(new Vector2((crate.X + 0.5f) * CellSize + 2f, bottom - 3f), 13f, 4f, 0.35f);
            DrawPixelTexture(texture, (crate.X + 0.5f) * CellSize, bottom, 28f, 28f);
        }
    }

    private void DrawPixelRangePreview()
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
        DrawCircle(center, radius, new Color(Palette.Teal.R, Palette.Teal.G, Palette.Teal.B, 0.11f));
        DrawArc(center, radius, 0, Mathf.Tau, 64, new Color(Palette.GoldLight.R, Palette.GoldLight.G, Palette.GoldLight.B, 0.70f), 2.0f, false);
        if (selected.MinRangeMilliCells > 0)
        {
            var innerRadius = selected.MinRangeMilliCells / 1000f * CellSize;
            DrawArc(center, innerRadius, 0, Mathf.Tau, 48, new Color(Palette.Coral.R, Palette.Coral.G, Palette.Coral.B, 0.62f), 1.5f, false);
        }
    }

    private void DrawPixelEntryMarker()
    {
        if (Map is null)
            return;
        var pulse = 0.70f + 0.30f * (0.5f + 0.5f * Mathf.Sin((float)_pixelClock * 4.2f));
        var orange = new Color(0.94f, 0.37f, 0.20f, pulse);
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
            var perpendicular = new Vector2(-dir.Y, dir.X);
            for (var i = 0; i < 2; i++)
            {
                var shift = i * 15f;
                var start = center - dir * (16f + shift);
                var tip = center + dir * (6f + shift);
                DrawLine(start, tip, orange, 4f, false);
                DrawColoredPolygon(new[]
                {
                    tip + dir * 9f,
                    tip - dir * 3f + perpendicular * 7f,
                    tip - dir * 3f - perpendicular * 7f,
                }, orange);
            }

            if (UiFont is not null)
            {
                var label = EntryLabel(entryName);
                var offsetX = entry.X == 0 ? 28f : entry.X == Map.Width - 1 ? -28f : 0f;
                var textPos = new Vector2(
                    center.X + offsetX - 40f,
                    entry.Y == 0 ? center.Y + 32f : center.Y - 34f);
                DrawString(UiFont, textPos + new Vector2(1, 2), label, HorizontalAlignment.Center, 80, 12, new Color(0.05f, 0.08f, 0.06f, 0.9f));
                DrawString(UiFont, textPos, label, HorizontalAlignment.Center, 80, 12, Palette.Hex("FFE4B5"));
            }
        }
    }

    private Vector2 BasePixelCenter()
    {
        if (Map is null)
            return Vector2.Zero;
        var x = (Map.BaseXMin + Map.BaseXMax + 1) * 0.5f * CellSize;
        var y = (Map.BaseYMin + Map.BaseYMax + 1) * 0.5f * CellSize;
        return new Vector2(x, y);
    }

    private Rect2 BasePixelRect()
    {
        if (Map is null)
            return default;
        return new Rect2(
            Map.BaseXMin * CellSize,
            Map.BaseYMin * CellSize,
            (Map.BaseXMax - Map.BaseXMin + 1) * CellSize,
            (Map.BaseYMax - Map.BaseYMin + 1) * CellSize);
    }

    private void DrawPixelBase()
    {
        if (PixelArt is null || Map is null)
            return;

        var baseRect = BasePixelRect();
        var center = BasePixelCenter();
        var baseBottom = baseRect.End.Y;

        // Rune ring beneath the crystal and a soft cyan pool of light.
        DrawSetTransform(center + new Vector2(0, 38f), 0f, new Vector2(1f, 0.46f));
        DrawCircle(Vector2.Zero, 68f, new Color(0.24f, 0.78f, 0.94f, 0.14f));
        DrawArc(Vector2.Zero, 66f, 0f, Mathf.Tau, 48, new Color(0.60f, 0.93f, 1f, 0.42f), 2.2f, false);
        DrawArc(Vector2.Zero, 49f, 0f, Mathf.Tau, 40, new Color(0.90f, 0.75f, 0.35f, 0.38f), 1.6f, false);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

        var glow = 0.88f + 0.12f * Mathf.Sin((float)_pixelClock * 2.8f);
        DrawSetTransform(center + new Vector2(0, 4f), 0f, new Vector2(1f, 0.62f));
        DrawCircle(Vector2.Zero, 54f * glow, new Color(0.28f, 0.82f, 1f, 0.20f));
        DrawCircle(Vector2.Zero, 34f * glow, new Color(0.42f, 0.92f, 1f, 0.22f));
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

        var keep = PixelArt.Get("keep");
        if (keep is not null)
            DrawPixelTexture(keep, center.X, baseBottom + 18f, 96f, 168f);

        // Two little torches on the keep corners (4-frame sheet).
        var torch = PixelArt.Get("torch");
        if (torch is not null)
        {
            var torchFrame = (int)(_pixelClock * 8f) & 3;
            DrawPixelSheetFrame(torch, torchFrame, 16, new Rect2(baseRect.Position.X + 9f, baseRect.Position.Y + 92f, 28f, 28f));
            DrawPixelSheetFrame(torch, torchFrame, 16, new Rect2(baseRect.End.X - 37f, baseRect.Position.Y + 92f, 28f, 28f));
        }

        var crystal = PixelArt.Crystal;
        if (crystal is not null)
        {
            var bob = Mathf.Round(Mathf.Sin((float)_pixelClock * 2.3f) * 2f);
            var crystalBottom = center.Y + 30f + bob;
            DrawPixelTexture(crystal, center.X, crystalBottom, 80f, 106f);

            // A bright pixel glint riding the crystal's upper edge.
            var glint = new Color(0.92f, 1f, 1f, 0.65f + 0.25f * Mathf.Sin((float)_pixelClock * 4.6f));
            var glintPos = new Vector2(center.X + 24f, center.Y - 67f + bob);
            DrawLine(glintPos + new Vector2(-4, 0), glintPos + new Vector2(4, 0), glint, 2f, false);
            DrawLine(glintPos + new Vector2(0, -4), glintPos + new Vector2(0, 4), glint, 2f, false);
        }

        if (_pixelClock < _pixelBaseFlashUntil)
            DrawCircle(center + new Vector2(0, -12f), 58f, new Color(1f, 0.78f, 0.68f, 0.12f));
    }

    private void DrawPixelCombatants()
    {
        if (Config is null || PixelArt is null)
            return;

        var items = new List<(float SortY, int Kind, int Id, DefenderSnapshot? Defender, EnemySnapshot? Enemy, Placement? Placement)>();
        if (Phase == "prep")
        {
            foreach (var placement in PrepPlacements)
            {
                if (!Config.Builds.TryGetValue(placement.BlueprintId, out var def))
                    continue;
                var cell = new GridPos(placement.X, placement.Y);
                var sortY = (placement.Y + 1) * CellSize - 2f;
                items.Add((sortY, 0, placement.Y * 100 + placement.X, null, null, placement));
            }
        }
        else
        {
            var snapshot = Snapshot;
            if (snapshot is null)
                return;
            foreach (var defender in snapshot.Defenders)
                items.Add(((defender.Y + 1) * CellSize - 2f, 0, defender.Id, defender, null, null));
            foreach (var enemy in snapshot.Enemies)
            {
                var center = PixelEnemyCenter(enemy);
                items.Add((center.Y + 30f, 1, enemy.Id, null, enemy, null));
            }
        }

        items.Sort((a, b) =>
        {
            var compare = a.SortY.CompareTo(b.SortY);
            if (compare != 0)
                return compare;
            compare = a.Kind.CompareTo(b.Kind);
            return compare != 0 ? compare : a.Id.CompareTo(b.Id);
        });

        foreach (var item in items)
        {
            if (item.Placement is { } placement)
            {
                var def = Config.Builds[placement.BlueprintId];
                DrawPixelDefender(def, new GridPos(placement.X, placement.Y), def.MaxHp, def.MaxHp, false, -9999, -1, (int)(_pixelClock * 20f));
            }
            else if (item.Defender is { } defender)
            {
                var def = Config.Builds[defender.BlueprintId];
                DrawPixelDefender(def, new GridPos(defender.X, defender.Y), defender.Hp, defender.MaxHp, defender.HasGarrisonBonus, defender.LastAttackTick, defender.Id, Snapshot!.Tick);
            }
            else if (item.Enemy is { } enemy)
            {
                DrawPixelEnemy(enemy, Snapshot!.Tick);
            }
        }
    }

    private void DrawPixelDefender(
        BuildDef def,
        GridPos cell,
        int hp,
        int maxHp,
        bool garrisonBonus,
        int lastAttackTick,
        int defenderId,
        int tick)
    {
        var flash = defenderId >= 0
            && _pixelDefenderFlash.TryGetValue(defenderId, out var until)
            && until > _pixelClock;

        switch (def.Kind)
        {
            case BuildKind.Wall:
                DrawPixelWall(def, cell, hp, maxHp, flash);
                break;
            case BuildKind.Spear:
                DrawPixelSpear(def, cell, garrisonBonus, lastAttackTick, defenderId, tick, flash);
                break;
            case BuildKind.Archer:
                DrawPixelArcher(def, cell, lastAttackTick, defenderId, tick, flash);
                break;
        }
    }

    private void DrawPixelWall(BuildDef def, GridPos cell, int hp, int maxHp, bool flash)
    {
        var center = CellCenter(cell);
        var bottom = (cell.Y + 1) * CellSize;
        if (def.Id.Contains("stone", StringComparison.Ordinal))
        {
            var stone = PixelArt!.Get("wall_stone");
            var tint = def.Id.Contains("iron", StringComparison.Ordinal)
                ? new Color(0.68f, 0.80f, 0.92f, 1f)
                : Colors.White;
            var rect = new Rect2(cell.X * CellSize + 1f, cell.Y * CellSize + 1f, CellSize - 2f, CellSize - 2f);
            DrawPixelShadow(new Vector2(center.X + 2f, bottom + 2f), 24f, 7f, 0.34f);
            if (stone is not null)
                DrawTextureRect(stone, rect, false, tint);
            if (flash && stone is not null)
                DrawTextureRect(PixelArt.GetWhite("wall_stone") ?? stone, rect, false, new Color(1, 1, 1, 0.58f));
        }
        else
        {
            var fence = PixelArt!.Get("fence");
            DrawPixelShadow(new Vector2(center.X + 2f, bottom + 3f), 20f, 6f, 0.38f);
            if (fence is not null)
            {
                DrawPixelTexture(fence, center.X, bottom + 2f, 36f, 52f);
                if (flash)
                    DrawPixelTexture(PixelArt.GetWhite("fence") ?? fence, center.X, bottom + 2f, 36f, 52f, new Color(1, 1, 1, 0.62f));
            }
        }

        if (hp < maxHp)
        {
            var damage = 1f - hp / (float)maxHp;
            var crack = new Color(0.12f, 0.09f, 0.07f, 0.78f);
            if (damage > 0.20f)
            {
                DrawLine(center + new Vector2(-6, -16), center + new Vector2(2, -8), crack, 2f, false);
                DrawLine(center + new Vector2(2, -8), center + new Vector2(-3, 2), crack, 2f, false);
            }
            if (damage > 0.48f)
            {
                DrawLine(center + new Vector2(10, -18), center + new Vector2(5, -7), crack, 2f, false);
                DrawLine(center + new Vector2(5, -7), center + new Vector2(12, 4), crack, 2f, false);
            }
            if (damage > 0.72f)
            {
                DrawLine(center + new Vector2(-14, 2), center + new Vector2(-4, 8), crack, 2f, false);
                DrawLine(center + new Vector2(-4, 8), center + new Vector2(-9, 15), crack, 2f, false);
            }
        }
    }

    private void DrawPixelSpear(
        BuildDef def,
        GridPos cell,
        bool garrisonBonus,
        int lastAttackTick,
        int defenderId,
        int tick,
        bool flash)
    {
        var center = CellCenter(cell);
        var bottom = (cell.Y + 1) * CellSize - 2f;
        DrawPixelShadow(new Vector2(center.X + 1f, bottom - 2f), 17f, 5f, 0.38f);

        var stone = def.Id.Contains("stone", StringComparison.Ordinal);
        var prefix = stone ? "spear_stone" : "spear_wood";
        var attacking = lastAttackTick >= 0 && tick - lastAttackTick >= 0 && tick - lastAttackTick < 5;
        var textureName = attacking ? prefix + "_attack" : prefix + "_idle";
        var texture = PixelArt!.Get(textureName);
        if (texture is not null)
        {
            var frame = attacking
                ? Mathf.Clamp(tick - lastAttackTick, 0, 3)
                : (int)(tick / 6f + Math.Abs(defenderId) + cell.X) & 3;
            var rect = new Rect2(center.X - 28f, bottom - 56f, 56f, 56f);
            var source = new Rect2(frame * 32, 0, 32, 32);
            DrawTextureRectRegion(texture, rect, source);
            if (flash)
            {
                var white = PixelArt?.GetWhite(textureName);
                if (white is not null)
                    DrawTextureRectRegion(white, rect, source, new Color(1, 1, 1, 0.62f));
            }
        }

        if (garrisonBonus)
        {
            var shield = PixelArt!.ShieldIcon;
            if (shield is not null)
                DrawTextureRect(shield, new Rect2(CellOrigin(cell).X + 2f, CellOrigin(cell).Y + 2f, 19f, 19f), false);
        }
    }

    private void DrawPixelArcher(
        BuildDef def,
        GridPos cell,
        int lastAttackTick,
        int defenderId,
        int tick,
        bool flash)
    {
        var center = CellCenter(cell);
        var cellBottom = (cell.Y + 1) * CellSize;
        var bottom = cellBottom + 8f;
        DrawPixelShadow(new Vector2(center.X + 2f, cellBottom + 17f), 31f, 11f, 0.40f);

        var stone = def.Id.Contains("stone", StringComparison.Ordinal);
        var towerName = stone ? "tower_stone_idle" : "tower_wood_idle";
        var tower = PixelArt!.Get(towerName);
        if (tower is not null)
        {
            var frames = Math.Max(1, tower.GetWidth() / 70);
            var frame = (int)(_pixelClock * 5f + Math.Abs(defenderId)) % frames;
            var rect = new Rect2(center.X - 35f, bottom - 130f, 70f, 130f);
            var source = new Rect2(frame * 70, 0, 70, 130);
            DrawTextureRectRegion(tower, rect, source);
            if (flash)
            {
                var white = PixelArt.GetWhite(towerName);
                if (white is not null)
                    DrawTextureRectRegion(white, rect, source, new Color(1, 1, 1, 0.58f));
            }
        }

        var attacking = lastAttackTick >= 0 && tick - lastAttackTick >= 0 && tick - lastAttackTick < 6;
        var archerName = attacking ? "archer_attack" : "archer_idle";
        var archer = PixelArt!.Get(archerName);
        if (archer is not null)
        {
            var frames = Math.Max(1, archer.GetWidth() / 48);
            var frame = attacking
                ? Mathf.Clamp(tick - lastAttackTick, 0, frames - 1)
                : (int)(tick / 5f + Math.Abs(defenderId) + cell.X) % frames;
            // Feet rest on the tower's platform, slightly inset from its top.
            var anchorY = bottom - 31f;
            var rect = new Rect2(center.X - 26f, anchorY - 52f, 52f, 52f);
            var source = new Rect2(frame * 48, 0, 48, 48);
            DrawTextureRectRegion(archer, rect, source);
            if (flash)
            {
                var white = PixelArt.GetWhite(archerName);
                if (white is not null)
                    DrawTextureRectRegion(white, rect, source, new Color(1, 1, 1, 0.55f));
            }
        }
    }

    private Vector2 PixelEnemyCenter(EnemySnapshot enemy)
    {
        var jitter = new Vector2(
            ((enemy.Id % 4) - 1.5f) * 4.0f,
            ((enemy.Id / 4) % 3 - 1.0f) * 4.5f);
        return new Vector2(
            (float)(enemy.VisualX + 0.5) * CellSize,
            (float)(enemy.VisualY + 0.5) * CellSize) + jitter;
    }

    private void DrawPixelEnemy(EnemySnapshot enemy, int tick)
    {
        var center = PixelEnemyCenter(enemy);
        var scale = PixelEnemyScale(enemy.EnemyId);
        var relativeScale = scale / 1.667f;
        DrawPixelShadow(new Vector2(center.X, center.Y + 22f), 18f * relativeScale, 7f * relativeScale, 0.42f);

        var facing = _pixelEnemyFacing.TryGetValue(enemy.Id, out var f) ? f.ToLowerInvariant() : "s";
        var attacking = enemy.LastAttackTick >= 0
            && tick - enemy.LastAttackTick >= 0
            && tick - enemy.LastAttackTick < 6;
        var textureName = $"goblin_{facing}_{(attacking ? "attack" : "walk")}";
        var texture = PixelArt!.Get(textureName) ?? PixelArt.Get("goblin_s_walk");
        if (texture is null)
            return;
        var frames = Math.Max(1, texture.GetWidth() / 48);
        var frame = attacking
            ? Mathf.Clamp(tick - enemy.LastAttackTick, 0, frames - 1)
            : (int)(tick / 3f + enemy.Id * 2) % frames;
        var bottom = PixelEnemyBottom(center, scale);
        var size = Mathf.Round(48f * scale);
        var rect = new Rect2(center.X - size * 0.5f, bottom - size, size, size);
        var source = new Rect2(frame * 48, 0, 48, 48);
        DrawTextureRectRegion(texture, rect, source, PixelEnemyTint(enemy.EnemyId));
        if (_pixelEnemyFlash.TryGetValue(enemy.Id, out var until) && until > _pixelClock)
        {
            var white = PixelArt.GetWhite(textureName);
            if (white is not null)
                DrawTextureRectRegion(white, rect, source, new Color(1, 1, 1, 0.65f));
        }

        DrawPixelEnemyAccessory(enemy.EnemyId, center, relativeScale, tick);
    }

    private static float PixelEnemyScale(string enemyId) => enemyId switch
    {
        "shield" => 1.95f,
        "torch" => 1.60f,
        "engineer" => 1.80f,
        "ram" => 1.95f,
        "catapult" => 1.75f,
        "standard_bearer" => 1.72f,
        "boss_vanguard" => 2.15f,
        _ => 1.667f,
    };

    private static Color PixelEnemyTint(string enemyId) => enemyId switch
    {
        "shield" => new Color(0.62f, 0.72f, 0.90f, 1f),
        "torch" => new Color(1.35f, 0.70f, 0.42f, 1f),
        "engineer" => new Color(1.15f, 0.95f, 0.55f, 1f),
        "boss_vanguard" => new Color(0.88f, 0.65f, 0.93f, 1f),
        _ => Colors.White,
    };

    private static float PixelEnemyBottom(Vector2 center, float scale) =>
        center.Y + 38f * scale / 1.667f;

    private void DrawPixelEnemyAccessory(string enemyId, Vector2 center, float relativeScale, int tick)
    {
        switch (enemyId)
        {
            case "shield":
            {
                var shield = PixelArt?.ShieldIcon;
                if (shield is not null)
                {
                    var size = 18f * relativeScale;
                    DrawTextureRect(shield, new Rect2(center.X - 26f * relativeScale, center.Y - 8f, size, size), false);
                }
                break;
            }
            case "torch":
            {
                const float flicker = 2f;
                var x = center.X - 24f * relativeScale;
                var y = center.Y - 2f;
                var wobble = ((tick / 2) & 1) == 0 ? -flicker : flicker;
                DrawRect(new Rect2(x - 4f, y - 13f + wobble, 8f, 15f), new Color(0.94f, 0.28f, 0.10f, 0.95f));
                DrawRect(new Rect2(x - 2f, y - 9f + wobble, 4f, 9f), new Color(1f, 0.72f, 0.20f, 0.95f));
                DrawRect(new Rect2(x - 1f, y - 6f + wobble, 2f, 4f), new Color(1f, 0.94f, 0.62f, 0.95f));
                break;
            }
            case "engineer":
            {
                var handleX = center.X + 16f * relativeScale;
                var top = center.Y - 26f * relativeScale;
                DrawRect(new Rect2(handleX, top, 3f, 16f * relativeScale), new Color(0.43f, 0.29f, 0.16f, 1f));
                DrawRect(new Rect2(handleX - 6f, top - 4f, 15f, 6f), new Color(0.68f, 0.72f, 0.77f, 1f));
                DrawRect(new Rect2(handleX - 7f, top - 2f, 17f, 2f), new Color(0.88f, 0.90f, 0.93f, 1f));
                break;
            }
        }
    }

    // ------------------------------------------------------------------
    // Overlays, bars, shots and pixel particles
    // ------------------------------------------------------------------
    private void DrawPixelHealthBars()
    {
        if (Phase == "prep" || Snapshot is null || Config is null)
            return;

        var snapshot = Snapshot;
        foreach (var defender in snapshot.Defenders)
        {
            if (defender.Hp >= defender.MaxHp)
                continue;
            if (!Config.Builds.TryGetValue(defender.BlueprintId, out var def))
                continue;
            var bottom = (defender.Y + 1) * CellSize;
            var top = def.Kind switch
            {
                BuildKind.Wall => bottom - 58f,
                BuildKind.Spear => bottom - 68f,
                _ => bottom - 110f,
            };
            var width = def.Kind == BuildKind.Archer ? 30f : 32f;
            var color = def.Kind switch
            {
                BuildKind.Wall => def.Id.Contains("stone") ? Palette.Hex("C6CBDA") : Palette.Hex("E3AE63"),
                BuildKind.Spear => Palette.Hex("E8C565"),
                _ => Palette.Hex("90D7E6"),
            };
            DrawPixelBar((defender.X + 0.5f) * CellSize, top, width, defender.Hp / (float)defender.MaxHp, color);
        }

        foreach (var enemy in snapshot.Enemies)
        {
            var center = PixelEnemyCenter(enemy);
            var scale = PixelEnemyScale(enemy.EnemyId);
            var top = PixelEnemyBottom(center, scale) - 48f * scale - 8f;
            var width = 32f + (scale - 1.667f) * 12f;
            DrawPixelBar(center.X, top, width, enemy.Hp / (float)enemy.MaxHp, Palette.Hex("DF5A4D"));
        }

        var baseRect = BasePixelRect();
        DrawPixelBar(baseRect.Position.X + baseRect.Size.X * 0.5f, baseRect.Position.Y - 16f, 78f,
            snapshot.BaseHp / (float)Math.Max(1, snapshot.BaseMaxHp), Palette.Hex("83E2F3"), 5f);
    }

    private void DrawPixelBar(float centerX, float top, float width, float ratio, Color fill, float height = 4f)
    {
        var left = Mathf.Round(centerX - width * 0.5f);
        var y = Mathf.Round(top);
        DrawRect(new Rect2(left - 1f, y - 1f, width + 2f, height + 2f), new Color(0.04f, 0.07f, 0.06f, 0.86f));
        var clamped = Mathf.Clamp(ratio, 0f, 1f);
        if (clamped > 0)
            DrawRect(new Rect2(left, y, Mathf.Round(width * clamped), height), fill);
        // Dark end-cap keeps the full bar readable on bright grass.
        DrawRect(new Rect2(left + width - 1f, y, 1f, height), new Color(0.1f, 0.14f, 0.11f, 0.42f));
    }

    private void DrawPixelShots()
    {
        foreach (var shot in _pixelShots)
        {
            var progress = 1f - shot.Life / Math.Max(0.001f, shot.TotalLife);
            var alpha = Mathf.Clamp(shot.Life / Math.Max(0.001f, shot.TotalLife) * 1.7f, 0f, 1f);
            var color = new Color(shot.Color.R, shot.Color.G, shot.Color.B, alpha);

            if (shot.Kind == PixelShotKind.Arrow)
            {
                var position = shot.From.Lerp(shot.To, Mathf.Clamp(progress, 0f, 1f));
                var direction = (shot.To - shot.From);
                if (direction.LengthSquared() < 0.01f)
                    direction = new Vector2(-1, 0);
                direction = direction.Normalized();
                var tail = position - direction * 11f;
                DrawLine(tail + new Vector2(1, 2), position + new Vector2(1, 2), new Color(0.05f, 0.07f, 0.04f, alpha * 0.55f), 2f, false);
                DrawLine(tail, position, color, 3f, false);
                var perpendicular = new Vector2(-direction.Y, direction.X);
                DrawColoredPolygon(new[]
                {
                    position + direction * 4f,
                    position - direction * 2f + perpendicular * 3f,
                    position - direction * 2f - perpendicular * 3f,
                }, color);
                if (progress > 0.84f)
                    DrawPixelImpact(shot.To, color, 0.55f);
            }
            else if (shot.Kind == PixelShotKind.Fire)
            {
                var position = shot.From.Lerp(shot.To, Mathf.Clamp(progress, 0f, 1f));
                var flicker = Mathf.Sin((float)_pixelClock * 27f + shot.From.X) * 2.5f;
                var core = position + new Vector2(0, flicker);
                var outer = new Color(0.94f, 0.31f, 0.11f, alpha);
                var middle = new Color(1f, 0.70f, 0.20f, alpha);
                var inner = new Color(1f, 0.95f, 0.67f, alpha);
                DrawRect(new Rect2(core.X - 7f, core.Y - 7f, 14f, 14f), outer);
                DrawRect(new Rect2(core.X - 4f, core.Y - 4f, 8f, 8f), middle);
                DrawRect(new Rect2(core.X - 2f, core.Y - 2f, 4f, 4f), inner);
                if (progress > 0.80f)
                    DrawPixelImpact(shot.To, color, 0.65f);
            }
            else
            {
                var radius = 8f + 6f * (1f - progress);
                var cross = new Color(color.R, color.G, color.B, alpha * 0.9f);
                DrawLine(shot.To + new Vector2(-radius, -radius * 0.35f), shot.To + new Vector2(radius, radius * 0.35f), cross, 2f, false);
                DrawLine(shot.To + new Vector2(-radius * 0.55f, radius), shot.To + new Vector2(radius * 0.55f, -radius), cross, 2f, false);
                DrawLine(shot.To + new Vector2(-radius * 0.2f, -radius), shot.To + new Vector2(radius * 0.2f, radius), cross, 2f, false);
            }
        }
    }

    private void DrawPixelImpact(Vector2 position, Color color, float strength)
    {
        var a = Mathf.Clamp(strength, 0f, 1f);
        var baseColor = new Color(color.R, color.G, color.B, color.A * a);
        DrawRect(new Rect2(position.X - 5f, position.Y - 1f, 10f, 2f), baseColor);
        DrawRect(new Rect2(position.X - 1f, position.Y - 5f, 2f, 10f), baseColor);
        DrawRect(new Rect2(position.X - 2f, position.Y - 2f, 4f, 4f), new Color(1f, 1f, 0.88f, color.A * a));
    }

    private void DrawPixelParticles()
    {
        foreach (var particle in _pixelParticles)
        {
            var ratio = Mathf.Clamp(particle.Life / Math.Max(0.001f, particle.TotalLife), 0f, 1f);
            var color = new Color(particle.Color.R, particle.Color.G, particle.Color.B, ratio);
            var half = particle.Size * 0.5f;
            DrawRect(new Rect2(
                Mathf.Round(particle.Position.X - half),
                Mathf.Round(particle.Position.Y - half),
                particle.Size,
                particle.Size), color);
        }
    }

    private void DrawPixelFloaters()
    {
        if (UiFont is null)
            return;
        foreach (var floater in _pixelFloaters)
        {
            var alpha = Mathf.Clamp(floater.Life / Math.Max(0.001f, floater.TotalLife) * 1.6f, 0f, 1f);
            var font = floater.FontSize;
            var pos = new Vector2(floater.Position.X - 45f, floater.Position.Y + font * 0.35f);
            var outline = new Color(0.07f, 0.09f, 0.06f, 0.92f * alpha);
            var offsets = new[]
            {
                new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1),
                new Vector2(-2, 0), new Vector2(2, 0), new Vector2(0, -2), new Vector2(0, 2),
            };
            foreach (var offset in offsets)
                DrawString(UiFont, pos + offset, floater.Text, HorizontalAlignment.Center, 90, font, outline);
            DrawString(UiFont, pos, floater.Text, HorizontalAlignment.Center, 90, font,
                new Color(floater.Color.R, floater.Color.G, floater.Color.B, alpha));
        }
    }

    private void DrawPixelHover()
    {
        if (Phase != "prep" || HoverCell is not GridPos hover || Map is null || Config is null)
            return;

        var rect = new Rect2(hover.X * CellSize, hover.Y * CellSize, CellSize, CellSize);
        var occupied = BuildPrepOccupancy().ContainsKey(hover);
        var selected = GetSelectedBlueprint();
        Color accent;
        Color fill;
        if (!Map.IsBuildable(hover))
        {
            accent = Palette.Coral;
            fill = new Color(Palette.Coral.R, Palette.Coral.G, Palette.Coral.B, 0.15f);
        }
        else if (occupied)
        {
            accent = Palette.Gold;
            fill = new Color(Palette.Gold.R, Palette.Gold.G, Palette.Gold.B, 0.18f);
        }
        else if (selected is not null && GetPrepSpent() + selected.DeploymentCost > DeploymentBudget)
        {
            accent = Palette.Coral;
            fill = new Color(Palette.Coral.R, Palette.Coral.G, Palette.Coral.B, 0.14f);
        }
        else
        {
            accent = Palette.Teal;
            fill = new Color(Palette.TealLight.R, Palette.TealLight.G, Palette.TealLight.B, 0.28f);
        }

        DrawRect(rect, fill);
        DrawRect(rect, new Color(accent.R, accent.G, accent.B, 0.92f), false, 2f);
        // Four brass corner ticks read as a game cursor.
        var tick = 8f;
        var brass = new Color(Palette.GoldLight.R, Palette.GoldLight.G, Palette.GoldLight.B, 0.95f);
        foreach (var corner in new[]
        {
            new Vector2(rect.Position.X, rect.Position.Y),
            new Vector2(rect.End.X, rect.Position.Y),
            new Vector2(rect.Position.X, rect.End.Y),
            new Vector2(rect.End.X, rect.End.Y),
        })
        {
            var sx = corner.X < rect.Position.X + 1f ? 1f : -1f;
            var sy = corner.Y < rect.Position.Y + 1f ? 1f : -1f;
            DrawLine(corner, corner + new Vector2(tick * sx, 0), brass, 2f, false);
            DrawLine(corner, corner + new Vector2(0, tick * sy), brass, 2f, false);
        }

        if (Map.IsBuildable(hover) && !occupied && selected is not null
            && GetPrepSpent() + selected.DeploymentCost <= DeploymentBudget)
        {
            var icon = PixelArt?.IconFor(SelectedBlueprintId ?? string.Empty);
            if (icon is not null)
                DrawTextureRect(icon, new Rect2(rect.Position.X + 8f, rect.Position.Y + 8f, 32f, 32f), false,
                    new Color(1, 1, 1, 0.92f));
        }
    }

    private Vector2 CellOrigin(GridPos cell) =>
        new(cell.X * CellSize, cell.Y * CellSize);

    private void DrawPixelShadow(Vector2 center, float radiusX, float radiusY, float alpha)
    {
        if (radiusX <= 0)
            return;
        DrawSetTransform(center, 0f, new Vector2(1f, Mathf.Max(0.05f, radiusY / radiusX)));
        DrawCircle(Vector2.Zero, radiusX, new Color(0.03f, 0.07f, 0.04f, alpha));
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void DrawPixelTexture(Texture2D texture, float centerX, float bottom, float width, float height, Color? tint = null)
    {
        var rect = new Rect2(centerX - width * 0.5f, bottom - height, width, height);
        DrawTextureRect(texture, rect, false, tint ?? Colors.White);
    }

    private void DrawPixelSheetFrame(
        Texture2D texture,
        int frameIndex,
        int frameWidth,
        Rect2 destination)
    {
        var frames = Math.Max(1, texture.GetWidth() / Math.Max(1, frameWidth));
        frameIndex %= frames;
        var source = new Rect2(frameIndex * frameWidth, 0, frameWidth, texture.GetHeight());
        DrawTextureRectRegion(texture, destination, source);
    }

    private void DrawPixelFrame()
    {
        var border = Palette.Hex("13251B");
        DrawRect(new Rect2(2, 2, BoardPixels - 4, BoardPixels - 4), border, false, 4f);
        DrawRect(new Rect2(5, 5, BoardPixels - 10, BoardPixels - 10), new Color(Palette.Gold.R, Palette.Gold.G, Palette.Gold.B, 0.28f), false, 1f);

        var brass = new Color(Palette.GoldLight.R, Palette.GoldLight.G, Palette.GoldLight.B, 0.70f);
        const float inset = 10f;
        const float length = 22f;
        foreach (var corner in new[]
        {
            new Vector2(inset, inset),
            new Vector2(BoardPixels - inset, inset),
            new Vector2(inset, BoardPixels - inset),
            new Vector2(BoardPixels - inset, BoardPixels - inset),
        })
        {
            var sx = corner.X < BoardPixels * 0.5f ? 1f : -1f;
            var sy = corner.Y < BoardPixels * 0.5f ? 1f : -1f;
            DrawLine(corner, corner + new Vector2(length * sx, 0), brass, 3f, false);
            DrawLine(corner, corner + new Vector2(0, length * sy), brass, 3f, false);
        }
    }
}
