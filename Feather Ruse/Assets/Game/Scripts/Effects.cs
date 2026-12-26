using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Feathers, smoke, flashes, sparks and tracers. A handful of particle systems shared by everything, set up in code.
/// </summary>
public class Effects : MonoBehaviour
{
    [SerializeField] Material feather, smoke, fire, flash, glow;
    [SerializeField] GameObject rocketPrefab;

    static Effects instance;
    static bool Off => instance == null || Replay.Muted;
    ParticleSystem feathers, puffs, flames, flashes, sparks, tracers;
    float trailDue;

    static readonly Color[] plumage =
    {
        new(0.93f, 0.94f, 0.96f), new(0.72f, 0.76f, 0.82f), new(0.42f, 0.48f, 0.58f), new(0.2f, 0.22f, 0.27f),
    };

    void Awake()
    {
        instance = this;
        feathers = Make("Feathers", feather, 260, 0.32f);
        ParticleSystem.LimitVelocityOverLifetimeModule air = feathers.limitVelocityOverLifetime;
        air.enabled = true;
        air.drag = 3.2f;
        air.multiplyDragByParticleSize = false;
        ParticleSystem.RotationOverLifetimeModule spin = feathers.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-3.5f, 3.5f);
        ParticleSystem.NoiseModule drift = feathers.noise;
        drift.enabled = true;
        drift.strength = 0.5f;
        drift.frequency = 0.6f;
        drift.quality = ParticleSystemNoiseQuality.Low;
        Fade(feathers, 0.7f);

