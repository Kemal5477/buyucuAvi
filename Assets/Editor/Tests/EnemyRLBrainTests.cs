using System;
using NUnit.Framework;

namespace BuyucuAvi.Tests
{
    [TestFixture]
    public class EnemyRLBrainTests
    {
        private static float[] CreateValidObservation(float seedOffset = 0f)
        {
            float[] obs = new float[GameBalanceRules.ObservationCount];
            for (int i = 0; i < obs.Length; i++)
            {
                obs[i] = (float)Math.Sin((i + 1) * 0.37 + seedOffset) * 0.6f;
            }
            return obs;
        }

        private static bool HasInvalidFloat(float[] values)
        {
            if (values == null) return true;
            for (int i = 0; i < values.Length; i++)
            {
                if (float.IsNaN(values[i]) || float.IsInfinity(values[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private static void AssertWeightsFinite(EnemyRLBrain.ModelWeights w)
        {
            Assert.IsNotNull(w);
            Assert.IsFalse(HasInvalidFloat(w.w1), "w1 içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.b1), "b1 içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.w2), "w2 içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.b2), "b2 içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.wMean), "wMean içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.bMean), "bMean içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.logStd), "logStd içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.wAttack), "wAttack içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.bAttack), "bAttack içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.wDash), "wDash içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.bDash), "bDash içinde geçersiz float bulundu.");
            Assert.IsFalse(HasInvalidFloat(w.wValue), "wValue içinde geçersiz float bulundu.");
            Assert.IsFalse(float.IsNaN(w.bValue) || float.IsInfinity(w.bValue), "bValue geçersiz float.");
        }

        [Test]
        public void Constructor_InitializesExpected28InputArchitecture()
        {
            EnemyRLBrain brain = new EnemyRLBrain(seed: 42);
            EnemyRLBrain.ModelWeights w = brain.ExportWeightsClone();

            Assert.AreEqual(0, brain.TotalSteps);
            Assert.AreEqual(0, brain.TotalUpdates);
            Assert.AreEqual(EnemyRLBrain.CurrentSchemaVersion, w.version);
            Assert.AreEqual(28, w.inputSize);
            Assert.AreEqual(48, w.hiddenSize);
            Assert.AreEqual(3, w.continuousSize);
            Assert.AreEqual(4, w.attackBranchSize);
            Assert.AreEqual(3, w.dashBranchSize);

            Assert.AreEqual(28 * 48, w.w1.Length);
            Assert.AreEqual(48 * 48, w.w2.Length);
            Assert.AreEqual(48 * 3, w.wMean.Length);
            Assert.AreEqual(48 * 4, w.wAttack.Length);
            Assert.AreEqual(48 * 3, w.wDash.Length);
            Assert.AreEqual(48, w.wValue.Length);
            AssertWeightsFinite(w);
        }

        [Test]
        public void DecideAction_ProducesBoundedFiniteOutputs_EvenWithExtremeOrNaNObservations()
        {
            EnemyRLBrain brain = new EnemyRLBrain(seed: 101);
            float[] extremeObs = new float[28];
            extremeObs[0] = float.NaN;
            extremeObs[1] = float.PositiveInfinity;
            extremeObs[2] = float.NegativeInfinity;
            extremeObs[3] = 10000f;
            extremeObs[4] = -10000f;

            bool[] allAttacks = new[] { true, true, true, true };
            bool[] allDashes = new[] { true, true, true };

            for (int step = 0; step < 40; step++)
            {
                EnemyRLBrain.ActionDecision decision = brain.DecideAction(extremeObs, allAttacks, allDashes, deterministic: false);

                Assert.IsFalse(float.IsNaN(decision.moveX) || float.IsInfinity(decision.moveX));
                Assert.IsFalse(float.IsNaN(decision.moveY) || float.IsInfinity(decision.moveY));
                Assert.IsFalse(float.IsNaN(decision.aimAdjust) || float.IsInfinity(decision.aimAdjust));
                Assert.GreaterOrEqual(decision.moveX, -1f);
                Assert.LessOrEqual(decision.moveX, 1f);
                Assert.GreaterOrEqual(decision.moveY, -1f);
                Assert.LessOrEqual(decision.moveY, 1f);
                Assert.GreaterOrEqual(decision.aimAdjust, -1f);
                Assert.LessOrEqual(decision.aimAdjust, 1f);
                Assert.GreaterOrEqual(decision.attackAction, 0);
                Assert.LessOrEqual(decision.attackAction, 3);
                Assert.GreaterOrEqual(decision.dashAction, 0);
                Assert.LessOrEqual(decision.dashAction, 2);
            }
        }

