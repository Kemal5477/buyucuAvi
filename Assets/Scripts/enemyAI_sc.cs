using System.Collections.Generic;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;

/// <summary>
/// buyucuAvi — Uzak dövüş (alev/büyü) odaklı ML-Agents Düşman Yapay Zekâsı.
/// - Gözlemler (15 float): Konum, oyuncuya göre bağıl vektör/mesafe, hızlar, büyü dolum oranı ve gelen saldırı tehdidi.
/// - Aksiyonlar: 3 Sürekli (MoveX, MoveY, AimLeadOffset) + 1 Ayrık dal (0: Bekle, 1: Alev/Büyü Fırlat).
/// - Eğitim Modu: mlagents-learn bağlıyken (veya forceTrainingSimulation açıkken) Biz scriptine
///   dokunmadan oyuncuyu ve karşı büyü tehditlerini simüle ederek tek başına eğitilir.
/// </summary>
[RequireComponent(typeof(BehaviorParameters))]
public class enemyAI_sc : Agent
{
    public const string DefaultBehaviorName = "EnemyWizard";
    public const int ObservationCount = 15;

    [Header("Hedef ve Giriş Bağlantıları")]
    [Tooltip("Boş bırakılırsa sahnedeki 'Biz' objesini otomatik bulur.")]
    public Transform target;
    private enemyController entryController;

    [Header("Hareket ve Arena Sınırları")]
    public float moveSpeed = 3.8f;
    [Tooltip("Büyü atarken kısa süreli yavaşlama çarpanı (doğal büyü yapma hissi).")]
    [Range(0.1f, 1f)] public float castSlowMultiplier = 0.35f;
    public Vector2 enemyBoundsX = new Vector2(-6.8f, 7.0f);
    public Vector2 enemyBoundsY = new Vector2(-0.2f, 2.6f);

    [Header("Uzak Dövüş (Alev / Büyü) Ayarları")]
    [Tooltip("Özel bir alev prefab'ı atayabilirsin. Boşsa otomatik parlak alev küresi üretir.")]
    public GameObject projectilePrefab;
    [Tooltip("Prefab yoksa kullanılacak isteğe bağlı alev sprite'ı (örn. Assets/alevler/1.png).")]
    public Sprite projectileSprite;
    public Transform firePoint;
    public float projectileSpeed = 7.5f;
    public float projectileHitRadius = 0.65f;
    public float attackCooldown = 1.15f;
    [Tooltip("Oyuncunun hareket yönüne göre ileri nişan (lead) açı sınırı (derece).")]
    public float maxAimLeadAngle = 35f;

    [Header("Kaçınma / Tehdit Algılama (Oyun İçi)")]
    [Tooltip("Arkadaşın oyuncu büyüsü eklediğinde algılanacak Tag (boşsa hız vektörüne göre algılar).")]
    public string playerAttackTag = "PlayerAttack";
    public float threatDetectionRadius = 6.0f;
    public float selfHitRadius = 0.6f;

    [Header("Eğitim (Training) Ayarları")]
    [Tooltip("Açıkken mlagents-learn bağlandığında eğitim simülasyonunu otomatik devreye alır.")]
    public bool autoDetectTrainingMode = true;
    [Tooltip("mlagents-learn olmadan Editor'de eğitim simülasyonunu test etmek için açabilirsin.")]
    public bool forceTrainingSimulation = false;
    public int trainingMaxSteps = 1500;
    public Vector2 playerBoundsX = new Vector2(-7.1f, 7.4f);
    public Vector2 playerBoundsY = new Vector2(-3.3f, -1.0f);
    public float simulatedPlayerSpeed = 4.6f;
    public int hitsToWinEpisode = 5;
    public int maxHitsTakenInEpisode = 4;

    // Dahili bileşenler ve durumlar
    private Animator animator;
    private SpriteRenderer spriteRenderer;
    private Rigidbody2D selfRb;
    private MonoBehaviour cachedPlayerController;
    private Rigidbody2D cachedPlayerRb;

