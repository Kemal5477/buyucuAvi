using UnityEngine;

public class bizController : MonoBehaviour
{
    public float speed = 5f;

    private Rigidbody2D rb;
    private Vector2 movement;

    [SerializeField] Vector2 sinirX = new Vector2(-7.0f, 7.0f);
    [SerializeField] Vector2 sinirY = new Vector2(-3.5f, -1.0f);

    [SerializeField] Transform firePoint;

    [Header("Mermi Hız Ayarları")]
    [SerializeField] float alevHizi = 12f;
    [SerializeField] float buzHizi = 10f;

    [Header("Animasyon Ayarı")]
    [SerializeField] private float attackDuration = 0.35f;
    private float attackEndTime = 0f;
    private bool isAttacking = false;
    private bool isWalking=false;

    private Animator animator;
    private SpriteRenderer spriteRenderer;

    // Kar Fırtınası yavaşlatma durumu (alan içindeyken yenilenir, çıkınca 1 sn daha sürer)
    private float activeSlowRatio = 0f;
    private float slowRemainingTimer = 0f;

    [Header("Prefabs")]
    [SerializeField] GameObject alevPrefab;
    [SerializeField] GameObject buzPrefab;
    [SerializeField] GameObject karaDelikPrefab;

    [Header("Ulti Ayarı")]
    [SerializeField] Transform dusmanHedef; // Sahnede düşman objesini buraya sürükleyin
    [SerializeField] float karaDelikSuresi = 3f;
    [SerializeField] float karaDelikHasari = 45f; // Saniye başına hasar (3 sn x 45 = 135)

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        animator = GetComponent<Animator>();
        spriteRenderer = GetComponent<SpriteRenderer>();
    }

    void Update()
    {
        movement.x = Input.GetAxisRaw("Horizontal");
        movement.y = Input.GetAxisRaw("Vertical");
        movement = movement.normalized;
        isWalkingf();


        if (isAttacking && Time.time >= attackEndTime)
        {
            isAttacking = false;
            if (animator != null)
            {
                animator.SetBool("isFire", false);
            }
        }

        if (slowRemainingTimer > 0f)
        {
            slowRemainingTimer -= Time.deltaTime;
            if (slowRemainingTimer <= 0f)
            {
                slowRemainingTimer = 0f;
                activeSlowRatio = 0f;
                if (spriteRenderer != null) spriteRenderer.color = Color.white;
            }
        }

        ClampPosition();
    }

    /// <summary>
    /// Kar Fırtınası gibi alan etkilerinin oyuncuyu yavaşlatması için çağrılır.
    /// Alan içindeyken her adımda tazelenir; alandan çıkıldığı andan itibaren lingerSeconds (1 sn) sonra biter.
    /// </summary>
    public void ApplyMovementSlow(float slowRatio, float lingerSeconds)
    {
        activeSlowRatio = Mathf.Clamp(slowRatio, 0f, 0.85f);
        slowRemainingTimer = Mathf.Max(slowRemainingTimer, lingerSeconds);
        if (spriteRenderer != null && activeSlowRatio > 0f)
        {
            spriteRenderer.color = new Color(0.72f, 0.92f, 1f, 1f);
        }
    }

    // 1. Slot: Alev Saldırısı
    public void AlevSaldirisi()
    {
        MermiAtesle(alevPrefab, alevHizi);
        GameAudioManager.PlayPlayerFire();
    }

    // 2. Slot: Buz Saldırısı
    public void BuzSaldirisi()
    {
        MermiAtesle(buzPrefab, buzHizi);
        GameAudioManager.PlayPlayerIce();
    }

    // 3. Slot: Kara Delik Ulti (Düşman neredeyse tam üstünde açılır)
    public void UltiSaldirisi()
    {
        if (karaDelikPrefab == null)
        {
            Debug.LogWarning("karaDelikPrefab Inspector'da atanmamış!");
            return;
        }

        Vector3 hedefKonum;

      if (dusmanHedef != null)
{
    hedefKonum = dusmanHedef.position;

    if (dusmanHedef.TryGetComponent<enemyAI_sc>(out enemyAI_sc dusmanAI))
    {
        dusmanAI.ApplyBlackHoleStun(karaDelikSuresi, karaDelikHasari);
    }
}
        else
        {
            // Düşman atanmadıysa farenin olduğu yerde açılır
            hedefKonum = Input.mousePosition;
            hedefKonum.z = Mathf.Abs(Camera.main.transform.position.z);
            hedefKonum = Camera.main.ScreenToWorldPoint(hedefKonum);
            hedefKonum.z = 0f;
        }

        GameObject karaDelik = Instantiate(karaDelikPrefab, hedefKonum, Quaternion.identity);
        Destroy(karaDelik, karaDelikSuresi);
        SaldiriAnimasyonuBaslat();
        GameAudioManager.PlayPlayerUlti();
    }

    private void MermiAtesle(GameObject prefab, float hiz)
    {
        if (prefab == null || firePoint == null || Camera.main == null)
            return;

        Vector3 imlecKonumu = Input.mousePosition;
        imlecKonumu.z = Mathf.Abs(Camera.main.transform.position.z);
        imlecKonumu = Camera.main.ScreenToWorldPoint(imlecKonumu);

        Vector2 yon = ((Vector2)imlecKonumu - (Vector2)firePoint.position).normalized;
        if (yon.sqrMagnitude < 0.0001f)
            return;

        float aci = Mathf.Atan2(yon.y, yon.x) * Mathf.Rad2Deg - 90f;
        Quaternion donus = Quaternion.Euler(0f, 0f, aci);

        GameObject mermi = Instantiate(prefab, firePoint.position, donus);

        // Rigidbody2D yoksa otomatik ekle ve hareket ayarlarını garantile
        if (!mermi.TryGetComponent<Rigidbody2D>(out Rigidbody2D mermiRb))
        {
            mermiRb = mermi.AddComponent<Rigidbody2D>();
        }
        mermiRb.bodyType = RigidbodyType2D.Dynamic;
        mermiRb.gravityScale = 0f;
        mermiRb.linearVelocity = yon * hiz;

        Destroy(mermi, 4f);
        SaldiriAnimasyonuBaslat();
    }

    private void SaldiriAnimasyonuBaslat()
    {
        if (animator != null)
        {
            animator.SetBool("isFire", true);
        }

        isAttacking = true;
        attackEndTime = Time.time + attackDuration;
    }
    private void yurumeAnimasyonuBaslat(){

        if(animator!=null){
            if(isWalking){
            animator.SetBool("isWalk",true);
            }
            else{
                 animator.SetBool("isWalk",false);
            }

        }
    }
    private void isWalkingf(){
        if(movement.x==0 &&  movement.y==0){
            isWalking=false;
        }
        else{
            isWalking=true;
        }
    }

    void FixedUpdate()
    {
        float speedMult = slowRemainingTimer > 0f ? (1f - activeSlowRatio) : 1f;
        rb.linearVelocity = movement * (speed * speedMult);
         yurumeAnimasyonuBaslat();

    }

    void ClampPosition()
    {
        Vector3 p = this.transform.position;
        p.x = Mathf.Clamp(p.x, sinirX.x, sinirX.y);
        p.y = Mathf.Clamp(p.y, sinirY.x, sinirY.y);
        this.transform.position = p;
    }
    
}