        [Test]
        public void DecideAction_WrongObservationLength_ThrowsArgumentException()
        {
            EnemyRLBrain brain = new EnemyRLBrain(seed: 7);
            bool[] atkMask = new[] { true, true, true, true };
            bool[] dshMask = new[] { true, true, true };

            Assert.Throws<ArgumentException>(() => brain.DecideAction(null, atkMask, dshMask));
            Assert.Throws<ArgumentException>(() => brain.DecideAction(new float[25], atkMask, dshMask));
            Assert.Throws<ArgumentException>(() => brain.DecideAction(new float[30], atkMask, dshMask));
        }

        [Test]
        public void DecideAction_RespectsAttackAndDashActionMasks_NeverSelectsDisallowedAction()
        {
            EnemyRLBrain brain = new EnemyRLBrain(seed: 55);
            brain.LearningEnabled = false;
            float[] obs = CreateValidObservation(0.5f);

            // Saldırı 2 (Yelpaze) ve 3 (Kar Fırtınası) kapalı, Uzun Dash (2) kapalı
            bool[] atkMask = new[] { true, true, false, false };
            bool[] dshMask = new[] { true, true, false };

            for (int i = 0; i < 200; i++)
            {
                EnemyRLBrain.ActionDecision d = brain.DecideAction(obs, atkMask, dshMask, deterministic: false);
                Assert.IsTrue(d.attackAction == 0 || d.attackAction == 1, "Maskelenmiş saldırı seçildi: " + d.attackAction);
                Assert.IsTrue(d.dashAction == 0 || d.dashAction == 1, "Maskelenmiş dash seçildi: " + d.dashAction);
            }

            // Tüm aksiyonlar false gelirse güvenli yedek olarak 0 (Bekle / Normal) seçilmeli
            bool[] allFalseAtk = new[] { false, false, false, false };
            bool[] allFalseDsh = new[] { false, false, false };
            EnemyRLBrain.ActionDecision fallback = brain.DecideAction(obs, allFalseAtk, allFalseDsh, deterministic: true);
            Assert.AreEqual(0, fallback.attackAction);
            Assert.AreEqual(0, fallback.dashAction);
        }

        [Test]
        public void DecideAction_DeterministicMode_IsReproducible()
        {
            EnemyRLBrain brain = new EnemyRLBrain(seed: 77);
            brain.LearningEnabled = false;
            float[] obs = CreateValidObservation(1.23f);
            bool[] atkMask = new[] { true, true, true, true };
            bool[] dshMask = new[] { true, true, true };

            EnemyRLBrain.ActionDecision first = brain.DecideAction(obs, atkMask, dshMask, deterministic: true);
            EnemyRLBrain.ActionDecision second = brain.DecideAction(obs, atkMask, dshMask, deterministic: true);

            Assert.AreEqual(first.moveX, second.moveX, 1e-6f);
            Assert.AreEqual(first.moveY, second.moveY, 1e-6f);
            Assert.AreEqual(first.aimAdjust, second.aimAdjust, 1e-6f);
            Assert.AreEqual(first.attackAction, second.attackAction);
            Assert.AreEqual(first.dashAction, second.dashAction);
        }