    private Vector2 arenaOrigin;
    private Vector2 currentVelocity;
    private Vector2 lastSelfPos;
    private Vector2 lastTargetPos;
    private Vector2 estimatedTargetVel;

    private float cooldownTimer;
    private float castSlowTimer;
    private int hitsLandedInEpisode;
    private int hitsTakenInEpisode;

    private bool hasWalkParam;
    private bool hasAttackParam;

    private readonly List<enemyProjectile_sc> activeProjectiles = new List<enemyProjectile_sc>();

    // Eğitim sırasında gelen oyuncu karşı-saldırı simülasyonu
    private class SimulatedThreat
    {
        public GameObject visualObj;
        public Vector2 position;
        public Vector2 velocity;
        public float closestDist = float.MaxValue;
    }

    private readonly List<SimulatedThreat> simulatedThreats = new List<SimulatedThreat>();
    private Vector2 simPlayerGoal;
    private float simPlayerGoalTimer;
    private float simCounterShotTimer;

    private static Sprite fallbackFireSprite;
    private static Sprite fallbackThreatSprite;

    public bool IsTrainingSimulationActive =>
        forceTrainingSimulation || (autoDetectTrainingMode && Academy.IsInitialized && Academy.Instance.IsCommunicatorOn);

    private void Reset()
    {
        ConfigureMLAgentsComponents();
    }

    private void OnValidate()
    {
        var bp = GetComponent<BehaviorParameters>();
        if (bp != null && bp.BehaviorName == "My Behavior")
        {
            ConfigureMLAgentsComponents();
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
            bp.BrainParameters.ActionSpec = new ActionSpec(3, new[] { 2 });
        }

        var requester = GetComponent<DecisionRequester>();
        if (requester == null)
        {
            requester = gameObject.AddComponent<DecisionRequester>();
        }
        requester.DecisionPeriod = 5;
        requester.TakeActionsBetweenDecisions = true;

        MaxStep = trainingMaxSteps;
    }

    public override void Initialize()
    {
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
            requester.DecisionPeriod = 5;
            requester.TakeActionsBetweenDecisions = true;
        }

        arenaOrigin = transform.parent != null ? (Vector2)transform.parent.position : Vector2.zero;

        ResolveTargetReference();
        CacheAnimatorParameters();

        // Normal oyun modunda (inference) episode süresi yüzünden düşman sıfırlanmasın
        MaxStep = IsTrainingSimulationActive ? trainingMaxSteps : 0;

