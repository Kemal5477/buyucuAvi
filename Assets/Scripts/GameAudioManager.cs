using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// buyucuAvi — Merkezi Müzik ve Aksiyona Bağlı Ses Yöneticisi (WebGL & Masaüstü uyumlu).
/// - Sahneler arası (AnaMenu <-> bfbdtb) kalıcı tekil (DontDestroyOnLoad) olarak çalışır.
/// - Ara bölüm zaferlerinde savaş müziğini kesmeden kısar (ducking), sonraki bölümde kaldığı yerden açar.
/// - Son bölüm / Master zaferinde müziği 0.4 sn fade-out ile durdurur; 2 sn sonra ara ekranda zafer sesini çalar.
/// - Oyuncu ölünce müziği anında keser, kısa dramatik kesilme SFX'i çalar; 2 sn sonra ara ekranda Game Over çalar.
/// </summary>
public class GameAudioManager : MonoBehaviour
{
    private const string ResourceRoot = "Audio/";
    private const string PrefMusicMuted = "BuyucuAvi_MusicMuted";
    private const string PrefSfxMuted = "BuyucuAvi_SfxMuted";

    private const float MenuMusicVolume = 0.45f;
    private const float NormalBattleVolume = 0.72f;
    private const float MasterBattleVolume = 0.70f;
    private const float DuckedVictoryVolume = 0.14f;

    public static GameAudioManager Instance { get; private set; }

    public static bool IsMusicMuted { get; private set; }
    public static bool IsSfxMuted { get; private set; }

    private AudioSource musicSource;
    private AudioSource sfxSource;
    private AudioSource jingleSource;

    private readonly Dictionary<string, AudioClip> clipCache = new Dictionary<string, AudioClip>();
    private readonly Dictionary<string, float> lastSfxTime = new Dictionary<string, float>();

    private string currentMusicKey;
    private float targetMusicVolume;
    private float musicFadeSpeed = 2.0f;
    private bool stopMusicAfterFade;
    private bool musicShouldBePlaying;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static GameAudioManager EnsureInstance()
    {
        if (Instance != null) return Instance;

        GameObject go = new GameObject("GameAudioManager");
        Instance = go.AddComponent<GameAudioManager>();
        DontDestroyOnLoad(go);
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        IsMusicMuted = PlayerPrefs.GetInt(PrefMusicMuted, 0) == 1;
        IsSfxMuted = PlayerPrefs.GetInt(PrefSfxMuted, 0) == 1;

        musicSource = CreateSource("MusicChannel", loop: true);
        sfxSource = CreateSource("SfxChannel", loop: false);
        jingleSource = CreateSource("JingleChannel", loop: false);

        ApplyMuteStates();
    }

    private AudioSource CreateSource(string label, bool loop)
    {
        GameObject child = new GameObject(label);
        child.transform.SetParent(transform, false);
        AudioSource src = child.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = loop;
        src.spatialBlend = 0f;
        src.ignoreListenerPause = true;
        return src;
    }

    private void Update()
    {
        // WebGL tarayıcı politikası ilk tıklamadan önce sesi durdurursa ilk etkileşimde otomatik başlat
        if (musicShouldBePlaying && !IsMusicMuted && musicSource != null && !musicSource.isPlaying && musicSource.clip != null)
        {
            if (Input.anyKeyDown || Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1))
            {
                musicSource.Play();
            }
        }

