using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// buyucuAvi — Saf C# Online RL (EnemyRLBrain) Tabanlı Düşman Büyücü Yapay Zekâsı.
/// - Harici paket (ML-Agents / Python / ONNX) gerektirmez; %100 lokaldir ve itch.io WebGL'de çalışır.
/// - Kural tabanlı karar mekanizması içermez; hareket, nişan, 3 farklı büyü saldırısı ve çift dash
///   kararlarının tamamı EnemyRLBrain sinir ağı tarafından verilir.
/// - Hem Eğitimsiz (oyun oynandıkça sıfırdan öğrenen) hem de Ön Eğitimli (Resources JSON) modları destekler.
/// </summary>
public class enemyAI_sc : MonoBehaviour
{
    public const int ObservationCount = 28;
    public const string HardModelResourcePath = "AIModels/hard_model";
    public const string MasterModelResourcePath = "AIModels/master_model";

    public enum AIBrainMode
    {
        UntrainedOnlineLearning = 0, // Kolay Mod: Sıfırdan başlar, oynadıkça öğrenir, ön eğitimli dosyaları ezmez
        PretrainedHard = 1,          // Zor Mod: Orta seviye ön eğitimli ağırlıklarla başlar
        PretrainedMaster = 2,        // Master Mod: Tam eğitimli en güçlü boss ağırlıklarıyla başlar
        FastSimulationTrainer = 3    // Unity içi hızlı ön eğitim simülasyonu (hard_model.json & master_model.json üretir)
    }

    [Header("Yapay Zekâ Modu & Karar Ayarları")]
    public AIBrainMode brainMode = AIBrainMode.UntrainedOnlineLearning;
    [Tooltip("Kaç FixedUpdate adımında bir sinir ağından yeni karar alınacağı (3 = 60ms).")]
    [Range(1, 10)] public int decisionPeriod = 3;
    [Tooltip("Bölüm / zorluk sisteminin düşman hasarını ölçeklemesi için çarpan.")]
    public float damageMultiplier = 1.0f;
    [Tooltip("Düşman kapıdan çıkıp arenaya girdiğinde ilk büyüyü atmadan önceki bekleme süresi (sn).")]
    public float entryAttackGraceSeconds = 0.75f;
    [Tooltip("Herhangi bir büyü atıldıktan sonra tüm saldırılar için ortak bekleme süresi (Global Cooldown).")]
    public float globalAttackCooldown = 1.0f;
    [Tooltip("Zorluğa göre büyü bekleme sürelerini ölçekler (Kolay > 1, Master < 1).")]
    public float attackCooldownMultiplier = 1.0f;

    [Header("Hedef ve Giriş Bağlantıları")]
    [Tooltip("Boş bırakılırsa sahnedeki 'Biz' objesini otomatik bulur.")]
    public Transform target;
    private enemyController entryController;

    [Header("Hareket ve Arena Sınırları")]
    public float moveSpeed = 5.0f;
    [Range(0.1f, 1f)] public float castSlowMultiplier = 0.45f;
    public Vector2 enemyBoundsX = new Vector2(-7.0f, 7.0f);
    public Vector2 enemyBoundsY = new Vector2(1.3f, 2.6f);

    [Header("Çift Dash & Hız Takviyesi Ayarları")]
    public float dashSpeed = 10f;
    public float shortDashDuration = 0.1f;
    public float shortDashCooldown = 2.0f;
    public float longDashDuration = 0.3f;
    public float longDashCooldown = 5.0f;
    public float dashSpeedBoostMultiplier = 1.1f;
    public float dashSpeedBoostDuration = 0.75f;
    public bool enableDashAfterimage = true;

    [Header("1. Saldırı: Tekli Alev Küresi (Attack1)")]
    public GameObject projectilePrefab;
    public Sprite projectileSprite;
    public Transform firePoint;
    public float projectileSpeed = 8.0f;
    public float projectileHitRadius = 0.52f;
    public float baseProjectileDamage = 32f;
    public float attackCooldown = 1.1f;
    public float maxAimLeadAngle = 35f;

    [Header("2. Saldırı: 3'lü Karanlık Yelpaze (Attack2)")]
    public GameObject spreadProjectilePrefab;
    public Sprite spreadProjectileSprite;
    public float spreadCooldown = 4.0f;
    public float spreadAngle = 25f;
    public float spreadProjectileSpeed = 7.6f;
    public float baseSpreadDamage = 25f;

    [Header("3. Saldırı: Kartopu -> Kar Fırtınası Alanı")]
    [Tooltip("5. adımda eklenecek özel kartopu ve kar fırtınası görselleri için hazır yuvalar.")]
    public Sprite snowballSprite;
    public Sprite blizzardZoneSprite;
    public float blizzardCooldown = 15.0f;
    public float snowballFlightSpeed = 8.6f;
    public float blizzardRadius = 1.65f;
    public float blizzardDuration = 7.0f;
    public float blizzardDamagePerSecond = 11.5f;
    [Range(0.05f, 0.8f)] public float blizzardSlowRatio = 0.50f;
    public float blizzardSlowLingerSeconds = 1.0f;

    [Header("Düşman İyileşme Orbları (Kırmızı Kalp — RL Gözlemli)")]
    public bool enableEnemyHealOrbs = true;
    public Sprite healOrbSprite;
    public RuntimeAnimatorController healOrbAnimatorController;
    public Vector2 healOrbSpawnInterval = new Vector2(20.0f, 30.0f);
    public float healOrbLifetime = 8.0f;
    public float healOrbFixedHealAmount = 35f;
    public float healOrbPickupRadius = 0.88f;

    [Header("Oyuncu Yeteneklerine Tepki (Alev / Buz / Kara Delik)")]
    public float threatDetectionRadius = 7.5f;
    public float selfHitRadius = 0.46f;
    public float iceSlowDuration = 2.5f;
    [Range(0.2f, 1f)] public float iceSlowMultiplier = 0.45f;
    public float blackHoleDangerRadius = 1.85f;
    public float blackHolePullStrength = 1.1f;

    [Header("Hareketlilik / Katı Anti-Camping & Anti-Köşe Ödül Ayarları")]
    public float campEscapeRadius = 1.6f;
    public float campThresholdSeconds = 0.75f;

    [Header("Unity İçi Hızlı Ön Eğitim Ayarları (FastSimulationTrainer)")]
    [Range(1f, 25f)] public float trainerTimeScale = 16f;
    public int trainingMaxSteps = 1500;
    public int hardExportStepThreshold = 25000;
    public int masterExportStepThreshold = 75000;
    public Vector2 playerBoundsX = new Vector2(-7.0f, 7.0f);
    public Vector2 playerBoundsY = new Vector2(-3.5f, -1.0f);
    public float simulatedPlayerSpeed = 5.0f;
    public float simFireBoltSpeed = 12f;
    public float simIceBoltSpeed = 10f;
    public int hitsToWinEpisode = 5;
    public int maxHitsTakenInEpisode = 5;

    // Eğitimsiz (Kolay) modda bölümler ve "Tekrar Dene" arasında öğrenilen ağırlıkları bellekte korur (dosya ezmez)
    private static EnemyRLBrain.ModelWeights untrainedSessionWeights;

    private EnemyRLBrain brain;
    private readonly float[] obsBuffer = new float[ObservationCount];
    private readonly bool[] attackMaskBuffer = new bool[4];
    private readonly bool[] dashMaskBuffer = new bool[3];
    private EnemyRLBrain.ActionDecision currentAction;

    // Dahili bileşenler
    private Animator animator;
    private SpriteRenderer spriteRenderer;
    private Rigidbody2D selfRb;
    private MonoBehaviour cachedPlayerController;
    private MonoBehaviour cachedSkillManager;
    private Rigidbody2D cachedPlayerRb;

    private Vector2 arenaOrigin;
    private Vector2 currentVelocity;
    private Vector2 lastTargetPos;
    private Vector2 estimatedTargetVel;

    private int fixedStepCounter;
    private int episodeDecisionSteps;
    private int completedEpisodes;
    private float currentEpisodeReward;
    private float rollingEpisodeReward;

    private float cooldownTimer;
    private float spreadCooldownTimer;
    private float blizzardCooldownTimer;
    private float globalAttackTimer;
    private float entryGraceTimer;
    private bool entryGraceStarted;
    private float castSlowTimer;
    private float iceSlowTimer;
    private float stunTimer;
    private float blackHoleDamagePerSecond;
    private float blackHoleTickTimer;
    private int blackHoleTicksRemaining;
    private float hitFlashTimer;
    private float healFlashTimer;
    private EnemyHealOrb activeHealOrb;
    private float healOrbSpawnTimer;

    private float dashTimer;
    private float shortDashCooldownTimer;
    private float longDashCooldownTimer;
    private float speedBoostTimer;
    private float afterimageSpawnTimer;
    private Vector2 dashDirection;
    private bool wasDashingLastStep;

    private Vector2 campAnchorPos;
    private float campTimer;
    private float repositionRewardCooldown;

    private int hitsLandedInEpisode;
    private int hitsTakenInEpisode;
    private bool episodeResetting;

    private bool hasWalkParam;
    private bool hasAttackParam;
    private bool hasAttack2Param;
    private bool hasLongDashParam;
    private bool hasTakeHitParam;

    private readonly List<enemyProjectile_sc> activeProjectiles = new List<enemyProjectile_sc>();
    private readonly List<enemyBlizzard_sc> activeBlizzards = new List<enemyBlizzard_sc>();
    private Transform activeRealBlackHole;
    private float realBlackHoleScanTimer;

    // Eğitim simülasyonu durumları
    private class SimulatedThreat
    {
        public GameObject visualObj;
        public Vector2 position;
        public Vector2 velocity;
        public bool isIce;
        public float closestDist = float.MaxValue;
        public bool dodgeRewardGiven;
    }

    private class SimulatedBlackHole
    {
        public GameObject visualObj;
        public Vector2 position;
        public float remainingTime;
        public float timeInside;
        public bool escapedRewardGiven;
        public bool heavyPenaltyGiven;
    }

    private readonly List<SimulatedThreat> simulatedThreats = new List<SimulatedThreat>();
    private SimulatedBlackHole simBlackHole;
    private Vector2 simPlayerGoal;
    private float simPlayerGoalTimer;
    private float simCounterShotTimer;
    private float simBlackHoleCooldownTimer;
    private float simPlayerSlowRatio;
    private float simPlayerSlowTimer;
    private bool hardModelExportedInSession;
    private float bestMasterRollingReward = float.NegativeInfinity;

