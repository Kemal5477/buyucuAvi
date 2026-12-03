using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class YetenekYonetici : MonoBehaviour
{
    [System.Serializable]
    public class YetenekSlotu
    {
        public string ad;
        public KeyCode tus;
        public float cooldownSuresi;
        public Image cooldownOverlay;
        public TMP_Text cooldownText;

        [HideInInspector] public float kalanSure;
    }

    public bizController oyuncu; // Sahnedeki karakterinizi buraya sürükleyeceksiniz
    public YetenekSlotu[] slotlar = new YetenekSlotu[3];

    void Start()
    {
        foreach (var slot in slotlar)
        {
            slot.kalanSure = 0f;
            if (slot.cooldownOverlay != null) slot.cooldownOverlay.fillAmount = 0f;
            if (slot.cooldownText != null) slot.cooldownText.text = "";
        }
    }

    void Update()
    {
        for (int i = 0; i < slotlar.Length; i++)
        {
            YetenekSlotu slot = slotlar[i];

            if (slot.kalanSure > 0f)
            {
                slot.kalanSure -= Time.deltaTime;
                if (slot.kalanSure <= 0f)
                {
                    slot.kalanSure = 0f;
                    if (slot.cooldownOverlay != null) slot.cooldownOverlay.fillAmount = 0f;
                    if (slot.cooldownText != null) slot.cooldownText.text = "";
                }
                else
                {
                    if (slot.cooldownOverlay != null)
                        slot.cooldownOverlay.fillAmount = slot.kalanSure / slot.cooldownSuresi;

                    if (slot.cooldownText != null)
                        slot.cooldownText.text = Mathf.CeilToInt(slot.kalanSure).ToString();
                }
            }

            // 1-2-3 tuşları (Ayrıca 1. slot için sol tık da çalışsın isterseniz)
            bool tusBasildi = Input.GetKeyDown(slot.tus) || (i == 0 && Input.GetMouseButtonDown(0));
            if (tusBasildi && slot.kalanSure <= 0f)
            {
                YetenekKullan(i);
            }
        }
    }

    public void YetenekKullan(int index)
    {
        if (index < 0 || index >= slotlar.Length) return;
        if (slotlar[index].kalanSure > 0f) return;

        slotlar[index].kalanSure = slotlar[index].cooldownSuresi;

        if (oyuncu == null)
        {
            Debug.LogWarning("YetenekYonetici içinde Oyuncu (bizController) atanmamış!");
            return;
        }

        if (index == 0) oyuncu.AlevSaldirisi();
        else if (index == 1) oyuncu.BuzSaldirisi();
        else if (index == 2) oyuncu.UltiSaldirisi();
    }
}