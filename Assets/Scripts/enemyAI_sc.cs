using System;
using System.Collections.Generic;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// buyucuAvi — Uzak dövüş (alev/büyü) ve çoklu yetenek kaçınma odaklı ML-Agents Düşman Yapay Zekâsı.
/// - Gözlemler (19 float):
///   [1..2]  Düşmanın arena içi normalize konumu
///   [3..5]  Oyuncuya bağıl vektör (X, Y) ve mesafe
///   [6..7]  Oyuncunun anlık hızı (hareketli hedefe ileri nişan almak için)
///   [8..9]  Düşmanın anlık hızı
///   [10]    Büyü atış hazırlık oranı (cooldown)
///   [11]    Buz yavaşlatma (chill) durumu [0..1]
///   [12..16] En yakın gelen oyuncu mermisi (Alev hız 12 / Buz hız 10): aktif mi, bağıl X/Y, hız X/Y
///   [17..19] Aktif Kara Delik Ultisi (UltiPrefab): aktif mi, merkeze bağıl X/Y
///   [20..22] Kısa Dash dolum oranı, Uzun Dash dolum oranı, Dash/Hız Takviyesi durumu
///   [23]     3'lü Yelpaze Saldırısı dolum oranı
/// - Aksiyonlar: 3 Sürekli (MoveX, MoveY, AimLeadOffset) + 2 Ayrık dal:
///   Dal 0 (Saldırı): 0 = Bekle, 1 = Tekli Alev (Attack1), 2 = 3'lü Karanlık Yelpaze (-25°/0°/+25°, 4s CD, Attack2)
///   Dal 1 (Dash):    0 = Normal, 1 = Kısa Dash (0.1s / 2s CD), 2 = Uzun Dash (0.3s / 5s CD, Jump+Fall)
/// </summary>
[RequireComponent(typeof(BehaviorParameters))]
public class enemyAI_sc : Agent
{
    public const string DefaultBehaviorName = "EnemyWizard";
    public const int ObservationCount = 23;

    [Header("Hedef ve Giriş Bağlantıları")]
    [Tooltip("Boş bırakılırsa sahnedeki 'Biz' objesini otomatik bulur.")]
    public Transform target;
    private enemyController entryController;

    [Header("Hareket ve Arena Sınırları")]
    public float moveSpeed = 5.0f;
    [Tooltip("Büyü atarken kısa süreli yavaşlama çarpanı.")]
    [Range(0.1f, 1f)] public float castSlowMultiplier = 0.4f;
    public Vector2 enemyBoundsX = new Vector2(-6.8f, 7.0f);
    public Vector2 enemyBoundsY = new Vector2(-0.2f, 2.6f);

    [Header("Çift Dash & Hız Takviyesi Ayarları")]
    public float dashSpeed = 10f;
    [Tooltip("Kısa Dash süresi (0.1 sn) ve bekleme süresi (2 sn).")]
    public float shortDashDuration = 0.1f;
    public float shortDashCooldown = 2.0f;
    [Tooltip("Uzun Dash süresi (0.3 sn) ve bekleme süresi (5 sn).")]
    public float longDashDuration = 0.3f;
    public float longDashCooldown = 5.0f;
    [Tooltip("Dash sonrası kazanılan +%10 hız takviyesi çarpanı ve süresi (0.75 sn).")]
    public float dashSpeedBoostMultiplier = 1.1f;
    public float dashSpeedBoostDuration = 0.75f;
    [Tooltip("Dash sırasında arkada bırakılan mor gölge izi (afterimage) açık mı?")]
    public bool enableDashAfterimage = true;

    [Header("Uzak Dövüş (Düşman Alev / Büyü) Ayarları")]
    [Tooltip("Özel bir alev prefab'ı atayabilirsin. Boşsa otomatik parlak alev küresi üretir.")]
    public GameObject projectilePrefab;
    [Tooltip("Prefab yoksa kullanılacak isteğe bağlı alev sprite'ı.")]
    public Sprite projectileSprite;
    public Transform firePoint;
    public float projectileSpeed = 8.0f;
    public float projectileHitRadius = 0.65f;
    public float attackCooldown = 1.1f;
    [Tooltip("Oyuncunun hareket yönüne göre ileri nişan (lead) açı sınırı (derece).")]
    public float maxAimLeadAngle = 35f;

    [Header("3'lü Karanlık Yelpaze (Spread Shot — Attack2)")]
    [Tooltip("İleride özel karanlık büyü prefab'ı çizersen buraya sürükleyebilirsin.")]
    public GameObject spreadProjectilePrefab;
    [Tooltip("Prefab yoksa kullanılacak isteğe bağlı karanlık büyü sprite'ı.")]
    public Sprite spreadProjectileSprite;
    public float spreadCooldown = 4.0f;
    [Tooltip("Sağ ve sol mermilerin merkezden açılma açısı (derece): -25, 0, +25.")]
    public float spreadAngle = 25f;
    public float spreadProjectileSpeed = 7.6f;

    [Header("Oyuncu Yeteneklerine Tepki (Alev / Buz / Kara Delik)")]
    public string playerAttackTag = "PlayerAttack";
    public float threatDetectionRadius = 7.5f;
    public float selfHitRadius = 0.58f;
    [Tooltip("Buz büyüsü isabet ettiğinde uygulanacak yavaşlatma süresi ve çarpanı.")]
    public float iceSlowDuration = 1.4f;
    [Range(0.2f, 1f)] public float iceSlowMultiplier = 0.55f;
    [Tooltip("Kara Delik ultisinin tehlike yarıçapı ve hafif merkeze çekim gücü.")]
    public float blackHoleDangerRadius = 1.85f;
    public float blackHolePullStrength = 1.1f;

