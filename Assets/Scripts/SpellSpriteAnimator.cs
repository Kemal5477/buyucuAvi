using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Assets/Resources/SpellVFX altındaki 64x64 yatay piksel-art animasyon şeritlerini
/// tek seferlik yükleyip önbelleğe alan hafif VFX kütüphanesi (WebGL & Masaüstü uyumlu).
/// </summary>
public static class SpellVfxLibrary
{
    private const string ResourceRoot = "SpellVFX/";
    private static readonly Dictionary<string, Sprite[]> Cache = new Dictionary<string, Sprite[]>();

    public static Sprite[] FireballFrames => GetOrLoadStrip("fireball_64x64_sheet", 8);
    public static Sprite[] FireBurstFrames => GetOrLoadStrip("fire_burst_64x64_sheet", 10);

    public static Sprite[] ArcaneMissileFrames => GetOrLoadStrip("arcane_missile_64x64_sheet", 8);
    public static Sprite[] VoidCollapseFrames => GetOrLoadStrip("void_collapse_64x64_sheet", 10);

    public static Sprite[] IceShardFrames => GetOrLoadStrip("ice_shard_64x64_sheet", 8);
    public static Sprite[] IceShatterFrames => GetOrLoadStrip("ice_shatter_64x64_sheet", 10);

    public static Sprite[] FrostNovaFrames => GetOrLoadStrip("frost_nova_64x64_sheet", 12);
    public static Sprite[] FrostNovaFadeFrames => GetOrLoadStrip("frost_nova_fade_64x64_sheet", 8);

    public static Sprite[] GetOrLoadStrip(string sheetName, int frameCount)
    {
        if (string.IsNullOrEmpty(sheetName) || frameCount <= 0) return null;

        if (Cache.TryGetValue(sheetName, out Sprite[] cached))
        {
            if (cached != null && cached.Length > 0 && cached[0] != null)
            {
                return cached;
            }
            Cache.Remove(sheetName);
        }

        Texture2D tex = Resources.Load<Texture2D>(ResourceRoot + sheetName);
        if (tex == null) return null;

        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;

        float frameWidth = (float)tex.width / frameCount;
        float frameHeight = tex.height;
        float pixelsPerUnit = Mathf.Max(1f, frameHeight);

        Sprite[] frames = new Sprite[frameCount];
        Vector2 pivot = new Vector2(0.5f, 0.5f);

        for (int i = 0; i < frameCount; i++)
        {
            Rect rect = new Rect(i * frameWidth, 0f, frameWidth, frameHeight);
            frames[i] = Sprite.Create(tex, rect, pivot, pixelsPerUnit, 0, SpriteMeshType.FullRect);
            frames[i].name = sheetName + "_" + i;
        }

        Cache[sheetName] = frames;
        return frames;
    }
}

/// <summary>
/// Mermi uçuşu, alan döngüsü ve tek seferlik çarpma patlamaları için hafif sprite-kare oynatıcı.
/// </summary>
public class SpellSpriteAnimator : MonoBehaviour
{
    private SpriteRenderer targetRenderer;
    private Sprite[] frames;
    private float frameRate = 12f;
    private bool loop = true;
    private bool destroyOnFinish = false;
    private float elapsed;
    private int currentIndex = -1;

    public void Play(Sprite[] clipFrames, float fps = 12f, bool shouldLoop = true, bool destroyWhenDone = false)
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<SpriteRenderer>();
        }

        frames = clipFrames;
        frameRate = Mathf.Max(1f, fps);
        loop = shouldLoop;
        destroyOnFinish = destroyWhenDone;
        elapsed = 0f;
        currentIndex = -1;

        ApplyFrame(0);
    }

    private void Update()
    {
        if (frames == null || frames.Length == 0 || targetRenderer == null) return;

        elapsed += Time.deltaTime;
        int rawIndex = Mathf.FloorToInt(elapsed * frameRate);

        if (loop)
        {
            int wrapped = rawIndex % frames.Length;
            ApplyFrame(wrapped);
        }
        else
        {
            if (rawIndex >= frames.Length)
            {
                if (destroyOnFinish)
                {
                    Destroy(gameObject);
                }
                else
                {
                    ApplyFrame(frames.Length - 1);
                }
                return;
            }

            ApplyFrame(rawIndex);
        }
    }

    private void ApplyFrame(int index)
    {
        if (frames == null || index < 0 || index >= frames.Length) return;
        if (index == currentIndex) return;
        currentIndex = index;
        if (targetRenderer != null)
        {
            targetRenderer.sprite = frames[index];
        }
    }

    /// <summary>
    /// İsabet veya fırtına açılış noktasında tek seferlik pixel-art patlama efekti oynatır ve kendini yok eder.
    /// </summary>
    public static void SpawnOneShot(
        Sprite[] clipFrames,
        Vector3 position,
        float scale = 1.35f,
        int sortingOrder = 7,
        float fps = 14f,
        Color? tint = null)
    {
        if (clipFrames == null || clipFrames.Length == 0) return;

        GameObject fx = new GameObject("SpellImpactVFX");
        fx.transform.position = position;
        fx.transform.localScale = new Vector3(scale, scale, 1f);

        SpriteRenderer sr = fx.AddComponent<SpriteRenderer>();
        sr.sortingOrder = sortingOrder;
        sr.color = tint ?? Color.white;

        SpellSpriteAnimator anim = fx.AddComponent<SpellSpriteAnimator>();
        anim.Play(clipFrames, fps, shouldLoop: false, destroyWhenDone: true);
    }
}
