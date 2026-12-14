using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class CanSistemi : MonoBehaviour
{
    public event Action<CanSistemi> OnDied;

    [Header("Can Ayarları")]
    public float maxCan = 100f;
    public float mevcutCan;

    [Header("UI Bağlantıları")]
    public Image canBariDolgu;       // Kırmızı veya mor dolgu Image'ı
    public TMP_Text canYazisiTMP;    // TextMeshPro kullandıysanız bunu bağlayın
    public Text canYazisiLegacy;     // Normal (Legacy) Text kullandıysanız bunu bağlayın

    private bool olduMu = false;

    public bool OlduMu => olduMu;

    void Start()
    {
        if (mevcutCan <= 0f || mevcutCan > maxCan)
        {
            mevcutCan = maxCan;
        }
        ArayuzuGuncelle();
    }

    /// <summary>
    /// Bölüm ve zorluk yöneticisinin düşman/oyuncu canını dinamik olarak ayarlamasını sağlar.
    /// </summary>
    public void CaniAyarla(float yeniMaxCan)
    {
        maxCan = Mathf.Max(1f, yeniMaxCan);
        mevcutCan = maxCan;
        olduMu = false;
        ArayuzuGuncelle();
    }

    // Düşman mermileri (enemyProjectile_sc) doğrudan "TakeDamage" adını aradığı için bunu ekledik
    public void TakeDamage(float miktar)
    {
        HasarAl(miktar);
    }

    public void HasarAl(float miktar)
    {
        if (olduMu) return;

        mevcutCan = Mathf.Clamp(mevcutCan - miktar, 0f, maxCan);
        ArayuzuGuncelle();

        if (mevcutCan <= 0f)
        {
            Ol();
        }
    }

    private void ArayuzuGuncelle()
    {
        if (canBariDolgu != null)
        {
            canBariDolgu.fillAmount = mevcutCan / maxCan;
        }

        string yazi = $"{Mathf.CeilToInt(mevcutCan)} / {Mathf.CeilToInt(maxCan)}";

        if (canYazisiTMP != null) canYazisiTMP.text = yazi;
        if (canYazisiLegacy != null) canYazisiLegacy.text = yazi;
    }

    private void Ol()
    {
        olduMu = true;
        Debug.Log(gameObject.name + " yenildi!");
        OnDied?.Invoke(this);
        gameObject.SetActive(false);
    }
}