        [Test]
        public void OnlinePPO_UpdatesWeightsAndCounters_WhenRolloutCompletes()
        {
            EnemyRLBrain brain = new EnemyRLBrain(seed: 123);
            brain.RolloutHorizon = 16;
            brain.LearningRate = 2e-3f;
            brain.LearningEnabled = true;

            EnemyRLBrain.ModelWeights before = brain.ExportWeightsClone();
            bool[] atkMask = new[] { true, true, true, true };
            bool[] dshMask = new[] { true, true, true };

            for (int step = 0; step < 36; step++)
            {
                float[] obs = CreateValidObservation(step * 0.25f);
                EnemyRLBrain.ActionDecision d = brain.DecideAction(obs, atkMask, dshMask, deterministic: false);
                float reward = d.attackAction == 1 ? 1.0f : -0.4f;
                brain.AddReward(reward);
            }
            brain.EndEpisode();

            EnemyRLBrain.ModelWeights after = brain.ExportWeightsClone();

            Assert.GreaterOrEqual(brain.TotalSteps, 36);
            Assert.GreaterOrEqual(brain.TotalUpdates, 2);
            AssertWeightsFinite(after);

            float totalWeightDelta = 0f;
            for (int i = 0; i < before.w1.Length; i++)
            {
                totalWeightDelta += Math.Abs(after.w1[i] - before.w1[i]);
            }
            for (int i = 0; i < before.wAttack.Length; i++)
            {
                totalWeightDelta += Math.Abs(after.wAttack[i] - before.wAttack[i]);
            }

            Assert.Greater(totalWeightDelta, 1e-4f, "Online PPO güncellemesi sonrası sinir ağı ağırlıkları değişmedi.");
        }

        [Test]
        public void OnlinePPO_LearnsPreferredActionOnSimpleRewardTask()
        {
            EnemyRLBrain brain = new EnemyRLBrain(seed: 2026);
            brain.RolloutHorizon = 16;
            brain.LearningRate = 4e-3f;
            brain.PpoEpochs = 4;
            brain.EntropyCoef = 0.005f;
            brain.LearningEnabled = true;

            bool[] atkMask = new[] { true, true, true, true };
            bool[] dshMask = new[] { true, false, false };

            float[] obsPositive = new float[28];
            obsPositive[0] = 1.0f;
            obsPositive[1] = 0.5f;

            float[] obsNegative = new float[28];
            obsNegative[0] = -1.0f;
            obsNegative[1] = -0.5f;

            // Basit bağlamsal görev: obs[0] > 0 iken attack 1, obs[0] < 0 iken attack 2 ödüllendirilir
            for (int ep = 0; ep < 35; ep++)
            {
                for (int step = 0; step < 16; step++)
                {
                    bool pos = (step % 2) == 0;
                    float[] obs = pos ? obsPositive : obsNegative;
                    int targetAction = pos ? 1 : 2;

                    EnemyRLBrain.ActionDecision d = brain.DecideAction(obs, atkMask, dshMask, deterministic: false);
                    brain.AddReward(d.attackAction == targetAction ? 1.5f : -0.8f);
                }
                brain.EndEpisode();
            }

            brain.LearningEnabled = false;
            EnemyRLBrain.ActionDecision evalPos = brain.DecideAction(obsPositive, atkMask, dshMask, deterministic: true);
            EnemyRLBrain.ActionDecision evalNeg = brain.DecideAction(obsNegative, atkMask, dshMask, deterministic: true);

            Assert.AreEqual(1, evalPos.attackAction, "Ajan pozitif gözlemde ödüllendirilen saldırıyı öğrenemedi.");
            Assert.AreEqual(2, evalNeg.attackAction, "Ajan negatif gözlemde ödüllendirilen saldırıyı öğrenemedi.");
        }

        [Test]
        public void LearningDisabled_DoesNotMutateWeightsOrRunUpdates()
        {
            EnemyRLBrain brain = new EnemyRLBrain(seed: 88);
            brain.LearningEnabled = false;
            brain.RolloutHorizon = 8;

            EnemyRLBrain.ModelWeights before = brain.ExportWeightsClone();
            bool[] atkMask = new[] { true, true, true, true };
            bool[] dshMask = new[] { true, true, true };

            for (int step = 0; step < 24; step++)
            {
                brain.DecideAction(CreateValidObservation(step), atkMask, dshMask, deterministic: false);
                brain.AddReward(1.0f);
            }
            brain.EndEpisode();

            EnemyRLBrain.ModelWeights after = brain.ExportWeightsClone();

            Assert.AreEqual(0, brain.TotalUpdates);
            for (int i = 0; i < before.w1.Length; i++)
            {
                Assert.AreEqual(before.w1[i], after.w1[i], 0f);
            }
            for (int i = 0; i < before.wAttack.Length; i++)
            {
                Assert.AreEqual(before.wAttack[i], after.wAttack[i], 0f);
            }
        }

