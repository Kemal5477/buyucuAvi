using System;
using UnityEngine;

/// <summary>
/// Düşman büyücünün kendi koridorunda beliren kırmızı kalp iyileşme orbu.
/// - Oyuncunun CanBonus (kalps.png + CanBonus.controller) görsel ve animasyonunu kullanır.
/// - Düşman üstünden geçince sabit +35 HP yeniler ve RL ödülü verir.
/// - Oyuncu bu kalbi Alev/Buz büyüleriyle vurup parçalayarak düşmanın iyileşmesini engelleyebilir.
/// </summary>
public class EnemyHealOrb : MonoBehaviour
{
    private enemyAI_sc ownerAI;
    private CanSistemi ownerHealth;
    private float fixedHealAmount = 35f;
    private float pickupRadius = 0.88f;
    private float lifetime = 8.0f;
    private float elapsed;

    private Vector3 basePosition;
    private float baseScale = 0.8f;
    private SpriteRenderer spriteRenderer;
    private bool consumed;

    private static Sprite fallbackHeartSprite;

    public void Initialize(
        enemyAI_sc owner,
        CanSistemi health,
        float healAmount,
        float duration,
        float collectRadius,
        Sprite customSprite = null,
        RuntimeAnimatorController customAnimatorController = null)
    {
        ownerAI = owner;
        ownerHealth = health;
        fixedHealAmount = Mathf.Max(5f, healAmount);
        lifetime = Mathf.Max(2f, duration);
        pickupRadius = Mathf.Max(0.45f, collectRadius);
        basePosition = transform.position;

        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null) spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = customSprite != null ? customSprite : GetOrCreateFallbackHeartSprite();
        spriteRenderer.sortingOrder = 5;

        if (customAnimatorController != null)
        {
            Animator anim = GetComponent<Animator>();
            if (anim == null) anim = gameObject.AddComponent<Animator>();
            anim.runtimeAnimatorController = customAnimatorController;
            baseScale = 0.8f; // CanBonus.prefab ile birebir aynı ölçek
        }
        else
        {
            baseScale = customSprite != null ? 0.8f : 0.9f;
        }
        transform.localScale = new Vector3(baseScale, baseScale, 1f);

        CircleCollider2D col = GetComponent<CircleCollider2D>();
        if (col == null) col = gameObject.AddComponent<CircleCollider2D>();
        col.isTrigger = true;
        col.radius = 0.55f;

        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;
    }

    private void Update()
    {
        if (consumed) return;

        elapsed += Time.deltaTime;
        if (elapsed >= lifetime)
        {
            consumed = true;
            ownerAI?.NotifyHealOrbExpired();
            Destroy(gameObject);
            return;
        }

        // Havada hafif süzülme ve son 1.6 sn uyarma yanıp sönmesi
        float bob = Mathf.Sin(elapsed * 4.2f) * 0.07f;
        transform.position = basePosition + new Vector3(0f, bob, 0f);

        float pulse = baseScale * (0.96f + Mathf.Sin(elapsed * 6.0f) * 0.05f);
        transform.localScale = new Vector3(pulse, pulse, 1f);

        if (spriteRenderer != null)
        {
            float remaining = lifetime - elapsed;
            float alpha = remaining < 1.6f
                ? (0.35f + 0.65f * Mathf.Abs(Mathf.Sin(elapsed * 14f)))
                : 1f;
            spriteRenderer.color = new Color(1f, 1f, 1f, alpha);
        }

        if (ownerAI != null && ownerAI.gameObject.activeInHierarchy)
        {
            float dist = Vector2.Distance(ownerAI.transform.position, transform.position);
            if (dist <= pickupRadius)
            {
                CollectByEnemy();
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (consumed || other == null) return;

        if (ownerAI != null && other.gameObject == ownerAI.gameObject)
        {
            CollectByEnemy();
            return;
        }

        // Oyuncu mermisi kalbi vurursa yok ederek düşmanın iyileşmesini engelleyebilir
        string tag = other.gameObject.tag;
        if (string.Equals(tag, "alev", StringComparison.Ordinal) ||
            string.Equals(tag, "buz", StringComparison.Ordinal))
        {
            consumed = true;
            GameAudioManager.PlayHitEnemy();
            ownerAI?.NotifyHealOrbDestroyedByPlayer();
            Destroy(other.gameObject);
            Destroy(gameObject);
        }
    }

    private void CollectByEnemy()
    {
        if (consumed) return;
        consumed = true;

        if (ownerHealth != null && !ownerHealth.OlduMu)
        {
            ownerHealth.canEkle(fixedHealAmount);
            GameAudioManager.PlayPickupHeal(isEnemy: true);
        }

        ownerAI?.NotifyHealOrbCollected();
        Destroy(gameObject);
    }

    private static Sprite GetOrCreateFallbackHeartSprite()
    {
        if (fallbackHeartSprite != null) return fallbackHeartSprite;

        const int size = 48;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color core = new Color(1f, 0.35f, 0.38f, 1f);
        Color edge = new Color(0.75f, 0.05f, 0.12f, 1f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x - size * 0.5f) / (size * 0.34f);
                float ny = (y - size * 0.46f) / (size * 0.34f);
                float eq = Mathf.Pow(nx * nx + ny * ny - 1f, 3f) - nx * nx * ny * ny * ny;
                if (eq <= 0f)
                {
                    float t = Mathf.Clamp01(Mathf.Sqrt(nx * nx + ny * ny) * 0.7f);
                    tex.SetPixel(x, y, Color.Lerp(core, edge, t));
                }
                else
                {
                    tex.SetPixel(x, y, Color.clear);
                }
            }
        }

        tex.Apply();
        fallbackHeartSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 44f);
        return fallbackHeartSprite;
    }
}
