using UnityEngine;

/// <summary>
/// Düşman büyücünün fırlattığı uzak dövüş alev/büyü mermisi.
/// Hem Collider2D (arkadaşın oyuncuya collider/can eklediğinde) hem de mesafe kontrolüyle
/// (şu an Biz üzerinde Collider2D yokken bile) kesintisiz çalışır.
/// </summary>
public class enemyProjectile_sc : MonoBehaviour
{
    [Header("Mermi Ayarları")]
    public float speed = 7.5f;
    public float damage = 10f;
    public float hitRadius = 0.65f;
    public float maxLifetime = 3.5f;

    private enemyAI_sc owner;
    private Transform target;
    private Vector2 direction;
    private Vector2 arenaOrigin;
    private float timer;
    private float closestDistance = float.MaxValue;
    private float hitRewardScale = 1f;
    private float missPenaltyScale = 1f;
    private bool resolved;
    private Sprite[] impactFrames;
    private float impactScale = 1.4f;

    public void ConfigureImpactEffect(Sprite[] frames, float scale = 1.4f)
    {
        impactFrames = frames;
        impactScale = scale;
    }

    public void Launch(
        enemyAI_sc ownerAgent,
        Transform targetTransform,
        Vector2 moveDirection,
        float projectileSpeed,
        float targetHitRadius,
        Vector2 originOffset,
        float rewardScale = 1f,
        float missScale = 1f)
    {
        owner = ownerAgent;
        target = targetTransform;
        direction = moveDirection.sqrMagnitude > 0.0001f ? moveDirection.normalized : Vector2.down;
        speed = projectileSpeed;
        hitRadius = targetHitRadius;
        arenaOrigin = originOffset;
        hitRewardScale = rewardScale;
        missPenaltyScale = missScale;
        timer = 0f;
        resolved = false;

        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, angle);

        if (target != null)
        {
            closestDistance = Vector2.Distance(transform.position, target.position);
        }
    }

    void FixedUpdate()
    {
        if (resolved) return;

        Vector2 prevPos = transform.position;
        Vector2 nextPos = prevPos + direction * (speed * Time.fixedDeltaTime);
        transform.position = nextPos;

        if (target != null)
        {
            Vector2 targetPos = target.position;
            float segDist = DistancePointToSegment(targetPos, prevPos, nextPos);
            if (segDist < closestDistance)
            {
                closestDistance = segDist;
            }

            // Biz üzerinde henüz Collider2D olmasa bile doğru isabet algılaması sağlar
            if (segDist <= hitRadius)
            {
                RegisterHit(target.gameObject);
                return;
            }
        }

        timer += Time.fixedDeltaTime;
        Vector2 relToArena = nextPos - arenaOrigin;
        if (timer >= maxLifetime || Mathf.Abs(relToArena.x) > 10.5f || Mathf.Abs(relToArena.y) > 6.5f)
        {
            RegisterMiss();
        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (resolved || other == null) return;
        if (owner != null && other.transform == owner.transform) return;

        if ((target != null && other.transform == target) || other.CompareTag("Player"))
        {
            RegisterHit(other.gameObject);
        }
    }

    private void RegisterHit(GameObject hitObject)
    {
        if (resolved) return;
        resolved = true;

        // Arkadaşın ileride oyuncu üzerine TakeDamage(float) eklediğinde otomatik tetiklenir
        if (hitObject != null)
        {
            hitObject.SendMessage("TakeDamage", damage, SendMessageOptions.DontRequireReceiver);
        }

        if (impactFrames != null && impactFrames.Length > 0 && (owner == null || !owner.IsTrainingSimulationActive))
        {
            SpellSpriteAnimator.SpawnOneShot(impactFrames, transform.position, impactScale, sortingOrder: 7, fps: 14f);
        }

        if (owner != null)
        {
            owner.NotifyProjectileHit(hitRewardScale);
        }

        Destroy(gameObject);
    }

    private void RegisterMiss()
    {
        if (resolved) return;
        resolved = true;

        if (owner != null)
        {
            owner.NotifyProjectileMissed(closestDistance, missPenaltyScale);
        }

        Destroy(gameObject);
    }

    private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float abLenSq = ab.sqrMagnitude;
        if (abLenSq < 0.000001f) return Vector2.Distance(p, a);

        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / abLenSq);
        Vector2 projection = a + ab * t;
        return Vector2.Distance(p, projection);
    }
}
