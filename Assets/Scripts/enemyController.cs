using UnityEngine;

public class enemyController : MonoBehaviour
{
    [Header("Giriş Ayarları")]
    public Transform stopPoint;
    public float walkSpeed = 2.5f;
    public float doorOpenDelay = 1.0f;

    private Animator animator;
    private SpriteRenderer spriteRenderer;
    private bool hasEntered = false;
    private float timer = 0f;

    void Start()
    {
        animator = GetComponent<Animator>();
        spriteRenderer = GetComponent<SpriteRenderer>();

        // Başlangıçta arka planın (0) arkasında gizli dursun
        if (spriteRenderer != null) spriteRenderer.sortingOrder = -1;
    }

    void Update()
    {
        if (hasEntered || stopPoint == null) return;

        timer += Time.deltaTime;
        if (timer < doorOpenDelay) return;

        // Kapı açıldığı an öne (2) çıksın ve yürümeye başlasın
        if (spriteRenderer != null && spriteRenderer.sortingOrder != 2)
            spriteRenderer.sortingOrder = 2;

        if (animator != null) animator.SetBool("isWalking", true);

        transform.position = Vector3.MoveTowards(
            transform.position,
            stopPoint.position,
            walkSpeed * Time.deltaTime
        );

        if (Vector3.Distance(transform.position, stopPoint.position) < 0.05f)
        {
            transform.position = stopPoint.position;
            hasEntered = true;
            if (animator != null) animator.SetBool("isWalking", false);
        }
    }
}