        // Time.timeScale == 0 iken (ölüm sekansı / ara ekran) unscaledDeltaTime ile pürüzsüz fade/ducking
        if (musicSource != null && musicSource.isPlaying)
        {
            float desired = IsMusicMuted ? 0f : targetMusicVolume;
            if (!Mathf.Approximately(musicSource.volume, desired))
            {
                musicSource.volume = Mathf.MoveTowards(musicSource.volume, desired, musicFadeSpeed * Time.unscaledDeltaTime);
            }

            if (stopMusicAfterFade && musicSource.volume <= 0.002f)
            {
                musicSource.Stop();
                musicSource.volume = 0f;
                stopMusicAfterFade = false;
                musicShouldBePlaying = false;
                currentMusicKey = null;
            }
        }
    }

    private AudioClip GetClip(string clipName)
    {
        if (string.IsNullOrEmpty(clipName)) return null;

        if (clipCache.TryGetValue(clipName, out AudioClip cached))
        {
            return cached;
        }

        AudioClip loaded = Resources.Load<AudioClip>(ResourceRoot + clipName);
        clipCache[clipName] = loaded;
        return loaded;
    }

    // ---------------- SES / MÜZİK AÇ-KAPA ----------------

    public static void ToggleMusicMute()
    {
        EnsureInstance();
        IsMusicMuted = !IsMusicMuted;
        PlayerPrefs.SetInt(PrefMusicMuted, IsMusicMuted ? 1 : 0);
        PlayerPrefs.Save();
        Instance.ApplyMuteStates();
    }

    public static void ToggleSfxMute()
    {
        EnsureInstance();
        IsSfxMuted = !IsSfxMuted;
        PlayerPrefs.SetInt(PrefSfxMuted, IsSfxMuted ? 1 : 0);
        PlayerPrefs.Save();
        Instance.ApplyMuteStates();
    }

    private void ApplyMuteStates()
    {
        if (musicSource != null)
        {
            musicSource.mute = IsMusicMuted;
            if (!IsMusicMuted && musicShouldBePlaying)
            {
                musicSource.volume = targetMusicVolume;
                if (!musicSource.isPlaying && musicSource.clip != null)
                {
                    musicSource.Play();
                }
            }
        }

        if (sfxSource != null) sfxSource.mute = IsSfxMuted;
        if (jingleSource != null) jingleSource.mute = IsSfxMuted;
    }

    // ---------------- MÜZİK AKIŞI (LOBİ / SAVAŞ / ZAFER / YENİLGİ) ----------------

    public static void PlayMenuMusic()
    {
        EnsureInstance().StartMusicTrack("bgm_menu", MenuMusicVolume, forceRestart: false);
    }

    public static void PlayBattleMusic(GameSessionManager.GameDifficulty difficulty, bool forceRestart = false)
    {
        bool isMaster = difficulty == GameSessionManager.GameDifficulty.MasterBoss;
        string key = isMaster ? "bgm_master" : "bgm_battle";
        float vol = isMaster ? MasterBattleVolume : NormalBattleVolume;
        EnsureInstance().StartMusicTrack(key, vol, forceRestart);
    }

    public static void StopJingle()
    {
        if (Instance != null && Instance.jingleSource != null && Instance.jingleSource.isPlaying)
        {
            Instance.jingleSource.Stop();
        }
    }

    private void StartMusicTrack(string key, float volume, bool forceRestart)
    {
        if (jingleSource != null && jingleSource.isPlaying)
        {
            jingleSource.Stop();
        }

        stopMusicAfterFade = false;

        // Aynı müzik zaten çalıyorsa (ör. ara bölüm zaferinde kısıldıysa) kesmeden eski sesine geri aç!
        if (!forceRestart && musicSource != null && musicSource.isPlaying && currentMusicKey == key)
        {
            targetMusicVolume = volume;
            musicFadeSpeed = 1.4f;
            musicShouldBePlaying = true;
            return;
        }

        AudioClip clip = GetClip(key);
        if (clip == null || musicSource == null) return;

        currentMusicKey = key;
        targetMusicVolume = volume;
        musicFadeSpeed = 2.0f;
        musicShouldBePlaying = true;

        musicSource.Stop();
        musicSource.clip = clip;
        musicSource.time = 0f;
        musicSource.volume = IsMusicMuted ? 0f : volume;
        musicSource.mute = IsMusicMuted;
        musicSource.Play();
    }

    /// <summary>
    /// Ölüm anında (t = 0s, 2 sn'lik ölüm animasyonu başlarken) çağrılır.
    /// - Zaferde: Düşman ölüm SFX'i çalar; savaş müziğine henüz dokunulmaz (ara ekran gelince kısılır/durur).
    /// - Oyuncu yenilgisinde: Savaş müziği ANINDA kesilir + kısa dramatik kesilme SFX'i çalar.
    /// </summary>
    public static void HandleDeathMoment(bool playerWon, bool isFinalStage)
    {
        EnsureInstance().OnDeathMomentInternal(playerWon);
    }

    private void OnDeathMomentInternal(bool playerWon)
    {
        if (playerWon)
        {
            PlaySfxInternal("sfx_enemy_death", 0.82f, 0.96f, 1.04f, 0.1f);
        }
        else
        {
            // Oyuncu öldü: savaş müziği ANINDA kesilir + kısa dramatik kesilme SFX'i çalar
            stopMusicAfterFade = false;
            musicShouldBePlaying = false;
            currentMusicKey = null;
            if (musicSource != null)
            {
                musicSource.Stop();
            }

            PlaySfxInternal("sfx_player_death", 0.92f, 1.0f, 1.0f, 0.1f);
        }
    }

    /// <summary>
    /// 2 saniyelik ölüm animasyonu bitip Zafer / Yenilgi ara ekranı açıldığı anda çağrılır.
    /// - Ara bölüm zaferinde savaş müziği bu anda kısılır (ducking) ve zafer sesi çalar.
    /// - Son bölüm / Master zaferinde savaş müziği bu anda 0.4 sn fade-out ile durur ve zafer sesi çalar.
    /// - Yenilgide Game Over orkestral fanfarı çalar.
    /// </summary>
    public static void HandleResultScreenShown(bool playerWon, bool isFinalStage = false)
    {
        EnsureInstance().OnResultScreenShownInternal(playerWon, isFinalStage);
    }

    private void OnResultScreenShownInternal(bool playerWon, bool isFinalStage)
    {
        if (playerWon && musicSource != null && musicSource.isPlaying)
        {
            if (isFinalStage)
            {
                targetMusicVolume = 0f;
                musicFadeSpeed = Mathf.Max(0.5f, musicSource.volume / 0.40f);
                stopMusicAfterFade = true;
            }
            else
            {
                stopMusicAfterFade = false;
                targetMusicVolume = DuckedVictoryVolume;
                musicFadeSpeed = 2.2f;
            }
        }

        if (IsSfxMuted || jingleSource == null) return;

        string clipKey = playerWon ? "sfx_victory" : "sfx_gameover";
        AudioClip clip = GetClip(clipKey);
        if (clip == null) return;

        jingleSource.Stop();
        jingleSource.clip = clip;
        jingleSource.volume = 1.0f;
        jingleSource.pitch = 1f;
        jingleSource.Play();
    }

    // ---------------- AKSİYON SES EFEKTLERİ (SFX) ----------------

    public static void PlayPlayerFire() => EnsureInstance().PlaySfxInternal("sfx_player_fire", 0.62f, 0.95f, 1.06f, 0.04f);
    public static void PlayPlayerIce() => EnsureInstance().PlaySfxInternal("sfx_player_ice", 0.66f, 0.96f, 1.05f, 0.05f);
    public static void PlayPlayerUlti() => EnsureInstance().PlaySfxInternal("sfx_player_ulti", 0.84f, 0.97f, 1.03f, 0.10f);

    public static void PlayEnemyFire() => EnsureInstance().PlaySfxInternal("sfx_enemy_fire", 0.56f, 0.93f, 1.06f, 0.05f);
    public static void PlayEnemySpread() => EnsureInstance().PlaySfxInternal("sfx_enemy_spread", 0.65f, 0.95f, 1.05f, 0.08f);
    public static void PlayEnemySnowball() => EnsureInstance().PlaySfxInternal("sfx_enemy_snowball", 0.62f, 0.96f, 1.04f, 0.08f);
    public static void PlayBlizzardOpen() => EnsureInstance().PlaySfxInternal("sfx_blizzard_open", 0.72f, 0.95f, 1.05f, 0.10f);
    public static void PlayEnemyDash(bool isLong) => EnsureInstance().PlaySfxInternal("sfx_enemy_dash", isLong ? 0.60f : 0.48f, isLong ? 0.88f : 1.04f, isLong ? 0.96f : 1.14f, 0.06f);

    public static void PlayHitPlayer() => EnsureInstance().PlaySfxInternal("sfx_hit_player", 0.72f, 0.94f, 1.06f, 0.07f);
    public static void PlayHitEnemy() => EnsureInstance().PlaySfxInternal("sfx_hit_enemy", 0.52f, 0.94f, 1.08f, 0.06f);

    public static void PlayPickupHeal(bool isEnemy = false) => EnsureInstance().PlaySfxInternal("sfx_pickup_heal", isEnemy ? 0.55f : 0.70f, isEnemy ? 0.88f : 0.98f, isEnemy ? 0.94f : 1.04f, 0.06f);
    public static void PlayPickupShield() => EnsureInstance().PlaySfxInternal("sfx_pickup_shield", 0.72f, 0.98f, 1.04f, 0.08f);
    public static void PlayPickupMeteor() => EnsureInstance().PlaySfxInternal("sfx_pickup_meteor", 0.76f, 0.95f, 1.05f, 0.08f);

    public static void PlayUiClick() => EnsureInstance().PlaySfxInternal("sfx_ui_click", 0.65f, 0.98f, 1.03f, 0.03f);

    private void PlaySfxInternal(string key, float volume, float minPitch, float maxPitch, float minInterval)
    {
        if (IsSfxMuted || sfxSource == null) return;

        float now = Time.unscaledTime;
        if (lastSfxTime.TryGetValue(key, out float last) && (now - last) < minInterval)
        {
            return;
        }
        lastSfxTime[key] = now;

        AudioClip clip = GetClip(key);
        if (clip == null) return;

        sfxSource.pitch = Mathf.Approximately(minPitch, maxPitch) ? minPitch : Random.Range(minPitch, maxPitch);
        sfxSource.PlayOneShot(clip, volume);
    }
}
