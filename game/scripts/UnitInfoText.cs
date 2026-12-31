using System.Globalization;
using TowerDefense.Sim.Core;

namespace TowerDefense.Game;

/// <summary>
/// Shared Chinese rules copy for the attack preparation panel and the codex.
/// Every sentence is derived from the balance config so the displayed values
/// cannot drift away from the simulation.
/// </summary>
public static class UnitInfoText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Seconds(BalanceConfig config, int ticks) =>
        (ticks / (double)config.TickRateHz).ToString("0.00", Invariant);

    public static string Frequency(BalanceConfig config, int intervalTicks) =>
        intervalTicks <= 0
            ? "—"
            : (config.TickRateHz / (double)intervalTicks).ToString("0.00", Invariant) + " 次/秒";

    public static string Percent(int basisPoints) =>
        (basisPoints / 100.0).ToString("0.##", Invariant) + "%";

    public static string Multiplier(int basisPoints) =>
        "×" + (basisPoints / 10_000.0).ToString("0.00", Invariant);

    public static string Cells(int milliCells) =>
        (milliCells / 1000.0).ToString("0.0", Invariant);

    public static string DamageType(string damageType) => damageType switch
    {
        "fire" => "火焰（无视护甲）",
        "blunt" => "打击",
        "pierce" => "穿刺",
        _ => damageType,
    };

    public static string TierName(int tier) => tier switch
    {
        1 => "木",
        2 => "石",
        3 => "铁",
        _ => "—",
    };

    public static string DefenderMechanic(BalanceConfig config, BuildDef def)
    {
        switch (def.Kind)
        {
            case BuildKind.Wall:
                return "单格城墙，阻挡四邻移动；被摧毁后留下可通行的缺口。" +
                    $"受到火焰伤害 {Multiplier(def.FireMultiplierBp)}。";
            case BuildKind.Spear:
                var spear = $"近战步兵，贴在完好城墙旁可获得“依托”：物理护甲 +{def.GarrisonArmorBonus}。" +
                    $"破甲 {Percent(def.ArmorPenBp)}，攻击最近的可达敌人。";
                return spear;
            default:
                var archer = "固定炮台，占格并阻挡移动，自动射击范围内最近的敌人。";
                if (def.SiegeDamageMultiplierBp > 10_000)
                    archer += $"对带攻城器械标签的投石车、攻城锤与 Boss 伤害 {Multiplier(def.SiegeDamageMultiplierBp)}。";
                if (def.PierceCount > 1)
                {
                    var falloffs = string.Join(" / ", def.PierceFalloffBp
                        .Take(def.PierceCount)
                        .Select(bp => (bp / 100.0).ToString("0", Invariant) + "%"));
                    archer += $"直线贯穿最多 {def.PierceCount} 个目标，由近到远按 {falloffs} 结算。";
                }
                if (def.MinRangeMilliCells > 0)
                    archer += $"最小射程 {Cells(def.MinRangeMilliCells)} 格，贴脸敌人不在目标内。";
                return archer;
        }
    }

    public static string AttackerMechanic(BalanceConfig config, EnemyDef def)
    {
        var copies = new List<string>();
        if (def.DamageType == "fire")
        {
            copies.Add("火焰攻击无视护甲；优先攻击城墙、弓弩台与基地。" +
                "对木 / 石 / 铁墙火焰倍率分别为 ×1.50 / ×1.00 / ×0.80。");
        }
        if (def.SplashRadiusMilliCells > 0 && def.SplashRatioBp > 0)
        {
            var targets = string.Join("、", def.SplashTargets.Select(TargetName));
            copies.Add($"主目标承受全额伤害；{Cells(def.SplashRadiusMilliCells)} 格内其他{targets}" +
                $"承受 {Percent(def.SplashRatioBp)} 溅射，不伤矛兵。");
        }
        if (def.Aura is { } aura)
        {
            copies.Add($"{Cells(aura.RadiusMilliCells)} 格内存活友军伤害 +{Percent(aura.DamageBonusBp)}、" +
                $"移速 +{Percent(aura.SpeedBonusBp)}；多个旗手{(aura.Stacks ? "可以叠加" : "不叠加")}。");
        }
        if (def.Slam is { } slam)
        {
            copies.Add($"每 {Seconds(config, slam.IntervalTicks)} 秒发动碎壁猛击，" +
                $"提前 {Seconds(config, slam.TelegraphTicks)} 秒预警：正面城墙承受 {Multiplier(slam.WallDamageMultiplierBp)} 伤害，" +
                $"墙后四邻矛兵承受猛击的 {Percent(slam.SpearBehindWallSplashBp)} 溅射。");
        }

        if (copies.Count == 0)
        {
            copies.Add(def.Id switch
            {
                "shield" => "重甲前排，移动缓慢但耐久极高，适合替火把兵、工兵与器械吸收箭矢和矛击。" +
                    $"破甲 {Percent(def.ArmorPenBp)}。",
                "engineer" => "专门的拆墙步兵，优先拆城墙与弓弩台；对结构伤害 " +
                    $"{Multiplier(def.StructureDamageMultiplierBp)}，破甲 {Percent(def.ArmorPenBp)}。",
                "ram" => "重型攻城锤，优先撞击城墙、弓弩台与基地；对结构伤害 " +
                    $"{Multiplier(def.StructureDamageMultiplierBp)}，破甲 {Percent(def.ArmorPenBp)}。",
                _ => "普通步兵，造价低的攻城主力；优先清理近处可达的守军，被城墙挡住时拆墙。",
            });
        }
        else if (def.StructureDamageMultiplierBp > 10_000)
        {
            copies.Add($"对结构伤害 {Multiplier(def.StructureDamageMultiplierBp)}，破甲 {Percent(def.ArmorPenBp)}。");
        }
        return string.Join(" ", copies);
    }

    private static string TargetName(string target) => target switch
    {
        "wall" => "城墙",
        "emplacement" => "弓弩台",
        "core" => "基地",
        _ => target,
    };

    public static string PrimaryTargets(EnemyDef def)
    {
        if (def.PrimaryTargets.Length == 0)
            return "先打可达守军";
        return "优先：" + string.Join("、", def.PrimaryTargets.Select(TargetName));
    }
}
