using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Sahneler arası (AnaMenu <-> bfbdtb) zorluk modu, 10 bölüm / Master Boss ilerleyişi
/// ve tur sonu akışlarını yöneten kalıcı oturum yöneticisi.
/// Sahneye manuel obje eklemeyi gerektirmez; çalışma anında otomatik başlar.
/// </summary>
public class GameSessionManager : MonoBehaviour
{
    public const string MainMenuSceneName = "AnaMenu";
    public const string GameplaySceneName = "bfbdtb";
    public const float DeathSequenceDuration = 2.0f;

    /// <summary>
    /// Ölüm anında çalınacak Zafer (true) veya Yenilgi (false) ses efekti için olay kancası.
    /// </summary>
    public static event Action<bool> OnMatchOutcomeAudioTrigger;

    public enum GameDifficulty
    {
        EasyUntrained = 0,  // Kolay: Eğitimsiz Model (oynadıkça öğrenir), 10 Bölüm
        HardPretrained = 1, // Zor: Ön Eğitimli Model (hard_model.json), 10 Bölüm
        MasterBoss = 2      // Master: Tam Eğitimli Boss (master_model.json), Tek Bölüm
    }

    public static GameSessionManager Instance { get; private set; }

    public static GameDifficulty CurrentDifficulty { get; private set; } = GameDifficulty.EasyUntrained;
    public static int CurrentStage { get; private set; } = 1;
    public static bool HasExplicitSelection { get; private set; } = false;