    [Header("Hareketlilik / Anti-Camping Ayarları")]
    [Tooltip("Bu yarıçapın dışına çıkmadan campThresholdSeconds kadar beklerse ceza alır.")]
    public float campEscapeRadius = 1.35f;
    public float campThresholdSeconds = 1.25f;

    [Header("Eğitim (Training) Ayarları")]
    [Tooltip("Açıkken mlagents-learn bağlandığında eğitim simülasyonunu otomatik devreye alır.")]
    public bool autoDetectTrainingMode = true;
    [Tooltip("mlagents-learn olmadan Editor'de eğitim simülasyonunu izlemek için açabilirsin.")]
    public bool forceTrainingSimulation = false;
    public int trainingMaxSteps = 1800;
    public Vector2 playerBoundsX = new Vector2(-7.1f, 7.4f);
    public Vector2 playerBoundsY = new Vector2(-3.3f, -1.0f);
    public float simulatedPlayerSpeed = 4.8f;
    [Tooltip("Arkadaşının gerçek Alev (12) ve Buz (10) hızlarıyla birebir uyumlu eğitim hızları.")]
    public float simFireBoltSpeed = 12f;
    public float simIceBoltSpeed = 10f;
    public int hitsToWinEpisode = 5;
    public int maxHitsTakenInEpisode = 5;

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

    private float cooldownTimer;
    private float spreadCooldownTimer;
    private float castSlowTimer;
    private float iceSlowTimer;
    private float stunTimer;
    private float hitFlashTimer;

    // Çift Dash & Dash sonrası +%10 hız takviyesi durumları
    private float dashTimer;
    private float shortDashCooldownTimer;
    private float longDashCooldownTimer;
    private float speedBoostTimer;
    private float afterimageSpawnTimer;
    private Vector2 dashDirection;
    private bool wasDashingLastStep;

    // Anti-camping (tek bölgede sabit kalmayı önleme) durumları
    private Vector2 campAnchorPos;
    private float campTimer;
    private float repositionRewardCooldown;

    private int hitsLandedInEpisode;
    private int hitsTakenInEpisode;

    private bool hasWalkParam;
    private bool hasAttackParam;
    private bool hasAttack2Param;
    private bool hasLongDashParam;
    private bool hasTakeHitParam;

    private readonly List<enemyProjectile_sc> activeProjectiles = new List<enemyProjectile_sc>();

    // Gerçek oyundaki Collider'sız AlevPrefab/BuzPrefab ve UltiPrefab takibi
    private readonly HashSet<int> processedRealProjectileIds = new HashSet<int>();
    private Transform activeRealBlackHole;
    private float realBlackHoleScanTimer;

    // Eğitim simülasyonu mermileri (Alev & Buz)
    private class SimulatedThreat
    {
        public GameObject visualObj;
        public Vector2 position;
        public Vector2 velocity;
        public bool isIce;
        public float closestDist = float.MaxValue;
        public bool dodgeRewardGiven;
    }

    // Eğitim simülasyonu Kara Delik ultisi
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

    private static Sprite fallbackFireSprite;
    private static Sprite fallbackSpreadSprite;
    private static Sprite fallbackPlayerFireSprite;
    private static Sprite fallbackPlayerIceSprite;
    private static Sprite fallbackBlackHoleSprite;

    public bool IsTrainingSimulationActive =>
        forceTrainingSimulation || (autoDetectTrainingMode && Academy.IsInitialized && Academy.Instance.IsCommunicatorOn);

    private void Reset()
    {
        ConfigureMLAgentsComponents();
    }

    private void OnValidate()
    {
        var bp = GetComponent<BehaviorParameters>();
        if (bp != null && (bp.BehaviorName == "My Behavior" || bp.BehaviorName == DefaultBehaviorName))
        {
            bp.BehaviorName = DefaultBehaviorName;
            bp.BrainParameters.VectorObservationSize = ObservationCount;
            bp.BrainParameters.NumStackedVectorObservations = 1;
            bp.BrainParameters.ActionSpec = new ActionSpec(3, new[] { 3, 3 });
        }
    }

    private void ConfigureMLAgentsComponents()
    {
        var bp = GetComponent<BehaviorParameters>();
        if (bp != null)
        {
            bp.BehaviorName = DefaultBehaviorName;
            bp.BrainParameters.VectorObservationSize = ObservationCount;
            bp.BrainParameters.NumStackedVectorObservations = 1;
            bp.BrainParameters.ActionSpec = new ActionSpec(3, new[] { 3, 3 });
        }

        var requester = GetComponent<DecisionRequester>();
        if (requester == null)
        {
            requester = gameObject.AddComponent<DecisionRequester>();
        }
        requester.DecisionPeriod = 3;
        requester.TakeActionsBetweenDecisions = true;

        MaxStep = trainingMaxSteps;
    }

