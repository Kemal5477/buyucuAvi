using UnityEngine;

public class bonusController : MonoBehaviour
{
    public GameObject meteorPrefab; // Unity'den meteor prefab'ını buraya sürükleyin
    [SerializeField]  float yasamSuresi = 4f;

    void Start()
    {
        Destroy(gameObject, yasamSuresi); // 1 saniye içinde alınmazsa kendini yok eder
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            CanSistemi cs = other.transform.GetComponent<CanSistemi>();

            if (this.CompareTag("can"))
            {
                if (cs != null)
                {
                    cs.canEkle(GameBalanceRules.HealOrbAmount);
                    GameAudioManager.PlayPickupHeal(isEnemy: false);
                }
            }
            else if (this.CompareTag("meteor"))
            {
                if (meteorPrefab != null)
                {
                    // Bonusun tam bulunduğu konumda (transform.position) meteoru oluşturur
                    Instantiate(meteorPrefab, transform.position, Quaternion.identity);
                    GameAudioManager.PlayPickupMeteor();
                }
            }
            else if (this.CompareTag("kalkan"))
            {
                if (cs != null)
                {
                    cs.EnableShield();
                    GameAudioManager.PlayPickupShield();
                }
            }

            Destroy(gameObject); // Bonusu aldıktan sonra sahneden siler
        }
    }
}