    private enemyAI_sc activeEnemyAI;
    private CanSistemi activeEnemyHealth;
    private CanSistemi activePlayerHealth;
    private bizController activePlayerController;
    private InGameUIManager activeInGameUI;
    private bool matchFinished;
    private Coroutine deathSequenceCoroutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
        Instance.HandleActiveSceneSetup(SceneManager.GetActiveScene());
    }

    public static GameSessionManager EnsureInstance()
    {
        if (Instance != null) return Instance;

        GameObject go = new GameObject("GameSessionManager");
        Instance = go.AddComponent<GameSessionManager>();
        DontDestroyOnLoad(go);
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }
    }

    // ---------------- SAF STATİK ZORLUK VE BÖLÜM FORMÜLLERİ (TEST EDİLEBİLİR) ----------------

    public static int GetTotalStages(GameDifficulty difficulty)
    {
        return difficulty == GameDifficulty.MasterBoss ? 1 : 10;
    }

    public static float GetStageEnemyMaxHp(GameDifficulty difficulty, int stage)
    {
        int clampedStage = Mathf.Clamp(stage, 1, GetTotalStages(difficulty));
        int step = clampedStage - 1;

        switch (difficulty)
        {
            case GameDifficulty.EasyUntrained:
                // Bölüm 1: 300 HP -> Bölüm 10: 570 HP (+30 HP / bölüm)
                return 300f + step * 30f;

            case GameDifficulty.HardPretrained:
                // Bölüm 1: 440 HP -> Bölüm 10: 800 HP (+40 HP / bölüm)
                return 440f + step * 40f;

            case GameDifficulty.MasterBoss:
                // Tek Bölüm Final Boss (düz 1000 HP)
                return 1000f;

            default:
                return 300f;
        }
    }

    public static float GetPlayerMaxHp()
    {
        return 300f;
    }

    public static float GetStageEnemyDamageMultiplier(GameDifficulty difficulty, int stage)
    {
        int clampedStage = Mathf.Clamp(stage, 1, GetTotalStages(difficulty));
        int step = clampedStage - 1;

        switch (difficulty)
        {
            case GameDifficulty.EasyUntrained:
                // Bölüm 1: 0.80x -> Bölüm 10: 1.25x (+0.05 / bölüm)
                return 0.80f + step * 0.05f;

            case GameDifficulty.HardPretrained:
                // Bölüm 1: 1.00x -> Bölüm 10: 1.45x (+0.05 / bölüm)
                return 1.00f + step * 0.05f;

            case GameDifficulty.MasterBoss:
                return 1.25f;

            default:
                return 1.0f;
        }
    }

    public static float GetGlobalAttackCooldown(GameDifficulty difficulty)
    {
        switch (difficulty)
        {
            case GameDifficulty.EasyUntrained:
                return 1.00f;
            case GameDifficulty.HardPretrained:
                return 0.65f;
            case GameDifficulty.MasterBoss:
                return 0.40f;
            default:
                return 1.00f;
        }
    }

    public static float GetAttackCooldownMultiplier(GameDifficulty difficulty)
    {
        switch (difficulty)
        {
            case GameDifficulty.EasyUntrained:
                return 1.25f;
            case GameDifficulty.HardPretrained:
                return 1.05f;
            case GameDifficulty.MasterBoss:
                return 0.85f;
            default:
                return 1.0f;
        }
    }

    public static enemyAI_sc.AIBrainMode GetBrainModeForDifficulty(GameDifficulty difficulty)
    {
        switch (difficulty)
        {
            case GameDifficulty.EasyUntrained:
                return enemyAI_sc.AIBrainMode.UntrainedOnlineLearning;
            case GameDifficulty.HardPretrained:
                return enemyAI_sc.AIBrainMode.PretrainedHard;
            case GameDifficulty.MasterBoss:
                return enemyAI_sc.AIBrainMode.PretrainedMaster;
            default:
                return enemyAI_sc.AIBrainMode.UntrainedOnlineLearning;
        }
    }

    public static string GetDifficultyTitle(GameDifficulty difficulty)
    {
        switch (difficulty)
        {
            case GameDifficulty.EasyUntrained:
                return "KOLAY (Eğitimsiz AI)";
            case GameDifficulty.HardPretrained:
                return "ZOR (Ön Eğitimli AI)";
            case GameDifficulty.MasterBoss:
                return "MASTER BOSS (Tam Eğitimli AI)";
            default:
                return "KOLAY";
        }
    }

    // ---------------- SAHNE GEÇİŞLERİ VE BÖLÜM YÖNETİMİ ----------------

    public static void StartNewGame(GameDifficulty difficulty)
    {
        EnsureInstance();
        CurrentDifficulty = difficulty;
        CurrentStage = 1;
        HasExplicitSelection = true;

        // Yeni bir Kolay (Eğitimsiz) oyun başlatıldığında sinir ağı tamamen sıfırdan (rastgele) başlasın
        // Ön eğitimli hard_model.json / master_model.json dosyalarına kesinlikle dokunulmaz!
        if (difficulty == GameDifficulty.EasyUntrained)
        {
            enemyAI_sc.ResetUntrainedSessionMemory();
        }

        Time.timeScale = 1f;
        SceneManager.LoadScene(GameplaySceneName);
    }

    public static void AdvanceToNextStage()
    {
        EnsureInstance();
        int maxStage = GetTotalStages(CurrentDifficulty);
        if (CurrentStage < maxStage)
        {
            CurrentStage++;
        }

        Time.timeScale = 1f;
        SceneManager.LoadScene(GameplaySceneName);
    }

    public static void RetryCurrentStage()
    {
        EnsureInstance();
        // Kolay (Eğitimsiz) modda aynı bölümü tekrarlarken öğrenilen ağırlıklar korunur
        Time.timeScale = 1f;
        SceneManager.LoadScene(GameplaySceneName);
    }

    public static void RestartFromStageOneKeepLearning()
    {
        EnsureInstance();
        // 1. bölümden yeniden başlar; Kolay (Eğitimsiz) moddaki öğrenilmiş ağırlıklar korunur
        CurrentStage = 1;
        Time.timeScale = 1f;
        SceneManager.LoadScene(GameplaySceneName);
    }

    public static void ReturnToMainMenu()
    {
        EnsureInstance();
        Time.timeScale = 1f;
        SceneManager.LoadScene(MainMenuSceneName);
    }

    // ---------------- OYUN SAHNESİ KURULUMU VE ÖLÜM OLAYLARI ----------------

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        HandleActiveSceneSetup(scene);
    }

    private void HandleActiveSceneSetup(Scene scene)
    {
        if (deathSequenceCoroutine != null)
        {
            StopCoroutine(deathSequenceCoroutine);
            deathSequenceCoroutine = null;
        }
        UnsubscribeHealthEvents();
        matchFinished = false;

        activeEnemyAI = FindFirstObjectByType<enemyAI_sc>();
        if (activeEnemyAI == null)
        {
            // AnaMenu veya savaşsız sahnedeyiz; sadece zaman ölçeğini normal tut
            Time.timeScale = 1f;
            return;
        }

        // Unity Editor'de manuel olarak FastSimulationTrainer seçildiyse eğitim simülasyonuna müdahale etme
        if (activeEnemyAI.IsTrainingSimulationActive)
        {
            return;
        }

        Time.timeScale = 1f;

        // Zorluk & bölüm ayarlarını düşmana uygula
        enemyAI_sc.AIBrainMode targetMode = GetBrainModeForDifficulty(CurrentDifficulty);
        if (HasExplicitSelection || activeEnemyAI.brainMode != targetMode)
        {
            if (activeEnemyAI.Brain != null)
            {
                activeEnemyAI.ConfigureBrainMode(targetMode);
            }
            else
            {
                activeEnemyAI.brainMode = targetMode;
            }
        }

        activeEnemyAI.damageMultiplier = GetStageEnemyDamageMultiplier(CurrentDifficulty, CurrentStage);
        activeEnemyAI.entryAttackGraceSeconds = 0.75f;
        activeEnemyAI.globalAttackCooldown = GetGlobalAttackCooldown(CurrentDifficulty);
        activeEnemyAI.attackCooldownMultiplier = GetAttackCooldownMultiplier(CurrentDifficulty);

        // Zorluğa göre hareket, dash ve büyü hızı temposu (Master gerçek boss hissi versin)
        if (CurrentDifficulty == GameDifficulty.HardPretrained)
        {
            activeEnemyAI.moveSpeed = 5.4f;
            activeEnemyAI.projectileSpeed = 9.0f;
            activeEnemyAI.spreadProjectileSpeed = 8.4f;
            activeEnemyAI.snowballFlightSpeed = 9.0f;
        }
        else if (CurrentDifficulty == GameDifficulty.MasterBoss)
        {
            // Hitbox'ı aşırı büyütmeden hafif boss vurgusu + yüksek çeviklik ve dengeli mermi hızı
            activeEnemyAI.transform.localScale = new Vector3(2.85f, 2.85f, 2.85f);
            activeEnemyAI.moveSpeed = 6.2f;
            activeEnemyAI.dashSpeed = 12.5f;
            activeEnemyAI.projectileSpeed = 10.0f;
            activeEnemyAI.spreadProjectileSpeed = 9.2f;
            activeEnemyAI.snowballFlightSpeed = 9.6f;
            activeEnemyAI.shortDashCooldown = 1.5f;
            activeEnemyAI.longDashCooldown = 3.8f;
        }

        // Düşman canını bölüme göre ayarla ve ölüm olayına abone ol
        activeEnemyHealth = activeEnemyAI.GetComponent<CanSistemi>();
        if (activeEnemyHealth != null)
        {
            float targetEnemyHp = GetStageEnemyMaxHp(CurrentDifficulty, CurrentStage);
            activeEnemyHealth.CaniAyarla(targetEnemyHp);
            activeEnemyHealth.OnDied += HandleEnemyDied;
        }

        // Oyuncu (Biz) can sistemini bul, 4x can dengesini uygula ve ölüm olayına abone ol
        activePlayerController = FindFirstObjectByType<bizController>();
        if (activePlayerController != null)
        {
            activePlayerHealth = activePlayerController.GetComponent<CanSistemi>();
            if (activePlayerHealth != null)
            {
                activePlayerHealth.CaniAyarla(GetPlayerMaxHp());
                activePlayerHealth.OnDied += HandlePlayerDied;
            }
        }

        // Ara menüler (ESC Pause, Bölüm Geçişi, Kazandın/Kaybettin ve AI HUD) sahnede yoksa otomatik kur
        activeInGameUI = FindFirstObjectByType<InGameUIManager>();
        if (activeInGameUI == null)
        {
            GameObject uiObj = new GameObject("InGameUIManager");
            activeInGameUI = uiObj.AddComponent<InGameUIManager>();
        }
        activeInGameUI.BindBattle(activeEnemyAI, CurrentDifficulty, CurrentStage, GetTotalStages(CurrentDifficulty));
    }

    private void UnsubscribeHealthEvents()
    {
        if (activeEnemyHealth != null) activeEnemyHealth.OnDied -= HandleEnemyDied;
        if (activePlayerHealth != null) activePlayerHealth.OnDied -= HandlePlayerDied;
        activeEnemyHealth = null;
        activePlayerHealth = null;
    }

    private void HandleEnemyDied(CanSistemi deadEnemy)
    {
        if (matchFinished) return;
        matchFinished = true;

        if (activeEnemyAI != null)
        {
            // Düşman yenildi -> negatif terminal ödül ile son online öğrenmeyi tamamla ve oturuma kaydet
            activeEnemyAI.FinishEpisode(-1.0f, autoRestartEpisode: false);
        }

        deathSequenceCoroutine = StartCoroutine(PlayDeathSequenceAndShowResult(
            deadTarget: deadEnemy != null ? deadEnemy.gameObject : null,
            playerWon: true));
    }

    private void HandlePlayerDied(CanSistemi deadPlayer)
    {
        if (matchFinished) return;
        matchFinished = true;

        if (activeEnemyAI != null)
        {
            // Düşman oyuncuyu yendi -> pozitif terminal ödül ile son online öğrenmeyi tamamla ve oturuma kaydet
            activeEnemyAI.FinishEpisode(+1.0f, autoRestartEpisode: false);
        }

        deathSequenceCoroutine = StartCoroutine(PlayDeathSequenceAndShowResult(
            deadTarget: deadPlayer != null ? deadPlayer.gameObject : null,
            playerWon: false));
    }

    private IEnumerator PlayDeathSequenceAndShowResult(GameObject deadTarget, bool playerWon)
    {
        // 1) Duraklatma menüsünü kilitle ve arena savaşını tamamen dondur
        if (activeInGameUI != null) activeInGameUI.LockPauseMenu(true);
        if (activeEnemyAI != null) activeEnemyAI.FreezeForMatchEnd();

        if (activePlayerController != null)
        {
            if (activePlayerController.TryGetComponent<Rigidbody2D>(out Rigidbody2D prb))
            {
                prb.linearVelocity = Vector2.zero;
            }
            if (activePlayerController.TryGetComponent<SpriteRenderer>(out SpriteRenderer psr))
            {
                psr.color = Color.white;
            }
            activePlayerController.enabled = false;
        }

        YetenekYonetici skillMgr = FindFirstObjectByType<YetenekYonetici>();
        if (skillMgr != null) skillMgr.enabled = false;

        SpawnManager_sc spawnMgr = FindFirstObjectByType<SpawnManager_sc>();
        if (spawnMgr != null) spawnMgr.OnPlayerDeath();

        Time.timeScale = 0f;

        // 2) Zafer / Yenilgi ses kancasını ölüm anında tetikle (Adım 5 ses sistemi buraya bağlanır)
        OnMatchOutcomeAudioTrigger?.Invoke(playerWon);

        // 3) Yalnızca ölen karakterin ölüm animasyonunu unscaledTime ile oynat
        if (deadTarget != null)
        {
            if (deadTarget.TryGetComponent<SpriteRenderer>(out SpriteRenderer sr))
            {
                sr.color = Color.white;
            }

            if (deadTarget.TryGetComponent<Animator>(out Animator deadAnim))
            {
                deadAnim.updateMode = AnimatorUpdateMode.UnscaledTime;
                deadAnim.SetTrigger("Die");
            }
        }

        // 4) 2 saniye boyunca ölüm animasyonunun oynayıp oturmasını bekle
        yield return new WaitForSecondsRealtime(DeathSequenceDuration);

        // 5) Süre dolunca uygun ara ekranı aç
        if (activeInGameUI != null)
        {
            int totalStages = GetTotalStages(CurrentDifficulty);
            if (playerWon)
            {
                if (CurrentStage >= totalStages)
                {
                    activeInGameUI.ShowFinalVictory(CurrentDifficulty);
                }
                else
                {
                    activeInGameUI.ShowStageCleared(CurrentDifficulty, CurrentStage, totalStages);
                }
            }
            else
            {
                activeInGameUI.ShowDefeat(CurrentDifficulty, CurrentStage, totalStages);
            }
        }

        deathSequenceCoroutine = null;
    }
}