    public override void Initialize()
    {
        // Pencere odağı kaybolsa bile (Alt+Tab) eğitimin arka planda kesintisiz sürmesini sağlar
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

        var requester = GetComponent<DecisionRequester>();
        if (requester == null)
        {
            requester = gameObject.AddComponent<DecisionRequester>();
            requester.TakeActionsBetweenDecisions = true;
        }
        // Hız 12 alevlerden zamanında kaçabilmek için 3 adımlık (60ms) karar periyodu
        requester.DecisionPeriod = 3;

        arenaOrigin = transform.parent != null ? (Vector2)transform.parent.position : Vector2.zero;

        ResolveTargetReference();
        CacheAnimatorParameters();

        MaxStep = IsTrainingSimulationActive ? trainingMaxSteps : 0;

        if (target != null)
        {
            lastTargetPos = target.position;
        }

        campAnchorPos = (Vector2)transform.position - arenaOrigin;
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

    public override void OnEpisodeBegin()
    {
        ClearActiveProjectiles();
        ClearSimulatedThreats();
        ClearSimulatedBlackHole();
        processedRealProjectileIds.Clear();

        cooldownTimer = 0.25f;
        spreadCooldownTimer = 0.75f;
        castSlowTimer = 0f;
        iceSlowTimer = 0f;
        hitFlashTimer = 0f;
        dashTimer = 0f;
        shortDashCooldownTimer = 0f;
        longDashCooldownTimer = 0f;
        speedBoostTimer = 0f;
        afterimageSpawnTimer = 0f;
        dashDirection = Vector2.zero;
        wasDashingLastStep = false;
        campTimer = 0f;
        repositionRewardCooldown = 0.5f;
        hitsLandedInEpisode = 0;
        hitsTakenInEpisode = 0;
        currentVelocity = Vector2.zero;
        estimatedTargetVel = Vector2.zero;
        UpdateSpriteTint();

        bool training = IsTrainingSimulationActive;
        MaxStep = training ? trainingMaxSteps : 0;

        if (training)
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
                Random.Range(enemyBoundsY.x + 0.3f, enemyBoundsY.y - 0.3f)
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

    private bool IsReadyToAct()
    {
        if (IsTrainingSimulationActive) return true;
        return entryController == null || entryController.HasEntered;
    }

    private bool IsDashing => dashTimer > 0f;

    private bool CanCastSpell()
    {
        return IsReadyToAct() && !IsDashing && cooldownTimer <= 0f;
    }

    private bool CanCastSpreadSpell()
    {
        return IsReadyToAct() && !IsDashing && spreadCooldownTimer <= 0f;
    }

    private bool CanShortDash()
    {
        return IsReadyToAct() && !IsDashing && shortDashCooldownTimer <= 0f;
    }

    private bool CanLongDash()
    {
        return IsReadyToAct() && !IsDashing && longDashCooldownTimer <= 0f;
    }

    public override void WriteDiscreteActionMask(IDiscreteActionMask actionMask)
    {
        if (!CanCastSpell())
        {
            actionMask.SetActionEnabled(0, 1, false);
        }

        if (!CanCastSpreadSpell())
        {
            actionMask.SetActionEnabled(0, 2, false);
        }

        if (!CanShortDash())
        {
            actionMask.SetActionEnabled(1, 1, false);
        }

        if (!CanLongDash())
        {
            actionMask.SetActionEnabled(1, 2, false);
        }
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        if (target == null)
        {
            for (int i = 0; i < ObservationCount; i++)
            {
                sensor.AddObservation(0f);
            }
            return;
        }

        Vector2 selfPos = (Vector2)transform.position - arenaOrigin;
        Vector2 targetPos = (Vector2)target.position - arenaOrigin;
        Vector2 toTarget = targetPos - selfPos;
        float distance = toTarget.magnitude;

        // 1-2: Düşmanın arena içi normalize konumu [-1, 1]
        sensor.AddObservation(NormalizeRange(selfPos.x, enemyBoundsX.x, enemyBoundsX.y));
        sensor.AddObservation(NormalizeRange(selfPos.y, enemyBoundsY.x, enemyBoundsY.y));

        // 3-5: Oyuncuya göre bağıl konum ve mesafe
        sensor.AddObservation(Mathf.Clamp(toTarget.x / 15f, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp(toTarget.y / 8f, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp01(distance / 15f));

        // 6-7: Oyuncunun tahmini hızı
        sensor.AddObservation(Mathf.Clamp(estimatedTargetVel.x / 6f, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp(estimatedTargetVel.y / 6f, -1f, 1f));

        // 8-9: Düşmanın kendi hızı
        float maxSpd = Mathf.Max(moveSpeed, 0.01f);
        sensor.AddObservation(Mathf.Clamp(currentVelocity.x / maxSpd, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp(currentVelocity.y / maxSpd, -1f, 1f));

        // 10: Büyü hazırlık oranı (1 = atışa hazır)
        float readyRatio = attackCooldown > 0.01f
            ? Mathf.Clamp01(1f - (cooldownTimer / attackCooldown))
            : 1f;
        sensor.AddObservation(readyRatio);

        // 11: Buz yavaşlatma etkisi oranı (0 = normal, >0 = buzlanmış)
        float chillRatio = iceSlowDuration > 0.01f
            ? Mathf.Clamp01(iceSlowTimer / iceSlowDuration)
            : 0f;
        sensor.AddObservation(chillRatio);

        // 12-16: En yakın gelen mermi tehdidi (Alev hız 12 / Buz hız 10)
        if (TryGetNearestProjectileThreat(out Vector2 threatRelPos, out Vector2 threatVel))
        {
            sensor.AddObservation(1f);
            sensor.AddObservation(Mathf.Clamp(threatRelPos.x / threatDetectionRadius, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(threatRelPos.y / threatDetectionRadius, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(threatVel.x / 14f, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(threatVel.y / 14f, -1f, 1f));
        }
        else
        {
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }

        // 17-19: Aktif Kara Delik Ultisi (UltiPrefab) alan tehdidi
        if (TryGetActiveBlackHole(out Vector2 bhRelPos))
        {
            float normRadius = Mathf.Max(blackHoleDangerRadius * 2f, 0.5f);
            sensor.AddObservation(1f);
            sensor.AddObservation(Mathf.Clamp(bhRelPos.x / normRadius, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(bhRelPos.y / normRadius, -1f, 1f));
        }
        else
        {
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }

        // 20-22: Kısa Dash hazırlık, Uzun Dash hazırlık ve aktif Dash / +%10 Hız Takviyesi durumu
        float shortDashReady = shortDashCooldown > 0.01f
            ? Mathf.Clamp01(1f - (shortDashCooldownTimer / shortDashCooldown))
            : 1f;
        float longDashReady = longDashCooldown > 0.01f
            ? Mathf.Clamp01(1f - (longDashCooldownTimer / longDashCooldown))
            : 1f;
        float dashState = IsDashing ? 1f : (speedBoostTimer > 0f ? 0.4f : 0f);
        sensor.AddObservation(shortDashReady);
        sensor.AddObservation(longDashReady);
        sensor.AddObservation(dashState);

        // 23: 3'lü Karanlık Yelpaze saldırısı hazırlık oranı
        float spreadReady = spreadCooldown > 0.01f
            ? Mathf.Clamp01(1f - (spreadCooldownTimer / spreadCooldown))
            : 1f;
        sensor.AddObservation(spreadReady);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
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

        float moveX = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);
        float moveY = Mathf.Clamp(actions.ContinuousActions[1], -1f, 1f);
        float aimAdjust = Mathf.Clamp(actions.ContinuousActions[2], -1f, 1f);
        int castAction = actions.DiscreteActions[0];
        int dashAction = actions.DiscreteActions.Length > 1 ? actions.DiscreteActions[1] : 0;

        Vector2 moveInput = new Vector2(moveX, moveY);
        if (moveInput.sqrMagnitude > 1f)
        {
            moveInput.Normalize();
        }

        // Çift Dash tetikleme (Dal 1: 1 = Kısa Dash [0.1s/2s CD], 2 = Uzun Dash [0.3s/5s CD])
        if (dashAction == 1 && CanShortDash())
        {
            TriggerDash(false, moveInput);
        }
        else if (dashAction == 2 && CanLongDash())
        {
            TriggerDash(true, moveInput);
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

        // Aktif Kara Delik varsa merkeze hafif çekim uygula (dash anında çekim azalır)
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

        Vector2 nextPos = (Vector2)transform.position + (currentVelocity + pullVel) * Time.fixedDeltaTime;
        nextPos.x = Mathf.Clamp(nextPos.x, arenaOrigin.x + enemyBoundsX.x, arenaOrigin.x + enemyBoundsX.y);
        nextPos.y = Mathf.Clamp(nextPos.y, arenaOrigin.y + enemyBoundsY.x, arenaOrigin.y + enemyBoundsY.y);
        SetSelfPosition(nextPos);

        UpdateVisuals(IsDashing ? dashDirection : moveInput);

        if (castAction == 1 && CanCastSpell())
        {
            CastRangedSpell(aimAdjust);
        }
        else if (castAction == 2 && CanCastSpreadSpell())
        {
            CastSpreadSpell(aimAdjust);
        }

        ApplyPositioningAndHazardRewards(nextPos - arenaOrigin);
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var cont = actionsOut.ContinuousActions;
        var disc = actionsOut.DiscreteActions;

        float hx = 0f;
        float hy = 0f;
        if (Input.GetKey(KeyCode.J)) hx -= 1f;
        if (Input.GetKey(KeyCode.L)) hx += 1f;
        if (Input.GetKey(KeyCode.I)) hy += 1f;
        if (Input.GetKey(KeyCode.K)) hy -= 1f;

        cont[0] = hx;
        cont[1] = hy;
        cont[2] = 0f;

        if (Input.GetKey(KeyCode.Q)) disc[0] = 2;
        else if (Input.GetKey(KeyCode.Space)) disc[0] = 1;
        else disc[0] = 0;

        if (disc.Length > 1)
        {
            if (Input.GetKey(KeyCode.LeftShift)) disc[1] = 1;
            else if (Input.GetKey(KeyCode.E)) disc[1] = 2;
            else disc[1] = 0;
        }
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        if (cooldownTimer > 0f) cooldownTimer = Mathf.Max(0f, cooldownTimer - dt);
         if (stunTimer > 0f) stunTimer = Mathf.Max(0f, stunTimer - dt);
        if (spreadCooldownTimer > 0f) spreadCooldownTimer = Mathf.Max(0f, spreadCooldownTimer - dt);
        if (castSlowTimer > 0f) castSlowTimer = Mathf.Max(0f, castSlowTimer - dt);
        if (repositionRewardCooldown > 0f) repositionRewardCooldown = Mathf.Max(0f, repositionRewardCooldown - dt);
        if (shortDashCooldownTimer > 0f) shortDashCooldownTimer = Mathf.Max(0f, shortDashCooldownTimer - dt);
        if (longDashCooldownTimer > 0f) longDashCooldownTimer = Mathf.Max(0f, longDashCooldownTimer - dt);

        bool dashTintChanged = false;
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
                // Dash bittiği an 0.75 sn boyunca +%10 hız takviyesi başlar
                speedBoostTimer = dashSpeedBoostDuration;
                wasDashingLastStep = false;
                dashTintChanged = true;
            }
        }
        else if (speedBoostTimer > 0f)
        {
            speedBoostTimer = Mathf.Max(0f, speedBoostTimer - dt);
            if (speedBoostTimer <= 0f) dashTintChanged = true;
        }
        else if (wasDashingLastStep)
        {
            wasDashingLastStep = false;
            dashTintChanged = true;
        }

        if (IsReadyToAct())
        {
            Vector2 localSelf = (Vector2)transform.position - arenaOrigin;
            if (Vector2.Distance(localSelf, campAnchorPos) >= campEscapeRadius)
            {
                campAnchorPos = localSelf;
                campTimer = 0f;
                if (repositionRewardCooldown <= 0f)
                {
                    AddReward(0.03f);
                    repositionRewardCooldown = 0.85f;
                }
            }
            else
            {
                campTimer += dt;
            }
        }

        bool tintChanged = false;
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
        if (tintChanged || dashTintChanged)
        {
            UpdateSpriteTint();
        }

        if (IsTrainingSimulationActive)
        {
            UpdateTrainingSimulation(dt);
        }
        else if (IsReadyToAct())
        {
            UpdateRealGameplayHazards(dt);
        }

        if (target != null)
        {
            Vector2 currentTargetPos = target.position;
            Vector2 rawVel = (currentTargetPos - lastTargetPos) / dt;
            estimatedTargetVel = Vector2.Lerp(estimatedTargetVel, rawVel, 0.5f);
            lastTargetPos = currentTargetPos;
        }
    }

    private void TriggerDash(bool isLongDash, Vector2 moveInput)
    {
        Vector2 localSelf = (Vector2)transform.position - arenaOrigin;
        Vector2 chosenDir = moveInput.sqrMagnitude > 0.08f
            ? moveInput.normalized
            : ComputeFallbackDashDirection(localSelf);

        dashDirection = chosenDir;
        dashTimer = isLongDash ? longDashDuration : shortDashDuration;
        afterimageSpawnTimer = 0f;
        wasDashingLastStep = true;

        if (isLongDash)
        {
            longDashCooldownTimer = longDashCooldown;
            // Uzun Dash (0.3 sn) sırasında Jump + Fall animasyonunu oynat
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
        UpdateSpriteTint();

        // Dash kararını tehdit durumuna göre ödüllendir veya boşa harcandıysa hafif cezalandır
        EvaluateDashReflexReward(isLongDash, chosenDir, localSelf);
    }

    private Vector2 ComputeFallbackDashDirection(Vector2 localSelf)
    {
        if (TryGetProjectileEscapeDirection(localSelf, out Vector2 projEscape, out _))
        {
            return projEscape;
        }

        if (TryGetActiveBlackHole(out Vector2 bhRelPos) && bhRelPos.magnitude < blackHoleDangerRadius)
        {
            if (bhRelPos.sqrMagnitude > 0.001f) return (-bhRelPos).normalized;
        }

        // Tehdit yoksa arenada daha geniş alan bulunan yatay yöne atıl
        float roomRight = enemyBoundsX.y - localSelf.x;
        float roomLeft = localSelf.x - enemyBoundsX.x;
        return roomRight >= roomLeft ? Vector2.right : Vector2.left;
    }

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
            if (align > 0.35f)
            {
                // Kara Delikten çıkmak için özellikle Uzun Dash çok etkilidir
                AddReward(isLongDash ? 0.28f : 0.18f);
            }
            else if (align < -0.2f)
            {
                AddReward(-0.10f);
            }
            return;
        }

        if (projectileDanger)
        {
            float align = Vector2.Dot(chosenDir, projEscape);
            if (align > 0.35f)
            {
                // Mermiden ani sıyrılma refleksi
                AddReward(isLongDash ? 0.24f : 0.22f);
            }
            else if (align < -0.2f)
            {
                AddReward(-0.10f);
            }
            return;
        }

        // Yakında tehdit yokken dash'i boşa harcamayı önle (özellikle 5 sn'lik Uzun Dash'i korusun)
        AddReward(isLongDash ? -0.16f : -0.08f);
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

    private void CastRangedSpell(float aimAdjust)
    {
        if (target == null) return;

        cooldownTimer = attackCooldown;
        castSlowTimer = 0.22f;

        if (hasAttackParam && animator != null)
        {
            animator.SetTrigger("Attack");
        }

        Vector2 spawnPos = firePoint != null
            ? (Vector2)firePoint.position
            : (Vector2)transform.position + new Vector2(0f, -0.25f);

        Vector2 baseDir = (Vector2)target.position - spawnPos;
        if (baseDir.sqrMagnitude < 0.0001f) baseDir = Vector2.down;
        baseDir.Normalize();

        float angleOffset = aimAdjust * maxAimLeadAngle;
        Vector2 finalDir = RotateVector(baseDir, angleOffset);

        GameObject projObj = CreateOrInstantiateProjectile(spawnPos, false);
        enemyProjectile_sc proj = projObj.GetComponent<enemyProjectile_sc>();
        if (proj == null)
        {
            proj = projObj.AddComponent<enemyProjectile_sc>();
        }

        activeProjectiles.RemoveAll(p => p == null);
        activeProjectiles.Add(proj);
        proj.Launch(this, target, finalDir, projectileSpeed, projectileHitRadius, arenaOrigin, 1f, 1f);
    }

    private void CastSpreadSpell(float aimAdjust)
    {
        if (target == null) return;

        spreadCooldownTimer = spreadCooldown;
        // 3'lü ağır saldırıdan hemen sonra aynı karede tekli atış spam'ini önle
        cooldownTimer = Mathf.Max(cooldownTimer, 0.55f);
        castSlowTimer = 0.28f;

        if (hasAttack2Param && animator != null)
        {
            animator.SetTrigger("Attack2");
        }
        else if (hasAttackParam && animator != null)
        {
            animator.SetTrigger("Attack");
        }

        Vector2 spawnPos = firePoint != null
            ? (Vector2)firePoint.position
            : (Vector2)transform.position + new Vector2(0f, -0.25f);

        Vector2 baseDir = (Vector2)target.position - spawnPos;
        if (baseDir.sqrMagnitude < 0.0001f) baseDir = Vector2.down;
        baseDir.Normalize();

        float centerOffset = aimAdjust * (maxAimLeadAngle * 0.7f);
        float[] fanAngles = { -spreadAngle, 0f, spreadAngle };

        activeProjectiles.RemoveAll(p => p == null);

        for (int i = 0; i < fanAngles.Length; i++)
        {
            Vector2 shotDir = RotateVector(baseDir, centerOffset + fanAngles[i]);
            GameObject projObj = CreateOrInstantiateProjectile(spawnPos, true);
            enemyProjectile_sc proj = projObj.GetComponent<enemyProjectile_sc>();
            if (proj == null)
            {
                proj = projObj.AddComponent<enemyProjectile_sc>();
            }

            activeProjectiles.Add(proj);
            proj.Launch(this, target, shotDir, spreadProjectileSpeed, projectileHitRadius, arenaOrigin, 0.85f, 0.55f);
        }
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
        go.transform.localScale = isSpread ? new Vector3(1.15f, 1.15f, 1f) : new Vector3(1.1f, 1.1f, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        if (isSpread)
        {
            sr.sprite = spreadProjectileSprite != null ? spreadProjectileSprite : GetOrCreateSpreadSprite();
        }
        else
        {
            sr.sprite = projectileSprite != null ? projectileSprite : GetOrCreateFireSprite();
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
        {
            spriteRenderer.color = new Color(1f, 0.45f, 0.45f, 1f);
        }
        else if (IsDashing)
        {
            spriteRenderer.color = new Color(0.82f, 0.6f, 1f, 0.85f);
        }
        else if (iceSlowTimer > 0f)
        {
            spriteRenderer.color = new Color(0.55f, 0.88f, 1f, 1f);
        }
        else if (speedBoostTimer > 0f)
        {
            spriteRenderer.color = new Color(1f, 0.92f, 0.72f, 1f);
        }
        else
        {
            spriteRenderer.color = Color.white;
        }
    }

    public void ApplyIceSlow()
    {
        iceSlowTimer = iceSlowDuration;
        UpdateSpriteTint();
    }
    public void ApplyBlackHoleStun(float stunDuration, float damage)
{
    stunTimer = stunDuration;
    dashTimer = 0f;
    currentVelocity = Vector2.zero;
    OnHitByPlayer(damage, false);
}

    private void ApplyPositioningAndHazardRewards(Vector2 localSelfPos)
    {
        if (target == null) return;

        Vector2 localTargetPos = (Vector2)target.position - arenaOrigin;
        float dist = Vector2.Distance(localSelfPos, localTargetPos);
        bool isCamping = campTimer >= campThresholdSeconds;

        // İdeal menzil ödülünü yalnızca sabit kamp kurmadığında ve hareket halindeyken ver
        if (!isCamping && currentVelocity.sqrMagnitude > 0.4f && dist >= 3.2f && dist <= 6.5f)
        {
            AddReward(0.0015f);
        }
        else if (dist < 2.2f)
        {
            AddReward(-0.003f);
        }

        // 1) Anti-camping: Aynı küçük bölgede beklemeye devam ederse artan adım cezası
        if (isCamping)
        {
            float extraCamp = Mathf.Clamp01((campTimer - campThresholdSeconds) / 1.5f);
            AddReward(-0.012f - 0.012f * extraCamp);
        }

        // Köşelere veya duvar dibine yapışıp kalmayı önleyen ceza
        float edgeDistX = Mathf.Min(localSelfPos.x - enemyBoundsX.x, enemyBoundsX.y - localSelfPos.x);
        float edgeDistY = Mathf.Min(localSelfPos.y - enemyBoundsY.x, enemyBoundsY.y - localSelfPos.y);
        if (edgeDistX < 0.35f || edgeDistY < 0.25f)
        {
            AddReward(-0.004f);
        }

        // 2) Anlık mermi çizgisinden yana (dik yönde) kaçma yönlendirmesi
        if (TryGetProjectileEscapeDirection(localSelfPos, out Vector2 escapeDir, out float lateralOffset) &&
            lateralOffset < 1.35f)
        {
            float evadeSpeed = Vector2.Dot(currentVelocity, escapeDir);
            if (evadeSpeed > 1.2f)
            {
                AddReward(0.018f);
            }
            else if (lateralOffset < 0.9f && (currentVelocity.sqrMagnitude < 0.6f || evadeSpeed < -0.4f))
            {
                AddReward(-0.018f);
            }
        }

        // 3) Kara Delik ultisinin içinde kalmaya devam ederse adım başı ceza
        if (TryGetActiveBlackHole(out Vector2 bhRelPos))
        {
            float bhDist = bhRelPos.magnitude;
            if (bhDist < blackHoleDangerRadius)
            {
                float severity = 1f - Mathf.Clamp01(bhDist / blackHoleDangerRadius);
                AddReward(-0.02f - 0.02f * severity);
            }
        }
    }

    public void NotifyProjectileHit(float rewardScale = 1f)
    {
        AddReward(1.0f * rewardScale);
        hitsLandedInEpisode++;

        if (IsTrainingSimulationActive && hitsLandedInEpisode >= hitsToWinEpisode)
        {
            AddReward(0.5f);
            EndEpisode();
        }
    }

    public void NotifyProjectileMissed(float closestApproach, float missScale = 1f)
    {
        if (closestApproach < 2.0f)
        {
            float nearBonus = Mathf.Lerp(0.05f, 0f, closestApproach / 2.0f);
            AddReward((nearBonus - 0.06f) * missScale);
        }
        else
        {
            AddReward(-0.08f * missScale);
        }
    }

   public void OnHitByPlayer(float damage = 10f, bool isIce = false)
    {
        // GERÇEK OYUNDA CAN DÜŞÜRME (Eğitim simülasyonu kapalıyken)
        if (!IsTrainingSimulationActive)
        {
            GetComponent<CanSistemi>()?.HasarAl(damage);
        }

        hitFlashTimer = 0.14f;
        if (hasTakeHitParam && animator != null)
        {
            animator.SetTrigger("TakeHit");
        }

        if (isIce)
        {
            ApplyIceSlow();
        }
        else
        {
            UpdateSpriteTint();
        }

        AddReward(isIce ? -0.65f : -0.6f);
        hitsTakenInEpisode++;

        if (IsTrainingSimulationActive && hitsTakenInEpisode >= maxHitsTakenInEpisode)
        {
            AddReward(-0.4f);
            EndEpisode();
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other == null) return;

        if (other.CompareTag("alev"))
        {
            OnHitByPlayer(15f, false); // Alev hasarı + kırmızı efekt
            Destroy(other.gameObject); // Mermiyi yok et
        }
        else if (other.CompareTag("buz"))
        {
            OnHitByPlayer(10f, true);  // Buz hasarı + mavi efekt + yavaşlatma
            Destroy(other.gameObject); // Mermiyi yok et
        }
    }

    // ---------------- GERÇEK OYUN: COLLIDER'SIZ ALEV / BUZ / KARA DELİK ALGILAMA ----------------

    private void UpdateRealGameplayHazards(float dt)
    {
        Vector2 selfPos = transform.position;

        // 1) AlevPrefab(Clone) ve BuzPrefab(Clone) mermilerinin isabet kontrolü (Collider2D olmasa bile)
        Rigidbody2D[] bodies = FindObjectsByType<Rigidbody2D>(FindObjectsSortMode.None);
       /* for (int i = 0; i < bodies.Length; i++)
        {
            Rigidbody2D rb = bodies[i];
            if (!IsRealPlayerProjectile(rb)) continue;

            int id = rb.gameObject.GetInstanceID();
            if (processedRealProjectileIds.Contains(id)) continue;

            Vector2 currPos = rb.transform.position;
            Vector2 prevPos = currPos - rb.linearVelocity * dt;
            float segDist = DistancePointToSegment(selfPos, prevPos, currPos);

            if (segDist <= selfHitRadius)
            {
                processedRealProjectileIds.Add(id);
                bool isIce = rb.gameObject.name.IndexOf("Buz", StringComparison.OrdinalIgnoreCase) >= 0;
                OnHitByPlayer(10f, isIce);
                Destroy(rb.gameObject);
            }
        }*/

        // 2) UltiPrefab(Clone) Kara Delik taraması (düşük maliyet için saniyede ~8 kez)
        realBlackHoleScanTimer -= dt;
        if (realBlackHoleScanTimer <= 0f)
        {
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
    }

    private bool IsRealPlayerProjectile(Rigidbody2D rb)
    {
        if (rb == null || rb == selfRb || rb == cachedPlayerRb) return false;
        if (target != null && rb.transform == target) return false;
        if (rb.GetComponent<enemyProjectile_sc>() != null) return false;
        return rb.linearVelocity.sqrMagnitude > 1.0f;
    }

    // ---------------- EĞİTİM SİMÜLASYONU (ALEV 12 + BUZ 10 + KARA DELİK ULTİ) ----------------

    private void UpdateTrainingSimulation(float dt)
    {
        if (target != null)
        {
            simPlayerGoalTimer -= dt;
            Vector2 currentPlayerPos = target.position;
            if (simPlayerGoalTimer <= 0f || Vector2.Distance(currentPlayerPos, simPlayerGoal) < 0.35f)
            {
                PickNewSimulatedPlayerGoal();
            }

            // Gelen düşman alevlerinden kısmi kaçınma (düşmanın ileri nişan öğrenmesi için)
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

            Vector2 desiredDir = (simPlayerGoal - currentPlayerPos).normalized + dodgeOffset;
            if (desiredDir.sqrMagnitude > 1f) desiredDir.Normalize();

            Vector2 nextPlayerPos = currentPlayerPos + desiredDir * (simulatedPlayerSpeed * dt);
            nextPlayerPos.x = Mathf.Clamp(nextPlayerPos.x, arenaOrigin.x + playerBoundsX.x, arenaOrigin.x + playerBoundsX.y);
            nextPlayerPos.y = Mathf.Clamp(nextPlayerPos.y, arenaOrigin.y + playerBoundsY.x, arenaOrigin.y + playerBoundsY.y);
            target.position = nextPlayerPos;

            // 1. & 2. Slot Simülasyonu: Gerçek hızlarda Alev (12) veya Buz (10) fırlat
            simCounterShotTimer -= dt;
            if (simCounterShotTimer <= 0f)
            {
                SpawnSimulatedThreat(nextPlayerPos);
                simCounterShotTimer = Random.Range(1.25f, 2.35f);
            }

            // 3. Slot Simülasyonu: Düşmanın tepesinde Kara Delik Ultisi aç (3 saniye kalır)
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

        int epBefore = CompletedEpisodes;
        UpdateSimulatedThreats(dt);
        if (CompletedEpisodes != epBefore) return;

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

        // %60 Alev (hız 12), %40 Buz (hız 10 + yavaşlatma)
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
                int episodeBefore = CompletedEpisodes;
                bool wasIce = th.isIce;
                RemoveSimulatedThreatAt(i);
                OnHitByPlayer(10f, wasIce);
                if (CompletedEpisodes != episodeBefore || i > simulatedThreats.Count)
                {
                    return;
                }
                continue;
            }

            // Mermi düşmanın yanından vuramadan geçtiği anda (ekran dışını beklemeden) anında kaçış ödülü ver
            if (!th.dodgeRewardGiven && th.closestDist < 2.2f && Vector2.Dot(th.velocity, selfPos - next) < -0.25f)
            {
                th.dodgeRewardGiven = true;
                AddReward(0.32f);
            }

            Vector2 relArena = next - arenaOrigin;
            if (Mathf.Abs(relArena.x) > 10.5f || Mathf.Abs(relArena.y) > 6.5f)
            {
                if (!th.dodgeRewardGiven && th.closestDist < 2.2f)
                {
                    AddReward(0.32f);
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
            remainingTime = 3.0f,
            timeInside = 0f,
            escapedRewardGiven = false,
            heavyPenaltyGiven = false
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
            // Kara deliğin içinde çok uzun süre (1.35 sn+) hareketsiz kalırsa ağır ulti hasarı cezası
            if (!simBlackHole.heavyPenaltyGiven && simBlackHole.timeInside >= 1.35f)
            {
                simBlackHole.heavyPenaltyGiven = true;
                int epBefore = CompletedEpisodes;
                OnHitByPlayer(15f, false);
                if (CompletedEpisodes != epBefore) return;
            }
        }
        else if (!simBlackHole.escapedRewardGiven)
        {
            // Üstünde açılan Kara Delik alanından başarıyla dışarı kaçtı!
            simBlackHole.escapedRewardGiven = true;
            AddReward(0.42f);
        }

        if (simBlackHole.remainingTime <= 0f)
        {
            ClearSimulatedBlackHole();
        }
    }

    // ---------------- TEHDİT SORGULARI (GÖZLEMLER VE HAREKET İÇİN ORTAK) ----------------

    private bool TryGetNearestProjectileThreat(out Vector2 relPos, out Vector2 vel)
    {
        relPos = Vector2.zero;
        vel = Vector2.zero;
        Vector2 selfPos = transform.position;
        float bestDistSq = threatDetectionRadius * threatDetectionRadius;
        bool found = false;

        // 1) Eğitimdeki simüle Alev/Buz mermileri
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

        // 2) Gerçek oyundaki Collider'sız AlevPrefab(Clone) ve BuzPrefab(Clone) mermileri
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

                bool matchesTag = !string.IsNullOrEmpty(playerAttackTag) && SafeCompareTag(rb.gameObject, playerAttackTag);
                if (!matchesTag && Vector2.Dot(objVel, toSelf) <= 0.5f) continue;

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
            if (activeProjectiles[i] != null)
            {
                Destroy(activeProjectiles[i].gameObject);
            }
        }
        activeProjectiles.Clear();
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

    private void OnDestroy()
    {
        ClearActiveProjectiles();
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
                if (d > 1f)
                    c = Color.clear;
                else if (d < 0.42f)
                    c = Color.Lerp(core, mid, d / 0.42f);
                else
                    c = Color.Lerp(mid, edge, (d - 0.42f) / 0.58f);

                tex.SetPixel(x, y, c);
            }
        }

        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), ppu);
    }

    /// <summary>
    /// Dash sırasında düşmanın arkasında kalan mor gölge izini yumuşakça söndürüp siler.
    /// </summary>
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

            if (t >= 1f)
            {
                Destroy(gameObject);
            }
        }

    }
    private void LateUpdate()
{
    ClampPosition();
}

private void ClampPosition()
{
    Vector3 p = transform.position;
    p.x = Mathf.Clamp(p.x, arenaOrigin.x + enemyBoundsX.x, arenaOrigin.x + enemyBoundsX.y);
    p.y = Mathf.Clamp(p.y, arenaOrigin.y + 1.3f, arenaOrigin.y + enemyBoundsY.y);
    transform.position = p;
}
}
