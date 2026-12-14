using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;

public class CanSistemi : MonoBehaviour
{
    [Header("Can Ayarları")]
    public float maxCan = 100f;
    public float mevcutCan;

    [Header("UI Bağlantıları")]
    public Image canBariDolgu;
    public TMP_Text canYazisiTMP;
    public Text canYazisiLegacy;

    private bool olduMu = false;

    [SerializeField] bool shield = false;
    [SerializeField] int bonusDisableWaitTime = 5;
    [SerializeField] GameObject shieldEffect;
    Coroutine shieldCoroutine;

    void Start()
    {
        mevcutCan = maxCan;
        ArayuzuGuncelle();
    }

    public void TakeDamage(float miktar)
    {
        HasarAl(miktar);
    }

    public void HasarAl(float miktar)
    {
        if (olduMu || shield) return;

        mevcutCan = Mathf.Clamp(mevcutCan - miktar, 0f, maxCan);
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
        gameObject.SetActive(false);
    }

    public void canEkle(float miktar)
    {
        if (olduMu) return;

        mevcutCan = Mathf.Clamp(mevcutCan + miktar, 0f, maxCan);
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