        lastSelfPos = transform.position;
        if (target != null)
        {
            lastTargetPos = target.position;
        }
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
    }

    private void CacheAnimatorParameters()
    {
        hasWalkParam = false;
        hasAttackParam = false;
        if (animator == null || animator.runtimeAnimatorController == null) return;

        foreach (AnimatorControllerParameter param in animator.parameters)
        {
            if (param.name == "isWalking" && param.type == AnimatorControllerParameterType.Bool)
                hasWalkParam = true;
            else if (param.name == "Attack" && param.type == AnimatorControllerParameterType.Trigger)
                hasAttackParam = true;
        }
    }

    public override void OnEpisodeBegin()
    {
        ClearActiveProjectiles();
        ClearSimulatedThreats();

        cooldownTimer = 0.25f;
        castSlowTimer = 0f;
        hitsLandedInEpisode = 0;
        hitsTakenInEpisode = 0;
        currentVelocity = Vector2.zero;
        estimatedTargetVel = Vector2.zero;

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

            // Eğitimde tüm arenayı öğrenmesi için rastgele başlangıç pozisyonu
            Vector2 randomEnemyPos = arenaOrigin + new Vector2(
                Random.Range(enemyBoundsX.x + 0.6f, enemyBoundsX.y - 0.6f),
                Random.Range(enemyBoundsY.x + 0.3f, enemyBoundsY.y - 0.3f)
            );
            SetSelfPosition(randomEnemyPos);

            if (target != null)
            {
                // Biz dosyasına dokunmadan yalnızca eğitim anında kontrolü simülasyona al
                if (cachedPlayerController != null) cachedPlayerController.enabled = false;
                if (cachedPlayerRb != null) cachedPlayerRb.linearVelocity = Vector2.zero;

                Vector2 randomPlayerPos = arenaOrigin + new Vector2(
                    Random.Range(playerBoundsX.x + 0.5f, playerBoundsX.y - 0.5f),
                    Random.Range(playerBoundsY.x + 0.2f, playerBoundsY.y - 0.2f)
                );
                target.position = randomPlayerPos;
                PickNewSimulatedPlayerGoal();
            }

            simCounterShotTimer = Random.Range(1.0f, 2.0f);
        }
        else
        {
            // Normal oyunda oyuncu kontrolü tamamen Biz'de kalsın
            if (cachedPlayerController != null) cachedPlayerController.enabled = true;
        }

        lastSelfPos = transform.position;
        if (target != null)
        {
            lastTargetPos = target.position;
        }
    }

    private bool IsReadyToAct()
    {
        if (IsTrainingSimulationActive) return true;
        return entryController == null || entryController.HasEntered;
    }

    private bool CanCastSpell()
    {
        return IsReadyToAct() && cooldownTimer <= 0f;
    }

    public override void WriteDiscreteActionMask(IDiscreteActionMask actionMask)
    {
        if (!CanCastSpell())
        {
            actionMask.SetActionEnabled(0, 1, false);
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
        float normSelfX = NormalizeRange(selfPos.x, enemyBoundsX.x, enemyBoundsX.y);
        float normSelfY = NormalizeRange(selfPos.y, enemyBoundsY.x, enemyBoundsY.y);
        sensor.AddObservation(normSelfX);
        sensor.AddObservation(normSelfY);

        // 3-5: Oyuncuya göre bağıl konum ve mesafe
        sensor.AddObservation(Mathf.Clamp(toTarget.x / 15f, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp(toTarget.y / 8f, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp01(distance / 15f));

        // 6-7: Oyuncunun tahmini hızı (hareketli hedefe ileri nişan almak için kritik)
        sensor.AddObservation(Mathf.Clamp(estimatedTargetVel.x / 6f, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp(estimatedTargetVel.y / 6f, -1f, 1f));

        // 8-9: Düşmanın kendi hızı
        float maxSpd = Mathf.Max(moveSpeed, 0.01f);
        sensor.AddObservation(Mathf.Clamp(currentVelocity.x / maxSpd, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp(currentVelocity.y / maxSpd, -1f, 1f));

        // 10: Büyü hazırlık oranı (1 = atışa hazır, 0 = yeni atıldı)
        float readyRatio = attackCooldown > 0.01f
            ? Mathf.Clamp01(1f - (cooldownTimer / attackCooldown))
            : 1f;
        sensor.AddObservation(readyRatio);

        // 11-15: En yakın gelen tehdit (oyuncu büyüsü / mermisi) bilgisi
        if (TryGetNearestThreat(out Vector2 threatRelPos, out Vector2 threatVel))
        {
            sensor.AddObservation(1f);
            sensor.AddObservation(Mathf.Clamp(threatRelPos.x / threatDetectionRadius, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(threatRelPos.y / threatDetectionRadius, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(threatVel.x / 10f, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(threatVel.y / 10f, -1f, 1f));
        }
        else
        {
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (!IsReadyToAct())
        {
            currentVelocity = Vector2.zero;
            return;
        }

        float moveX = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);
        float moveY = Mathf.Clamp(actions.ContinuousActions[1], -1f, 1f);
        float aimAdjust = Mathf.Clamp(actions.ContinuousActions[2], -1f, 1f);
        int castAction = actions.DiscreteActions[0];

        Vector2 moveInput = new Vector2(moveX, moveY);
        if (moveInput.sqrMagnitude > 1f)
        {
            moveInput.Normalize();
        }

        float speedMult = castSlowTimer > 0f ? castSlowMultiplier : 1f;
        currentVelocity = moveInput * (moveSpeed * speedMult);

        Vector2 nextPos = (Vector2)transform.position + currentVelocity * Time.fixedDeltaTime;
        nextPos.x = Mathf.Clamp(nextPos.x, arenaOrigin.x + enemyBoundsX.x, arenaOrigin.x + enemyBoundsX.y);
        nextPos.y = Mathf.Clamp(nextPos.y, arenaOrigin.y + enemyBoundsY.x, arenaOrigin.y + enemyBoundsY.y);
        SetSelfPosition(nextPos);

        UpdateVisuals(moveInput);

        if (castAction == 1 && CanCastSpell())
        {
            CastRangedSpell(aimAdjust);
        }

        ApplyPositioningRewards(nextPos - arenaOrigin);
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var cont = actionsOut.ContinuousActions;
        var disc = actionsOut.DiscreteActions;

        // Test amaçlı ok tuşları (veya IJKL) + Space ile manuel kontrol
        float hx = 0f;
        float hy = 0f;
        if (Input.GetKey(KeyCode.J)) hx -= 1f;
        if (Input.GetKey(KeyCode.L)) hx += 1f;
        if (Input.GetKey(KeyCode.I)) hy += 1f;
        if (Input.GetKey(KeyCode.K)) hy -= 1f;

        cont[0] = hx;
        cont[1] = hy;
        cont[2] = 0f;
        disc[0] = Input.GetKey(KeyCode.Space) ? 1 : 0;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        if (cooldownTimer > 0f) cooldownTimer = Mathf.Max(0f, cooldownTimer - dt);
        if (castSlowTimer > 0f) castSlowTimer = Mathf.Max(0f, castSlowTimer - dt);

        if (IsTrainingSimulationActive)
        {
            UpdateTrainingSimulation(dt);
        }

        if (target != null)
        {
            Vector2 currentTargetPos = target.position;
            Vector2 rawVel = (currentTargetPos - lastTargetPos) / dt;
            estimatedTargetVel = Vector2.Lerp(estimatedTargetVel, rawVel, 0.5f);
            lastTargetPos = currentTargetPos;
        }

        lastSelfPos = transform.position;
    }

    private void CastRangedSpell(float aimAdjust)
    {
        if (target == null) return;

        cooldownTimer = attackCooldown;
        castSlowTimer = 0.25f;

        if (hasAttackParam && animator != null)
        {
            animator.SetTrigger("Attack");
        }

        Vector2 spawnPos = firePoint != null
            ? (Vector2)firePoint.position
            : (Vector2)transform.position + new Vector2(0f, -0.25f);

        Vector2 baseDir = ((Vector2)target.position - spawnPos);
        if (baseDir.sqrMagnitude < 0.0001f) baseDir = Vector2.down;
        baseDir.Normalize();

        float angleOffset = aimAdjust * maxAimLeadAngle;
        Vector2 finalDir = RotateVector(baseDir, angleOffset);

        GameObject projObj = CreateOrInstantiateProjectile(spawnPos);
        enemyProjectile_sc proj = projObj.GetComponent<enemyProjectile_sc>();
        if (proj == null)
        {
            proj = projObj.AddComponent<enemyProjectile_sc>();
        }

        activeProjectiles.RemoveAll(p => p == null);
        activeProjectiles.Add(proj);
        proj.Launch(this, target, finalDir, projectileSpeed, projectileHitRadius, arenaOrigin);
    }

    private GameObject CreateOrInstantiateProjectile(Vector2 spawnPos)
    {
        if (projectilePrefab != null)
        {
            return Instantiate(projectilePrefab, spawnPos, Quaternion.identity);
        }

        GameObject go = new GameObject("EnemyFireball");
        go.transform.position = spawnPos;
        go.transform.localScale = new Vector3(1.1f, 1.1f, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = projectileSprite != null ? projectileSprite : GetOrCreateFireSprite();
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
            // Saldırı veya bekleme anında oyuncuya dönük dursun, yürürken hareket yönüne baksın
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

    private void ApplyPositioningRewards(Vector2 localSelfPos)
    {
        if (target == null) return;

        Vector2 localTargetPos = (Vector2)target.position - arenaOrigin;
        float dist = Vector2.Distance(localSelfPos, localTargetPos);

        // Uzak dövüş büyücüsü için ideal menzil koruma (3.2 - 6.5 birim)
        if (dist >= 3.2f && dist <= 6.5f)
        {
            AddReward(0.0015f);
        }
        else if (dist < 2.2f)
        {
            AddReward(-0.003f);
        }

        // Köşelere veya duvar dibine yapışıp kalmayı önleyen hafif ceza
        float edgeDistX = Mathf.Min(localSelfPos.x - enemyBoundsX.x, enemyBoundsX.y - localSelfPos.x);
        float edgeDistY = Mathf.Min(localSelfPos.y - enemyBoundsY.x, enemyBoundsY.y - localSelfPos.y);
        if (edgeDistX < 0.35f || edgeDistY < 0.25f)
        {
            AddReward(-0.0035f);
        }
    }

    /// <summary>
    /// Fırlatılan alev/büyü oyuncuya (Biz) isabet ettiğinde çağrılır.
    /// </summary>
    public void NotifyProjectileHit()
    {
        AddReward(1.0f);
        hitsLandedInEpisode++;

        if (IsTrainingSimulationActive && hitsLandedInEpisode >= hitsToWinEpisode)
        {
            AddReward(0.5f);
            EndEpisode();
        }
    }

    /// <summary>
    /// Fırlatılan alev/büyü ıskaladığında çağrılır; yakın geçişlere ufak nişan şekillendirme ödülü verir.
    /// </summary>
    public void NotifyProjectileMissed(float closestApproach)
    {
        if (closestApproach < 2.0f)
        {
            float nearBonus = Mathf.Lerp(0.05f, 0f, closestApproach / 2.0f);
            AddReward(nearBonus - 0.06f);
        }
        else
        {
            AddReward(-0.08f);
        }
    }

    /// <summary>
    /// Arkadaşın oyuncu saldırısını tamamladığında düşmana hasar/ceza bildirmek için çağırabileceği genel metot.
    /// </summary>
    public void OnHitByPlayer(float damage = 10f)
    {
        AddReward(-0.6f);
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
        if (!string.IsNullOrEmpty(playerAttackTag) && SafeCompareTag(other.gameObject, playerAttackTag))
        {
            OnHitByPlayer();
        }
    }

    // ---------------- EĞİTİM SİMÜLASYONU (BİZ DOSYASINA DOKUNMADAN) ----------------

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

            // Gelen düşman alevlerinden kısmi kaçınma davranışı (düşmanın ileri nişan öğrenmesi için)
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

            // Karşı büyü tehdidi üret (düşmanın kaçma ve pozisyon değiştirme öğrenmesi için)
            simCounterShotTimer -= dt;
            if (simCounterShotTimer <= 0f)
            {
                SpawnSimulatedThreat(nextPlayerPos);
                simCounterShotTimer = Random.Range(1.5f, 2.7f);
            }
        }

        UpdateSimulatedThreats(dt);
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
        Vector2 dir = RotateVector(toEnemy.normalized, Random.Range(-10f, 10f));
        float threatSpeed = Random.Range(5.8f, 7.2f);

        GameObject vis = new GameObject("SimPlayerBolt");
        vis.transform.position = fromPos;
        vis.transform.localScale = new Vector3(0.85f, 0.85f, 1f);
        SpriteRenderer sr = vis.AddComponent<SpriteRenderer>();
        sr.sprite = GetOrCreateThreatSprite();
        sr.sortingOrder = 6;

        simulatedThreats.Add(new SimulatedThreat
        {
            visualObj = vis,
            position = fromPos,
            velocity = dir * threatSpeed,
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
                RemoveSimulatedThreatAt(i);
                OnHitByPlayer();
                // OnHitByPlayer() içinde EndEpisode() çağrıldıysa liste temizlenmiştir, döngüden çık
                if (CompletedEpisodes != episodeBefore || i > simulatedThreats.Count)
                {
                    return;
                }
                continue;
            }

            Vector2 relArena = next - arenaOrigin;
            if (Mathf.Abs(relArena.x) > 10.5f || Mathf.Abs(relArena.y) > 6.5f)
            {
                // Yakından geçen saldırıdan başarıyla kaçındıysa ödüllendir
                if (th.closestDist < 2.2f)
                {
                    AddReward(0.25f);
                }
                RemoveSimulatedThreatAt(i);
            }
        }
    }

    private bool TryGetNearestThreat(out Vector2 relPos, out Vector2 vel)
    {
        relPos = Vector2.zero;
        vel = Vector2.zero;
        Vector2 selfPos = transform.position;
        float bestDistSq = threatDetectionRadius * threatDetectionRadius;
        bool found = false;

        // 1) Eğitimdeki simüle tehditler
        for (int i = 0; i < simulatedThreats.Count; i++)
        {
            SimulatedThreat th = simulatedThreats[i];
            Vector2 toSelf = selfPos - th.position;
            // Yalnızca düşmana doğru yaklaşmakta olan tehditleri dikkate al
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

        // 2) Gerçek oyundaki oyuncu mermileri / büyüleri
        if (!IsTrainingSimulationActive)
        {
            Collider2D[] hits = Physics2D.OverlapCircleAll(selfPos, threatDetectionRadius);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D c = hits[i];
                if (c == null || c.transform == transform) continue;
                if (target != null && c.transform == target) continue;
                if (c.GetComponent<enemyProjectile_sc>() != null) continue;

                bool matchesTag = !string.IsNullOrEmpty(playerAttackTag) && SafeCompareTag(c.gameObject, playerAttackTag);
                Rigidbody2D rb = c.attachedRigidbody;
                Vector2 objVel = rb != null ? rb.linearVelocity : Vector2.zero;
                Vector2 toSelf = selfPos - (Vector2)c.transform.position;

                if (!matchesTag && Vector2.Dot(objVel, toSelf) <= 0.5f) continue;

                float dSq = toSelf.sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    relPos = (Vector2)c.transform.position - selfPos;
                    vel = objVel;
                    found = true;
                }
            }
        }

        return found;
    }

    private static bool SafeCompareTag(GameObject go, string tagToCheck)
    {
        try
        {
            return go.CompareTag(tagToCheck);
        }
        catch
        {
            return false;
        }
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

    private void OnDestroy()
    {
        ClearActiveProjectiles();
        ClearSimulatedThreats();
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

    private static Sprite GetOrCreateThreatSprite()
    {
        if (fallbackThreatSprite == null)
        {
            fallbackThreatSprite = CreateRadialOrbSprite(
                new Color(0.8f, 0.98f, 1f, 1f),
                new Color(0.15f, 0.65f, 1f, 0.95f),
                new Color(0.05f, 0.25f, 0.9f, 0f));
        }
        return fallbackThreatSprite;
    }

    private static Sprite CreateRadialOrbSprite(Color core, Color mid, Color edge)
    {
        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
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
                else if (d < 0.38f)
                    c = Color.Lerp(core, mid, d / 0.38f);
                else
                    c = Color.Lerp(mid, edge, (d - 0.38f) / 0.62f);

                tex.SetPixel(x, y, c);
            }
        }

        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 64f);
    }
}
