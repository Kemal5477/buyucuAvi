using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace BuyucuAvi.Tests
{
    [TestFixture]
    public class PretrainedModelsTests
    {
        private static string GetModelFilePath(string fileName)
        {
            return Path.Combine(Application.dataPath, "Resources", "AIModels", fileName);
        }

        private static int CountInvalidFloats(float[] arr)
        {
            if (arr == null) return 1;
            int count = 0;
            for (int i = 0; i < arr.Length; i++)
            {
                if (float.IsNaN(arr[i]) || float.IsInfinity(arr[i]))
                {
                    count++;
                }
            }
            return count;
        }

        private static EnemyRLBrain LoadValidatedModel(string fileName)
        {
            string path = GetModelFilePath(fileName);
            Assert.IsTrue(File.Exists(path), "Model dosyası bulunamadı: " + path);

            string json = File.ReadAllText(path);
            Assert.IsFalse(string.IsNullOrWhiteSpace(json), "Model dosyası boş: " + fileName);

            EnemyRLBrain brain = new EnemyRLBrain(seed: 1);
            brain.LearningEnabled = false;
            bool loaded = brain.LoadFromJson(json);
            Assert.IsTrue(loaded, "Model dosyası EnemyRLBrain şemasına yüklenemedi: " + fileName);

            EnemyRLBrain.ModelWeights w = brain.ExportWeightsClone();
            Assert.AreEqual(28, w.inputSize, fileName + " giriş boyutu 28 olmalı.");
            Assert.AreEqual(48, w.hiddenSize, fileName + " gizli katman boyutu 48 olmalı.");
            Assert.AreEqual(28 * 48, w.w1.Length);
            Assert.AreEqual(48 * 48, w.w2.Length);
            Assert.AreEqual(48 * 3, w.wMean.Length);
            Assert.AreEqual(48 * 4, w.wAttack.Length);
            Assert.AreEqual(48 * 3, w.wDash.Length);
            Assert.AreEqual(48, w.wValue.Length);

            int invalidCount =
                CountInvalidFloats(w.w1) +
                CountInvalidFloats(w.b1) +
                CountInvalidFloats(w.w2) +
                CountInvalidFloats(w.b2) +
                CountInvalidFloats(w.wMean) +
                CountInvalidFloats(w.bMean) +
                CountInvalidFloats(w.logStd) +
                CountInvalidFloats(w.wAttack) +
                CountInvalidFloats(w.bAttack) +
                CountInvalidFloats(w.wDash) +
                CountInvalidFloats(w.bDash) +
                CountInvalidFloats(w.wValue) +
                ((float.IsNaN(w.bValue) || float.IsInfinity(w.bValue)) ? 1 : 0);

            Assert.AreEqual(0, invalidCount, fileName + " içinde NaN veya Infinity ağırlık tespit edildi.");
            return brain;
        }

        [Test]
        public void HardModelJson_ExistsAndLoadsCleanlyWith28Inputs()
        {
            EnemyRLBrain hard = LoadValidatedModel("hard_model.json");
            Assert.Greater(hard.TotalSteps, 50000, "Zor mod modeli yeterli eğitim adımına sahip değil.");
            Assert.Greater(hard.TotalUpdates, 100, "Zor mod modeli yeterli PPO güncellemesine sahip değil.");
        }

        [Test]
        public void MasterModelJson_ExistsAndLoadsCleanlyWith28Inputs()
        {
            EnemyRLBrain master = LoadValidatedModel("master_model.json");
            Assert.GreaterOrEqual(master.TotalSteps, 200000, "Master mod modeli yeterli eğitim adımına sahip değil.");
            Assert.Greater(master.TotalUpdates, 500, "Master mod modeli yeterli PPO güncellemesine sahip değil.");
        }

        [Test]
        public void PretrainedModels_MasterHasMoreTrainingThanHard()
        {
            EnemyRLBrain hard = LoadValidatedModel("hard_model.json");
            EnemyRLBrain master = LoadValidatedModel("master_model.json");

            Assert.Greater(master.TotalSteps, hard.TotalSteps, "Master modeli Zor modelinden daha fazla eğitilmiş olmalı.");
        }

        [Test]
        public void PretrainedModels_AreDistinctAndProduceValidMaskedInference()
        {
            EnemyRLBrain hard = LoadValidatedModel("hard_model.json");
            EnemyRLBrain master = LoadValidatedModel("master_model.json");

            EnemyRLBrain.ModelWeights hardW = hard.ExportWeightsClone();
            EnemyRLBrain.ModelWeights masterW = master.ExportWeightsClone();

            float diff = 0f;
            for (int i = 0; i < hardW.w1.Length; i++)
            {
                diff += Math.Abs(hardW.w1[i] - masterW.w1[i]);
            }
            Assert.Greater(diff, 1.0f, "hard_model.json ve master_model.json ağırlıkları birbirinden farklı olmalı.");

            // Gerçekçi savaş gözlemi: tehdit yaklaşıyor + can orbu sahada aktif (obs[25..27])
            float[] combatObs = new float[28];
            combatObs[0] = 0.25f;  // Düşman X
            combatObs[1] = 0.10f;  // Düşman Y
            combatObs[2] = -0.20f; // Oyuncu bağıl X
            combatObs[3] = -0.65f; // Oyuncu bağıl Y
            combatObs[12] = 0.05f; // Tehdit 1 X
            combatObs[13] = -0.30f;// Tehdit 1 Y
            combatObs[15] = 0.85f; // Tehdit 1 Y hızı (yukarı geliyor)
            combatObs[25] = 1.0f;  // Can orbu aktif
            combatObs[26] = -0.35f;// Can orbu bağıl X
            combatObs[27] = 0.05f; // Can orbu bağıl Y

            bool[] atkMask = new[] { true, true, true, false }; // Kar fırtınası CD'de
            bool[] dshMask = new[] { true, true, true };

            EnemyRLBrain.ActionDecision hardDecision = hard.DecideAction(combatObs, atkMask, dshMask, deterministic: true);
            EnemyRLBrain.ActionDecision masterDecision = master.DecideAction(combatObs, atkMask, dshMask, deterministic: true);

            Assert.AreNotEqual(3, hardDecision.attackAction);
            Assert.AreNotEqual(3, masterDecision.attackAction);
            Assert.GreaterOrEqual(masterDecision.moveX, -1f);
            Assert.LessOrEqual(masterDecision.moveX, 1f);
            Assert.GreaterOrEqual(masterDecision.moveY, -1f);
            Assert.LessOrEqual(masterDecision.moveY, 1f);
        }
    }
}
