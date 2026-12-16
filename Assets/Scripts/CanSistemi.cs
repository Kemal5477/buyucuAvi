using System;
using System.Collections;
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
    public Image canBariDolgu;
    public TMP_Text canYazisiTMP;
    public Text canYazisiLegacy;

    private bool olduMu = false;

    public bool OlduMu => olduMu;

    [SerializeField] bool shield = false;
    [SerializeField] int bonusDisableWaitTime = 5;
    [SerializeField] GameObject shieldEffect;
    Coroutine shieldCoroutine;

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

    public void TakeDamage(float miktar)
    {
        HasarAl(miktar);
    }

    public void HasarAl(float miktar)
    {
        if (olduMu || shield) return;

        mevcutCan = GameBalanceRules.CalculateDamagedHp(mevcutCan, maxCan, miktar, olduMu, shield);
        ArayuzuGuncelle();

        if (mevcutCan <= 0f)
        {
            GameObject smObj = GameObject.Find("SpawnManager");
            if (smObj != null && smObj.TryGetComponent<SpawnManager_sc>(out SpawnManager_sc sm))
            {
                sm.OnPlayerDeath();
            }
            Ol();
        }
        else
        {
            if (CompareTag("Player")) GameAudioManager.PlayHitPlayer();
            else GameAudioManager.PlayHitEnemy();
        }
    }

    void ArayuzuGuncelle()
    {
        if (canBariDolgu != null)
        {
            canBariDolgu.fillAmount = mevcutCan / maxCan;
        }

        string yazi = Mathf.CeilToInt(mevcutCan) + " / " + Mathf.CeilToInt(maxCan);

        if (canYazisiTMP != null)
        {
            canYazisiTMP.textWrappingMode = TextWrappingModes.NoWrap;
            canYazisiTMP.alignment = TextAlignmentOptions.Center;
            canYazisiTMP.text = yazi;
        }
        if (canYazisiLegacy != null) canYazisiLegacy.text = yazi;
    }

    void Ol()
    {
        olduMu = true;
        Debug.Log(gameObject.name + " yenildi!");

        if (TryGetComponent<Collider2D>(out Collider2D col)) col.enabled = false;
        if (TryGetComponent<Rigidbody2D>(out Rigidbody2D rb)) rb.linearVelocity = Vector2.zero;

        if (OnDied != null)
        {
            // Ölüm animasyonu oynatılacağı için objeyi gizleme; akışı GameSessionManager yönetir
            OnDied.Invoke(this);
        }
        else
        {
            gameObject.SetActive(false);
        }
    }

    public void canEkle(float miktar)
    {
        if (olduMu) return;

        mevcutCan = GameBalanceRules.CalculateHealedHp(mevcutCan, maxCan, miktar, olduMu);
        ArayuzuGuncelle();
    }

    public void EnableShield()
    {
        shield = true;
        if (shieldEffect != null) shieldEffect.SetActive(true);

        if (shieldCoroutine != null)
        {
            StopCoroutine(shieldCoroutine);
        }
        shieldCoroutine = StartCoroutine(DisableShieldRoutine());
    }

    IEnumerator DisableShieldRoutine()
    {
        yield return new WaitForSeconds(bonusDisableWaitTime);
        shield = false;
        if (shieldEffect != null) shieldEffect.SetActive(false);
        shieldCoroutine = null;
    }
}
