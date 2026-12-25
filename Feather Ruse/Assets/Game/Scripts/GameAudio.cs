using UnityEngine;

public enum Sfx { Peck, Throw, Splat, Steal, Bank, Unmask, Oops, Click, Finish }

/// <summary>
/// All sound, synthesised at start-up, so there are no audio files to license. The music is an original
/// music-box waltz written for this game.
/// </summary>
public class GameAudio : MonoBehaviour
{
    const int Rate = 44100;
    static GameAudio instance;

    AudioSource music, wind, ui;
    AudioSource[] world;
    AudioClip[] clips;
    int next;

    public static float MusicVolume
    {
        get => PlayerPrefs.GetFloat("vol.music", 0.6f);
        set { PlayerPrefs.SetFloat("vol.music", value); if (instance != null) instance.ApplyVolumes(); }
    }

    public static float SfxVolume
    {
        get => PlayerPrefs.GetFloat("vol.sfx", 0.8f);
        set { PlayerPrefs.SetFloat("vol.sfx", value); if (instance != null) instance.ApplyVolumes(); }
    }

    void Awake()
    {
        instance = this;
        clips = new AudioClip[System.Enum.GetValues(typeof(Sfx)).Length];
        clips[(int)Sfx.Peck] = Make("Peck", 0.05f, (t, n) => Mathf.Sin(t * 2200f * Tau) * Mathf.Exp(-t * 90f) * 0.5f + n * Mathf.Exp(-t * 160f) * 0.4f);
        clips[(int)Sfx.Throw] = Make("Throw", 0.22f, (t, n) => n * Mathf.Exp(-t * 14f) * 0.35f + Mathf.Sin((520f - 1300f * t) * t * Tau) * Mathf.Exp(-t * 16f) * 0.5f);
        clips[(int)Sfx.Splat] = Make("Splat", 0.25f, (t, n) => n * Mathf.Exp(-t * 26f) * 0.7f + Mathf.Sin(120f * t * Tau) * Mathf.Exp(-t * 22f) * 0.6f);
        clips[(int)Sfx.Steal] = Make("Steal", 0.12f, (t, n) => Mathf.Sin((880f + 2400f * t) * t * Tau) * Mathf.Exp(-t * 16f) * 0.5f);
        clips[(int)Sfx.Bank] = Notes("Bank", 0.11f, 659f, 784f, 988f, 1319f);
        clips[(int)Sfx.Unmask] = Notes("Unmask", 0.1f, 523f, 784f, 1047f);
        clips[(int)Sfx.Oops] = Notes("Oops", 0.16f, 392f, 330f, 262f);
        clips[(int)Sfx.Click] = Make("Click", 0.03f, (t, n) => n * Mathf.Exp(-t * 180f) * 0.4f);
        clips[(int)Sfx.Finish] = Notes("Finish", 0.17f, 523f, 659f, 784f, 1047f, 1319f);

        music = Source("Music", true);
        music.clip = MusicBox();
        wind = Source("Wind", true);
        wind.clip = Wind();
        ui = Source("UI", false);
        world = new AudioSource[8];
        for (int i = 0; i < world.Length; i++)
        {
            world[i] = Source("World" + i, false);
            world[i].spatialBlend = 1f;
            world[i].minDistance = 3f;
            world[i].maxDistance = 22f;
            world[i].rolloffMode = AudioRolloffMode.Linear;
        }
        ApplyVolumes();
        music.Play();
        wind.Play();
    }

    void ApplyVolumes()
    {
        music.volume = MusicVolume * 0.45f;
        wind.volume = SfxVolume * 0.18f;
        ui.volume = SfxVolume * 0.7f;
        foreach (AudioSource s in world) s.volume = SfxVolume;
    }

    public static void Play(Sfx sfx)
    {
        if (instance != null) instance.ui.PlayOneShot(instance.clips[(int)sfx]);
    }

    public static void Play(Sfx sfx, Vector3 at)
    {
        if (instance == null) return;
        AudioSource s = instance.world[instance.next++ % instance.world.Length];
        s.transform.position = at;
        s.pitch = Random.Range(0.92f, 1.08f);
        s.clip = instance.clips[(int)sfx];
        s.Play();
    }

    AudioSource Source(string label, bool loop)
    {
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        AudioSource s = go.AddComponent<AudioSource>();
        s.loop = loop;
        s.playOnAwake = false;
        return s;
    }

