using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// AnaMenu sahnesindeki Kolay (Eğitimsiz), Zor (Ön Eğitimli) ve Master (Tam Eğitimli Boss)
/// butonlarını oyun sahnesine (bfbdtb) bağlayan köprü bileşeni.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [Header("Lobi Buton Referansları (İsteğe Bağlı — Boşsa İsimle Bulur)")]
    public Button easyModeButton;
    public Button hardModeButton;
    public Button masterModeButton;
    public Button quitButton;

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

        if (easyModeButton != null)
        {
            easyModeButton.onClick.RemoveListener(StartEasyMode);
            easyModeButton.onClick.AddListener(StartEasyMode);
        }

        if (hardModeButton != null)
        {
            hardModeButton.onClick.RemoveListener(StartHardMode);
            hardModeButton.onClick.AddListener(StartHardMode);
        }

        if (masterModeButton != null)
        {
            masterModeButton.onClick.RemoveListener(StartMasterMode);
            masterModeButton.onClick.AddListener(StartMasterMode);
        }

        if (quitButton != null)
        {
            quitButton.onClick.RemoveListener(QuitGame);
            quitButton.onClick.AddListener(QuitGame);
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
