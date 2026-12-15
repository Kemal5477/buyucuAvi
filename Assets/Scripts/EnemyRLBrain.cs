using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// buyucuAvi — Saf C# Online Actor-Critic (PPO-Clip + GAE + Adam) Yapay Zekâ Modeli.
/// - %100 lokal çalışır (Python, ONNX veya harici API gerektirmez; itch.io WebGL uyumludur).
/// - Kural tabanlı hiçbir karar mekanizması içermez: Hareket (X, Y), nişan açısı,
///   saldırı seçimi (Bekle / Tekli Alev / 3'lü Yelpaze / Kartopu-Kar Fırtınası) ve
///   dash seçimi (Normal / Kısa Dash / Uzun Dash) tamamen sinir ağı çıktısıyla belirlenir.
/// - Oyun oynandıkça (Online RL) gerçek zamanlı ağırlık günceller; ön eğitimli JSON modellerini ezmez.
/// </summary>
public class EnemyRLBrain
{
    public const int CurrentSchemaVersion = 1;

    [Serializable]
    public class ModelWeights
    {
        public int version = CurrentSchemaVersion;
        public int inputSize;
        public int hiddenSize;
        public int continuousSize;
        public int attackBranchSize;
        public int dashBranchSize;

        public float[] w1;
        public float[] b1;
        public float[] w2;
        public float[] b2;

        public float[] wMean;
        public float[] bMean;
        public float[] logStd;

        public float[] wAttack;
        public float[] bAttack;

        public float[] wDash;
        public float[] bDash;

        public float[] wValue;
        public float bValue;

        public int trainedSteps;
        public int trainedUpdates;

        public ModelWeights Clone()
        {
            return new ModelWeights
            {
                version = version,
                inputSize = inputSize,
                hiddenSize = hiddenSize,
                continuousSize = continuousSize,
                attackBranchSize = attackBranchSize,
                dashBranchSize = dashBranchSize,
                w1 = (float[])w1.Clone(),
                b1 = (float[])b1.Clone(),
                w2 = (float[])w2.Clone(),
                b2 = (float[])b2.Clone(),
                wMean = (float[])wMean.Clone(),
                bMean = (float[])bMean.Clone(),
                logStd = (float[])logStd.Clone(),
                wAttack = (float[])wAttack.Clone(),
                bAttack = (float[])bAttack.Clone(),
                wDash = (float[])wDash.Clone(),
                bDash = (float[])bDash.Clone(),
                wValue = (float[])wValue.Clone(),
                bValue = bValue,
                trainedSteps = trainedSteps,
                trainedUpdates = trainedUpdates
            };
        }
    }

    public struct ActionDecision
    {
        public float moveX;
        public float moveY;
        public float aimAdjust;
        public int attackAction; // 0: Bekle, 1: Tekli Alev, 2: 3'lü Yelpaze, 3: Kartopu/Kar Fırtınası
        public int dashAction;   // 0: Normal, 1: Kısa Dash, 2: Uzun Dash
    }

    private struct Transition
    {
        public float[] obs;
        public float[] rawCont;
        public int attackAction;
        public int dashAction;
        public bool[] attackMask;
        public bool[] dashMask;
        public float oldLogProb;
        public float value;
        public float reward;
        public bool done;
    }

    // Hiperparametreler
    public float LearningRate { get; set; } = 8e-4f;
    public float Gamma { get; set; } = 0.98f;
    public float GaeLambda { get; set; } = 0.94f;
    public float ClipEpsilon { get; set; } = 0.2f;
    public float EntropyCoef { get; set; } = 0.015f;
    public float ValueCoef { get; set; } = 0.5f;
    public float MaxGradNorm { get; set; } = 1.0f;
    public int RolloutHorizon { get; set; } = 32;
    public int PpoEpochs { get; set; } = 3;
    public bool LearningEnabled { get; set; } = true;

    // Canlı telemetri (UI ve birim testler için)
    public int TotalSteps => weights.trainedSteps;
    public int TotalUpdates => weights.trainedUpdates;
    public float RecentWindowReward { get; private set; }

