using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// AnaMenu sahnesindeki Kolay (Eğitimsiz AI), Zor (Ön Eğitimli AI) ve Master (Tam Eğitimli Boss)
/// butonlarını oyun sahnesine (bfbdtb) bağlayan ve butonlara canlı hover/nefes animasyonu ekleyen kontrolcü.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [Header("Lobi Buton Referansları (İsteğe Bağlı — Boşsa İsimle Bulur)")]
    public Button easyModeButton;
    public Button hardModeButton;
    public Button masterModeButton;
    public Button quitButton;

    [Header("Buton Hover Efekti")]
    public bool enableButtonAnimations = true;
    public float hoverScale = 1.05f;
    public float pulseAmplitude = 0f;
    public float pulseSpeed = 0f;

    private void Start()
    {
        Time.timeScale = 1f;
        AutoBindButtons();
    }

    private void AutoBindButtons()
    {
        if (easyModeButton == null) easyModeButton = FindButtonByName("EasyModeButton");
        if (hardModeButton == null) hardModeButton = FindButtonByName("HardModeButton");
        if (masterModeButton == null) masterModeButton = FindButtonByName("MasterModeButton");
        if (quitButton == null) quitButton = FindButtonByName("QuitButton");

        BindButton(easyModeButton, StartEasyMode, 0f);
        BindButton(hardModeButton, StartHardMode, 1.1f);
        BindButton(masterModeButton, StartMasterMode, 2.2f);
        BindButton(quitButton, QuitGame, 3.0f);
    }

    private void BindButton(Button button, UnityEngine.Events.UnityAction action, float phaseOffset)
    {
        if (button == null) return;

        button.onClick.RemoveListener(action);
        button.onClick.AddListener(() =>
        {
            GameAudioManager.PlayUiClick();
            action();
        });

        if (enableButtonAnimations)
        {
            MenuButtonHoverEffect fx = button.GetComponent<MenuButtonHoverEffect>();
            if (fx == null) fx = button.gameObject.AddComponent<MenuButtonHoverEffect>();
            fx.hoverScale = hoverScale;
            fx.pulseAmplitude = pulseAmplitude;
            fx.pulseSpeed = pulseSpeed;
            fx.phaseOffset = phaseOffset;
        }
    }

    private static Button FindButtonByName(string objectName)
    {
        GameObject obj = GameObject.Find(objectName);
        return obj != null ? obj.GetComponent<Button>() : null;
    }

    /// <summary>
    /// Kolay Mod — Eğitimsiz AI (Oyun oynandıkça sıfırdan öğrenir, 10 Bölüm).
    /// </summary>
    public void StartEasyMode()
    {
        GameSessionManager.StartNewGame(GameSessionManager.GameDifficulty.EasyUntrained);
    }

    /// <summary>
    /// Zor Mod — Ön Eğitimli AI (10 Bölüm).
    /// </summary>
    public void StartHardMode()
    {
        GameSessionManager.StartNewGame(GameSessionManager.GameDifficulty.HardPretrained);
    }

    /// <summary>
    /// Master Mod — Tam Eğitimli En Güçlü Boss (Tek Bölüm).
    /// </summary>
    public void StartMasterMode()
    {
        GameSessionManager.StartNewGame(GameSessionManager.GameDifficulty.MasterBoss);
    }

    public void QuitGame()
    {
        Application.Quit();
    }
}

/// <summary>
/// Lobi butonlarına mouse üzerine gelindiğinde büyüme, tıklandığında basılma hissi
/// ve boşta hafif nefes alma animasyonu ekleyen yardımcı bileşen.
/// </summary>
public class MenuButtonHoverEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    public float hoverScale = 1.05f;
    public float pressScale = 0.96f;
    public float pulseAmplitude = 0f;
    public float pulseSpeed = 0f;
    public float phaseOffset = 0f;

    private Vector3 baseScale = Vector3.one;
    private bool isHovered;
    private bool isPressed;

    private void Awake()
    {
        baseScale = transform.localScale;
        if (baseScale == Vector3.zero) baseScale = Vector3.one;
    }

    private void Update()
    {
        float targetFactor = 1f;
        if (isPressed)
        {
            targetFactor = pressScale;
        }
        else if (isHovered)
        {
            targetFactor = hoverScale;
        }
        else if (pulseAmplitude > 0f)
        {
            targetFactor = 1f + Mathf.Sin(Time.unscaledTime * pulseSpeed + phaseOffset) * pulseAmplitude;
        }

        Vector3 target = baseScale * targetFactor;
        transform.localScale = Vector3.Lerp(transform.localScale, target, Mathf.Clamp01(Time.unscaledDeltaTime * 14f));
    }

    public void OnPointerEnter(PointerEventData eventData) => isHovered = true;
    public void OnPointerExit(PointerEventData eventData) { isHovered = false; isPressed = false; }
    public void OnPointerDown(PointerEventData eventData) => isPressed = true;
    public void OnPointerUp(PointerEventData eventData) => isPressed = false;
}
