using UnityEngine;

/// <summary>
/// Düşman büyücünün 3. benzersiz saldırısı: Kartopu -> Kar Fırtınası Alanı (Blizzard AoE).
/// 1) Kartopu oyuncu koridorundaki hedef noktaya uçar (veya yolda oyuncuya çarparsa erken patlar).
/// 2) Hedefe ulaştığında 6 sn boyunca aktif kalan bir Kar Fırtınası alanı oluşturur.
/// 3) Alan içindeki oyuncuya saniyede 2 hasar verir ve %25 yavaşlatır;
///    oyuncu alandan çıktığında hasar anında durur, %25 yavaşlatma 1 sn daha devam eder.
/// </summary>
public class enemyBlizzard_sc : MonoBehaviour
{
    [Header("Kartopu Uçuş Ayarları")]
    public float snowballSpeed = 8.2f;
    public float directHitRadius = 0.55f;

    [Header("Kar Fırtınası Alan Ayarları")]
    public float blizzardRadius = 1.8f;
    public float blizzardDuration = 6.0f;
    public float damagePerSecond = 2.0f;
    [Range(0.05f, 0.8f)] public float slowRatio = 0.25f;
    public float slowLingerSeconds = 1.0f;

    private enemyAI_sc owner;
    private Transform target;
    private bizController targetBiz;
    private SpriteRenderer spriteRenderer;
    private SpellSpriteAnimator spriteAnimator;
    private Sprite blizzardZoneSprite;
    private Sprite[] blizzardLoopFrames;
    private Sprite[] blizzardFadeFrames;
    private Sprite[] shatterFrames;
    private bool hasDirectionalFlightSprite;
    private bool fadeAnimationStarted;

    private Vector2 landingPoint;
    private bool isZoneActive;
    private float zoneTimer;
    private float damageTickTimer;
    private bool everAffectedTarget;
    private int rewardTicksGranted;

    private static Sprite fallbackSnowballSprite;
    private static Sprite fallbackBlizzardZoneSprite;

    public bool IsZoneActive => isZoneActive;
    public Vector2 ZoneCenter => transform.position;
    public float ZoneRadius => blizzardRadius;

    public void LaunchSnowball(
        enemyAI_sc ownerAgent,
        Transform targetTransform,
        Vector2 targetLandingPoint,
        float flightSpeed,
        float radius,
        float durationSeconds,
        float dps,
        float moveSlowRatio,
        float lingerSeconds,
        Sprite customSnowballSprite = null,
        Sprite customBlizzardSprite = null)
    {
        owner = ownerAgent;
        target = targetTransform;
        targetBiz = target != null ? target.GetComponent<bizController>() : null;
        landingPoint = targetLandingPoint;

        snowballSpeed = flightSpeed;
        blizzardRadius = radius;
        blizzardDuration = durationSeconds;
        damagePerSecond = dps;
        slowRatio = moveSlowRatio;
        slowLingerSeconds = lingerSeconds;
        blizzardZoneSprite = customBlizzardSprite;

        isZoneActive = false;
        everAffectedTarget = false;
        rewardTicksGranted = 0;

        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
        {
            spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
        }

        Sprite[] flightFrames = customSnowballSprite == null ? SpellVfxLibrary.IceShardFrames : null;
        blizzardLoopFrames = customBlizzardSprite == null ? SpellVfxLibrary.FrostNovaFrames : null;
        blizzardFadeFrames = customBlizzardSprite == null ? SpellVfxLibrary.FrostNovaFadeFrames : null;
        shatterFrames = SpellVfxLibrary.IceShatterFrames;
        fadeAnimationStarted = false;

        if (flightFrames != null && flightFrames.Length > 0)
        {
            hasDirectionalFlightSprite = true;
            spriteAnimator = GetComponent<SpellSpriteAnimator>();
            if (spriteAnimator == null) spriteAnimator = gameObject.AddComponent<SpellSpriteAnimator>();
            spriteAnimator.Play(flightFrames, fps: 12f, shouldLoop: true, destroyWhenDone: false);

            Vector2 dir = landingPoint - (Vector2)transform.position;
            if (dir.sqrMagnitude > 0.0001f)
            {
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }
            transform.localScale = new Vector3(1.32f, 1.32f, 1f);
        }
        else
        {
            hasDirectionalFlightSprite = false;
            spriteRenderer.sprite = customSnowballSprite != null ? customSnowballSprite : GetOrCreateSnowballSprite();
            transform.localScale = new Vector3(1.1f, 1.1f, 1f);
        }

        spriteRenderer.sortingOrder = 6;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        if (!isZoneActive)
        {
            UpdateSnowballFlight(dt);
        }
        else
        {
            UpdateBlizzardZone(dt);
        }
    }

