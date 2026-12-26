using System;
using UnityEngine;

/// <summary>Every sound in the game. Each is a set of recordings called Name_1, Name_2 and so on in Assets/Audio.</summary>
public enum Sfx
{
    PistolShot, SniperShot, RocketLaunch, Explosion, PistolReload, SniperBolt, RocketReload, Draw, DryFire,
    Impact, BodyHit, HitMarker, Knockout, Hurt, Wings, Flutter, Coo, Peck, Pickup, Click, MatchEnd,
}

/// <summary>Plays recorded sounds. The project builder fills the lists; the sources are listed in SOURCES.md next to the files.</summary>
public class GameAudio : MonoBehaviour
{
    [Serializable]
    public class Sound
    {
        public Sfx id;
        public AudioClip[] takes;
    }

    [SerializeField] Sound[] sounds;
    [SerializeField] AudioClip music, wind, rocketFly;

    static GameAudio instance;

    AudioSource musicSource, windSource, ui;
    readonly AudioSource[] world = new AudioSource[20];
    Sound[] byId;
    int next;

    /// <summary>Loudness, and how many metres away it can still be heard.</summary>
    static (float volume, float reach) Mix(Sfx s) => s switch
    {
        Sfx.PistolShot => (0.75f, 75f),
        Sfx.SniperShot => (1f, 140f),
        Sfx.RocketLaunch => (0.85f, 80f),
        Sfx.Explosion => (1f, 140f),
        Sfx.PistolReload or Sfx.SniperBolt or Sfx.RocketReload => (0.6f, 14f),
        Sfx.Draw or Sfx.DryFire => (0.5f, 12f),
        Sfx.Impact => (0.5f, 28f),
        Sfx.BodyHit => (0.6f, 28f),
        Sfx.Knockout => (0.8f, 35f),
        Sfx.Wings => (0.3f, 13f),
        Sfx.Flutter => (0.5f, 26f),
        Sfx.Coo => (0.4f, 14f),
        Sfx.Peck => (0.3f, 9f),
        Sfx.HitMarker => (0.55f, 0f),
        Sfx.Click => (0.4f, 0f),
        _ => (0.8f, 40f),
    };

    public static float MusicVolume
    {
        get => PlayerPrefs.GetFloat("vol.music", 0.5f);
        set { PlayerPrefs.SetFloat("vol.music", value); if (instance != null) instance.ApplyVolumes(); }
    }

    public static float SfxVolume
    {
        get => PlayerPrefs.GetFloat("vol.sfx", 0.9f);
        set { PlayerPrefs.SetFloat("vol.sfx", value); if (instance != null) instance.ApplyVolumes(); }
    }

    void Awake()
    {
        instance = this;
        byId = new Sound[Enum.GetValues(typeof(Sfx)).Length];
        foreach (Sound s in sounds) byId[(int)s.id] = s;
        musicSource = Source("Music", music);
        windSource = Source("Wind", wind);
        ui = Source("UI", null);
        for (int i = 0; i < world.Length; i++)
        {
            world[i] = Source("World" + i, null);
            Place(world[i]);
        }
        ApplyVolumes();
    }

    static void Place(AudioSource s)
    {
        s.spatialBlend = 1f;
        s.dopplerLevel = 0f;
        s.minDistance = 4f;
        s.rolloffMode = AudioRolloffMode.Linear;
    }

    void ApplyVolumes()
    {
        musicSource.volume = MusicVolume * 0.4f;
        windSource.volume = SfxVolume * 0.35f;
        ui.volume = SfxVolume;
    }

    AudioClip Take(Sfx id)
    {
        AudioClip[] takes = byId[(int)id]?.takes;
        return takes == null || takes.Length == 0 ? null : takes[UnityEngine.Random.Range(0, takes.Length)];
    }

    /// <summary>For the player only, not placed in the world.</summary>
    public static void Play(Sfx id)
    {
        AudioClip clip = instance != null ? instance.Take(id) : null;
        if (clip != null) instance.ui.PlayOneShot(clip, Mix(id).volume);
    }

    public static void Play(Sfx id, Vector3 at)
    {
        AudioClip clip = instance != null ? instance.Take(id) : null;
        Camera ear = Camera.main;
        (float volume, float reach) = Mix(id);
        if (clip == null || ear == null || (ear.transform.position - at).sqrMagnitude > reach * reach) return;
        AudioSource s = instance.world[instance.next++ % instance.world.Length];
        s.transform.position = at;
        s.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
        s.volume = SfxVolume * volume;
        s.maxDistance = reach;
        s.clip = clip;
        s.Play();
    }

    public static void Shot(Weapon w, Vector3 at) =>
        Play(w switch { Weapon.Rocket => Sfx.RocketLaunch, Weapon.Sniper => Sfx.SniperShot, _ => Sfx.PistolShot }, at);

    public static void Reload(Weapon w) =>
        Play(w switch { Weapon.Rocket => Sfx.RocketReload, Weapon.Sniper => Sfx.SniperBolt, _ => Sfx.PistolReload });

    /// <summary>The motor of a rocket in flight.</summary>
    public static void AddMotor(GameObject rocket)
    {
        if (instance == null || instance.rocketFly == null) return;
        AudioSource s = rocket.AddComponent<AudioSource>();
        Place(s);
        s.clip = instance.rocketFly;
        s.loop = true;
        s.volume = SfxVolume * 0.7f;
        s.maxDistance = 45f;
        s.Play();
    }

    AudioSource Source(string label, AudioClip loop)
    {
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        AudioSource s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.clip = loop;
        s.loop = loop != null;
        if (loop != null) s.Play();
        return s;
    }
}
