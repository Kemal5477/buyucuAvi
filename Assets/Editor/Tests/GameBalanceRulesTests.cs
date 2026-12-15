using NUnit.Framework;

namespace BuyucuAvi.Tests
{
    [TestFixture]
    public class GameBalanceRulesTests
    {
        [Test]
        public void TotalStages_EasyAndHardHave10_MasterHas1()
        {
            Assert.AreEqual(10, GameBalanceRules.GetTotalStages(GameBalanceRules.DifficultyTier.EasyUntrained));
            Assert.AreEqual(10, GameBalanceRules.GetTotalStages(GameBalanceRules.DifficultyTier.HardPretrained));
            Assert.AreEqual(1, GameBalanceRules.GetTotalStages(GameBalanceRules.DifficultyTier.MasterBoss));
        }

        [Test]
        public void EnemyMaxHp_FollowsExpectedDifficultyScalingAndClamping()
        {
            // Kolay: 300 -> 570 (+30 / bölüm)
            Assert.AreEqual(300f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.EasyUntrained, 1), 1e-4f);
            Assert.AreEqual(420f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.EasyUntrained, 5), 1e-4f);
            Assert.AreEqual(570f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.EasyUntrained, 10), 1e-4f);

            // Zor: 440 -> 800 (+40 / bölüm)
            Assert.AreEqual(440f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.HardPretrained, 1), 1e-4f);
            Assert.AreEqual(600f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.HardPretrained, 5), 1e-4f);
            Assert.AreEqual(800f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.HardPretrained, 10), 1e-4f);

            // Master: Tek bölüm 1200 HP
            Assert.AreEqual(1200f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.MasterBoss, 1), 1e-4f);

            // Sınır dışı bölüm değerleri güvenle kırpılmalı
            Assert.AreEqual(300f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.EasyUntrained, -3), 1e-4f);
            Assert.AreEqual(570f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.EasyUntrained, 99), 1e-4f);
            Assert.AreEqual(1200f, GameBalanceRules.GetStageEnemyMaxHp(GameBalanceRules.DifficultyTier.MasterBoss, 5), 1e-4f);
        }

        [Test]
        public void EnemyDamageMultiplier_ScalesMonotonicallyPerDifficulty()
        {
            Assert.AreEqual(0.80f, GameBalanceRules.GetStageEnemyDamageMultiplier(GameBalanceRules.DifficultyTier.EasyUntrained, 1), 1e-4f);
            Assert.AreEqual(1.25f, GameBalanceRules.GetStageEnemyDamageMultiplier(GameBalanceRules.DifficultyTier.EasyUntrained, 10), 1e-4f);

            Assert.AreEqual(1.00f, GameBalanceRules.GetStageEnemyDamageMultiplier(GameBalanceRules.DifficultyTier.HardPretrained, 1), 1e-4f);
            Assert.AreEqual(1.45f, GameBalanceRules.GetStageEnemyDamageMultiplier(GameBalanceRules.DifficultyTier.HardPretrained, 10), 1e-4f);

            Assert.AreEqual(1.25f, GameBalanceRules.GetStageEnemyDamageMultiplier(GameBalanceRules.DifficultyTier.MasterBoss, 1), 1e-4f);

            for (int s = 1; s < 10; s++)
            {
                float easyCurr = GameBalanceRules.GetStageEnemyDamageMultiplier(GameBalanceRules.DifficultyTier.EasyUntrained, s);
                float easyNext = GameBalanceRules.GetStageEnemyDamageMultiplier(GameBalanceRules.DifficultyTier.EasyUntrained, s + 1);
                Assert.Greater(easyNext, easyCurr);

                float hardCurr = GameBalanceRules.GetStageEnemyDamageMultiplier(GameBalanceRules.DifficultyTier.HardPretrained, s);
                float hardNext = GameBalanceRules.GetStageEnemyDamageMultiplier(GameBalanceRules.DifficultyTier.HardPretrained, s + 1);
                Assert.Greater(hardNext, hardCurr);
            }
        }

        [Test]
        public void CooldownScaling_GetsFasterAtHigherDifficulties()
        {
            float easyGlobal = GameBalanceRules.GetGlobalAttackCooldown(GameBalanceRules.DifficultyTier.EasyUntrained);
            float hardGlobal = GameBalanceRules.GetGlobalAttackCooldown(GameBalanceRules.DifficultyTier.HardPretrained);
            float masterGlobal = GameBalanceRules.GetGlobalAttackCooldown(GameBalanceRules.DifficultyTier.MasterBoss);

            Assert.AreEqual(1.00f, easyGlobal, 1e-4f);
            Assert.AreEqual(0.65f, hardGlobal, 1e-4f);
            Assert.AreEqual(0.40f, masterGlobal, 1e-4f);
            Assert.Greater(easyGlobal, hardGlobal);
            Assert.Greater(hardGlobal, masterGlobal);

            float easyMult = GameBalanceRules.GetAttackCooldownMultiplier(GameBalanceRules.DifficultyTier.EasyUntrained);
            float hardMult = GameBalanceRules.GetAttackCooldownMultiplier(GameBalanceRules.DifficultyTier.HardPretrained);
            float masterMult = GameBalanceRules.GetAttackCooldownMultiplier(GameBalanceRules.DifficultyTier.MasterBoss);

            Assert.AreEqual(1.25f, easyMult, 1e-4f);
            Assert.AreEqual(1.05f, hardMult, 1e-4f);
            Assert.AreEqual(0.85f, masterMult, 1e-4f);
        }

        [Test]
        public void PlayerMaxHpAndHealOrbAmount_MatchConfiguredBalance()
        {
            Assert.AreEqual(300f, GameBalanceRules.PlayerMaxHp, 1e-4f);
            Assert.AreEqual(35f, GameBalanceRules.HealOrbAmount, 1e-4f);
            Assert.AreEqual(0.05f, GameBalanceRules.UltiCooldownReductionPerDamage, 1e-5f);
        }

        [Test]
        public void UltiCooldownReduction_ReducesBy5PercentOfDamageAndClampsAtZero()
        {
            // Alev (18 hasar) -> -0.90 sn
            Assert.AreEqual(29.10f, GameBalanceRules.CalculateReducedCooldown(30f, 18f), 1e-4f);
            // Buz (22 hasar) -> -1.10 sn
            Assert.AreEqual(28.90f, GameBalanceRules.CalculateReducedCooldown(30f, 22f), 1e-4f);
            // Meteor (29 hasar) -> -1.45 sn
            Assert.AreEqual(28.55f, GameBalanceRules.CalculateReducedCooldown(30f, 29f), 1e-4f);

            // Sıfırın altına düşmemeli
            Assert.AreEqual(0f, GameBalanceRules.CalculateReducedCooldown(0.5f, 22f), 1e-4f);
            // Negatif/sıfır hasar süreyi değiştirmemeli
            Assert.AreEqual(15f, GameBalanceRules.CalculateReducedCooldown(15f, 0f), 1e-4f);
            Assert.AreEqual(15f, GameBalanceRules.CalculateReducedCooldown(15f, -10f), 1e-4f);
        }

        [Test]
        public void DamageCalculation_RespectsShieldDeathAndZeroClamp()
        {
            // Normal hasar
            Assert.AreEqual(268f, GameBalanceRules.CalculateDamagedHp(300f, 300f, 32f, isDead: false, shieldActive: false), 1e-4f);
            // Ölümcül fazla hasar 0'da kırpılır
            Assert.AreEqual(0f, GameBalanceRules.CalculateDamagedHp(20f, 300f, 95f, isDead: false, shieldActive: false), 1e-4f);
            // Kalkan aktifken hasar alınmaz
            Assert.AreEqual(200f, GameBalanceRules.CalculateDamagedHp(200f, 300f, 50f, isDead: false, shieldActive: true), 1e-4f);
            // Ölü karakter hasar almaz
            Assert.AreEqual(0f, GameBalanceRules.CalculateDamagedHp(0f, 300f, 50f, isDead: true, shieldActive: false), 1e-4f);
        }

        [Test]
        public void HealCalculation_Adds35AndClampsToMaxHp_NeverHealsWhenDead()
        {
            // Normal iyileştirme (+35 HP)
            Assert.AreEqual(235f, GameBalanceRules.CalculateHealedHp(200f, 300f, GameBalanceRules.HealOrbAmount, isDead: false), 1e-4f);
            // Max HP aşımında üst sınırda kalır
            Assert.AreEqual(300f, GameBalanceRules.CalculateHealedHp(285f, 300f, GameBalanceRules.HealOrbAmount, isDead: false), 1e-4f);
            // Ölü karakter iyileştirilemez
            Assert.AreEqual(0f, GameBalanceRules.CalculateHealedHp(0f, 300f, GameBalanceRules.HealOrbAmount, isDead: true), 1e-4f);
        }
    }
}