    private static Sprite fallbackFireSprite;
    private static Sprite fallbackSpreadSprite;
    private static Sprite fallbackPlayerFireSprite;
    private static Sprite fallbackPlayerIceSprite;
    private static Sprite fallbackBlackHoleSprite;

    public bool IsTrainingSimulationActive => brainMode == AIBrainMode.FastSimulationTrainer;
    public EnemyRLBrain Brain => brain;
    public int TotalBrainSteps => brain != null ? brain.TotalSteps : 0;
    public int TotalBrainUpdates => brain != null ? brain.TotalUpdates : 0;
    public float RecentBrainReward => brain != null ? brain.RecentWindowReward : 0f;
    public float RollingEpisodeReward => rollingEpisodeReward;

    /// <summary>
    /// Ana Menü'den yeni bir "Kolay (Eğitimsiz)" oyun başlatıldığında çağrılır;
    /// eğitimsiz oturum ağırlıklarını sıfırlar (ön eğitimli JSON modellerine dokunmaz).
    /// </summary>
    public static void ResetUntrainedSessionMemory()
    {
        untrainedSessionWeights = null;
    }

    private void Awake()
    {
        Application.runInBackground = true;

        animator = GetComponent<Animator>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        selfRb = GetComponent<Rigidbody2D>();
        entryController = GetComponent<enemyController>();

        if (selfRb != null)
        {
            selfRb.gravityScale = 0f;
            selfRb.constraints = RigidbodyConstraints2D.FreezeRotation;
        }

        arenaOrigin = transform.parent != null ? (Vector2)transform.parent.position : Vector2.zero;
    }

    private void Start()
    {
        ResolveTargetReference();
        CacheAnimatorParameters();
        InitializeBrainForMode(brainMode);
        BeginEpisode();
    }

    /// <summary>
    /// Zorluk/Bölüm yöneticisi tarafından çalışma anında mod değiştirmek için çağrılabilir.
    /// </summary>
    public void ConfigureBrainMode(AIBrainMode mode)
    {
        brainMode = mode;
        InitializeBrainForMode(mode);
    }

    private void InitializeBrainForMode(AIBrainMode mode)
    {
        brain = new EnemyRLBrain(ObservationCount, 48, 3, 4, 3);

        switch (mode)
        {
            case AIBrainMode.UntrainedOnlineLearning:
                // 30-tohum benchmark ile doğrulanmış kararlı Online RL ayarı (köşe %6.3, sıfır pinpon)
                brain.LearningEnabled = true;
                brain.LearningRate = 5.0e-4f;
                brain.RolloutHorizon = 32;
                brain.PpoEpochs = 3;
                brain.EntropyCoef = 0.025f;
                brain.MaxGradNorm = 0.5f;

                if (untrainedSessionWeights != null)
                {
                    brain.ImportWeights(untrainedSessionWeights);
                }
                else
                {
                    brain.InitializeRandomWeights();
                    untrainedSessionWeights = brain.ExportWeightsClone();
                }
                break;

            case AIBrainMode.PretrainedHard:
                LoadPretrainedFromResources(HardModelResourcePath, allowFallbackToMaster: false);
                // Zor modda ön eğitimli model kullanılır, Resources dosyasına asla yazılmaz
                brain.LearningEnabled = true;
                brain.LearningRate = 3.5e-4f;
                brain.RolloutHorizon = 32;
                brain.EntropyCoef = 0.01f;
                break;

            case AIBrainMode.PretrainedMaster:
                LoadPretrainedFromResources(MasterModelResourcePath, allowFallbackToMaster: true);
                // Master modda tam eğitimli en güçlü ağırlıklar sabit ve kararlı çalışır
                brain.LearningEnabled = false;
                break;

            case AIBrainMode.FastSimulationTrainer:
                brain.LearningEnabled = true;
                brain.LearningRate = 6.5e-4f;
                brain.RolloutHorizon = 64;
                brain.PpoEpochs = 3;
                brain.EntropyCoef = 0.014f;
                Time.timeScale = trainerTimeScale;
                break;
        }
    }

    private void LoadPretrainedFromResources(string resourcePath, bool allowFallbackToMaster)
    {
        TextAsset asset = Resources.Load<TextAsset>(resourcePath);
        if (asset == null && allowFallbackToMaster)
        {
            asset = Resources.Load<TextAsset>(HardModelResourcePath);
        }

        if (asset != null && brain.LoadFromJson(asset.text))
        {
            return;
        }

        Debug.LogWarning($"enemyAI_sc: '{resourcePath}' ön eğitimli modeli henüz bulunamadı, başlangıç ağırlıklarıyla çalışıyor.");
        brain.InitializeRandomWeights();
    }

    private void ResolveTargetReference()
    {
        if (target == null && transform.parent != null)
        {
            Transform sibling = transform.parent.Find("Biz");
            if (sibling != null) target = sibling;
        }

        if (target == null)
        {
            GameObject bizObj = GameObject.Find("Biz");
            if (bizObj != null) target = bizObj.transform;
        }

        if (target == null)
        {
            bizController foundBiz = FindFirstObjectByType<bizController>();
            if (foundBiz != null) target = foundBiz.transform;
        }

        if (target != null)
        {
            cachedPlayerController = target.GetComponent<bizController>();
            cachedPlayerRb = target.GetComponent<Rigidbody2D>();
        }

        if (cachedSkillManager == null)
        {
            cachedSkillManager = FindFirstObjectByType<YetenekYonetici>();
        }
    }

    private void CacheAnimatorParameters()
    {
        hasWalkParam = false;
        hasAttackParam = false;
        hasAttack2Param = false;
        hasLongDashParam = false;
        hasTakeHitParam = false;
        if (animator == null || animator.runtimeAnimatorController == null) return;

        foreach (AnimatorControllerParameter param in animator.parameters)
        {
            if (param.name == "isWalking" && param.type == AnimatorControllerParameterType.Bool)
                hasWalkParam = true;
            else if (param.name == "Attack" && param.type == AnimatorControllerParameterType.Trigger)
                hasAttackParam = true;
            else if (param.name == "Attack2" && param.type == AnimatorControllerParameterType.Trigger)
                hasAttack2Param = true;
            else if (param.name == "LongDash" && param.type == AnimatorControllerParameterType.Trigger)
                hasLongDashParam = true;
            else if (param.name == "TakeHit" && param.type == AnimatorControllerParameterType.Trigger)
                hasTakeHitParam = true;
        }
    }

    /// <summary>
    /// Yeni tur / bölüm başlangıcında sahne durumunu temizler ve varsa önceki tur öğrenmesini kaydeder.
    /// </summary>
    public void BeginEpisode()
    {
        episodeResetting = false;
        ClearActiveProjectiles();
        ClearActiveBlizzards();
        ClearActiveHealOrb();
        ClearSimulatedThreats();
        ClearSimulatedBlackHole();

        fixedStepCounter = 0;
        episodeDecisionSteps = 0;
        currentEpisodeReward = 0f;

        cooldownTimer = 0f;
        spreadCooldownTimer = 0.35f;
        blizzardCooldownTimer = 0.75f;
        globalAttackTimer = 0f;
        entryGraceTimer = IsTrainingSimulationActive ? 0f : entryAttackGraceSeconds;
        entryGraceStarted = false;
        castSlowTimer = 0f;
        iceSlowTimer = 0f;
        stunTimer = 0f;
        blackHoleDamagePerSecond = 0f;
        blackHoleTickTimer = 0f;
        blackHoleTicksRemaining = 0;
        hitFlashTimer = 0f;
        healFlashTimer = 0f;
        healOrbSpawnTimer = Random.Range(healOrbSpawnInterval.x * 0.7f, healOrbSpawnInterval.y * 0.85f);
        dashTimer = 0f;
        shortDashCooldownTimer = 0f;
        longDashCooldownTimer = 0f;
        speedBoostTimer = 0f;
        afterimageSpawnTimer = 0f;
        dashDirection = Vector2.zero;
        wasDashingLastStep = false;
        campTimer = 0f;
        repositionRewardCooldown = 0.5f;
        simPlayerSlowRatio = 0f;
        simPlayerSlowTimer = 0f;

        hitsLandedInEpisode = 0;
        hitsTakenInEpisode = 0;
        currentVelocity = Vector2.zero;
        estimatedTargetVel = Vector2.zero;
        currentAction = default;
        UpdateSpriteTint();

        if (IsTrainingSimulationActive)
        {
            if (entryController != null)
            {
                entryController.CompleteEntryImmediately();
            }
            else if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = 2;
            }

            Vector2 randomEnemyPos = arenaOrigin + new Vector2(
                Random.Range(enemyBoundsX.x + 0.6f, enemyBoundsX.y - 0.6f),
                Random.Range(enemyBoundsY.x + 0.25f, enemyBoundsY.y - 0.25f)
            );
            SetSelfPosition(randomEnemyPos);

            if (target != null)
            {
                if (cachedPlayerController != null) cachedPlayerController.enabled = false;
                if (cachedSkillManager != null) cachedSkillManager.enabled = false;
                if (cachedPlayerRb != null) cachedPlayerRb.linearVelocity = Vector2.zero;

                Vector2 randomPlayerPos = arenaOrigin + new Vector2(
                    Random.Range(playerBoundsX.x + 0.5f, playerBoundsX.y - 0.5f),
                    Random.Range(playerBoundsY.x + 0.2f, playerBoundsY.y - 0.2f)
                );
                target.position = randomPlayerPos;
                PickNewSimulatedPlayerGoal();
            }

            simCounterShotTimer = Random.Range(0.9f, 1.8f);
            simBlackHoleCooldownTimer = Random.Range(3.5f, 6.5f);
        }
        else
        {
            if (cachedPlayerController != null) cachedPlayerController.enabled = true;
            if (cachedSkillManager != null) cachedSkillManager.enabled = true;
        }

        if (target != null)
        {
            lastTargetPos = target.position;
        }