    private readonly int inSize;
    private readonly int hidSize;
    private readonly int contSize;
    private readonly int atkSize;
    private readonly int dshSize;

    private ModelWeights weights;
    private readonly System.Random rng;

    // İleri yayılım çalışma tamponları
    private readonly float[] h1;
    private readonly float[] h2;
    private readonly float[] meanBuf;
    private readonly float[] atkLogitsBuf;
    private readonly float[] atkProbsBuf;
    private readonly float[] dshLogitsBuf;
    private readonly float[] dshProbsBuf;

    // Gradyan ve Adam moment tamponları
    private readonly float[] gW1, gB1, gW2, gB2, gWMean, gBMean, gLogStd, gWAtk, gBAtk, gWDsh, gBDsh, gWVal;
    private float gBVal;

    private float[][] adamM;
    private float[][] adamV;
    private float adamMBVal, adamVBVal;
    private int adamStep;

    // Deneyim tamponu (Rollout)
    private readonly List<Transition> rollout = new List<Transition>(128);
    private Transition pendingStep;
    private bool hasPendingStep;
    private float windowRewardAccum;
    private int windowStepCount;

    public EnemyRLBrain(
        int inputSize = 28,
        int hiddenSize = 48,
        int continuousSize = 3,
        int attackBranchSize = 4,
        int dashBranchSize = 3,
        int? seed = null)
    {
        inSize = inputSize;
        hidSize = hiddenSize;
        contSize = continuousSize;
        atkSize = attackBranchSize;
        dshSize = dashBranchSize;

        rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random( Guid.NewGuid().GetHashCode() );

        h1 = new float[hidSize];
        h2 = new float[hidSize];
        meanBuf = new float[contSize];
        atkLogitsBuf = new float[atkSize];
        atkProbsBuf = new float[atkSize];
        dshLogitsBuf = new float[dshSize];
        dshProbsBuf = new float[dshSize];

        gW1 = new float[inSize * hidSize];
        gB1 = new float[hidSize];
        gW2 = new float[hidSize * hidSize];
        gB2 = new float[hidSize];
        gWMean = new float[hidSize * contSize];
        gBMean = new float[contSize];
        gLogStd = new float[contSize];
        gWAtk = new float[hidSize * atkSize];
        gBAtk = new float[atkSize];
        gWDsh = new float[hidSize * dshSize];
        gBDsh = new float[dshSize];
        gWVal = new float[hidSize];

        InitializeRandomWeights();
    }

    /// <summary>
    /// Eğitimsiz mod için modeli tamamen rastgele (başlangıçta rastgele kararlar üretecek şekilde) başlatır.
    /// </summary>
    public void InitializeRandomWeights()
    {
        weights = new ModelWeights
        {
            version = CurrentSchemaVersion,
            inputSize = inSize,
            hiddenSize = hidSize,
            continuousSize = contSize,
            attackBranchSize = atkSize,
            dashBranchSize = dshSize,
            w1 = CreateXavierArray(inSize, hidSize, 1.0f),
            b1 = new float[hidSize],
            w2 = CreateXavierArray(hidSize, hidSize, 1.0f),
            b2 = new float[hidSize],
            // Politika çıkış katmanları küçük ölçekle başlar -> başlangıçta eşit olasılıklı (rastgele) keşif
            wMean = CreateXavierArray(hidSize, contSize, 0.04f),
            bMean = new float[contSize],
            logStd = new float[contSize],
            wAttack = CreateXavierArray(hidSize, atkSize, 0.08f),
            bAttack = new float[atkSize],
            wDash = CreateXavierArray(hidSize, dshSize, 0.08f),
            bDash = new float[dshSize],
            wValue = CreateXavierArray(hidSize, 1, 0.5f),
            bValue = 0f,
            trainedSteps = 0,
            trainedUpdates = 0
        };

        for (int i = 0; i < contSize; i++)
        {
            weights.logStd[i] = -0.18f; // std ≈ 0.83 (başlangıçta tek duvara kilitlenmeden dengeli keşif)
        }

        ResetOptimizerAndBuffers();
    }