    private void UpdateSnowballFlight(float dt)
    {
        Vector2 current = transform.position;
        Vector2 next = Vector2.MoveTowards(current, landingPoint, snowballSpeed * dt);
        transform.position = next;
        if (!hasDirectionalFlightSprite)
        {
            transform.Rotate(0f, 0f, -360f * dt);
        }

        // Uçuş sırasında oyuncuya doğrudan temas ederse olduğu yerde fırtınayı aç
        if (target != null && Vector2.Distance(next, target.position) <= directHitRadius)
        {
            ActivateBlizzardZone(next);
            return;
        }

        if (Vector2.Distance(next, landingPoint) <= 0.06f)
        {
            ActivateBlizzardZone(landingPoint);
        }
    }

    private void ActivateBlizzardZone(Vector2 center)
    {
        isZoneActive = true;
        zoneTimer = blizzardDuration;
        damageTickTimer = 0.25f; // İlk hasar kontrolü kısa sürede başlasın
        fadeAnimationStarted = false;
        transform.position = center;
        transform.rotation = Quaternion.identity;

        if (owner == null || !owner.IsTrainingSimulationActive)
        {
            GameAudioManager.PlayBlizzardOpen();
            if (shatterFrames != null && shatterFrames.Length > 0)
            {
                SpellSpriteAnimator.SpawnOneShot(shatterFrames, center, scale: 2.15f, sortingOrder: 7, fps: 14f);
            }
        }

        bool useAnimatedFrostNova = blizzardLoopFrames != null && blizzardLoopFrames.Length > 0;
        if (spriteRenderer != null)
        {
            // Arka planın (0) üstünde, karakterlerin (2 ve 5) ayaklarının altında görünsün
            spriteRenderer.sortingOrder = 1;

            if (useAnimatedFrostNova)
            {
                if (spriteAnimator == null) spriteAnimator = gameObject.AddComponent<SpellSpriteAnimator>();
                spriteAnimator.Play(blizzardLoopFrames, fps: 12f, shouldLoop: true, destroyWhenDone: false);
                spriteRenderer.color = new Color(1f, 1f, 1f, 0.90f);
            }
            else
            {
                if (spriteAnimator != null) spriteAnimator.enabled = false;
                spriteRenderer.sprite = blizzardZoneSprite != null ? blizzardZoneSprite : GetOrCreateBlizzardZoneSprite();
                spriteRenderer.color = new Color(0.78f, 0.94f, 1f, 0.72f);
            }
        }

        float diameter = blizzardRadius * 2f;
        float visualScale = useAnimatedFrostNova ? diameter * 1.12f : diameter;
        transform.localScale = new Vector3(visualScale, visualScale, 1f);

        // Açıldığı anda oyuncu alanın içindeyse yavaşlatmayı hemen uygula
        ApplyZoneEffectIfTargetInside(0f, true);
    }

    private void UpdateBlizzardZone(float dt)
    {
        zoneTimer -= dt;
        bool hasAnimatedNova = blizzardLoopFrames != null && blizzardLoopFrames.Length > 0;
        transform.Rotate(0f, 0f, (hasAnimatedNova ? 38f : 95f) * dt);

        // Son 0.67 saniyede 8 karelik frost_nova_fade animasyonuna pürüzsüz geçiş yap
        if (hasAnimatedNova && !fadeAnimationStarted && zoneTimer <= 0.67f &&
            blizzardFadeFrames != null && blizzardFadeFrames.Length > 0 && spriteAnimator != null)
        {
            fadeAnimationStarted = true;
            spriteAnimator.Play(blizzardFadeFrames, fps: 12f, shouldLoop: false, destroyWhenDone: false);
        }
        else if (!hasAnimatedNova && spriteRenderer != null && zoneTimer < 0.8f)
        {
            float alpha = Mathf.Clamp01(zoneTimer / 0.8f) * 0.72f;
            spriteRenderer.color = new Color(0.78f, 0.94f, 1f, alpha);
        }

        ApplyZoneEffectIfTargetInside(dt, false);

        if (zoneTimer <= 0f)
        {
            if (!everAffectedTarget && owner != null)
            {
                owner.NotifyBlizzardExpiredWithoutHit();
            }
            Destroy(gameObject);
        }
    }

