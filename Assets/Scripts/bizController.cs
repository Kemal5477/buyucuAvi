using UnityEngine;

public class bizController : MonoBehaviour
{
    public float speed = 5f;

    private Rigidbody2D rb;
    private Vector2 movement;

    [SerializeField] Vector2 sinirX = new Vector2(-7.1f, 7.4f);
    [SerializeField] Vector2 sinirY = new Vector2(-3.3f, -1.0f);

    [SerializeField] Transform firePoint;
    [SerializeField] float fireRate = 1.0f;
    float nextFireTime = 0f;

    [Header("Alev Hareket Ayarı")]
    [SerializeField] float alevHizi = 12f;

    [Header("Animasyon Ayarı")]
    [SerializeField] private float attackDuration = 0.35f; // Ateş animasyonunun Idle'a dönme süresi
    private float attackEndTime = 0f;
    private bool isAttacking = false;

    private Animator animator;

    // prefabs
    [SerializeField] GameObject alevPrefab;

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        animator = GetComponent<Animator>();
    }

    void Update()
    {
        movement.x = Input.GetAxisRaw("Horizontal");
        movement.y = Input.GetAxisRaw("Vertical");

        movement = movement.normalized;

        if (Input.GetMouseButtonDown(0))
        {
            OnFire();
        }

        // Ateş animasyonu süresi dolduysa isFire'ı kapatıp Idle'a döndür
        if (isAttacking && Time.time >= attackEndTime)
        {
            isAttacking = false;
            if (animator != null)
            {
                animator.SetBool("isFire", false);
            }
        }

        ClampPosition();
    }

    public void OnFire()
    {
        if (Time.time >= nextFireTime)
        {
            if (alevPrefab == null || firePoint == null || Camera.main == null)
                return;

            // Mouse ekran konumunu al
            Vector3 imlecKonumu = Input.mousePosition;

            // Kameranın Z uzaklığını hesaba kat
            imlecKonumu.z = Mathf.Abs(Camera.main.transform.position.z);

            // Ekran koordinatını dünya koordinatına çevir
            imlecKonumu = Camera.main.ScreenToWorldPoint(imlecKonumu);

            // FirePoint ile mouse arasındaki yönü hesapla
            Vector2 yon = ((Vector2)imlecKonumu - (Vector2)firePoint.position).normalized;

            if (yon.sqrMagnitude < 0.0001f)
                return;

            // Merminin bakacağı açıyı hesapla
            float aci = Mathf.Atan2(yon.y, yon.x) * Mathf.Rad2Deg - 90f;

            Quaternion donus = Quaternion.Euler(0f, 0f, aci);

            // Mermiyi oluştur
            GameObject alev = Instantiate(alevPrefab, firePoint.position, donus);

            // Mermiyi mouse yönünde hareket ettir
            if (alev.TryGetComponent<Rigidbody2D>(out Rigidbody2D alevRb))
            {
                alevRb.linearVelocity = yon * alevHizi;
            }

            if (animator != null)
            {
                animator.SetBool("isFire", true);
            }

            isAttacking = true;
            attackEndTime = Time.time + attackDuration;
            nextFireTime = Time.time + fireRate;
        }
    }

    void FixedUpdate()
    {
        rb.linearVelocity = movement * speed;
    }

    void ClampPosition()
    {
        Vector3 p = this.transform.position;
        p.x = Mathf.Clamp(p.x, sinirX.x, sinirX.y);
        p.y = Mathf.Clamp(p.y, sinirY.x, sinirY.y);
        this.transform.position = p;
    }
}