        puffs = Billow("Smoke", smoke, 220);
        flames = Billow("Fire", fire, 60);
        flames.GetComponent<ParticleSystemRenderer>().sortingOrder = 1; // in front of its own smoke
        flashes = Make("Flashes", flash, 40, 0f);
        sparks = Make("Sparks", glow, 160, 0.9f);
        Stretch(sparks, 0.03f, 1.5f);
        tracers = Make("Tracers", glow, 60, 0f);
        Stretch(tracers, 0f, 60f);
    }

    /// <summary>Clouds that swell and slow down: smoke, dust and fire.</summary>
    ParticleSystem Billow(string label, Material material, int most)
    {
        ParticleSystem ps = Make(label, material, most, -0.03f);
        ParticleSystem.TextureSheetAnimationModule sheet = ps.textureSheetAnimation;
        sheet.enabled = true;
        sheet.numTilesX = sheet.numTilesY = 2;
        sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
        sheet.frameOverTime = 0f;
        ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
        grow.enabled = true;
        grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f, 0f, 2.2f), new Keyframe(1f, 1f, 0.2f, 0f)));
        ParticleSystem.LimitVelocityOverLifetimeModule slow = ps.limitVelocityOverLifetime;
        slow.enabled = true;
        slow.drag = 2.5f;
        slow.multiplyDragByParticleSize = false;
        Fade(ps, 0.1f);
        return ps;
    }

    ParticleSystem Make(string label, Material material, int most, float gravity)
    {
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop();
        ParticleSystem.MainModule main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = most;
        main.gravityModifier = gravity;
        main.playOnAwake = false;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.maxParticleSize = 3f;
        ps.Play();
        return ps;
    }

    static void Stretch(ParticleSystem ps, float bySpeed, float length)
    {
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = bySpeed;
        r.lengthScale = length;
    }

    static void Fade(ParticleSystem ps, float from)
    {
        ParticleSystem.ColorOverLifetimeModule c = ps.colorOverLifetime;
        c.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f) }, new[] { new GradientAlphaKey(1f, from), new GradientAlphaKey(0f, 1f) });
        c.color = g;
    }

    /// <summary>Particles are unlit, so tint them with the light of the current map.</summary>
    static Color Lit(Color c)
    {
        var up = new[] { Vector3.up };
        var light = new Color[1];
        RenderSettings.ambientProbe.Evaluate(up, light);
        // A hint of its colour is enough, or feathers under a blue sky turn blue.
        Color l = Color.Lerp(light[0], Color.white * light[0].grayscale, 0.55f) * 0.9f + Color.white * 0.4f;
        return new Color(Mathf.Min(1f, c.r * l.r), Mathf.Min(1f, c.g * l.g), Mathf.Min(1f, c.b * l.b), c.a);
    }

    static void Emit(ParticleSystem ps, Vector3 at, Vector3 velocity, float size, float life, Color color, float turn = 0f)
    {
        var p = new ParticleSystem.EmitParams { position = at, velocity = velocity, startSize = size, startLifetime = life, startColor = color, rotation = turn };
        p.applyShapeToPosition = false;
        ps.Emit(p, 1);
    }

    static float R(float a, float b) => Random.Range(a, b);

    void Feathers(Vector3 at, int count, float speed, float size)
    {
        for (int i = 0; i < count; i++)
        {
            // Mostly pale, with a few dark flight feathers.
            Color c = Lit(plumage[Mathf.Min(3, (int)(Random.value * Random.value * 4.6f))]);
            Emit(feathers, at + Random.insideUnitSphere * 0.2f, Random.onUnitSphere * R(speed * 0.3f, speed) + Vector3.up * speed * 0.3f, size * R(0.6f, 1.25f), R(1.3f, 3.2f), c, R(0f, 360f));
        }
    }

    void Smoke(Vector3 at, Vector3 velocity, float size, float life, float shade, float alpha) =>
        Emit(puffs, at, velocity, size, life, Lit(new Color(shade, shade, shade * 1.02f, alpha)), R(0f, 360f));

    // ------------------------------------------------------------ what the game asks for

    /// <summary>Wipe everything, for a cut to another moment.</summary>
    public static void Clear()
    {
        if (instance == null) return;
        foreach (ParticleSystem ps in instance.GetComponentsInChildren<ParticleSystem>()) ps.Clear();
    }

    /// <summary>A pigeon was hit but is still up.</summary>
    public static void Puff(Vector3 at)
    {
        if (Off) return;
        instance.Feathers(at, 5, 3f, 0.17f);
        GameAudio.Play(Sfx.BodyHit, at);
    }

    public static void KnockOut(Vector3 at)
    {
        if (Off) return;
        instance.Feathers(at, 42, 7.5f, 0.27f);
        for (int i = 0; i < 5; i++) instance.Smoke(at + Random.insideUnitSphere * 0.25f, Random.insideUnitSphere * 1.2f, R(0.9f, 1.4f), R(0.5f, 0.9f), 0.95f, 0.55f);
        GameAudio.Play(Sfx.Knockout, at);
        GameAudio.Play(Sfx.Flutter, at);
    }

    /// <summary>A bullet struck a wall. back points at the shooter.</summary>
    public static void Impact(Vector3 at, Vector3 back)
    {
        if (Off) return;
        for (int i = 0; i < 2; i++) instance.Smoke(at + back * 0.05f, back * R(0.4f, 1.4f) + Random.insideUnitSphere * 0.5f, R(0.35f, 0.6f), R(0.35f, 0.7f), 0.75f, 0.6f);
        for (int i = 0; i < 5; i++)
            Emit(instance.sparks, at, (back + Random.insideUnitSphere * 0.9f) * R(3f, 8f), R(0.03f, 0.05f), R(0.1f, 0.25f), new Color(1f, 0.75f, 0.35f));
        GameAudio.Play(Sfx.Impact, at);
    }

    public static void Muzzle(Vector3 at, Vector3 forward, Weapon w)
    {
        if (Off) return;
        float size = w == Weapon.Pistol ? 0.5f : w == Weapon.Sniper ? 0.95f : 1.1f;
        Emit(instance.flashes, at + forward * size * 0.18f, Vector3.zero, size, 0.05f, Color.white, R(0f, 360f));
        int count = w == Weapon.Pistol ? 1 : 3;
        for (int i = 0; i < count; i++) instance.Smoke(at + forward * 0.1f, forward * R(0.8f, 3f), R(0.3f, 0.5f) * count * 0.6f, R(0.35f, 0.7f), 0.85f, 0.35f);
        if (w != Weapon.Rocket) return;
        for (int i = 0; i < 7; i++) instance.Smoke(at - forward * 1.1f, -forward * R(2f, 7f) + Random.insideUnitSphere, R(0.7f, 1.3f), R(0.6f, 1.2f), 0.88f, 0.6f); // back blast
    }

    public static void Tracer(Vector3 from, Vector3 end, Weapon w)
    {
        if (Off) return;
        Vector3 way = end - from;
        float distance = way.magnitude, speed = w == Weapon.Sniper ? 320f : 190f;
        if (distance < 2f) return;
        Emit(instance.tracers, from, way / distance * speed, w == Weapon.Sniper ? 0.05f : 0.032f, distance / speed, new Color(1f, 0.86f, 0.55f, 0.9f));
        if (w != Weapon.Sniper) return;
        // A thin trail that gives the shooter away for a moment.
        for (float d = 1f; d < Mathf.Min(distance, 60f); d += 1.6f)
            instance.Smoke(from + way / distance * d, Random.insideUnitSphere * 0.12f, 0.2f, 0.9f, 0.95f, 0.22f);
    }

    public static GameObject NewRocket(Vector3 at, Vector3 direction)
    {
        if (Off) return null;
        GameObject rocket = Instantiate(instance.rocketPrefab, at, Quaternion.LookRotation(direction));
        GameAudio.AddMotor(rocket);
        return rocket;
    }

    /// <summary>Smoke and flame behind a rocket in flight.</summary>
    public static void Trail(Vector3 at, float dt)
    {
        if (Off) return;
        Emit(instance.flashes, at, Vector3.zero, 0.45f, 0.03f, new Color(1f, 0.8f, 0.6f), R(0f, 360f));
        instance.trailDue += dt * 45f;
        for (; instance.trailDue > 1f; instance.trailDue -= 1f)
            instance.Smoke(at + Random.insideUnitSphere * 0.06f, Random.insideUnitSphere * 0.4f, R(0.45f, 0.7f), R(0.7f, 1.2f), 0.9f, 0.5f);
    }

    public static void Explode(Vector3 at)
    {
        if (Off) return;
        for (int i = 0; i < 3; i++) Emit(instance.flashes, at + Random.insideUnitSphere * 0.4f, Vector3.zero, R(5f, 7f), R(0.08f, 0.14f), Color.white, R(0f, 360f));
        for (int i = 0; i < 18; i++)
            Emit(instance.flames, at + Random.insideUnitSphere * 0.6f, Random.onUnitSphere * R(3f, 9f) + Vector3.up, R(2f, 3.8f), R(0.3f, 0.6f), new Color(1f, R(0.24f, 0.46f), 0.05f, 0.75f), R(0f, 360f));
        for (int i = 0; i < 18; i++)
            instance.Smoke(at + Random.insideUnitSphere * 0.9f, Random.onUnitSphere * R(2.5f, 8f) + Vector3.up * 1.5f, R(2.2f, 4.2f), R(1f, 2.2f), R(0.35f, 0.62f), 0.6f);
        for (int i = 0; i < 22; i++)
            Emit(instance.sparks, at, Random.onUnitSphere * R(7f, 18f) + Vector3.up * 3f, R(0.04f, 0.09f), R(0.3f, 0.8f), new Color(1f, 0.7f, 0.3f));
        GameAudio.Play(Sfx.Explosion, at);
    }
}
