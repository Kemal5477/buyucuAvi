using System;

/// <summary>
/// buyucuAvi — Saf C# Zorluk, Bölüm ve Savaş Denge Formülleri.
/// UnityEngine bağımlılığı içermez; hem çalışma anında hem de birim testlerde tek kaynak olarak kullanılır.
/// </summary>
public static class GameBalanceRules
{
    public enum DifficultyTier
    {
        EasyUntrained = 0,
        HardPretrained = 1,
        MasterBoss = 2
    }

    public const int ObservationCount = 28;
    public const float PlayerMaxHp = 300f;
    public const float HealOrbAmount = 35f;
    public const float UltiCooldownReductionPerDamage = 0.05f;

    public static int GetTotalStages(DifficultyTier difficulty)
    {
        return difficulty == DifficultyTier.MasterBoss ? 1 : 10;
    }

    public static int ClampStage(DifficultyTier difficulty, int stage)
    {
        int maxStage = GetTotalStages(difficulty);
        if (stage < 1) return 1;
        if (stage > maxStage) return maxStage;
        return stage;
    }

    public static float GetStageEnemyMaxHp(DifficultyTier difficulty, int stage)
    {
        int step = ClampStage(difficulty, stage) - 1;

        switch (difficulty)
        {
            case DifficultyTier.EasyUntrained:
                // Bölüm 1: 300 HP -> Bölüm 10: 570 HP (+30 HP / bölüm)
                return 300f + step * 30f;

            case DifficultyTier.HardPretrained:
                // Bölüm 1: 440 HP -> Bölüm 10: 800 HP (+40 HP / bölüm)
                return 440f + step * 40f;

            case DifficultyTier.MasterBoss:
                // Tek Bölüm Final Boss (düz 1200 HP)
                return 1200f;

            default:
                return 300f;
        }
    }

    public static float GetStageEnemyDamageMultiplier(DifficultyTier difficulty, int stage)
    {
        int step = ClampStage(difficulty, stage) - 1;

        switch (difficulty)
        {
            case DifficultyTier.EasyUntrained:
                // Bölüm 1: 0.80x -> Bölüm 10: 1.25x (+0.05 / bölüm)
                return 0.80f + step * 0.05f;

            case DifficultyTier.HardPretrained:
                // Bölüm 1: 1.00x -> Bölüm 10: 1.45x (+0.05 / bölüm)
                return 1.00f + step * 0.05f;

            case DifficultyTier.MasterBoss:
                return 1.25f;

            default:
                return 1.0f;
        }
    }

    public static float GetGlobalAttackCooldown(DifficultyTier difficulty)
    {
        switch (difficulty)
        {
            case DifficultyTier.EasyUntrained:
                return 1.00f;
            case DifficultyTier.HardPretrained:
                return 0.52f;
            case DifficultyTier.MasterBoss:
                return 0.40f;
            default:
                return 1.00f;
        }
    }

    public static float GetAttackCooldownMultiplier(DifficultyTier difficulty)
    {
        switch (difficulty)
        {
            case DifficultyTier.EasyUntrained:
                return 1.25f;
            case DifficultyTier.HardPretrained:
                return 0.92f;
            case DifficultyTier.MasterBoss:
                return 0.85f;
            default:
                return 1.0f;
        }
    }

    public static string GetDifficultyTitle(DifficultyTier difficulty)
    {
        switch (difficulty)
        {
            case DifficultyTier.EasyUntrained:
                return "KOLAY (Eğitimsiz AI)";
            case DifficultyTier.HardPretrained:
                return "ZOR (Ön Eğitimli AI)";
            case DifficultyTier.MasterBoss:
                return "MASTER BOSS (Tam Eğitimli AI)";
            default:
                return "KOLAY";
        }
    }

    public static float CalculateReducedCooldown(
        float currentRemaining,
        float damage,
        float reductionPerDamage = UltiCooldownReductionPerDamage)
    {
        if (currentRemaining <= 0f || damage <= 0f || reductionPerDamage <= 0f)
        {
            return Math.Max(0f, currentRemaining);
        }

        float updated = currentRemaining - damage * reductionPerDamage;
        return updated <= 0f ? 0f : updated;
    }

    public static float CalculateDamagedHp(float currentHp, float maxHp, float damage, bool isDead, bool shieldActive)
    {
        if (isDead || shieldActive || damage <= 0f)
        {
            return ClampFloat(currentHp, 0f, Math.Max(1f, maxHp));
        }

        return ClampFloat(currentHp - damage, 0f, Math.Max(1f, maxHp));
    }

    public static float CalculateHealedHp(float currentHp, float maxHp, float healAmount, bool isDead)
    {
        if (isDead || healAmount <= 0f)
        {
            return ClampFloat(currentHp, 0f, Math.Max(1f, maxHp));
        }

        return ClampFloat(currentHp + healAmount, 0f, Math.Max(1f, maxHp));
    }

    private static float ClampFloat(float value, float min, float max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}