    private void ApplyZoneEffectIfTargetInside(float dt, bool initialActivation)
    {
        if (target == null) return;

        float dist = Vector2.Distance(transform.position, target.position);
        if (dist > blizzardRadius) return;

        // Oyuncu fırtına alanı içinde!
        // 1) %25 yavaşlatmayı ve "çıktıktan sonra 1 sn sürme" sayacını tazele
        if (targetBiz != null && targetBiz.enabled)
        {
            targetBiz.ApplyMovementSlow(slowRatio, slowLingerSeconds);
        }

        if (owner != null)
        {
            owner.NotifySimulatedPlayerInBlizzard(slowRatio, slowLingerSeconds);
        }

        if (!everAffectedTarget)
        {
            everAffectedTarget = true;
            if (owner != null)
            {
                owner.NotifyBlizzardCaughtTarget();
            }
        }

        if (initialActivation) return;

        // 2) Alan içinde duruldukça saniye başına 2 hasar (0.5 sn'de bir 1.0 hasar olarak pürüzsüz düşer)
        damageTickTimer -= dt;
        if (damageTickTimer <= 0f)
        {
            const float tickInterval = 0.5f;
            damageTickTimer += tickInterval;
            float tickDamage = damagePerSecond * tickInterval; // 2.0 * 0.5 = 1.0 hasar

            if (owner == null || !owner.IsTrainingSimulationActive)
            {
                target.gameObject.SendMessage("TakeDamage", tickDamage, SendMessageOptions.DontRequireReceiver);
            }

            if (owner != null && rewardTicksGranted < 6)
            {
                rewardTicksGranted++;
                owner.NotifyBlizzardDamageTick();
            }
        }
    }

    private static Sprite GetOrCreateSnowballSprite()
    {
        if (fallbackSnowballSprite != null) return fallbackSnowballSprite;

        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float maxR = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxR;
                Color c;
                if (d > 1f) c = Color.clear;
                else if (d < 0.55f) c = Color.Lerp(Color.white, new Color(0.8f, 0.95f, 1f, 1f), d / 0.55f);
                else c = Color.Lerp(new Color(0.55f, 0.85f, 1f, 0.95f), new Color(0.35f, 0.7f, 1f, 0f), (d - 0.55f) / 0.45f);
                tex.SetPixel(x, y, c);
            }
        }

        tex.Apply();
        fallbackSnowballSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 64f);
        return fallbackSnowballSprite;
    }

    private static Sprite GetOrCreateBlizzardZoneSprite()
    {
        if (fallbackBlizzardZoneSprite != null) return fallbackBlizzardZoneSprite;

        // 1 birim çapında (yarıçap 0.5) dönen kar fırtınası halkası + kar tanecikleri dokusu
        const int size = 96;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float maxR = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 rel = new Vector2(x, y) - center;
                float d = rel.magnitude / maxR;
                if (d > 1f)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }

                float angle = Mathf.Atan2(rel.y, rel.x);
                float swirl = 0.5f + 0.5f * Mathf.Sin(angle * 4f + d * 10f);
                float outerRing = Mathf.SmoothStep(0.72f, 0.93f, d) * (1f - Mathf.SmoothStep(0.94f, 1.0f, d));
                float alpha = Mathf.Clamp01(0.22f + 0.25f * swirl * (1f - d * 0.4f) + 0.48f * outerRing);

                // Rastgele kar benekleri hissi (deterministik hash)
                int hash = ((x * 73856093) ^ (y * 19349663)) & 127;
                bool flake = hash < 5 && d < 0.9f;
                Color baseCol = flake
                    ? new Color(1f, 1f, 1f, Mathf.Min(1f, alpha + 0.45f))
                    : new Color(0.68f, 0.91f, 1f, alpha);

                tex.SetPixel(x, y, baseCol);
            }
        }

        tex.Apply();
        fallbackBlizzardZoneSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return fallbackBlizzardZoneSprite;
    }
}