        [Test]
        public void JsonRoundTrip_PreservesExactWeightsAndDeterministicDecisions()
        {
            EnemyRLBrain source = new EnemyRLBrain(seed: 314);
            source.LearningEnabled = false;

            string json = source.ToJson(prettyPrint: false);
            Assert.IsFalse(string.IsNullOrWhiteSpace(json));

            EnemyRLBrain loaded = new EnemyRLBrain(seed: 999);
            loaded.LearningEnabled = false;
            bool ok = loaded.LoadFromJson(json);

            Assert.IsTrue(ok, "Geçerli model JSON'ı geri yüklenemedi.");

            float[] obs = CreateValidObservation(0.75f);
            bool[] atkMask = new[] { true, true, true, true };
            bool[] dshMask = new[] { true, true, true };

            EnemyRLBrain.ActionDecision d1 = source.DecideAction(obs, atkMask, dshMask, deterministic: true);
            EnemyRLBrain.ActionDecision d2 = loaded.DecideAction(obs, atkMask, dshMask, deterministic: true);

            Assert.AreEqual(d1.moveX, d2.moveX, 1e-5f);
            Assert.AreEqual(d1.moveY, d2.moveY, 1e-5f);
            Assert.AreEqual(d1.aimAdjust, d2.aimAdjust, 1e-5f);
            Assert.AreEqual(d1.attackAction, d2.attackAction);
            Assert.AreEqual(d1.dashAction, d2.dashAction);
        }

        [Test]
        public void LoadFromJson_RejectsInvalidOrIncompatibleSchemas()
        {
            EnemyRLBrain brain = new EnemyRLBrain(seed: 19);

            Assert.IsFalse(brain.LoadFromJson(null));
            Assert.IsFalse(brain.LoadFromJson(""));
            Assert.IsFalse(brain.LoadFromJson("{ bozuk_json"));
            Assert.IsFalse(brain.LoadFromJson("{\"inputSize\":25,\"hiddenSize\":48,\"continuousSize\":3,\"attackBranchSize\":4,\"dashBranchSize\":3}"));
        }

        [Test]
        public void ImportWeights_DeepCopiesSnapshot_SoTrainingNeverMutatesOriginal()
        {
            EnemyRLBrain pretrainedSnapshotOwner = new EnemyRLBrain(seed: 404);
            EnemyRLBrain.ModelWeights snapshot = pretrainedSnapshotOwner.ExportWeightsClone();
            float originalW10 = snapshot.w1[0];
            float originalWAtk0 = snapshot.wAttack[0];

            EnemyRLBrain sessionBrain = new EnemyRLBrain(seed: 505);
            sessionBrain.ImportWeights(snapshot);
            sessionBrain.RolloutHorizon = 8;
            sessionBrain.LearningRate = 3e-3f;
            sessionBrain.LearningEnabled = true;

            bool[] atkMask = new[] { true, true, true, true };
            bool[] dshMask = new[] { true, true, true };

            for (int step = 0; step < 20; step++)
            {
                sessionBrain.DecideAction(CreateValidObservation(step * 0.4f), atkMask, dshMask, deterministic: false);
                sessionBrain.AddReward(step % 2 == 0 ? 1f : -1f);
            }
            sessionBrain.EndEpisode();

            Assert.Greater(sessionBrain.TotalUpdates, 0);
            Assert.AreEqual(originalW10, snapshot.w1[0], 0f, "Orijinal snapshot w1 dışarıdan bozuldu.");
            Assert.AreEqual(originalWAtk0, snapshot.wAttack[0], 0f, "Orijinal snapshot wAttack dışarıdan bozuldu.");
        }
    }
}
