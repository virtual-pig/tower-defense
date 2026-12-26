namespace TowerDefense.Sim.Core;

public static class CombatMath
{
    /// <summary>Physical damage reduction in basis points: 10000 = 100%.</summary>
    public static int MitigationBp(int armor, int armorPenBp)
    {
        if (armor <= 0)
            return 0;
        var pen = Math.Clamp(armorPenBp, 0, SimConstants.BasisPoints);
        var armorTerm = (long)armor * (SimConstants.BasisPoints - pen);
        // A_eff = armorTerm / 10000; R = A_eff / (A_eff + 100)
        // R_bp = 10000 * armorTerm / (armorTerm + 1_000_000)
        var reduction = armorTerm * SimConstants.BasisPoints / (armorTerm + 1_000_000L);
        return (int)Math.Min(SimConstants.MaxMitigationBp, reduction);
    }

    public static int PhysicalDamage(
        int baseDamage,
        int armor,
        int armorPenBp,
        int structureDamageMultiplierBp = SimConstants.BasisPoints)
    {
        if (baseDamage <= 0)
            return 0;
        var raw = (int)((long)baseDamage * structureDamageMultiplierBp / SimConstants.BasisPoints);
        var reductionBp = MitigationBp(armor, armorPenBp);
        return (int)((long)raw * (SimConstants.BasisPoints - reductionBp) / SimConstants.BasisPoints);
    }

    public static int FireDamage(int baseDamage, int fireMultiplierBp)
    {
        if (baseDamage <= 0)
            return 0;
        return (int)((long)baseDamage * fireMultiplierBp / SimConstants.BasisPoints);
    }
}
