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
    private bool showTelemetry = true;
    private float telemetryRefreshTimer;

    // Pause Menüsü
    private GameObject pauseOverlay;
    private bool isPaused;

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

        // ESC ile Pause Menüsü (Zafer/Yenilgi paneli açık değilken)
        if (!isResultShown && Input.GetKeyDown(KeyCode.Escape))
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

    public void TogglePause()
    {
        if (isResultShown) return;

        isPaused = !isPaused;
        Time.timeScale = isPaused ? 0f : 1f;
        if (pauseOverlay != null)
        {
            pauseOverlay.SetActive(isPaused);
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

        resultTitleText.text = $"BÖLÜM {stage} / {maxStages} TAMAMLANDI!";
        resultTitleText.color = new Color(0.55f, 0.95f, 0.65f, 1f);

        string aiNote = difficulty == GameSessionManager.GameDifficulty.EasyUntrained
            ? "\n(Eğitimsiz AI bu bölümde öğrendiklerini bir sonraki bölüme taşıyor!)"
            : "\n(Sonraki bölümde düşmanın canı ve hasarı biraz daha artacak.)";

        resultSubtitleText.text = $"{GameSessionManager.GetDifficultyTitle(difficulty)}{aiNote}";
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
        resultTitleText.text = isMaster ? "MASTER BÜYÜCÜ YENİLDİ!" : "TEBRİKLER, KAZANDIN!";
        resultTitleText.color = new Color(1f, 0.86f, 0.35f, 1f);
        resultSubtitleText.text = isMaster
            ? "En güçlü tam eğitimli yapay zekâ boss'unu alt ettin!"
            : $"{GameSessionManager.GetDifficultyTitle(difficulty)} modundaki tüm bölümleri tamamladın!";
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

        resultTitleText.text = "YENİLDİN!";
        resultTitleText.color = new Color(1f, 0.42f, 0.42f, 1f);

        string learningHint = difficulty == GameSessionManager.GameDifficulty.EasyUntrained
            ? "\n(Tekrar denerken düşman AI bu turda öğrendiği deneyimleri korur.)"
            : "";

        string stageLabel = maxStages > 1 ? $"Bölüm {stage} / {maxStages}" : "Final Boss";
        resultSubtitleText.text = $"{GameSessionManager.GetDifficultyTitle(difficulty)} — {stageLabel}{learningHint}";
        primaryActionLabel.text = "Tekrar Dene";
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
                GameSessionManager.RetryCurrentStage();
                break;
        }
    }

    private void UpdateStageHudText()
    {
        if (stageHudText == null) return;

        string stageText = totalStages > 1
            ? $"Bölüm {currentStage} / {totalStages}"
            : "Tek Bölüm — Final Boss";
        stageHudText.text = $"{GameSessionManager.GetDifficultyTitle(currentDifficulty)}  |  {stageText}";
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
        // Sol üst: Zorluk & Bölüm bandı
        GameObject hudBar = CreatePanel(parent, "StageHudBar", new Color(0.06f, 0.05f, 0.1f, 0.72f));
        RectTransform hudRt = hudBar.GetComponent<RectTransform>();
        hudRt.anchorMin = new Vector2(0.5f, 1f);
        hudRt.anchorMax = new Vector2(0.5f, 1f);
        hudRt.pivot = new Vector2(0.5f, 1f);
        hudRt.anchoredPosition = new Vector2(0f, -14f);
        hudRt.sizeDelta = new Vector2(660f, 44f);

        stageHudText = CreateText(hudBar.transform, "StageHudText", "", 22, TextAnchor.MiddleCenter, new Color(0.96f, 0.92f, 0.8f, 1f));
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

        // Sağ üst: Tıklanabilir Pause / ESC butonu
        Button pauseBtn = CreateButton(parent, "TopPauseButton", "||  ESC", new Color(0.16f, 0.14f, 0.24f, 0.85f), TogglePause, 19);
        RectTransform pbRt = pauseBtn.GetComponent<RectTransform>();
        pbRt.anchorMin = new Vector2(1f, 1f);
        pbRt.anchorMax = new Vector2(1f, 1f);
        pbRt.pivot = new Vector2(1f, 1f);
        pbRt.anchoredPosition = new Vector2(-18f, -14f);
        pbRt.sizeDelta = new Vector2(126f, 44f);
    }

    private void BuildPausePanel(Transform parent)
    {
        pauseOverlay = CreatePanel(parent, "PauseOverlay", new Color(0.02f, 0.02f, 0.05f, 0.78f));
        StretchRect(pauseOverlay.GetComponent<RectTransform>(), 0f, 0f);

        GameObject box = CreatePanel(pauseOverlay.transform, "PauseCard", new Color(0.11f, 0.09f, 0.17f, 0.96f));
        RectTransform boxRt = box.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.5f, 0.5f);
        boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(460f, 390f);

        Text title = CreateText(box.transform, "PauseTitle", "OYUN DURAKLATILDI", 34, TextAnchor.MiddleCenter, new Color(0.98f, 0.86f, 0.45f, 1f));
        RectTransform titleRt = title.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -26f);
        titleRt.sizeDelta = new Vector2(0f, 52f);

        CreateMenuButton(box.transform, "ResumeBtn", "Devam Et (ESC)", new Color(0.2f, 0.52f, 0.34f, 1f), new Vector2(0f, 34f), TogglePause);
        CreateMenuButton(box.transform, "RestartBtn", "Bölümü Yeniden Başlat", new Color(0.28f, 0.32f, 0.55f, 1f), new Vector2(0f, -44f), () => GameSessionManager.RetryCurrentStage());
        CreateMenuButton(box.transform, "MainMenuBtn", "Ana Menüye Dön", new Color(0.52f, 0.2f, 0.24f, 1f), new Vector2(0f, -122f), () => GameSessionManager.ReturnToMainMenu());

        pauseOverlay.SetActive(false);
    }

    private void BuildResultPanel(Transform parent)
    {
        resultOverlay = CreatePanel(parent, "ResultOverlay", new Color(0.02f, 0.02f, 0.05f, 0.82f));
        StretchRect(resultOverlay.GetComponent<RectTransform>(), 0f, 0f);

        GameObject box = CreatePanel(resultOverlay.transform, "ResultCard", new Color(0.11f, 0.09f, 0.17f, 0.97f));
        RectTransform boxRt = box.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.5f, 0.5f);
        boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(580f, 400f);

        resultTitleText = CreateText(box.transform, "ResultTitle", "SONUÇ", 36, TextAnchor.MiddleCenter, Color.white);
        RectTransform rtTitle = resultTitleText.rectTransform;
        rtTitle.anchorMin = new Vector2(0f, 1f);
        rtTitle.anchorMax = new Vector2(1f, 1f);
        rtTitle.pivot = new Vector2(0.5f, 1f);
        rtTitle.anchoredPosition = new Vector2(0f, -28f);
        rtTitle.sizeDelta = new Vector2(-32f, 56f);

        resultSubtitleText = CreateText(box.transform, "ResultSubtitle", "", 21, TextAnchor.MiddleCenter, new Color(0.86f, 0.86f, 0.92f, 1f));
        RectTransform rtSub = resultSubtitleText.rectTransform;
        rtSub.anchorMin = new Vector2(0f, 1f);
        rtSub.anchorMax = new Vector2(1f, 1f);
        rtSub.pivot = new Vector2(0.5f, 1f);
        rtSub.anchoredPosition = new Vector2(0f, -94f);
        rtSub.sizeDelta = new Vector2(-48f, 92f);

        primaryActionButton = CreateMenuButton(box.transform, "PrimaryActionBtn", "Devam", new Color(0.24f, 0.52f, 0.36f, 1f), new Vector2(0f, -44f), OnPrimaryResultActionClicked);
        primaryActionLabel = primaryActionButton.GetComponentInChildren<Text>();

        CreateMenuButton(box.transform, "ResultMainMenuBtn", "Ana Menüye Dön", new Color(0.45f, 0.22f, 0.28f, 1f), new Vector2(0f, -124f), () => GameSessionManager.ReturnToMainMenu());

        resultOverlay.SetActive(false);
    }

    private Button CreateMenuButton(Transform parent, string name, string label, Color color, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        Button btn = CreateButton(parent, name, label, color, onClick, 24);
        RectTransform rt = btn.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(360f, 60f);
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
        btn.onClick.AddListener(onClick);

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
