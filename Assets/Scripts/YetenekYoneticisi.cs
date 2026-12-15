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

    [Header("Ulti Cooldown Kısaltma")]
    [Tooltip("Düşmana verilen hasar (Ulti hariç) başına Ulti bekleme süresinden düşülecek saniye oranı (0.05 = %5).")]
    public float ultiCooldownReductionPerDamage = 0.05f;

    void Start()
    {
        for (int i = 0; i < slotlar.Length; i++)
        {
            YetenekSlotu slot = slotlar[i];
            if (i == 0)
            {
                // 1. saldırı (Alev) hemen hazır başlar
                slot.kalanSure = 0f;
                if (slot.cooldownOverlay != null) slot.cooldownOverlay.fillAmount = 0f;
                if (slot.cooldownText != null) slot.cooldownText.text = "";
            }
            else
            {
                // 2. (Buz) ve 3. (Ulti) saldırılar tam cooldown süresiyle başlar
                slot.kalanSure = slot.cooldownSuresi;
                if (slot.cooldownOverlay != null) slot.cooldownOverlay.fillAmount = slot.cooldownSuresi > 0f ? 1f : 0f;
                if (slot.cooldownText != null) slot.cooldownText.text = slot.cooldownSuresi > 0f ? Mathf.CeilToInt(slot.kalanSure).ToString() : "";
            }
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

            // 1-2-3 tuşları + Fare: Sol Tık (Alev), Sağ Tık (Buz), Teker Tıklama (Ulti)
            bool tusBasildi = Input.GetKeyDown(slot.tus)
                || (i == 0 && Input.GetMouseButtonDown(0))
                || (i == 1 && Input.GetMouseButtonDown(1))
                || (i == 2 && Input.GetMouseButtonDown(2));
            if (tusBasildi && slot.kalanSure <= 0f)
            {
                YetenekKullan(i);
            }
        }
    }

    /// <summary>
    /// Ulti dışındaki saldırılar (Alev, Buz, Meteor) düşmana vurduğunda hasarın %5'i kadar saniye
    /// 3. slot (Ulti) bekleme süresini kısaltır.
    /// </summary>
    public void ReduceUltiCooldownFromDamage(float damage)
    {
        if (damage <= 0f || ultiCooldownReductionPerDamage <= 0f) return;
        if (slotlar == null || slotlar.Length < 3) return;

        YetenekSlotu ultiSlot = slotlar[2];
        if (ultiSlot == null || ultiSlot.kalanSure <= 0f) return;

        ultiSlot.kalanSure = GameBalanceRules.CalculateReducedCooldown(
            ultiSlot.kalanSure,
            damage,
            ultiCooldownReductionPerDamage);

        if (ultiSlot.kalanSure <= 0f)
        {
            if (ultiSlot.cooldownOverlay != null) ultiSlot.cooldownOverlay.fillAmount = 0f;
            if (ultiSlot.cooldownText != null) ultiSlot.cooldownText.text = "";
        }
        else
        {
            if (ultiSlot.cooldownOverlay != null && ultiSlot.cooldownSuresi > 0f)
                ultiSlot.cooldownOverlay.fillAmount = ultiSlot.kalanSure / ultiSlot.cooldownSuresi;
            if (ultiSlot.cooldownText != null)
                ultiSlot.cooldownText.text = Mathf.CeilToInt(ultiSlot.kalanSure).ToString();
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