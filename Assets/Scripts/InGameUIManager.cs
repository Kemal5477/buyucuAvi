using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Oyun içi tüm ara menüleri (ESC Pause Menüsü, Bölüm Geçişi, Zafer/Yenilgi ekranları ve
/// canlı AI Öğrenme Göstergesi) sahne dosyasına dokunmadan çalışma anında temizce oluşturur.
/// </summary>
public class InGameUIManager : MonoBehaviour
{
    private enemyAI_sc boundEnemyAI;
    private GameSessionManager.GameDifficulty currentDifficulty;
    private int currentStage;
    private int totalStages;

    private Canvas rootCanvas;
    private Font uiFont;

    // HUD öğeleri
    private Text stageHudText;
    private Text aiTelemetryText;
    private GameObject aiTelemetryPanel;
    private bool showTelemetry = false;
    private float telemetryRefreshTimer;

    // Pause Menüsü
    private GameObject pauseOverlay;
    private bool isPaused;
    private bool pauseLocked;
    private Button musicToggleButton;
    private Text musicToggleLabel;
    private Button sfxToggleButton;
    private Text sfxToggleLabel;

    // Sonuç / Bölüm Geçiş Paneli
    private GameObject resultOverlay;
    private Text resultTitleText;
    private Text resultSubtitleText;
    private Button primaryActionButton;
    private Text primaryActionLabel;
    private bool isResultShown;

    private enum ResultKind
    {
        None,
        StageCleared,
        FinalVictory,
        Defeat
    }

    private ResultKind activeResultKind = ResultKind.None;

    private void Awake()
    {
        EnsureEventSystem();
        uiFont = LoadBuiltinFont();
        BuildCanvasAndPanels();
    }

    public void BindBattle(
        enemyAI_sc enemyAI,
        GameSessionManager.GameDifficulty difficulty,
        int stage,
        int maxStages)
    {
        boundEnemyAI = enemyAI;
        currentDifficulty = difficulty;
        currentStage = stage;
        totalStages = maxStages;

        isPaused = false;
        pauseLocked = false;
        isResultShown = false;
        activeResultKind = ResultKind.None;

        if (pauseOverlay != null) pauseOverlay.SetActive(false);
        if (resultOverlay != null) resultOverlay.SetActive(false);

        UpdateStageHudText();
        RefreshAiTelemetryText();
    }

    private void Update()
    {
        if (boundEnemyAI != null && boundEnemyAI.IsTrainingSimulationActive)
        {
            return;
        }

        // F1 ile canlı AI öğrenme göstergesini aç/kapa
        if (Input.GetKeyDown(KeyCode.F1) && aiTelemetryPanel != null)
        {
            showTelemetry = !showTelemetry;
            aiTelemetryPanel.SetActive(showTelemetry);
        }

        // ESC ile Pause Menüsü (Zafer/Yenilgi paneli veya ölüm sekansı aktif değilken)
        if (!isResultShown && !pauseLocked && Input.GetKeyDown(KeyCode.Escape))
        {
            TogglePause();
        }

        // Canlı AI telemetrisini saniyede 4 kez güncelle
        telemetryRefreshTimer += Time.unscaledDeltaTime;
        if (telemetryRefreshTimer >= 0.25f)
        {
            telemetryRefreshTimer = 0f;
            RefreshAiTelemetryText();
        }
    }

    public void LockPauseMenu(bool locked)
    {
        pauseLocked = locked;
        if (locked && isPaused)
        {
            isPaused = false;
            if (pauseOverlay != null) pauseOverlay.SetActive(false);
        }
    }

    public void TogglePause()
    {
        if (isResultShown || pauseLocked) return;

        isPaused = !isPaused;
        Time.timeScale = isPaused ? 0f : 1f;
        if (pauseOverlay != null)
        {
            pauseOverlay.SetActive(isPaused);
            if (isPaused) RefreshAudioToggleButtons();
        }
    }

    public void ShowStageCleared(GameSessionManager.GameDifficulty difficulty, int stage, int maxStages)
    {
        isResultShown = true;
        isPaused = false;
        activeResultKind = ResultKind.StageCleared;
        Time.timeScale = 0f;

        if (pauseOverlay != null) pauseOverlay.SetActive(false);
        if (resultOverlay != null) resultOverlay.SetActive(true);

        resultTitleText.text = $"BÖLÜM {stage} / {maxStages} TAMAMLANDI";
        resultTitleText.color = new Color(0.55f, 0.95f, 0.65f, 1f);
        resultSubtitleText.text = "";
        resultSubtitleText.gameObject.SetActive(false);
        primaryActionLabel.text = $"Bölüm {stage + 1}'e Geç";
    }

    public void ShowFinalVictory(GameSessionManager.GameDifficulty difficulty)
    {
        isResultShown = true;
        isPaused = false;
        activeResultKind = ResultKind.FinalVictory;
        Time.timeScale = 0f;

        if (pauseOverlay != null) pauseOverlay.SetActive(false);
        if (resultOverlay != null) resultOverlay.SetActive(true);

        bool isMaster = difficulty == GameSessionManager.GameDifficulty.MasterBoss;
        resultTitleText.text = isMaster ? "MASTER BÜYÜCÜ YENİLDİ" : "KAZANDIN!";
        resultTitleText.color = new Color(1f, 0.86f, 0.35f, 1f);
        resultSubtitleText.text = "";
        resultSubtitleText.gameObject.SetActive(false);
        primaryActionLabel.text = "Baştan Oyna";
    }

    public void ShowDefeat(GameSessionManager.GameDifficulty difficulty, int stage, int maxStages)
    {
        isResultShown = true;
        isPaused = false;
        activeResultKind = ResultKind.Defeat;
        Time.timeScale = 0f;

        if (pauseOverlay != null) pauseOverlay.SetActive(false);
        if (resultOverlay != null) resultOverlay.SetActive(true);

        resultTitleText.text = "YENİLDİN";
        resultTitleText.color = new Color(1f, 0.42f, 0.42f, 1f);
        resultSubtitleText.text = "";
        resultSubtitleText.gameObject.SetActive(false);
        primaryActionLabel.text = maxStages > 1 ? "Baştan Başla" : "Tekrar Dene";
    }

    private void OnPrimaryResultActionClicked()
    {
        switch (activeResultKind)
        {
            case ResultKind.StageCleared:
                GameSessionManager.AdvanceToNextStage();
                break;
            case ResultKind.FinalVictory:
                GameSessionManager.StartNewGame(currentDifficulty);
                break;
            case ResultKind.Defeat:
                GameSessionManager.RestartFromStageOneKeepLearning();
                break;
        }
    }

    private void UpdateStageHudText()
    {
        if (stageHudText == null) return;

        string shortMode;
        switch (currentDifficulty)
        {
            case GameSessionManager.GameDifficulty.EasyUntrained:
                shortMode = "KOLAY";
                break;
            case GameSessionManager.GameDifficulty.HardPretrained:
                shortMode = "ZOR";
                break;
            default:
                shortMode = "MASTER";
                break;
        }

        stageHudText.text = totalStages > 1
            ? $"{shortMode}  •  Bölüm {currentStage} / {totalStages}"
            : $"{shortMode}  •  Final";
    }

    private void RefreshAiTelemetryText()
    {
        if (aiTelemetryText == null || boundEnemyAI == null) return;

        string modeLabel;
        switch (boundEnemyAI.brainMode)
        {
            case enemyAI_sc.AIBrainMode.UntrainedOnlineLearning:
                modeLabel = "Aktif Online Öğrenme";
                break;
            case enemyAI_sc.AIBrainMode.PretrainedHard:
                modeLabel = "Ön Eğitimli + Canlı Adaptasyon";
                break;
            default:
                modeLabel = "Tam Ön Eğitimli (Sabit)";
                break;
        }

        aiTelemetryText.text =
            $"AI: {modeLabel}  |  Karar: {boundEnemyAI.TotalBrainSteps}  |  Güncelleme: {boundEnemyAI.TotalBrainUpdates}  |  Ödül: {boundEnemyAI.RecentBrainReward:+0.00;-0.00;0.00}  [F1]";
    }

    // ---------------- ÇALIŞMA ANI UI İNŞASI (SAHNE ÇAKIŞMASIZ) ----------------

    private void BuildCanvasAndPanels()
    {
        GameObject canvasObj = new GameObject("InGameRuntimeCanvas");
        canvasObj.transform.SetParent(transform, false);

        rootCanvas = canvasObj.AddComponent<Canvas>();
        rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        rootCanvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasObj.AddComponent<GraphicRaycaster>();

        BuildTopHud(canvasObj.transform);
        BuildPausePanel(canvasObj.transform);
        BuildResultPanel(canvasObj.transform);
    }

    private void BuildTopHud(Transform parent)
    {
        // Üst orta: Sade Zorluk & Bölüm bandı
        GameObject hudBar = CreatePanel(parent, "StageHudBar", new Color(0.06f, 0.05f, 0.1f, 0.65f));
        RectTransform hudRt = hudBar.GetComponent<RectTransform>();
        hudRt.anchorMin = new Vector2(0.5f, 1f);
        hudRt.anchorMax = new Vector2(0.5f, 1f);
        hudRt.pivot = new Vector2(0.5f, 1f);
        hudRt.anchoredPosition = new Vector2(0f, -14f);
        hudRt.sizeDelta = new Vector2(360f, 38f);

        stageHudText = CreateText(hudBar.transform, "StageHudText", "", 20, TextAnchor.MiddleCenter, new Color(0.96f, 0.92f, 0.8f, 1f));
        StretchRect(stageHudText.rectTransform, 10f, 4f);

        // Sol alt / üst alt satır: Canlı AI Öğrenme Göstergesi (Jüri ve oynanış videosu için)
        aiTelemetryPanel = CreatePanel(parent, "AITelemetryBar", new Color(0.05f, 0.06f, 0.12f, 0.68f));
        RectTransform telRt = aiTelemetryPanel.GetComponent<RectTransform>();
        telRt.anchorMin = new Vector2(0f, 0f);
        telRt.anchorMax = new Vector2(0f, 0f);
        telRt.pivot = new Vector2(0f, 0f);
        telRt.anchoredPosition = new Vector2(18f, 16f);
        telRt.sizeDelta = new Vector2(820f, 34f);

        aiTelemetryText = CreateText(aiTelemetryPanel.transform, "AITelemetryText", "", 17, TextAnchor.MiddleLeft, new Color(0.75f, 0.9f, 1f, 0.95f));
        StretchRect(aiTelemetryText.rectTransform, 12f, 4f);
        aiTelemetryPanel.SetActive(showTelemetry);

        // Sağ üst: Tıklanabilir Pause butonu
        Button pauseBtn = CreateButton(parent, "TopPauseButton", "||", new Color(0.16f, 0.14f, 0.24f, 0.8f), TogglePause, 20);
        RectTransform pbRt = pauseBtn.GetComponent<RectTransform>();
        pbRt.anchorMin = new Vector2(1f, 1f);
        pbRt.anchorMax = new Vector2(1f, 1f);
        pbRt.pivot = new Vector2(1f, 1f);
        pbRt.anchoredPosition = new Vector2(-16f, -14f);
        pbRt.sizeDelta = new Vector2(54f, 38f);
    }

    private void BuildPausePanel(Transform parent)
    {
        pauseOverlay = CreatePanel(parent, "PauseOverlay", new Color(0.02f, 0.02f, 0.05f, 0.78f));
        StretchRect(pauseOverlay.GetComponent<RectTransform>(), 0f, 0f);

        GameObject box = CreatePanel(pauseOverlay.transform, "PauseCard", new Color(0.11f, 0.09f, 0.17f, 0.96f));
        RectTransform boxRt = box.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.5f, 0.5f);
        boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(420f, 476f);

        Text title = CreateText(box.transform, "PauseTitle", "DURAKLATILDI", 30, TextAnchor.MiddleCenter, new Color(0.98f, 0.86f, 0.45f, 1f));
        RectTransform titleRt = title.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -22f);
        titleRt.sizeDelta = new Vector2(0f, 48f);

        CreateMenuButton(box.transform, "ResumeBtn", "Devam Et", new Color(0.2f, 0.52f, 0.34f, 1f), new Vector2(0f, 108f), TogglePause);
        CreateMenuButton(box.transform, "RestartStageBtn", "Bölümü Yeniden Başlat", new Color(0.26f, 0.36f, 0.58f, 1f), new Vector2(0f, 40f), () => GameSessionManager.RetryCurrentStage());
        CreateMenuButton(box.transform, "RestartAllBtn", "Baştan Başlat", new Color(0.42f, 0.28f, 0.52f, 1f), new Vector2(0f, -28f), () => GameSessionManager.RestartFromStageOneKeepLearning());
        CreateMenuButton(box.transform, "MainMenuBtn", "Ana Menü", new Color(0.52f, 0.2f, 0.24f, 1f), new Vector2(0f, -96f), () => GameSessionManager.ReturnToMainMenu());

        // Alt satır: Müzik ve Ses Efektleri ayrı aç/kapa butonları
        musicToggleButton = CreateButton(box.transform, "MusicToggleBtn", "Müzik: Açık", new Color(0.22f, 0.40f, 0.36f, 1f), OnMusicToggleClicked, 19);
        RectTransform mRt = musicToggleButton.GetComponent<RectTransform>();
        mRt.anchorMin = new Vector2(0.5f, 0.5f);
        mRt.anchorMax = new Vector2(0.5f, 0.5f);
        mRt.anchoredPosition = new Vector2(-80f, -168f);
        mRt.sizeDelta = new Vector2(148f, 46f);
        musicToggleLabel = musicToggleButton.GetComponentInChildren<Text>();

        sfxToggleButton = CreateButton(box.transform, "SfxToggleBtn", "Efekt: Açık", new Color(0.22f, 0.40f, 0.36f, 1f), OnSfxToggleClicked, 19);
        RectTransform sRt = sfxToggleButton.GetComponent<RectTransform>();
        sRt.anchorMin = new Vector2(0.5f, 0.5f);
        sRt.anchorMax = new Vector2(0.5f, 0.5f);
        sRt.anchoredPosition = new Vector2(80f, -168f);
        sRt.sizeDelta = new Vector2(148f, 46f);
        sfxToggleLabel = sfxToggleButton.GetComponentInChildren<Text>();

        RefreshAudioToggleButtons();
        pauseOverlay.SetActive(false);
    }

    private void OnMusicToggleClicked()
    {
        GameAudioManager.ToggleMusicMute();
        RefreshAudioToggleButtons();
    }

    private void OnSfxToggleClicked()
    {
        GameAudioManager.ToggleSfxMute();
        RefreshAudioToggleButtons();
    }

    private void RefreshAudioToggleButtons()
    {
        Color activeColor = new Color(0.20f, 0.44f, 0.36f, 1f);
        Color mutedColor = new Color(0.32f, 0.22f, 0.26f, 1f);

        if (musicToggleButton != null && musicToggleLabel != null)
        {
            bool muted = GameAudioManager.IsMusicMuted;
            musicToggleLabel.text = muted ? "Müzik: Kapalı" : "Müzik: Açık";
            if (musicToggleButton.TryGetComponent<Image>(out Image img)) img.color = muted ? mutedColor : activeColor;
        }

        if (sfxToggleButton != null && sfxToggleLabel != null)
        {
            bool muted = GameAudioManager.IsSfxMuted;
            sfxToggleLabel.text = muted ? "Efekt: Kapalı" : "Efekt: Açık";
            if (sfxToggleButton.TryGetComponent<Image>(out Image img)) img.color = muted ? mutedColor : activeColor;
        }
    }

    private void BuildResultPanel(Transform parent)
    {
        resultOverlay = CreatePanel(parent, "ResultOverlay", new Color(0.02f, 0.02f, 0.05f, 0.82f));
        StretchRect(resultOverlay.GetComponent<RectTransform>(), 0f, 0f);

        GameObject box = CreatePanel(resultOverlay.transform, "ResultCard", new Color(0.11f, 0.09f, 0.17f, 0.97f));
        RectTransform boxRt = box.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.5f, 0.5f);
        boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(460f, 290f);

        resultTitleText = CreateText(box.transform, "ResultTitle", "SONUÇ", 32, TextAnchor.MiddleCenter, Color.white);
        RectTransform rtTitle = resultTitleText.rectTransform;
        rtTitle.anchorMin = new Vector2(0f, 1f);
        rtTitle.anchorMax = new Vector2(1f, 1f);
        rtTitle.pivot = new Vector2(0.5f, 1f);
        rtTitle.anchoredPosition = new Vector2(0f, -28f);
        rtTitle.sizeDelta = new Vector2(-32f, 52f);

        resultSubtitleText = CreateText(box.transform, "ResultSubtitle", "", 18, TextAnchor.MiddleCenter, new Color(0.86f, 0.86f, 0.92f, 1f));
        RectTransform rtSub = resultSubtitleText.rectTransform;
        rtSub.anchorMin = new Vector2(0f, 1f);
        rtSub.anchorMax = new Vector2(1f, 1f);
        rtSub.pivot = new Vector2(0.5f, 1f);
        rtSub.anchoredPosition = new Vector2(0f, -84f);
        rtSub.sizeDelta = new Vector2(-40f, 40f);
        resultSubtitleText.gameObject.SetActive(false);

        primaryActionButton = CreateMenuButton(box.transform, "PrimaryActionBtn", "Devam", new Color(0.24f, 0.52f, 0.36f, 1f), new Vector2(0f, -12f), OnPrimaryResultActionClicked);
        primaryActionLabel = primaryActionButton.GetComponentInChildren<Text>();

        CreateMenuButton(box.transform, "ResultMainMenuBtn", "Ana Menü", new Color(0.45f, 0.22f, 0.28f, 1f), new Vector2(0f, -88f), () => GameSessionManager.ReturnToMainMenu());

        resultOverlay.SetActive(false);
    }

    private Button CreateMenuButton(Transform parent, string name, string label, Color color, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        Button btn = CreateButton(parent, name, label, color, onClick, 24);
        RectTransform rt = btn.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(310f, 54f);
        return btn;
    }

    private GameObject CreatePanel(Transform parent, string name, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.transform.SetParent(parent, false);
        Image img = obj.GetComponent<Image>();
        img.color = color;
        return obj;
    }

    private Text CreateText(Transform parent, string name, string content, int fontSize, TextAnchor alignment, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        obj.transform.SetParent(parent, false);
        Text txt = obj.GetComponent<Text>();
        txt.font = uiFont;
        txt.text = content;
        txt.fontSize = fontSize;
        txt.alignment = alignment;
        txt.color = color;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        return txt;
    }

    private Button CreateButton(Transform parent, string name, string label, Color bgColor, UnityEngine.Events.UnityAction onClick, int fontSize)
    {
        GameObject obj = CreatePanel(parent, name, bgColor);
        Button btn = obj.AddComponent<Button>();

        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(() =>
        {
            GameAudioManager.PlayUiClick();
            onClick?.Invoke();
        });

        Text txt = CreateText(obj.transform, "Label", label, fontSize, TextAnchor.MiddleCenter, Color.white);
        StretchRect(txt.rectTransform, 8f, 4f);
        return btn;
    }

    private static void StretchRect(RectTransform rt, float padX, float padY)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(padX, padY);
        rt.offsetMax = new Vector2(-padX, -padY);
    }

    private static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;

        GameObject es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        es.AddComponent<StandaloneInputModule>();
    }

    private static Font LoadBuiltinFont()
    {
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return f;
    }
}