    const float Tau = Mathf.PI * 2f;

    delegate float Wave(float t, float noise);

    static AudioClip Make(string label, float seconds, Wave wave)
    {
        var rng = new System.Random(label.Length * 31 + label[0]);
        var data = new float[(int)(seconds * Rate)];
        for (int i = 0; i < data.Length; i++)
        {
            float edge = Mathf.Min(1f, Mathf.Min(i, data.Length - 1 - i) / (0.004f * Rate));
            data[i] = Mathf.Clamp(wave((float)i / Rate, (float)rng.NextDouble() * 2f - 1f) * edge, -1f, 1f);
        }
        return Clip(label, data);
    }

    static AudioClip Notes(string label, float gap, params float[] hz)
    {
        var data = new float[(int)((gap * hz.Length + 0.5f) * Rate)];
        for (int i = 0; i < hz.Length; i++) Chime(data, gap * i, hz[i], 0.34f, 7f, false);
        return Clip(label, data);
    }

    static void Chime(float[] data, float start, float hz, float gain, float decay, bool wrap)
    {
        int from = (int)(start * Rate), length = (int)(Mathf.Min(4.5f / decay, 2.5f) * Rate);
        for (int i = 0; i < length; i++)
        {
            int at = from + i;
            if (at >= data.Length) { if (!wrap) return; at %= data.Length; }
            float t = (float)i / Rate;
            float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * decay) * Mathf.Min(1f, (length - i) / (0.02f * Rate));
            data[at] += gain * env * (Mathf.Sin(hz * t * Tau) + 0.35f * Mathf.Sin(hz * 3.01f * t * Tau) * Mathf.Exp(-t * 9f));
        }
    }

    /// <summary>Sixteen bars in 3/4 over D - Bm - G - A, melody in scale steps above D. 0 is a rest.</summary>
    static AudioClip MusicBox()
    {
        const float beat = 0.46f;
        int[] scale = { 0, 2, 4, 5, 7, 9, 11 };
        int[] melody =
        {
            5, 0, 8,  7, 5, 0,  6, 4, 2,  5, 0, 0,   3, 5, 7,  9, 0, 7,  8, 6, 4,  5, 0, 2,
            10, 0, 8, 9, 7, 5,  6, 8, 0,  9, 7, 0,   5, 3, 0,  4, 6, 8,  7, 0, 6,  8, 0, 0,
        };
        int[] roots = { 0, 9, 5, 7 };
        bool[] minor = { false, true, false, false };
        var data = new float[(int)(melody.Length * beat * Rate)];
        for (int i = 0; i < melody.Length; i++)
        {
            int bar = i / 3 % 4, pulse = i % 3;
            int root = roots[bar] - (roots[bar] > 6 ? 12 : 0);
            int semis = pulse == 0 ? root : pulse == 1 ? root + (minor[bar] ? 3 : 4) + 12 : root + 19;
            Chime(data, i * beat, 146.83f * Mathf.Pow(2f, semis / 12f), pulse == 0 ? 0.16f : 0.08f, 2.6f, true);
            if (melody[i] == 0) continue;
            int step = melody[i] - 1;
            Chime(data, i * beat, 587.33f * Mathf.Pow(2f, (scale[step % 7] + 12 * (step / 7)) / 12f), 0.2f, 2.8f, true);
        }
        return Clip("MarketWaltz", data);
    }

    static AudioClip Wind()
    {
        var rng = new System.Random(12);
        int length = Rate * 8, fade = Rate;
        var raw = new float[length + fade];
        float low = 0f;
        for (int i = 0; i < raw.Length; i++)
        {
            low += ((float)rng.NextDouble() * 2f - 1f - low) * 0.02f;
            raw[i] = low * 4f * (0.7f + 0.3f * Mathf.Sin(i / (float)Rate * Tau / 4f));
        }
        var data = new float[length];
        for (int i = 0; i < length; i++)
        {
            float k = i < fade ? (float)i / fade : 1f;
            data[i] = Mathf.Clamp(raw[i] * k + (i < fade ? raw[length + i] * (1f - k) : 0f), -1f, 1f);
        }
        return Clip("Wind", data);
    }

    static AudioClip Clip(string label, float[] data)
    {
        AudioClip c = AudioClip.Create(label, data.Length, 1, Rate, false);
        c.SetData(data, 0);
        return c;
    }
}
