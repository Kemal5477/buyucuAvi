using UnityEngine;

public class MeteorMermi : MonoBehaviour
{
    public float hiz = 10f;
    public float hasar = 29f;

    private Transform hedef;

    void Start()
    {
        // Sahnedeki düşmanı "Enemy" tag'i ile bulur
        GameObject dusman = GameObject.FindGameObjectWithTag("Enemy");
        if (dusman != null)
        {
            hedef = dusman.transform;
        }

        // Düşmana değmese bile 5 saniye sonra kendini siler
        Destroy(gameObject, 5f);
    }

    void Update()
    {
        if (hedef == null) return;

        // Düşmana doğru düz şekilde ilerler
        transform.position = Vector2.MoveTowards(transform.position, hedef.position, hiz * Time.deltaTime);
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Enemy"))
        {
            CanSistemi dusmanCani = other.GetComponent<CanSistemi>();
            if (dusmanCani != null)
            {
                dusmanCani.TakeDamage(hasar);
            }
            Destroy(gameObject); // Çarpınca meteoru yok et
        }
    }
}