        campAnchorPos = (Vector2)transform.position - arenaOrigin;
    }

    /// <summary>
    /// Bölüm bittiğinde (düşman veya oyuncu yenildiğinde ya da simülasyon turu tamamlandığında)
    /// son öğrenme güncellemesini çalıştırır ve Eğitimsiz oturum ağırlıklarını belleğe yedekler.
    /// </summary>
    public void FinishEpisode(float terminalReward = 0f, bool autoRestartEpisode = false)
    {
        if (episodeResetting) return;
        episodeResetting = true;

        if (Mathf.Abs(terminalReward) > 0.0001f)
        {
            GiveReward(terminalReward);
        }

        if (brain != null)
        {
            brain.EndEpisode();
            if (brainMode == AIBrainMode.UntrainedOnlineLearning)
            {
                untrainedSessionWeights = brain.ExportWeightsClone();
            }
        }

        completedEpisodes++;
        rollingEpisodeReward = completedEpisodes == 1
            ? currentEpisodeReward
            : Mathf.Lerp(rollingEpisodeReward, currentEpisodeReward, 0.12f);

        if (IsTrainingSimulationActive)
        {
            HandleTrainerCheckpointsAndLogs();
        }

        if (autoRestartEpisode)
        {
            BeginEpisode();
        }
    }

    private void OnDisable()
    {
        // Sahne yenilenirken veya düşman yenildiğinde (CanSistemi SetActive(false) yaptığında)
        // açık deneyimlerin boşa gitmemesi için online öğrenmeyi tamamla ve oturuma kaydet!
        if (brain != null && brain.LearningEnabled && !episodeResetting)
        {
            brain.EndEpisode();
            if (brainMode == AIBrainMode.UntrainedOnlineLearning)
            {
                untrainedSessionWeights = brain.ExportWeightsClone();
            }
        }
    }

    private void GiveReward(float amount)
    {
        currentEpisodeReward += amount;
        brain?.AddReward(amount);
    }

    private bool IsReadyToAct()
    {
        if (IsTrainingSimulationActive) return true;
        return entryController == null || entryController.HasEntered;
    }

    private bool IsDashing => dashTimer > 0f;
    private bool CanCastAnySpell() => IsReadyToAct() && !IsDashing && stunTimer <= 0f && entryGraceTimer <= 0f && globalAttackTimer <= 0f;
    private bool CanCastSingle() => CanCastAnySpell() && cooldownTimer <= 0f;
    private bool CanCastSpread() => CanCastAnySpell() && spreadCooldownTimer <= 0f;
    private bool CanCastBlizzard() => CanCastAnySpell() && blizzardCooldownTimer <= 0f;
    private bool CanShortDash() => IsReadyToAct() && !IsDashing && stunTimer <= 0f && iceSlowTimer <= 0f && shortDashCooldownTimer <= 0f;
    private bool CanLongDash() => IsReadyToAct() && !IsDashing && stunTimer <= 0f && iceSlowTimer <= 0f && longDashCooldownTimer <= 0f;

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f || brain == null) return;

        UpdateTimers(dt);

        if (IsTrainingSimulationActive)
        {
            UpdateTrainingSimulation(dt);
            if (episodeResetting) return;
        }
        else if (IsReadyToAct())
        {
            ScanRealBlackHole(dt);
        }

        if (IsReadyToAct())
        {
            UpdateHealOrbSpawner(dt);
        }

        if (target != null)
        {
            Vector2 currentTargetPos = target.position;
            Vector2 rawVel = (currentTargetPos - lastTargetPos) / dt;
            estimatedTargetVel = Vector2.Lerp(estimatedTargetVel, rawVel, 0.5f);
            lastTargetPos = currentTargetPos;
        }

        if (!IsReadyToAct())
        {
            currentVelocity = Vector2.zero;
            return;
        }

        if (stunTimer > 0f)
        {
            currentVelocity = Vector2.zero;
            UpdateVisuals(Vector2.zero);
            return;
        }

        // Karar periyodu geldiğinde sinir ağından yeni aksiyon al
        if (fixedStepCounter % decisionPeriod == 0)
        {
            FillObservations(obsBuffer);
            FillActionMasks();

            bool useDeterministic = brainMode == AIBrainMode.PretrainedMaster && !brain.LearningEnabled;
            currentAction = brain.DecideAction(obsBuffer, attackMaskBuffer, dashMaskBuffer, deterministic: useDeterministic);
            episodeDecisionSteps++;

            ExecuteDiscreteDecisions(currentAction);
            ApplyStepShapingRewards();

            if (IsTrainingSimulationActive && episodeDecisionSteps >= trainingMaxSteps)
            {
                FinishEpisode(0f, autoRestartEpisode: true);
                return;
            }
        }

        fixedStepCounter++;
        ApplyContinuousMovement(dt, currentAction);
    }

    private void UpdateTimers(float dt)
    {
        bool ready = IsReadyToAct();
        if (ready && !entryGraceStarted)
        {
            entryGraceStarted = true;
            entryGraceTimer = IsTrainingSimulationActive ? 0f : entryAttackGraceSeconds;
        }

        if (ready)
        {
            if (entryGraceTimer > 0f) entryGraceTimer = Mathf.Max(0f, entryGraceTimer - dt);
            if (globalAttackTimer > 0f) globalAttackTimer = Mathf.Max(0f, globalAttackTimer - dt);
            if (cooldownTimer > 0f) cooldownTimer = Mathf.Max(0f, cooldownTimer - dt);
            if (spreadCooldownTimer > 0f) spreadCooldownTimer = Mathf.Max(0f, spreadCooldownTimer - dt);
            if (blizzardCooldownTimer > 0f) blizzardCooldownTimer = Mathf.Max(0f, blizzardCooldownTimer - dt);
        }

        if (stunTimer > 0f)
        {
            stunTimer = Mathf.Max(0f, stunTimer - dt);
            if (blackHoleTicksRemaining > 0 && blackHoleDamagePerSecond > 0f)
            {
                blackHoleTickTimer -= dt;
                if (blackHoleTickTimer <= 0f)
                {
                    blackHoleTicksRemaining--;
                    blackHoleTickTimer += 1.0f;
                    OnHitByPlayer(blackHoleDamagePerSecond, false);
                }
            }
            if (stunTimer <= 0f)
            {
                blackHoleTicksRemaining = 0;
                blackHoleDamagePerSecond = 0f;
            }
        }
        if (castSlowTimer > 0f) castSlowTimer = Mathf.Max(0f, castSlowTimer - dt);
        if (repositionRewardCooldown > 0f) repositionRewardCooldown = Mathf.Max(0f, repositionRewardCooldown - dt);
        if (shortDashCooldownTimer > 0f) shortDashCooldownTimer = Mathf.Max(0f, shortDashCooldownTimer - dt);
        if (longDashCooldownTimer > 0f) longDashCooldownTimer = Mathf.Max(0f, longDashCooldownTimer - dt);

        if (IsReadyToAct() && stunTimer <= 0f)
        {
            Vector2 localSelf = (Vector2)transform.position - arenaOrigin;
            if (Vector2.Distance(localSelf, campAnchorPos) >= campEscapeRadius)
            {
                campAnchorPos = localSelf;
                campTimer = 0f;
                if (repositionRewardCooldown <= 0f)
                {
                    GiveReward(0.08f);
                    repositionRewardCooldown = 0.65f;
                }
            }
            else
            {
                campTimer += dt;
            }
        }

        bool tintChanged = false;
        if (dashTimer > 0f)
        {
            dashTimer = Mathf.Max(0f, dashTimer - dt);
            wasDashingLastStep = true;

            if (enableDashAfterimage)
            {
                afterimageSpawnTimer -= dt;
                if (afterimageSpawnTimer <= 0f)
                {
                    SpawnDashAfterimage();
                    afterimageSpawnTimer = 0.045f;
                }
            }

            if (dashTimer <= 0f)
            {
                speedBoostTimer = dashSpeedBoostDuration;
                wasDashingLastStep = false;
                tintChanged = true;
            }
        }
        else if (speedBoostTimer > 0f)
        {
            speedBoostTimer = Mathf.Max(0f, speedBoostTimer - dt);
            if (speedBoostTimer <= 0f) tintChanged = true;
        }
        else if (wasDashingLastStep)
        {
            wasDashingLastStep = false;
            tintChanged = true;
        }

        if (iceSlowTimer > 0f)
        {
            iceSlowTimer = Mathf.Max(0f, iceSlowTimer - dt);
            tintChanged = true;
        }
        if (hitFlashTimer > 0f)
        {
            hitFlashTimer = Mathf.Max(0f, hitFlashTimer - dt);
            tintChanged = true;
        }
        if (healFlashTimer > 0f)
        {
            healFlashTimer = Mathf.Max(0f, healFlashTimer - dt);
            tintChanged = true;
        }
        if (tintChanged)
        {
            UpdateSpriteTint();
        }
    }

    private void FillActionMasks()
    {
        // Fiziksel bekleme süresi (cooldown) maskeleri
        attackMaskBuffer[0] = true;
        attackMaskBuffer[1] = CanCastSingle();
        attackMaskBuffer[2] = CanCastSpread();
        attackMaskBuffer[3] = CanCastBlizzard();

        dashMaskBuffer[0] = true;
        dashMaskBuffer[1] = CanShortDash();
        dashMaskBuffer[2] = CanLongDash();
    }

    private void FillObservations(float[] obs)
    {
        if (target == null)
        {
            Array.Clear(obs, 0, obs.Length);
            return;
        }

        Vector2 selfPos = (Vector2)transform.position - arenaOrigin;
        Vector2 targetPos = (Vector2)target.position - arenaOrigin;
        Vector2 toTarget = targetPos - selfPos;
        float distance = toTarget.magnitude;

        // 0-1: Düşman normalize konumu
        obs[0] = NormalizeRange(selfPos.x, enemyBoundsX.x, enemyBoundsX.y);
        obs[1] = NormalizeRange(selfPos.y, enemyBoundsY.x, enemyBoundsY.y);

        // 2-4: Oyuncuya bağıl konum ve mesafe
        obs[2] = Mathf.Clamp(toTarget.x / 14f, -1f, 1f);
        obs[3] = Mathf.Clamp(toTarget.y / 7f, -1f, 1f);
        obs[4] = Mathf.Clamp01(distance / 15f);

        // 5-6: Oyuncunun tahmini hızı
        obs[5] = Mathf.Clamp(estimatedTargetVel.x / 6f, -1f, 1f);
        obs[6] = Mathf.Clamp(estimatedTargetVel.y / 6f, -1f, 1f);

        // 7-8: Düşmanın kendi hızı
        float maxSpd = Mathf.Max(moveSpeed, 0.01f);
        obs[7] = Mathf.Clamp(currentVelocity.x / maxSpd, -1f, 1f);
        obs[8] = Mathf.Clamp(currentVelocity.y / maxSpd, -1f, 1f);

        // 9-10: Tekli büyü hazırlığı ve buzlanma oranı
        obs[9] = attackCooldown > 0.01f ? Mathf.Clamp01(1f - cooldownTimer / attackCooldown) : 1f;
        obs[10] = iceSlowDuration > 0.01f ? Mathf.Clamp01(iceSlowTimer / iceSlowDuration) : 0f;

        // 11-15: En yakın gelen oyuncu mermisi (Alev 12 / Buz 10)
        if (TryGetNearestProjectileThreat(out Vector2 threatRelPos, out Vector2 threatVel))
        {
            obs[11] = 1f;
            obs[12] = Mathf.Clamp(threatRelPos.x / threatDetectionRadius, -1f, 1f);
            obs[13] = Mathf.Clamp(threatRelPos.y / threatDetectionRadius, -1f, 1f);
            obs[14] = Mathf.Clamp(threatVel.x / 14f, -1f, 1f);
            obs[15] = Mathf.Clamp(threatVel.y / 14f, -1f, 1f);
        }
        else
        {
            obs[11] = 0f;
            obs[12] = 0f;
            obs[13] = 0f;
            obs[14] = 0f;
            obs[15] = 0f;
        }

        // 16-18: Aktif Kara Delik Ultisi
        if (TryGetActiveBlackHole(out Vector2 bhRelPos))
        {
            float normRadius = Mathf.Max(blackHoleDangerRadius * 2f, 0.5f);
            obs[16] = 1f;
            obs[17] = Mathf.Clamp(bhRelPos.x / normRadius, -1f, 1f);
            obs[18] = Mathf.Clamp(bhRelPos.y / normRadius, -1f, 1f);
        }
        else
        {
            obs[16] = 0f;
            obs[17] = 0f;
            obs[18] = 0f;
        }

        // 19-21: Kısa Dash, Uzun Dash ve aktif Dash/Boost durumu
        obs[19] = shortDashCooldown > 0.01f ? Mathf.Clamp01(1f - shortDashCooldownTimer / shortDashCooldown) : 1f;
        obs[20] = longDashCooldown > 0.01f ? Mathf.Clamp01(1f - longDashCooldownTimer / longDashCooldown) : 1f;
        obs[21] = IsDashing ? 1f : (speedBoostTimer > 0f ? 0.4f : 0f);

        // 22: 3'lü Yelpaze hazırlık oranı
        obs[22] = spreadCooldown > 0.01f ? Mathf.Clamp01(1f - spreadCooldownTimer / spreadCooldown) : 1f;

        // 23-24: Kar Fırtınası hazırlık oranı ve sahnede aktif fırtına var mı
        obs[23] = blizzardCooldown > 0.01f ? Mathf.Clamp01(1f - blizzardCooldownTimer / blizzardCooldown) : 1f;
        activeBlizzards.RemoveAll(b => b == null);
        obs[24] = activeBlizzards.Count > 0 ? 1f : 0f;

        // 25-27: Düşman koridorundaki aktif iyileşme orbu algılaması (yön tamamen RL ağına verilir)
        if (activeHealOrb != null)
        {
            Vector2 orbRel = (Vector2)activeHealOrb.transform.position - (Vector2)transform.position;
            obs[25] = 1f;
            obs[26] = Mathf.Clamp(orbRel.x / 14f, -1f, 1f);
            obs[27] = Mathf.Clamp(orbRel.y / 3f, -1f, 1f);
        }
        else
        {
            obs[25] = 0f;
            obs[26] = 0f;
            obs[27] = 0f;
        }
    }

    private void ExecuteDiscreteDecisions(EnemyRLBrain.ActionDecision decision)
    {
        Vector2 modelMoveDir = new Vector2(decision.moveX, decision.moveY);

        // Dash kararı (yön tamamen sinir ağının ürettiği moveX/moveY vektöründen alınır — sıfır kural tabanlı karar!)
        if (decision.dashAction == 1 && CanShortDash())
        {
            TriggerDash(false, modelMoveDir);
        }
        else if (decision.dashAction == 2 && CanLongDash())
        {
            TriggerDash(true, modelMoveDir);
        }

        // Saldırı kararı (1: Tekli Alev, 2: 3'lü Yelpaze, 3: Kartopu -> Kar Fırtınası)
        if (decision.attackAction == 1 && CanCastSingle())
        {
            CastSingleFireball(decision.aimAdjust);
        }
        else if (decision.attackAction == 2 && CanCastSpread())
        {
            CastSpreadSpell(decision.aimAdjust);
        }
        else if (decision.attackAction == 3 && CanCastBlizzard())
        {
            CastSnowballBlizzard(decision.aimAdjust);
        }
    }

    private void ApplyContinuousMovement(float dt, EnemyRLBrain.ActionDecision decision)
    {
        Vector2 moveInput = new Vector2(decision.moveX, decision.moveY);
        if (moveInput.sqrMagnitude > 1f)
        {
            moveInput.Normalize();
        }

        if (IsDashing)
        {
            currentVelocity = dashDirection * dashSpeed;
        }
        else
        {
            float speedMult = 1f;
            if (castSlowTimer > 0f) speedMult *= castSlowMultiplier;
            if (iceSlowTimer > 0f) speedMult *= iceSlowMultiplier;
            if (speedBoostTimer > 0f) speedMult *= dashSpeedBoostMultiplier;

            currentVelocity = moveInput * (moveSpeed * speedMult);
        }

        Vector2 pullVel = Vector2.zero;
        if (TryGetActiveBlackHole(out Vector2 bhRelPos))
        {
            float bhDist = bhRelPos.magnitude;
            if (bhDist < blackHoleDangerRadius && bhDist > 0.02f)
            {
                float pullMult = IsDashing ? 0.35f : 1f;
                pullVel = (bhRelPos / bhDist) * (blackHolePullStrength * pullMult);
            }
        }

        Vector2 nextPos = (Vector2)transform.position + (currentVelocity + pullVel) * dt;
        nextPos.x = Mathf.Clamp(nextPos.x, arenaOrigin.x + enemyBoundsX.x, arenaOrigin.x + enemyBoundsX.y);
        nextPos.y = Mathf.Clamp(nextPos.y, arenaOrigin.y + enemyBoundsY.x, arenaOrigin.y + enemyBoundsY.y);
        SetSelfPosition(nextPos);

        UpdateVisuals(IsDashing ? dashDirection : moveInput);
    }

    private void TriggerDash(bool isLongDash, Vector2 modelMoveVec)
    {
        // Yön %100 sinir ağı çıktısından gelir (kural tabanlı kaçış yönü seçimi yoktur)
        Vector2 chosenDir = modelMoveVec.sqrMagnitude > 0.0001f
            ? modelMoveVec.normalized
            : new Vector2(modelMoveVec.x >= 0f ? 1f : -1f, 0f);

        dashDirection = chosenDir;
        dashTimer = isLongDash ? longDashDuration : shortDashDuration;
        afterimageSpawnTimer = 0f;
        wasDashingLastStep = true;

        if (isLongDash)
        {
            longDashCooldownTimer = longDashCooldown;
            if (hasLongDashParam && animator != null)
            {
                animator.SetTrigger("LongDash");
            }
        }
        else
        {
            shortDashCooldownTimer = shortDashCooldown;
        }

        if (enableDashAfterimage)
        {
            SpawnDashAfterimage();
            afterimageSpawnTimer = 0.045f;
        }
        if (!IsTrainingSimulationActive)
        {
            GameAudioManager.PlayEnemyDash(isLongDash);
        }
        UpdateSpriteTint();

        Vector2 localSelf = (Vector2)transform.position - arenaOrigin;
        EvaluateDashReflexReward(isLongDash, chosenDir, localSelf);
    }

    private void CastSingleFireball(float aimAdjust)
    {
        if (target == null) return;

        float cdMult = Mathf.Max(0.25f, attackCooldownMultiplier);
        cooldownTimer = attackCooldown * cdMult;
        globalAttackTimer = Mathf.Max(globalAttackTimer, globalAttackCooldown);
        castSlowTimer = 0.22f;

        if (hasAttackParam && animator != null)
        {
            animator.SetTrigger("Attack");
        }

        Vector2 spawnPos = GetSpellSpawnPosition();
        Vector2 baseDir = GetDirectionToTarget(spawnPos);
        Vector2 finalDir = RotateVector(baseDir, aimAdjust * maxAimLeadAngle);

        GameObject projObj = CreateOrInstantiateProjectile(spawnPos, false);
        enemyProjectile_sc proj = projObj.GetComponent<enemyProjectile_sc>();
        if (proj == null) proj = projObj.AddComponent<enemyProjectile_sc>();
        proj.damage = baseProjectileDamage * damageMultiplier;
        proj.ConfigureImpactEffect(SpellVfxLibrary.FireBurstFrames, 1.45f);

        activeProjectiles.RemoveAll(p => p == null);
        activeProjectiles.Add(proj);
        proj.Launch(this, target, finalDir, projectileSpeed, projectileHitRadius, arenaOrigin, 1f, 1f);
        if (!IsTrainingSimulationActive) GameAudioManager.PlayEnemyFire();
    }

    private void CastSpreadSpell(float aimAdjust)
    {
        if (target == null) return;

        float cdMult = Mathf.Max(0.25f, attackCooldownMultiplier);
        spreadCooldownTimer = spreadCooldown * cdMult;
        globalAttackTimer = Mathf.Max(globalAttackTimer, globalAttackCooldown);
        cooldownTimer = Mathf.Max(cooldownTimer, globalAttackCooldown);
        castSlowTimer = 0.28f;

        TriggerHeavyCastAnimation();

        Vector2 spawnPos = GetSpellSpawnPosition();
        Vector2 baseDir = GetDirectionToTarget(spawnPos);
        float centerOffset = aimAdjust * (maxAimLeadAngle * 0.7f);
        float[] fanAngles = { -spreadAngle, 0f, spreadAngle };

        activeProjectiles.RemoveAll(p => p == null);

        for (int i = 0; i < fanAngles.Length; i++)
        {
            Vector2 shotDir = RotateVector(baseDir, centerOffset + fanAngles[i]);
            GameObject projObj = CreateOrInstantiateProjectile(spawnPos, true);
            enemyProjectile_sc proj = projObj.GetComponent<enemyProjectile_sc>();
            if (proj == null) proj = projObj.AddComponent<enemyProjectile_sc>();
            proj.damage = baseSpreadDamage * damageMultiplier;
            proj.ConfigureImpactEffect(SpellVfxLibrary.VoidCollapseFrames, 1.35f);

            activeProjectiles.Add(proj);
            proj.Launch(this, target, shotDir, spreadProjectileSpeed, projectileHitRadius, arenaOrigin, 0.85f, 0.55f);
        }
        if (!IsTrainingSimulationActive) GameAudioManager.PlayEnemySpread();
    }

    private void CastSnowballBlizzard(float aimAdjust)
    {
        if (target == null) return;

        float cdMult = Mathf.Max(0.25f, attackCooldownMultiplier);
        blizzardCooldownTimer = blizzardCooldown * cdMult;
        globalAttackTimer = Mathf.Max(globalAttackTimer, globalAttackCooldown);
        cooldownTimer = Mathf.Max(cooldownTimer, globalAttackCooldown);
        castSlowTimer = 0.28f;

        TriggerHeavyCastAnimation();

        Vector2 spawnPos = GetSpellSpawnPosition();
        // Modelin aimAdjust çıktısına göre oyuncu koridorunda (-7..7, -3.5..-1.0) hedef iniş noktası
        Vector2 targetPos = target.position;
        Vector2 leadTarget = targetPos + new Vector2(aimAdjust * 2.6f, 0f);
        leadTarget.x = Mathf.Clamp(leadTarget.x, arenaOrigin.x + playerBoundsX.x + 0.6f, arenaOrigin.x + playerBoundsX.y - 0.6f);
        leadTarget.y = Mathf.Clamp(leadTarget.y, arenaOrigin.y + playerBoundsY.x + 0.2f, arenaOrigin.y + playerBoundsY.y - 0.2f);

        GameObject snowObj = new GameObject("EnemySnowballBlizzard");
        snowObj.transform.position = spawnPos;
        enemyBlizzard_sc blizzard = snowObj.AddComponent<enemyBlizzard_sc>();

        activeBlizzards.RemoveAll(b => b == null);
        activeBlizzards.Add(blizzard);

        blizzard.LaunchSnowball(
            this,
            target,
            leadTarget,
            snowballFlightSpeed,
            blizzardRadius,
            blizzardDuration,
            blizzardDamagePerSecond * damageMultiplier,
            blizzardSlowRatio,
            blizzardSlowLingerSeconds,
            snowballSprite,
            blizzardZoneSprite);
        if (!IsTrainingSimulationActive) GameAudioManager.PlayEnemySnowball();
    }

    private Vector2 GetSpellSpawnPosition()
    {
        return firePoint != null
            ? (Vector2)firePoint.position
            : (Vector2)transform.position + new Vector2(0f, -0.25f);
    }

    private Vector2 GetDirectionToTarget(Vector2 fromPos)
    {
        Vector2 dir = (Vector2)target.position - fromPos;
        return dir.sqrMagnitude < 0.0001f ? Vector2.down : dir.normalized;
    }

    private void TriggerHeavyCastAnimation()
    {
        if (animator == null) return;
        if (hasAttack2Param) animator.SetTrigger("Attack2");
        else if (hasAttackParam) animator.SetTrigger("Attack");
    }

    private GameObject CreateOrInstantiateProjectile(Vector2 spawnPos, bool isSpread)
    {
        GameObject prefabToUse = isSpread && spreadProjectilePrefab != null
            ? spreadProjectilePrefab
            : projectilePrefab;

        if (prefabToUse != null)
        {
            return Instantiate(prefabToUse, spawnPos, Quaternion.identity);
        }

        GameObject go = new GameObject(isSpread ? "EnemyDarkSpreadOrb" : "EnemyFireball");
        go.transform.position = spawnPos;

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        Sprite customOverride = isSpread ? spreadProjectileSprite : projectileSprite;
        Sprite[] animatedFrames = customOverride == null
            ? (isSpread ? SpellVfxLibrary.ArcaneMissileFrames : SpellVfxLibrary.FireballFrames)
            : null;

        if (animatedFrames != null && animatedFrames.Length > 0)
        {
            SpellSpriteAnimator anim = go.AddComponent<SpellSpriteAnimator>();
            anim.Play(animatedFrames, fps: 12f, shouldLoop: true, destroyWhenDone: false);
            go.transform.localScale = isSpread ? new Vector3(1.28f, 1.28f, 1f) : new Vector3(1.38f, 1.38f, 1f);
        }
        else
        {
            go.transform.localScale = isSpread ? new Vector3(1.15f, 1.15f, 1f) : new Vector3(1.1f, 1.1f, 1f);
            if (isSpread)
            {
                sr.sprite = spreadProjectileSprite != null ? spreadProjectileSprite : GetOrCreateSpreadSprite();
            }
            else
            {
                sr.sprite = projectileSprite != null ? projectileSprite : GetOrCreateFireSprite();
            }
        }
        sr.sortingOrder = 6;

        CircleCollider2D col = go.AddComponent<CircleCollider2D>();
        col.isTrigger = true;
        col.radius = 0.22f;

        Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;

        return go;
    }

    private void SpawnDashAfterimage()
    {
        if (spriteRenderer == null || spriteRenderer.sprite == null) return;

        GameObject ghost = new GameObject("EnemyDashGhost");
        ghost.transform.position = transform.position;
        ghost.transform.rotation = transform.rotation;
        ghost.transform.localScale = transform.localScale;

        SpriteRenderer gsr = ghost.AddComponent<SpriteRenderer>();
        gsr.sprite = spriteRenderer.sprite;
        gsr.flipX = spriteRenderer.flipX;
        gsr.sortingLayerID = spriteRenderer.sortingLayerID;
        gsr.sortingOrder = spriteRenderer.sortingOrder - 1;
        gsr.color = new Color(0.68f, 0.25f, 1f, 0.55f);

        var fade = ghost.AddComponent<DashAfterimageFade>();
        fade.Init(gsr, 0.22f);
    }

    private void UpdateVisuals(Vector2 moveInput)
    {
        bool moving = moveInput.sqrMagnitude > 0.03f;
        if (hasWalkParam && animator != null)
        {
            animator.SetBool("isWalking", moving);
        }

        if (spriteRenderer != null)
        {
            if (Mathf.Abs(moveInput.x) > 0.15f)
            {
                spriteRenderer.flipX = moveInput.x < 0f;
            }
            else if (target != null)
            {
                spriteRenderer.flipX = target.position.x < transform.position.x;
            }
        }
    }

    private void UpdateSpriteTint()
    {
        if (spriteRenderer == null) return;

        if (hitFlashTimer > 0f)
            spriteRenderer.color = new Color(1f, 0.45f, 0.45f, 1f);
        else if (healFlashTimer > 0f)
            spriteRenderer.color = new Color(0.55f, 1f, 0.68f, 1f);
        else if (IsDashing)
            spriteRenderer.color = new Color(0.82f, 0.6f, 1f, 0.85f);
        else if (iceSlowTimer > 0f)
            spriteRenderer.color = new Color(0.55f, 0.88f, 1f, 1f);
        else if (speedBoostTimer > 0f)
            spriteRenderer.color = new Color(1f, 0.92f, 0.72f, 1f);
        else
            spriteRenderer.color = Color.white;
    }

    // ---------------- ÖDÜL VE GERİ BİLDİRİM METOTLARI ----------------

    private void EvaluateDashReflexReward(bool isLongDash, Vector2 chosenDir, Vector2 localSelf)
    {
        bool projectileDanger = TryGetProjectileEscapeDirection(localSelf, out Vector2 projEscape, out float lateralOffset)
            && lateralOffset < 1.55f;

        bool blackHoleDanger = TryGetActiveBlackHole(out Vector2 bhRelPos)
            && bhRelPos.magnitude < blackHoleDangerRadius;

        if (blackHoleDanger)
        {
            Vector2 awayFromHole = bhRelPos.sqrMagnitude > 0.001f ? (-bhRelPos).normalized : chosenDir;
            float align = Vector2.Dot(chosenDir, awayFromHole);
            if (align > 0.35f) GiveReward(isLongDash ? 0.28f : 0.18f);
            else if (align < -0.2f) GiveReward(-0.10f);
            return;
        }

        if (projectileDanger)
        {
            float align = Vector2.Dot(chosenDir, projEscape);
            if (align > 0.35f) GiveReward(isLongDash ? 0.24f : 0.22f);
            else if (align < -0.2f) GiveReward(-0.10f);
            return;
        }

        GiveReward(isLongDash ? -0.16f : -0.08f);
    }

    private void ApplyStepShapingRewards()
    {
        if (target == null) return;

        Vector2 localSelfPos = (Vector2)transform.position - arenaOrigin;
        Vector2 localTargetPos = (Vector2)target.position - arenaOrigin;
        float dist = Vector2.Distance(localSelfPos, localTargetPos);
        bool isCamping = campTimer >= campThresholdSeconds;

        // Yumuşak Kuadratik Merkezleme + Yönlü Geri Dönüş RL Ödülü (pinpon salınımını önler, kural tabanlı değildir)
        float absX = Mathf.Abs(localSelfPos.x);
        float normX = Mathf.Clamp01(absX / 7.0f);
        GiveReward(-0.045f * normX * normX);

        if (!isCamping && absX <= 3.5f && Mathf.Abs(currentVelocity.x) > 1.5f)
        {
            GiveReward(0.015f);
        }
        else if (dist < 2.1f)
        {
            GiveReward(-0.004f);
        }

        // Anti-Camping cezası (0.75 sn yerinde durursa)
        if (isCamping)
        {
            float extraCamp = Mathf.Clamp01((campTimer - campThresholdSeconds) / 1.0f);
            GiveReward(-0.04f - 0.08f * extraCamp);
        }

        // |x| > 3.5 bölgesinde yumuşak yönlü geri dönüş gradyanı (merkeze yönelirse ödül, duvara iterse ceza)
        if (absX > 3.5f)
        {
            float outerRatio = Mathf.Clamp01((absX - 3.5f) / 3.5f);
            float towardCenterX = -Mathf.Sign(localSelfPos.x);
            float escapeAlign = currentAction.moveX * towardCenterX;
            GiveReward(escapeAlign * (0.04f + 0.06f * outerRatio));
        }

        float edgeDistY = Mathf.Min(localSelfPos.y - enemyBoundsY.x, enemyBoundsY.y - localSelfPos.y);
        if (edgeDistY < 0.18f)
        {
            GiveReward(-0.025f);
        }

        if (TryGetProjectileEscapeDirection(localSelfPos, out Vector2 escapeDir, out float lateralOffset) &&
            lateralOffset < 1.35f)
        {
            float evadeSpeed = Vector2.Dot(currentVelocity, escapeDir);
            if (evadeSpeed > 1.2f)
                GiveReward(0.02f);
            else if (lateralOffset < 0.9f && (currentVelocity.sqrMagnitude < 0.6f || evadeSpeed < -0.4f))
                GiveReward(-0.02f);
        }

        if (TryGetActiveBlackHole(out Vector2 bhRelPos))
        {
            float bhDist = bhRelPos.magnitude;
            if (bhDist < blackHoleDangerRadius)
            {
                float severity = 1f - Mathf.Clamp01(bhDist / blackHoleDangerRadius);
                GiveReward(-0.02f - 0.02f * severity);
            }
        }

        // Aktif iyileşme orbu varsa ve acil tehlike yoksa orba yaklaşmayı hafifçe ödüllendir (RL yönlendirmesi)
        if (activeHealOrb != null && currentVelocity.sqrMagnitude > 0.4f)
        {
            Vector2 toOrb = (Vector2)activeHealOrb.transform.position - (Vector2)transform.position;
            if (toOrb.sqrMagnitude > 0.1f)
            {
                float approach = Vector2.Dot(currentVelocity, toOrb.normalized);
                if (approach > 1.2f) GiveReward(0.015f);
            }
        }
    }

    public void NotifyHealOrbCollected()
    {
        activeHealOrb = null;
        healFlashTimer = 0.25f;
        UpdateSpriteTint();
        GiveReward(0.75f);
    }

    public void NotifyHealOrbDestroyedByPlayer()
    {
        activeHealOrb = null;
        GiveReward(-0.12f);
    }

    public void NotifyHealOrbExpired()
    {
        activeHealOrb = null;
    }

    private void UpdateHealOrbSpawner(float dt)
    {
        if (!enableEnemyHealOrbs) return;
        if (activeHealOrb != null) return;

        healOrbSpawnTimer -= dt;
        if (healOrbSpawnTimer > 0f) return;

        // Can %96'nın üstündeyse gerçek oyunda boşuna spawn etme, kısa süre sonra tekrar kontrol et
        if (!IsTrainingSimulationActive)
        {
            CanSistemi cs = GetComponent<CanSistemi>();
            if (cs != null && !cs.OlduMu && cs.mevcutCan >= cs.maxCan * 0.96f)
            {
                healOrbSpawnTimer = 2.0f;
                return;
            }
        }

        SpawnEnemyHealOrb();
        healOrbSpawnTimer = Random.Range(healOrbSpawnInterval.x, healOrbSpawnInterval.y);
    }

    private void SpawnEnemyHealOrb()
    {
        // Kırmızı kalp orblarını köşe duvarlarına değil, aktif orta savaş alanına ([-5.2, 5.2]) yerleştir
        float minOrbX = Mathf.Max(enemyBoundsX.x + 1.8f, -5.2f);
        float maxOrbX = Mathf.Min(enemyBoundsX.y - 1.8f, 5.2f);
        Vector2 selfLocal = (Vector2)transform.position - arenaOrigin;
        Vector2 spawnLocal = new Vector2(
            Random.Range(minOrbX, maxOrbX),
            Random.Range(enemyBoundsY.x + 0.14f, enemyBoundsY.y - 0.14f));

        // Düşmanın hemen üstünde belirmemesi için en az 2.4 birim uzakta seç
        for (int tries = 0; tries < 8; tries++)
        {
            if (Vector2.Distance(spawnLocal, selfLocal) >= 2.4f) break;
            spawnLocal = new Vector2(
                Random.Range(minOrbX, maxOrbX),
                Random.Range(enemyBoundsY.x + 0.14f, enemyBoundsY.y - 0.14f));
        }

        GameObject orbObj = new GameObject("EnemyHealOrb");
        orbObj.transform.position = arenaOrigin + spawnLocal;
        activeHealOrb = orbObj.AddComponent<EnemyHealOrb>();
        activeHealOrb.Initialize(
            this,
            GetComponent<CanSistemi>(),
            healOrbFixedHealAmount,
            healOrbLifetime,
            healOrbPickupRadius,
            healOrbSprite,
            healOrbAnimatorController);
    }

    private void ClearActiveHealOrb()
    {
        if (activeHealOrb != null)
        {
            Destroy(activeHealOrb.gameObject);
            activeHealOrb = null;
        }
    }

    public void NotifyProjectileHit(float rewardScale = 1f)
    {
        GiveReward(1.0f * rewardScale);
        hitsLandedInEpisode++;

        if (IsTrainingSimulationActive && hitsLandedInEpisode >= hitsToWinEpisode)
        {
            FinishEpisode(0.5f, autoRestartEpisode: true);
        }
    }

    public void NotifyProjectileMissed(float closestApproach, float missScale = 1f)
    {
        if (closestApproach < 2.0f)
        {
            float nearBonus = Mathf.Lerp(0.05f, 0f, closestApproach / 2.0f);
            GiveReward((nearBonus - 0.06f) * missScale);
        }
        else
        {
            GiveReward(-0.08f * missScale);
        }
    }

    public void NotifyBlizzardCaughtTarget()
    {
        GiveReward(0.45f);
    }

    public void NotifyBlizzardDamageTick()
    {
        GiveReward(0.18f);
    }

    public void NotifyBlizzardExpiredWithoutHit()
    {
        GiveReward(-0.08f);
    }

    public void NotifySimulatedPlayerInBlizzard(float slowRatio, float lingerSeconds)
    {
        if (!IsTrainingSimulationActive) return;
        simPlayerSlowRatio = Mathf.Clamp(slowRatio, 0f, 0.85f);
        simPlayerSlowTimer = Mathf.Max(simPlayerSlowTimer, lingerSeconds);
    }

    public void ApplyIceSlow()
    {
        iceSlowTimer = iceSlowDuration;
        UpdateSpriteTint();
    }

    public void ApplyBlackHoleStun(float stunDuration, float damagePerSecond)
    {
        stunTimer = Mathf.Max(stunTimer, stunDuration);
        dashTimer = 0f;
        currentVelocity = Vector2.zero;

        // Tuttuğu her saniye damagePerSecond hasar uygular (örn. 3 sn x 45 = 135 hasar: 0., 1. ve 2. saniye)
        int totalTicks = Mathf.Max(1, Mathf.RoundToInt(stunDuration));
        blackHoleDamagePerSecond = damagePerSecond;
        blackHoleTicksRemaining = totalTicks - 1;
        blackHoleTickTimer = 1.0f;

        OnHitByPlayer(damagePerSecond, false);
    }

    public void OnHitByPlayer(float damage = 10f, bool isIce = false)
    {
        if (!IsTrainingSimulationActive)
        {
            GetComponent<CanSistemi>()?.HasarAl(damage);
        }

        hitFlashTimer = 0.14f;
        if (hasTakeHitParam && animator != null)
        {
            animator.SetTrigger("TakeHit");
        }

        if (isIce) ApplyIceSlow();
        else UpdateSpriteTint();

        GiveReward(isIce ? -0.65f : -0.6f);
        hitsTakenInEpisode++;

        if (IsTrainingSimulationActive && hitsTakenInEpisode >= maxHitsTakenInEpisode)
        {
            FinishEpisode(-0.4f, autoRestartEpisode: true);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other == null) return;

        if (SafeCompareTag(other.gameObject, "alev"))
        {
            OnHitByPlayer(18f, false);
            NotifyPlayerNonUltiHit(18f);
            Destroy(other.gameObject);
        }
        else if (SafeCompareTag(other.gameObject, "buz"))
        {
            OnHitByPlayer(22f, true);
            NotifyPlayerNonUltiHit(22f);
            Destroy(other.gameObject);
        }
        else if (other.TryGetComponent<MeteorMermi>(out MeteorMermi meteor))
        {
            // MeteorMermi kendi içinde CanSistemi.TakeDamage çağırır; burada görsel tepki, RL cezası ve Ulti CD kısaltması uygulanır
            hitFlashTimer = 0.18f;
            if (hasTakeHitParam && animator != null) animator.SetTrigger("TakeHit");
            UpdateSpriteTint();
            GiveReward(-0.75f);
            hitsTakenInEpisode++;
            NotifyPlayerNonUltiHit(meteor.hasar);
        }
    }

    private void NotifyPlayerNonUltiHit(float damage)
    {
        if (IsTrainingSimulationActive) return;
        if (cachedSkillManager == null) cachedSkillManager = FindFirstObjectByType<YetenekYonetici>();
        if (cachedSkillManager is YetenekYonetici yy)
        {
            yy.ReduceUltiCooldownFromDamage(damage);
        }
    }

    // ---------------- TEHDİT ALGILAMA (GERÇEK OYUN + SİMÜLASYON ORTAK) ----------------

    private void ScanRealBlackHole(float dt)
    {
        realBlackHoleScanTimer -= dt;
        if (realBlackHoleScanTimer > 0f) return;
        realBlackHoleScanTimer = 0.12f;

        if (activeRealBlackHole == null)
        {
            Animator[] anims = FindObjectsByType<Animator>(FindObjectsSortMode.None);
            for (int i = 0; i < anims.Length; i++)
            {
                if (anims[i] == null || anims[i] == animator) continue;
                string objName = anims[i].gameObject.name;
                if (objName.IndexOf("Ulti", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("KaraDelik", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    activeRealBlackHole = anims[i].transform;
                    break;
                }
            }
        }
    }

    private bool IsRealPlayerProjectile(Rigidbody2D rb)
    {
        if (rb == null || rb == selfRb || rb == cachedPlayerRb) return false;
        if (target != null && rb.transform == target) return false;
        if (rb.GetComponent<enemyProjectile_sc>() != null) return false;
        return rb.linearVelocity.sqrMagnitude > 1.0f;
    }

    private bool TryGetNearestProjectileThreat(out Vector2 relPos, out Vector2 vel)
    {
        relPos = Vector2.zero;
        vel = Vector2.zero;
        Vector2 selfPos = transform.position;
        float bestDistSq = threatDetectionRadius * threatDetectionRadius;
        bool found = false;

        for (int i = 0; i < simulatedThreats.Count; i++)
        {
            SimulatedThreat th = simulatedThreats[i];
            Vector2 toSelf = selfPos - th.position;
            if (Vector2.Dot(th.velocity, toSelf) <= 0f) continue;

            float dSq = toSelf.sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                relPos = th.position - selfPos;
                vel = th.velocity;
                found = true;
            }
        }

        if (!IsTrainingSimulationActive)
        {
            Rigidbody2D[] bodies = FindObjectsByType<Rigidbody2D>(FindObjectsSortMode.None);
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody2D rb = bodies[i];
                if (!IsRealPlayerProjectile(rb)) continue;

                Vector2 objPos = rb.transform.position;
                Vector2 objVel = rb.linearVelocity;
                Vector2 toSelf = selfPos - objPos;
                if (Vector2.Dot(objVel, toSelf) <= 0.5f) continue;

                float dSq = toSelf.sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    relPos = objPos - selfPos;
                    vel = objVel;
                    found = true;
                }
            }
        }

        return found;
    }

    private bool TryGetProjectileEscapeDirection(Vector2 localSelfPos, out Vector2 escapeDir, out float lateralOffset)
    {
        escapeDir = Vector2.zero;
        lateralOffset = float.MaxValue;

        if (!TryGetNearestProjectileThreat(out Vector2 threatRelPos, out Vector2 threatVel) ||
            threatVel.sqrMagnitude <= 0.5f)
        {
            return false;
        }

        Vector2 boltDir = threatVel.normalized;
        Vector2 toSelf = -threatRelPos;
        float along = Vector2.Dot(toSelf, boltDir);
        if (along <= 0f) return false;

        Vector2 perpVec = toSelf - boltDir * along;
        lateralOffset = perpVec.magnitude;

        if (lateralOffset > 0.08f)
        {
            escapeDir = perpVec / lateralOffset;
        }
        else
        {
            Vector2 rightPerp = new Vector2(-boltDir.y, boltDir.x);
            float roomRight = enemyBoundsX.y - localSelfPos.x;
            float roomLeft = localSelfPos.x - enemyBoundsX.x;
            float preferredXSign = roomRight >= roomLeft ? 1f : -1f;
            escapeDir = (rightPerp.x * preferredXSign >= 0f) ? rightPerp : -rightPerp;
        }

        return true;
    }

    private bool TryGetActiveBlackHole(out Vector2 relPos)
    {
        relPos = Vector2.zero;
        Vector2 selfPos = transform.position;

        if (simBlackHole != null)
        {
            relPos = simBlackHole.position - selfPos;
            return true;
        }

        if (!IsTrainingSimulationActive && activeRealBlackHole != null)
        {
            relPos = (Vector2)activeRealBlackHole.position - selfPos;
            return true;
        }

        return false;
    }

    // ---------------- UNITY İÇİ HIZLI ÖN EĞİTİM SİMÜLASYONU ----------------

    private void UpdateTrainingSimulation(float dt)
    {
        if (simPlayerSlowTimer > 0f)
        {
            simPlayerSlowTimer -= dt;
            if (simPlayerSlowTimer <= 0f)
            {
                simPlayerSlowTimer = 0f;
                simPlayerSlowRatio = 0f;
            }
        }

        if (target != null)
        {
            simPlayerGoalTimer -= dt;
            Vector2 currentPlayerPos = target.position;
            if (simPlayerGoalTimer <= 0f || Vector2.Distance(currentPlayerPos, simPlayerGoal) < 0.35f)
            {
                PickNewSimulatedPlayerGoal();
            }

            Vector2 dodgeOffset = Vector2.zero;
            for (int i = activeProjectiles.Count - 1; i >= 0; i--)
            {
                if (activeProjectiles[i] == null)
                {
                    activeProjectiles.RemoveAt(i);
                    continue;
                }

                Vector2 toPlayer = currentPlayerPos - (Vector2)activeProjectiles[i].transform.position;
                if (toPlayer.sqrMagnitude < 5.5f && toPlayer.y < 0.2f)
                {
                    dodgeOffset.x += Mathf.Sign(toPlayer.x == 0f ? 1f : toPlayer.x) * 0.85f;
                }
            }

            // Aktif Kar Fırtınası alanından dışarı çıkmaya çalışan simüle oyuncu
            for (int i = activeBlizzards.Count - 1; i >= 0; i--)
            {
                if (activeBlizzards[i] == null)
                {
                    activeBlizzards.RemoveAt(i);
                    continue;
                }
                if (!activeBlizzards[i].IsZoneActive) continue;

                Vector2 away = currentPlayerPos - activeBlizzards[i].ZoneCenter;
                if (away.magnitude < activeBlizzards[i].ZoneRadius + 0.25f)
                {
                    dodgeOffset += (away.sqrMagnitude > 0.001f ? away.normalized : Vector2.right) * 1.1f;
                }
            }

            Vector2 desiredDir = (simPlayerGoal - currentPlayerPos).normalized + dodgeOffset;
            if (desiredDir.sqrMagnitude > 1f) desiredDir.Normalize();

            float simSpeedMult = simPlayerSlowTimer > 0f ? (1f - simPlayerSlowRatio) : 1f;
            Vector2 nextPlayerPos = currentPlayerPos + desiredDir * (simulatedPlayerSpeed * simSpeedMult * dt);
            nextPlayerPos.x = Mathf.Clamp(nextPlayerPos.x, arenaOrigin.x + playerBoundsX.x, arenaOrigin.x + playerBoundsX.y);
            nextPlayerPos.y = Mathf.Clamp(nextPlayerPos.y, arenaOrigin.y + playerBoundsY.x, arenaOrigin.y + playerBoundsY.y);
            target.position = nextPlayerPos;

            simCounterShotTimer -= dt;
            if (simCounterShotTimer <= 0f)
            {
                SpawnSimulatedThreat(nextPlayerPos);
                simCounterShotTimer = Random.Range(1.25f, 2.35f);
            }

            if (simBlackHole == null)
            {
                simBlackHoleCooldownTimer -= dt;
                if (simBlackHoleCooldownTimer <= 0f)
                {
                    SpawnSimulatedBlackHole(transform.position);
                    simBlackHoleCooldownTimer = Random.Range(5.5f, 8.5f);
                }
            }
        }

        UpdateSimulatedThreats(dt);
        if (episodeResetting) return;

        UpdateSimulatedBlackHole(dt);
    }

    private void PickNewSimulatedPlayerGoal()
    {
        simPlayerGoal = arenaOrigin + new Vector2(
            Random.Range(playerBoundsX.x + 0.3f, playerBoundsX.y - 0.3f),
            Random.Range(playerBoundsY.x + 0.15f, playerBoundsY.y - 0.15f)
        );
        simPlayerGoalTimer = Random.Range(0.7f, 1.8f);
    }

    private void SpawnSimulatedThreat(Vector2 fromPos)
    {
        Vector2 toEnemy = (Vector2)transform.position - fromPos;
        if (toEnemy.sqrMagnitude < 0.001f) toEnemy = Vector2.up;
        Vector2 dir = RotateVector(toEnemy.normalized, Random.Range(-9f, 9f));

        bool isIce = Random.value < 0.4f;
        float threatSpeed = isIce ? simIceBoltSpeed : simFireBoltSpeed;

        GameObject vis = new GameObject(isIce ? "SimPlayerIceBolt" : "SimPlayerFireBolt");
        vis.transform.position = fromPos;
        vis.transform.localScale = new Vector3(0.85f, 0.85f, 1f);
        SpriteRenderer sr = vis.AddComponent<SpriteRenderer>();
        sr.sprite = isIce ? GetOrCreatePlayerIceSprite() : GetOrCreatePlayerFireSprite();
        sr.sortingOrder = 6;

        simulatedThreats.Add(new SimulatedThreat
        {
            visualObj = vis,
            position = fromPos,
            velocity = dir * threatSpeed,
            isIce = isIce,
            closestDist = Vector2.Distance(fromPos, transform.position)
        });
    }

    private void UpdateSimulatedThreats(float dt)
    {
        Vector2 selfPos = transform.position;

        for (int i = simulatedThreats.Count - 1; i >= 0; i--)
        {
            SimulatedThreat th = simulatedThreats[i];
            Vector2 prev = th.position;
            Vector2 next = prev + th.velocity * dt;
            th.position = next;

            if (th.visualObj != null)
            {
                th.visualObj.transform.position = next;
            }

            float segDist = DistancePointToSegment(selfPos, prev, next);
            if (segDist < th.closestDist)
            {
                th.closestDist = segDist;
            }

            if (segDist <= selfHitRadius)
            {
                bool wasIce = th.isIce;
                RemoveSimulatedThreatAt(i);
                OnHitByPlayer(10f, wasIce);
                if (episodeResetting || i > simulatedThreats.Count) return;
                continue;
            }

            if (!th.dodgeRewardGiven && th.closestDist < 2.2f && Vector2.Dot(th.velocity, selfPos - next) < -0.25f)
            {
                th.dodgeRewardGiven = true;
                GiveReward(0.32f);
            }

            Vector2 relArena = next - arenaOrigin;
            if (Mathf.Abs(relArena.x) > 10.5f || Mathf.Abs(relArena.y) > 6.5f)
            {
                if (!th.dodgeRewardGiven && th.closestDist < 2.2f)
                {
                    GiveReward(0.32f);
                }
                RemoveSimulatedThreatAt(i);
            }
        }
    }

    private void SpawnSimulatedBlackHole(Vector2 spawnCenter)
    {
        ClearSimulatedBlackHole();

        GameObject vis = new GameObject("SimUltiBlackHole");
        vis.transform.position = spawnCenter;
        float diameter = blackHoleDangerRadius * 2f;
        vis.transform.localScale = new Vector3(diameter, diameter, 1f);

        SpriteRenderer sr = vis.AddComponent<SpriteRenderer>();
        sr.sprite = GetOrCreateBlackHoleSprite();
        sr.sortingOrder = 1;

        simBlackHole = new SimulatedBlackHole
        {
            visualObj = vis,
            position = spawnCenter,
            remainingTime = 3.0f
        };
    }

    private void UpdateSimulatedBlackHole(float dt)
    {
        if (simBlackHole == null) return;

        simBlackHole.remainingTime -= dt;
        if (simBlackHole.visualObj != null)
        {
            simBlackHole.visualObj.transform.Rotate(0f, 0f, -180f * dt);
        }

        float dist = Vector2.Distance(transform.position, simBlackHole.position);
        if (dist < blackHoleDangerRadius)
        {
            simBlackHole.timeInside += dt;
            if (!simBlackHole.heavyPenaltyGiven && simBlackHole.timeInside >= 1.35f)
            {
                simBlackHole.heavyPenaltyGiven = true;
                OnHitByPlayer(15f, false);
                if (episodeResetting) return;
            }
        }
        else if (!simBlackHole.escapedRewardGiven)
        {
            simBlackHole.escapedRewardGiven = true;
            GiveReward(0.42f);
        }

        if (simBlackHole.remainingTime <= 0f)
        {
            ClearSimulatedBlackHole();
        }
    }

    private void HandleTrainerCheckpointsAndLogs()
    {
        if (brain == null) return;

        if (completedEpisodes % 20 == 0)
        {
            Debug.Log($"[C# RL Eğitim] Tur: {completedEpisodes} | Karar Adımı: {brain.TotalSteps} | Güncelleme: {brain.TotalUpdates} | Ortalama Ödül: {rollingEpisodeReward:F2}");
        }

#if UNITY_EDITOR
        string dir = Path.Combine(Application.dataPath, "Resources", "AIModels");

        if (!hardModelExportedInSession && brain.TotalSteps >= hardExportStepThreshold)
        {
            Directory.CreateDirectory(dir);
            string hardPath = Path.Combine(dir, "hard_model.json");
            File.WriteAllText(hardPath, brain.ToJson(false));
            hardModelExportedInSession = true;
            Debug.Log($"[C# RL Eğitim] Zor Mod ön eğitimli modeli kaydedildi: {hardPath} (Adım: {brain.TotalSteps})");
        }

        if (brain.TotalSteps >= masterExportStepThreshold && rollingEpisodeReward > bestMasterRollingReward)
        {
            bestMasterRollingReward = rollingEpisodeReward;
            Directory.CreateDirectory(dir);
            string masterPath = Path.Combine(dir, "master_model.json");
            File.WriteAllText(masterPath, brain.ToJson(false));
            Debug.Log($"[C# RL Eğitim] Master Mod en iyi modeli güncellendi: {masterPath} (Ödül: {rollingEpisodeReward:F2}, Adım: {brain.TotalSteps})");
        }
#endif
    }

    // ---------------- YARDIMCI TEMİZLİK VE GÖRSEL ÜRETİM ----------------

    private static bool SafeCompareTag(GameObject go, string tagToCheck)
    {
        if (go == null || string.IsNullOrEmpty(tagToCheck)) return false;
        return string.Equals(go.tag, tagToCheck, StringComparison.Ordinal);
    }

    private void SetSelfPosition(Vector2 pos)
    {
        if (selfRb != null && selfRb.bodyType != RigidbodyType2D.Static)
        {
            selfRb.MovePosition(pos);
        }
        transform.position = pos;
    }

    private void ClearActiveProjectiles()
    {
        for (int i = 0; i < activeProjectiles.Count; i++)
        {
            if (activeProjectiles[i] != null) Destroy(activeProjectiles[i].gameObject);
        }
        activeProjectiles.Clear();
    }

    private void ClearActiveBlizzards()
    {
        for (int i = 0; i < activeBlizzards.Count; i++)
        {
            if (activeBlizzards[i] != null) Destroy(activeBlizzards[i].gameObject);
        }
        activeBlizzards.Clear();
    }

    private void ClearSimulatedThreats()
    {
        for (int i = simulatedThreats.Count - 1; i >= 0; i--)
        {
            RemoveSimulatedThreatAt(i);
        }
    }

    private void RemoveSimulatedThreatAt(int index)
    {
        if (simulatedThreats[index].visualObj != null)
        {
            Destroy(simulatedThreats[index].visualObj);
        }
        simulatedThreats.RemoveAt(index);
    }

    private void ClearSimulatedBlackHole()
    {
        if (simBlackHole != null && simBlackHole.visualObj != null)
        {
            Destroy(simBlackHole.visualObj);
        }
        simBlackHole = null;
    }

    /// <summary>
    /// Maç ölüm anında aktif tehlikeleri temizler ve yapay zekâyı dondurur (ölüm animasyonu için).
    /// </summary>
    public void FreezeForMatchEnd()
    {
        ClearActiveProjectiles();
        ClearActiveBlizzards();
        ClearActiveHealOrb();
        blackHoleTicksRemaining = 0;
        blackHoleDamagePerSecond = 0f;
        currentVelocity = Vector2.zero;

        if (selfRb != null) selfRb.linearVelocity = Vector2.zero;
        if (hasWalkParam && animator != null) animator.SetBool("isWalking", false);
        if (spriteRenderer != null) spriteRenderer.color = Color.white;

        enabled = false;
    }

    private void OnDestroy()
    {
        ClearActiveProjectiles();
        ClearActiveBlizzards();
        ClearActiveHealOrb();
        ClearSimulatedThreats();
        ClearSimulatedBlackHole();
    }

    private static float NormalizeRange(float value, float min, float max)
    {
        if (Mathf.Approximately(max, min)) return 0f;
        return Mathf.Clamp(((value - min) / (max - min)) * 2f - 1f, -1f, 1f);
    }

    private static Vector2 RotateVector(Vector2 v, float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        float sin = Mathf.Sin(rad);
        float cos = Mathf.Cos(rad);
        return new Vector2(cos * v.x - sin * v.y, sin * v.x + cos * v.y);
    }

    private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float abLenSq = ab.sqrMagnitude;
        if (abLenSq < 0.000001f) return Vector2.Distance(p, a);

        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / abLenSq);
        return Vector2.Distance(p, a + ab * t);
    }

    private static Sprite GetOrCreateFireSprite()
    {
        if (fallbackFireSprite == null)
        {
            fallbackFireSprite = CreateRadialOrbSprite(
                new Color(1f, 0.92f, 0.35f, 1f),
                new Color(1f, 0.32f, 0.05f, 0.95f),
                new Color(0.75f, 0.05f, 0.25f, 0f));
        }
        return fallbackFireSprite;
    }

    private static Sprite GetOrCreateSpreadSprite()
    {
        if (fallbackSpreadSprite == null)
        {
            fallbackSpreadSprite = CreateRadialOrbSprite(
                new Color(1f, 0.35f, 0.55f, 1f),
                new Color(0.58f, 0.08f, 0.85f, 0.95f),
                new Color(0.22f, 0.02f, 0.4f, 0f));
        }
        return fallbackSpreadSprite;
    }

    private static Sprite GetOrCreatePlayerFireSprite()
    {
        if (fallbackPlayerFireSprite == null)
        {
            fallbackPlayerFireSprite = CreateRadialOrbSprite(
                new Color(1f, 0.95f, 0.6f, 1f),
                new Color(1f, 0.48f, 0.1f, 0.95f),
                new Color(0.9f, 0.15f, 0.05f, 0f));
        }
        return fallbackPlayerFireSprite;
    }

    private static Sprite GetOrCreatePlayerIceSprite()
    {
        if (fallbackPlayerIceSprite == null)
        {
            fallbackPlayerIceSprite = CreateRadialOrbSprite(
                new Color(0.9f, 1f, 1f, 1f),
                new Color(0.2f, 0.78f, 1f, 0.95f),
                new Color(0.05f, 0.35f, 0.95f, 0f));
        }
        return fallbackPlayerIceSprite;
    }

    private static Sprite GetOrCreateBlackHoleSprite()
    {
        if (fallbackBlackHoleSprite == null)
        {
            fallbackBlackHoleSprite = CreateRadialOrbSprite(
                new Color(0.04f, 0.01f, 0.08f, 0.92f),
                new Color(0.45f, 0.08f, 0.78f, 0.65f),
                new Color(0.2f, 0.02f, 0.45f, 0f),
                64,
                64f);
        }
        return fallbackBlackHoleSprite;
    }

    private static Sprite CreateRadialOrbSprite(Color core, Color mid, Color edge, int size = 32, float ppu = 64f)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float maxR = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxR;
                Color c;
                if (d > 1f) c = Color.clear;
                else if (d < 0.42f) c = Color.Lerp(core, mid, d / 0.42f);
                else c = Color.Lerp(mid, edge, (d - 0.42f) / 0.58f);

                tex.SetPixel(x, y, c);
            }
        }

        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), ppu);
    }

    private class DashAfterimageFade : MonoBehaviour
    {
        private SpriteRenderer sr;
        private float duration;
        private float elapsed;
        private Color startColor;

        public void Init(SpriteRenderer targetSr, float fadeDuration)
        {
            sr = targetSr;
            duration = Mathf.Max(fadeDuration, 0.05f);
            startColor = targetSr != null ? targetSr.color : Color.white;
        }

        private void Update()
        {
            if (sr == null)
            {
                Destroy(gameObject);
                return;
            }

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            Color c = startColor;
            c.a = Mathf.Lerp(startColor.a, 0f, t);
            sr.color = c;

            if (t >= 1f) Destroy(gameObject);
        }
    }
    private void LateUpdate()
    {
        if (!IsReadyToAct()) return;
        ClampPosition();
    }

    private void ClampPosition()
    {
        Vector3 p = transform.position;
        p.x = Mathf.Clamp(p.x, arenaOrigin.x + enemyBoundsX.x, arenaOrigin.x + enemyBoundsX.y);
        p.y = Mathf.Clamp(p.y, arenaOrigin.y + enemyBoundsY.x, arenaOrigin.y + enemyBoundsY.y);
        transform.position = p;
    }
}