    private void ResetOptimizerAndBuffers()
    {
        float[][] paramArrays = GetParameterArrays();
        adamM = new float[paramArrays.Length][];
        adamV = new float[paramArrays.Length][];
        for (int i = 0; i < paramArrays.Length; i++)
        {
            adamM[i] = new float[paramArrays[i].Length];
            adamV[i] = new float[paramArrays[i].Length];
        }
        adamMBVal = 0f;
        adamVBVal = 0f;
        adamStep = 0;

        rollout.Clear();
        hasPendingStep = false;
        windowRewardAccum = 0f;
        windowStepCount = 0;
    }

    public ModelWeights ExportWeightsClone()
    {
        return weights.Clone();
    }

    public void ImportWeights(ModelWeights source)
    {
        if (source == null || !IsCompatible(source))
        {
            Debug.LogWarning("EnemyRLBrain: Uyumsuz veya boş ağırlık verisi, rastgele ağırlıklarla başlatılıyor.");
            InitializeRandomWeights();
            return;
        }

        weights = source.Clone();
        ResetOptimizerAndBuffers();
    }

    public string ToJson(bool prettyPrint = false)
    {
        return JsonUtility.ToJson(weights, prettyPrint);
    }

    public bool LoadFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;

        try
        {
            ModelWeights loaded = JsonUtility.FromJson<ModelWeights>(json);
            if (!IsCompatible(loaded)) return false;

            ImportWeights(loaded);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"EnemyRLBrain JSON yükleme hatası: {ex.Message}");
            return false;
        }
    }

    private bool IsCompatible(ModelWeights m)
    {
        return m != null
            && m.inputSize == inSize
            && m.hiddenSize == hidSize
            && m.continuousSize == contSize
            && m.attackBranchSize == atkSize
            && m.dashBranchSize == dshSize
            && m.w1 != null && m.w1.Length == inSize * hidSize
            && m.w2 != null && m.w2.Length == hidSize * hidSize
            && m.wMean != null && m.wMean.Length == hidSize * contSize
            && m.wAttack != null && m.wAttack.Length == hidSize * atkSize
            && m.wDash != null && m.wDash.Length == hidSize * dshSize
            && m.wValue != null && m.wValue.Length == hidSize;
    }

    /// <summary>
    /// Gözlem vektörünü sinir ağından geçirip tüm aksiyonları seçer.
    /// Bir önceki karar adımından biriken ödülü rollout tamponuna kaydeder ve horizon dolunca online günceller.
    /// </summary>
    public ActionDecision DecideAction(float[] observations, bool[] attackMask, bool[] dashMask, bool deterministic = false)
    {
        if (observations == null || observations.Length != inSize)
        {
            throw new ArgumentException($"Gözlem boyutu {inSize} olmalı.");
        }

        // Önceki adımı kapat (henüz kapanmadıysa)
        CommitPendingStep(false);

        float[] obsCopy = new float[inSize];
        for (int i = 0; i < inSize; i++)
        {
            float v = observations[i];
            obsCopy[i] = (float.IsNaN(v) || float.IsInfinity(v)) ? 0f : Mathf.Clamp(v, -5f, 5f);
        }

        bool[] atkMaskCopy = NormalizeMask(attackMask, atkSize);
        bool[] dshMaskCopy = NormalizeMask(dashMask, dshSize);

        float value = Forward(obsCopy, atkMaskCopy, dshMaskCopy);

        float[] rawCont = new float[contSize];
        float logProb = 0f;

        for (int i = 0; i < contSize; i++)
        {
            float std = Mathf.Exp(Mathf.Clamp(weights.logStd[i], -1.6f, -0.15f));
            float sample = deterministic ? meanBuf[i] : meanBuf[i] + SampleStandardNormal() * std;
            rawCont[i] = sample;
            logProb += GaussianLogProb(sample, meanBuf[i], std);
        }

        int chosenAttack = deterministic
            ? ArgMaxProbability(atkProbsBuf)
            : SampleCategorical(atkProbsBuf);
        logProb += Mathf.Log(Mathf.Max(atkProbsBuf[chosenAttack], 1e-7f));

        int chosenDash = deterministic
            ? ArgMaxProbability(dshProbsBuf)
            : SampleCategorical(dshProbsBuf);
        logProb += Mathf.Log(Mathf.Max(dshProbsBuf[chosenDash], 1e-7f));

        weights.trainedSteps++;

        if (LearningEnabled)
        {
            pendingStep = new Transition
            {
                obs = obsCopy,
                rawCont = rawCont,
                attackAction = chosenAttack,
                dashAction = chosenDash,
                attackMask = atkMaskCopy,
                dashMask = dshMaskCopy,
                oldLogProb = logProb,
                value = value,
                reward = 0f,
                done = false
            };
            hasPendingStep = true;
        }

        return new ActionDecision
        {
            moveX = Mathf.Clamp(rawCont[0], -1f, 1f),
            moveY = Mathf.Clamp(rawCont[1], -1f, 1f),
            aimAdjust = Mathf.Clamp(rawCont[2], -1f, 1f),
            attackAction = chosenAttack,
            dashAction = chosenDash
        };
    }

    /// <summary>
    /// Aktif karar adımına ödül/ceza ekler.
    /// </summary>
    public void AddReward(float reward)
    {
        if (float.IsNaN(reward) || float.IsInfinity(reward)) return;

        windowRewardAccum += reward;
        windowStepCount++;
        if (windowStepCount >= 50)
        {
            RecentWindowReward = Mathf.Lerp(RecentWindowReward, windowRewardAccum, 0.35f);
            windowRewardAccum = 0f;
            windowStepCount = 0;
        }

        if (LearningEnabled && hasPendingStep)
        {
            pendingStep.reward += reward;
        }
    }

    /// <summary>
    /// Bölüm / tur bittiğinde açık adımı terminal olarak kapatır ve bekleyen deneyimler üzerinden öğrenmeyi çalıştırır.
    /// </summary>
    public void EndEpisode(float[] terminalObservations = null)
    {
        CommitPendingStep(true);

        if (LearningEnabled && rollout.Count >= 8)
        {
            UpdatePolicyFromRollout(0f);
        }
        else
        {
            rollout.Clear();
        }
    }

    private void CommitPendingStep(bool isTerminal)
    {
        if (!hasPendingStep) return;

        pendingStep.done = isTerminal;
        rollout.Add(pendingStep);
        hasPendingStep = false;

        if (!isTerminal && LearningEnabled && rollout.Count >= RolloutHorizon)
        {
            // Son durumun değerini bootstrap et
            Transition last = rollout[rollout.Count - 1];
            float bootstrapVal = Forward(last.obs, last.attackMask, last.dashMask);
            UpdatePolicyFromRollout(bootstrapVal);
        }
    }

    private float Forward(float[] obs, bool[] atkMask, bool[] dshMask)
    {
        // Katman 1: Tanh(W1 * obs + b1)
        for (int j = 0; j < hidSize; j++)
        {
            float sum = weights.b1[j];
            int rowOffset = j * inSize;
            for (int i = 0; i < inSize; i++)
            {
                sum += weights.w1[rowOffset + i] * obs[i];
            }
            h1[j] = FastTanh(sum);
        }

        // Katman 2: Tanh(W2 * h1 + b2)
        for (int j = 0; j < hidSize; j++)
        {
            float sum = weights.b2[j];
            int rowOffset = j * hidSize;
            for (int i = 0; i < hidSize; i++)
            {
                sum += weights.w2[rowOffset + i] * h1[i];
            }
            h2[j] = FastTanh(sum);
        }

        // Sürekli Aksiyon Ortalamaları: Tanh(WMean * h2 + bMean)
        for (int k = 0; k < contSize; k++)
        {
            float sum = weights.bMean[k];
            int rowOffset = k * hidSize;
            for (int j = 0; j < hidSize; j++)
            {
                sum += weights.wMean[rowOffset + j] * h2[j];
            }
            meanBuf[k] = FastTanh(sum);
        }

        // Ayrık Dal 0 (Saldırı) Logit & Maskeli Softmax
        for (int k = 0; k < atkSize; k++)
        {
            float sum = weights.bAttack[k];
            int rowOffset = k * hidSize;
            for (int j = 0; j < hidSize; j++)
            {
                sum += weights.wAttack[rowOffset + j] * h2[j];
            }
            atkLogitsBuf[k] = sum;
        }
        MaskedSoftmax(atkLogitsBuf, atkMask, atkProbsBuf);

        // Ayrık Dal 1 (Dash) Logit & Maskeli Softmax
        for (int k = 0; k < dshSize; k++)
        {
            float sum = weights.bDash[k];
            int rowOffset = k * hidSize;
            for (int j = 0; j < hidSize; j++)
            {
                sum += weights.wDash[rowOffset + j] * h2[j];
            }
            dshLogitsBuf[k] = sum;
        }
        MaskedSoftmax(dshLogitsBuf, dshMask, dshProbsBuf);

        // Değer (Critic) Çıkışı: WValue * h2 + bValue
        float val = weights.bValue;
        for (int j = 0; j < hidSize; j++)
        {
            val += weights.wValue[j] * h2[j];
        }

        return val;
    }

    private void UpdatePolicyFromRollout(float bootstrapValue)
    {
        int n = rollout.Count;
        if (n == 0) return;

        float[] advantages = new float[n];
        float[] returns = new float[n];

        float gae = 0f;
        for (int t = n - 1; t >= 0; t--)
        {
            Transition tr = rollout[t];
            float nextValue = (t == n - 1)
                ? (tr.done ? 0f : bootstrapValue)
                : (tr.done ? 0f : rollout[t + 1].value);
            float nonTerminal = tr.done ? 0f : 1f;

            float delta = tr.reward + Gamma * nextValue * nonTerminal - tr.value;
            gae = delta + Gamma * GaeLambda * nonTerminal * gae;
            advantages[t] = gae;
            returns[t] = gae + tr.value;
        }

        // Avantaj normalizasyonu (kararlı gradyan ölçeği için)
        float advMean = 0f;
        for (int t = 0; t < n; t++) advMean += advantages[t];
        advMean /= n;

        float advVar = 0f;
        for (int t = 0; t < n; t++)
        {
            float d = advantages[t] - advMean;
            advVar += d * d;
        }
        float advStd = Mathf.Sqrt(advVar / n + 1e-6f);
        for (int t = 0; t < n; t++)
        {
            advantages[t] = (advantages[t] - advMean) / advStd;
        }

        float invN = 1f / n;
        float[] dMeanPre = new float[contSize];
        float[] dAtkLogit = new float[atkSize];
        float[] dDshLogit = new float[dshSize];
        float[] dH2 = new float[hidSize];
        float[] dZ2 = new float[hidSize];
        float[] dH1 = new float[hidSize];
        float[] dZ1 = new float[hidSize];

        for (int epoch = 0; epoch < PpoEpochs; epoch++)
        {
            ZeroGradients();

            for (int t = 0; t < n; t++)
            {
                Transition tr = rollout[t];
                float predVal = Forward(tr.obs, tr.attackMask, tr.dashMask);

                // Yeni log-olasılık hesapla
                float newLogProb = 0f;
                for (int i = 0; i < contSize; i++)
                {
                    float std = Mathf.Exp(Mathf.Clamp(weights.logStd[i], -1.6f, -0.15f));
                    newLogProb += GaussianLogProb(tr.rawCont[i], meanBuf[i], std);
                }
                newLogProb += Mathf.Log(Mathf.Max(atkProbsBuf[tr.attackAction], 1e-7f));
                newLogProb += Mathf.Log(Mathf.Max(dshProbsBuf[tr.dashAction], 1e-7f));

                float ratio = Mathf.Exp(Mathf.Clamp(newLogProb - tr.oldLogProb, -4f, 4f));
                float adv = advantages[t];

                bool clipped = (adv >= 0f && ratio > 1f + ClipEpsilon) ||
                               (adv < 0f && ratio < 1f - ClipEpsilon);

                // Maksimize edilecek hedef J için d(-J)/d(logProb) = -(ratio * adv)
                float dLossDLogProb = clipped ? 0f : -(ratio * adv) * invN;

                // 1) Sürekli başlık gradyanları
                for (int i = 0; i < contSize; i++)
                {
                    float logS = Mathf.Clamp(weights.logStd[i], -1.6f, -0.15f);
                    float std = Mathf.Exp(logS);
                    float invVar = 1f / (std * std);
                    float diff = tr.rawCont[i] - meanBuf[i];

                    float dLogProbDMean = diff * invVar;
                    float dMeanDZ = 1f - meanBuf[i] * meanBuf[i];
                    dMeanPre[i] = dLossDLogProb * dLogProbDMean * dMeanDZ;

                    float dLogProbDLogStd = (diff * diff) * invVar - 1f;
                    // Entropi bonusu: Gaussian entropi türevi dH/d(logStd) = +1 -> kayıptan çıkar
                    gLogStd[i] += dLossDLogProb * dLogProbDLogStd - (EntropyCoef * 0.15f * invN);
                }

                // 2) Saldırı ayrık başlık gradyanları (+ kategorik entropi bonusu)
                float atkEntropy = ComputeEntropy(atkProbsBuf);
                for (int k = 0; k < atkSize; k++)
                {
                    if (!tr.attackMask[k])
                    {
                        dAtkLogit[k] = 0f;
                        continue;
                    }
                    float p = atkProbsBuf[k];
                    float dLogPDLogit = (k == tr.attackAction ? 1f : 0f) - p;
                    float dEntDLogit = p > 1e-7f ? p * (-Mathf.Log(p) - atkEntropy) : 0f;
                    dAtkLogit[k] = dLossDLogProb * dLogPDLogit - (EntropyCoef * dEntDLogit * invN);
                }

                // 3) Dash ayrık başlık gradyanları (+ kategorik entropi bonusu)
                float dshEntropy = ComputeEntropy(dshProbsBuf);
                for (int k = 0; k < dshSize; k++)
                {
                    if (!tr.dashMask[k])
                    {
                        dDshLogit[k] = 0f;
                        continue;
                    }
                    float p = dshProbsBuf[k];
                    float dLogPDLogit = (k == tr.dashAction ? 1f : 0f) - p;
                    float dEntDLogit = p > 1e-7f ? p * (-Mathf.Log(p) - dshEntropy) : 0f;
                    dDshLogit[k] = dLossDLogProb * dLogPDLogit - (EntropyCoef * dEntDLogit * invN);
                }

                // 4) Critic değer kaybı gradyanı: 0.5 * ValueCoef * (V - R)^2
                float valDiff = Mathf.Clamp(predVal - returns[t], -5f, 5f);
                float dVal = ValueCoef * valDiff * invN;

                // Başlıklardan h2'ye geri yayılım
                Array.Clear(dH2, 0, hidSize);

                for (int k = 0; k < contSize; k++)
                {
                    float g = dMeanPre[k];
                    gBMean[k] += g;
                    int rowOffset = k * hidSize;
                    for (int j = 0; j < hidSize; j++)
                    {
                        gWMean[rowOffset + j] += g * h2[j];
                        dH2[j] += weights.wMean[rowOffset + j] * g;
                    }
                }

                for (int k = 0; k < atkSize; k++)
                {
                    float g = dAtkLogit[k];
                    if (g == 0f) continue;
                    gBAtk[k] += g;
                    int rowOffset = k * hidSize;
                    for (int j = 0; j < hidSize; j++)
                    {
                        gWAtk[rowOffset + j] += g * h2[j];
                        dH2[j] += weights.wAttack[rowOffset + j] * g;
                    }
                }

                for (int k = 0; k < dshSize; k++)
                {
                    float g = dDshLogit[k];
                    if (g == 0f) continue;
                    gBDsh[k] += g;
                    int rowOffset = k * hidSize;
                    for (int j = 0; j < hidSize; j++)
                    {
                        gWDsh[rowOffset + j] += g * h2[j];
                        dH2[j] += weights.wDash[rowOffset + j] * g;
                    }
                }

                gBVal += dVal;
                for (int j = 0; j < hidSize; j++)
                {
                    gWVal[j] += dVal * h2[j];
                    dH2[j] += weights.wValue[j] * dVal;
                }

                // Katman 2 geri yayılım
                for (int j = 0; j < hidSize; j++)
                {
                    dZ2[j] = dH2[j] * (1f - h2[j] * h2[j]);
                    gB2[j] += dZ2[j];
                }

                Array.Clear(dH1, 0, hidSize);
                for (int j = 0; j < hidSize; j++)
                {
                    float g = dZ2[j];
                    int rowOffset = j * hidSize;
                    for (int i = 0; i < hidSize; i++)
                    {
                        gW2[rowOffset + i] += g * h1[i];
                        dH1[i] += weights.w2[rowOffset + i] * g;
                    }
                }

                // Katman 1 geri yayılım
                for (int j = 0; j < hidSize; j++)
                {
                    dZ1[j] = dH1[j] * (1f - h1[j] * h1[j]);
                    gB1[j] += dZ1[j];
                    float g = dZ1[j];
                    int rowOffset = j * inSize;
                    for (int i = 0; i < inSize; i++)
                    {
                        gW1[rowOffset + i] += g * tr.obs[i];
                    }
                }
            }

            ApplyAdamStep();
        }

        weights.trainedUpdates++;
        rollout.Clear();
    }

    private void ZeroGradients()
    {
        Array.Clear(gW1, 0, gW1.Length);
        Array.Clear(gB1, 0, gB1.Length);
        Array.Clear(gW2, 0, gW2.Length);
        Array.Clear(gB2, 0, gB2.Length);
        Array.Clear(gWMean, 0, gWMean.Length);
        Array.Clear(gBMean, 0, gBMean.Length);
        Array.Clear(gLogStd, 0, gLogStd.Length);
        Array.Clear(gWAtk, 0, gWAtk.Length);
        Array.Clear(gBAtk, 0, gBAtk.Length);
        Array.Clear(gWDsh, 0, gWDsh.Length);
        Array.Clear(gBDsh, 0, gBDsh.Length);
        Array.Clear(gWVal, 0, gWVal.Length);
        gBVal = 0f;
    }

    private void ApplyAdamStep()
    {
        float[][] paramArrays = GetParameterArrays();
        float[][] gradArrays = GetGradientArrays();

        // Küresel L2 gradyan norm kırpma (Gradient Clipping)
        float normSq = gBVal * gBVal;
        for (int a = 0; a < gradArrays.Length; a++)
        {
            float[] gArr = gradArrays[a];
            for (int i = 0; i < gArr.Length; i++)
            {
                normSq += gArr[i] * gArr[i];
            }
        }

        float norm = Mathf.Sqrt(normSq);
        float clipScale = (norm > MaxGradNorm && norm > 1e-6f) ? (MaxGradNorm / norm) : 1f;

        adamStep++;
        const float beta1 = 0.9f;
        const float beta2 = 0.999f;
        const float eps = 1e-8f;
        float biasCorr1 = 1f - Mathf.Pow(beta1, adamStep);
        float biasCorr2 = 1f - Mathf.Pow(beta2, adamStep);
        float stepSize = LearningRate * Mathf.Sqrt(biasCorr2) / biasCorr1;

        for (int a = 0; a < paramArrays.Length; a++)
        {
            float[] p = paramArrays[a];
            float[] g = gradArrays[a];
            float[] m = adamM[a];
            float[] v = adamV[a];

            for (int i = 0; i < p.Length; i++)
            {
                float gi = g[i] * clipScale;
                m[i] = beta1 * m[i] + (1f - beta1) * gi;
                v[i] = beta2 * v[i] + (1f - beta2) * gi * gi;
                p[i] -= stepSize * m[i] / (Mathf.Sqrt(v[i]) + eps);
            }
        }

        float gb = gBVal * clipScale;
        adamMBVal = beta1 * adamMBVal + (1f - beta1) * gb;
        adamVBVal = beta2 * adamVBVal + (1f - beta2) * gb * gb;
        weights.bValue -= stepSize * adamMBVal / (Mathf.Sqrt(adamVBVal) + eps);

        for (int i = 0; i < contSize; i++)
        {
            weights.logStd[i] = Mathf.Clamp(weights.logStd[i], -1.6f, -0.15f);
        }
    }

    private float[][] GetParameterArrays()
    {
        return new[]
        {
            weights.w1, weights.b1,
            weights.w2, weights.b2,
            weights.wMean, weights.bMean, weights.logStd,
            weights.wAttack, weights.bAttack,
            weights.wDash, weights.bDash,
            weights.wValue
        };
    }

    private float[][] GetGradientArrays()
    {
        return new[]
        {
            gW1, gB1,
            gW2, gB2,
            gWMean, gBMean, gLogStd,
            gWAtk, gBAtk,
            gWDsh, gBDsh,
            gWVal
        };
    }

    private float[] CreateXavierArray(int fanIn, int fanOut, float gain)
    {
        float[] arr = new float[fanIn * fanOut];
        float limit = gain * Mathf.Sqrt(6f / (fanIn + fanOut));
        for (int i = 0; i < arr.Length; i++)
        {
            arr[i] = ((float)rng.NextDouble() * 2f - 1f) * limit;
        }
        return arr;
    }

    private float SampleStandardNormal()
    {
        double u1 = Math.Max(1e-7, rng.NextDouble());
        double u2 = rng.NextDouble();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
    }

    private int SampleCategorical(float[] probs)
    {
        float r = (float)rng.NextDouble();
        float cum = 0f;
        int lastValid = 0;
        for (int i = 0; i < probs.Length; i++)
        {
            if (probs[i] > 0f) lastValid = i;
            cum += probs[i];
            if (r <= cum && probs[i] > 0f) return i;
        }
        return lastValid;
    }

    private static int ArgMaxProbability(float[] probs)
    {
        int best = 0;
        float bestVal = -1f;
        for (int i = 0; i < probs.Length; i++)
        {
            if (probs[i] > bestVal)
            {
                bestVal = probs[i];
                best = i;
            }
        }
        return best;
    }

    private static bool[] NormalizeMask(bool[] mask, int size)
    {
        bool[] result = new bool[size];
        bool anyTrue = false;
        for (int i = 0; i < size; i++)
        {
            bool allowed = mask == null || i >= mask.Length || mask[i];
            result[i] = allowed;
            if (allowed) anyTrue = true;
        }
        if (!anyTrue) result[0] = true;
        return result;
    }

    private static void MaskedSoftmax(float[] logits, bool[] mask, float[] outProbs)
    {
        float maxLogit = float.NegativeInfinity;
        for (int i = 0; i < logits.Length; i++)
        {
            if (mask[i] && logits[i] > maxLogit) maxLogit = logits[i];
        }

        if (float.IsNegativeInfinity(maxLogit))
        {
            outProbs[0] = 1f;
            for (int i = 1; i < outProbs.Length; i++) outProbs[i] = 0f;
            return;
        }

        float sum = 0f;
        for (int i = 0; i < logits.Length; i++)
        {
            if (!mask[i])
            {
                outProbs[i] = 0f;
            }
            else
            {
                float e = Mathf.Exp(Mathf.Clamp(logits[i] - maxLogit, -20f, 0f));
                outProbs[i] = e;
                sum += e;
            }
        }

        if (sum <= 1e-8f)
        {
            outProbs[0] = 1f;
            for (int i = 1; i < outProbs.Length; i++) outProbs[i] = 0f;
            return;
        }

        float invSum = 1f / sum;
        for (int i = 0; i < outProbs.Length; i++)
        {
            outProbs[i] *= invSum;
        }
    }

    private static float GaussianLogProb(float x, float mean, float std)
    {
        float diff = (x - mean) / std;
        return -0.5f * diff * diff - Mathf.Log(std) - 0.91893853f; // 0.5 * ln(2*pi)
    }

    private static float ComputeEntropy(float[] probs)
    {
        float h = 0f;
        for (int i = 0; i < probs.Length; i++)
        {
            float p = probs[i];
            if (p > 1e-7f) h -= p * Mathf.Log(p);
        }
        return h;
    }

    private static float FastTanh(float x)
    {
        if (x > 10f) return 1f;
        if (x < -10f) return -1f;
        return (float)Math.Tanh(x);
    }
}
