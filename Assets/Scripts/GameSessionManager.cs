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
    private InGameUIManager activeInGameUI;
    private bool matchFinished;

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
                // Bölüm 1: 80 HP -> Bölüm 10: 170 HP (+10 HP / bölüm)
                return 80f + step * 10f;

            case GameDifficulty.HardPretrained:
                // Bölüm 1: 110 HP -> Bölüm 10: 218 HP (+12 HP / bölüm)
                return 110f + step * 12f;

            case GameDifficulty.MasterBoss:
                // Tek Bölüm Final Boss
                return 260f;

            default:
                return 100f;
        }
    }

    public static float GetStageEnemyDamageMultiplier(GameDifficulty difficulty, int stage)
    {
        int clampedStage = Mathf.Clamp(stage, 1, GetTotalStages(difficulty));
        int step = clampedStage - 1;

        switch (difficulty)
        {
            case GameDifficulty.EasyUntrained:
                // Bölüm 1: 0.85x -> Bölüm 10: 1.30x
                return 0.85f + step * 0.05f;

            case GameDifficulty.HardPretrained:
                // Bölüm 1: 1.00x -> Bölüm 10: 1.45x
                return 1.00f + step * 0.05f;

            case GameDifficulty.MasterBoss:
                return 1.40f;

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
        // Kolay (Eğitimsiz) modda "Tekrar Dene" deyince öğrenilen ağırlıklar korunur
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

        // Master Boss görsel ölçek vurgusu
        if (CurrentDifficulty == GameDifficulty.MasterBoss)
        {
            activeEnemyAI.transform.localScale = new Vector3(3.3f, 3.3f, 3.3f);
        }

        // Düşman canını bölüme göre ayarla ve ölüm olayına abone ol
        activeEnemyHealth = activeEnemyAI.GetComponent<CanSistemi>();
        if (activeEnemyHealth != null)
        {
            float targetEnemyHp = GetStageEnemyMaxHp(CurrentDifficulty, CurrentStage);
            activeEnemyHealth.CaniAyarla(targetEnemyHp);
            activeEnemyHealth.OnDied += HandleEnemyDied;
        }

        // Oyuncu (Biz) can sistemini bul ve ölüm olayına abone ol
        bizController playerCtrl = FindFirstObjectByType<bizController>();
        if (playerCtrl != null)
        {
            activePlayerHealth = playerCtrl.GetComponent<CanSistemi>();
            if (activePlayerHealth != null)
            {
                activePlayerHealth.CaniAyarla(activePlayerHealth.maxCan);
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

        int totalStages = GetTotalStages(CurrentDifficulty);
        bool isFinalVictory = CurrentStage >= totalStages;

        if (activeInGameUI != null)
        {
            if (isFinalVictory)
            {
                activeInGameUI.ShowFinalVictory(CurrentDifficulty);
            }
            else
            {
                activeInGameUI.ShowStageCleared(CurrentDifficulty, CurrentStage, totalStages);
            }
        }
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

        if (activeInGameUI != null)
        {
            activeInGameUI.ShowDefeat(CurrentDifficulty, CurrentStage, GetTotalStages(CurrentDifficulty));
        }
    }
}
