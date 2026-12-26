using System.Collections.Generic;
using UnityEngine;

/// <summary>What a bird looks like at one moment. Live birds and replayed ones are drawn from the same thing.</summary>
public struct BirdLook
{
    public Vector3 Position;
    public float Yaw;
    public BirdMotion Motion;
    public Weapon Gun;
    public bool Out, Unseen;

    public Quaternion Rotation => Quaternion.Euler(0f, Yaw, 0f);
    public Vector3 Centre => Position + Vector3.up * 0.5f;
    public Vector3 GunPoint => Position + Vector3.up * 0.85f;
}

/// <summary>
/// Shows a knocked out player their last seconds through the eyes of whoever got them. Every machine remembers what it has
/// just drawn, so nothing extra is sent and it only ever shows the past. The match itself carries on underneath:
/// birds are drawn from the recording while <see cref="Playing"/>, and live effects stay quiet.
/// </summary>
[DefaultExecutionOrder(-20)]
public class Replay : MonoBehaviour
{
    const float Pause = 0.9f, Before = 4.2f, After = 0.8f, Step = 1f / 40f;
    /// <summary>From being knocked out to the end of the replay.</summary>
    public const float Total = Pause + Before + After;

    class Frame
    {
        public float time = -100f;
        public readonly BirdLook[] looks = new BirdLook[FlockSync.MaxBirds];
    }

    enum Kind { Shot, Rocket, Blast }

    struct Happening
    {
        public float time;
        public Kind kind;
        public int by, victim;
        public Weapon gun;
        public Vector3 from, to; // for a rocket, to is its direction
        public bool stopped;
    }

    class Flying { public GameObject view; public Vector3 at, direction; public float age; }

    static Replay instance;

    readonly Frame[] frames = new Frame[(int)((Total + 1f) / Step)];
    readonly List<Happening> happened = new();
    readonly List<Flying> rockets = new();
    readonly bool[] wasOut = new bool[FlockSync.MaxBirds];
    int newest, next, killer, victim;
    float recordAt, startAt = -1f, knockedAt, clock, mix;
    Weapon gun;
    Frame a, b;
    bool drawing;

    public static bool Playing { get; private set; }
    /// <summary>Knocked out, and the replay is about to start.</summary>
    public static bool Coming => instance != null && instance.startAt > 0f && !Playing;
    /// <summary>What happens live should not be seen or heard now.</summary>
    public static bool Muted => Playing && !instance.drawing;
    public static float Progress => Playing ? Mathf.Clamp01((instance.clock - instance.knockedAt + Before) / (Before + After)) : 0f;
    public static BirdLook Killer => instance.Look(instance.killer);
    public static BirdLook Victim => instance.Look(instance.victim);
    /// <summary>The attacker is looking through the sniper's scope.</summary>
    public static bool Scoped { get; private set; }

    public static BirdLook Of(Bird bird) => instance.Look(bird.Slot.Value);

    void Awake()
    {
        instance = this;
        Playing = Scoped = false;
        for (int i = 0; i < frames.Length; i++) frames[i] = new Frame();
    }

    // ------------------------------------------------------------ remembering

    static void Add(Happening h)
    {
        if (instance == null) return;
        h.time = Time.time;
        instance.happened.Add(h);
    }

    public static void SawShot(Bird by, Weapon w, Shot shot) => Add(new Happening
        { kind = Kind.Shot, by = by.Slot.Value, gun = w, to = shot.End, stopped = shot.Stopped, victim = shot.Victim != null ? shot.Victim.Slot.Value : -1 });
    public static void SawRocket(Bird by, Vector3 from, Vector3 direction) => Add(new Happening { kind = Kind.Rocket, by = by.Slot.Value, gun = Weapon.Rocket, from = from, to = direction });
    public static void SawBlast(Vector3 at) => Add(new Happening { kind = Kind.Blast, to = at });

    void Record()
    {
        if (Time.time < recordAt) return;
        recordAt = Time.time + Step * 0.95f;
        newest = (newest + 1) % frames.Length;
        Frame f = frames[newest];
        f.time = Time.time;
        for (int i = 0; i < f.looks.Length; i++)
        {
            Bird bird = Bird.BySlot(i);
            f.looks[i] = bird != null ? bird.Look : new BirdLook { Out = true };
        }
        int old = happened.FindIndex(h => h.time > Time.time - Total - 1f);
        if (old > 0 && !Playing) happened.RemoveRange(0, old);
    }

    // ------------------------------------------------------------ playing back

    /// <summary>The player on this machine has just been knocked out.</summary>
    public static void Begin(int killer, int victim, Weapon gun)
    {
        if (instance == null) return;
        Stop();
        instance.killer = killer;
        instance.victim = victim;
        instance.gun = gun;
        instance.knockedAt = Time.time;
        instance.startAt = Time.time + Pause;
    }

    public static void Stop()
    {
        if (instance == null) return;
        instance.startAt = -1f;
        if (!Playing) return;
        foreach (Flying r in instance.rockets) if (r.view != null) Destroy(r.view);
        instance.rockets.Clear();
        Playing = Scoped = false;
        Effects.Clear();
    }

    void LateUpdate()
    {
        PlayerAgent me = PlayerAgent.Local;
        if (me == null || MatchManager.Instance == null) { Stop(); return; }
        Record();
        if (startAt < 0f || Time.time < startAt) return;
        if (me.Bird != null || MatchManager.Instance.State.Value == MatchState.Ended) { Stop(); return; }
        clock = knockedAt - Before + Time.time - startAt;
        if (clock > knockedAt + After) { Stop(); return; }
        Find();
        if (!Playing)
        {
            Playing = true;
            Effects.Clear();
            next = happened.FindIndex(h => h.time >= clock);
            if (next < 0) next = happened.Count;
            for (int i = 0; i < wasOut.Length; i++) wasOut[i] = Look(i).Out;
        }
        Scoped = gun == Weapon.Sniper && Look(killer).Gun == Weapon.Sniper
            && happened.Exists(h => h.by == killer && h.gun == Weapon.Sniper && h.time > clock - 0.35f && h.time < clock + 1.5f);
        drawing = true;
        for (; next < happened.Count && happened[next].time <= clock; next++) Show(happened[next]);
        MoveRockets(Time.deltaTime);
        for (int i = 0; i < wasOut.Length; i++)
        {
            BirdLook look = Look(i);
            if (look.Out && !wasOut[i]) Effects.KnockOut(Look(i, a).Centre);
            wasOut[i] = look.Out;
        }
        drawing = false;
    }

    /// <summary>The two remembered moments on either side of the clock.</summary>
    void Find()
    {
        int at = newest;
        for (int i = 1; i < frames.Length - 1 && frames[at].time > clock; i++) at = (at + frames.Length - 1) % frames.Length;
        a = frames[at];
        b = at == newest ? a : frames[(at + 1) % frames.Length];
        mix = b.time > a.time ? Mathf.Clamp01((clock - a.time) / (b.time - a.time)) : 0f;
    }

    static BirdLook Look(int slot, Frame f) => f.looks[slot];

    BirdLook Look(int slot)
    {
        BirdLook now = a.looks[slot], then = b.looks[slot];
        if (!now.Out && !then.Out && (then.Position - now.Position).sqrMagnitude < 4f)
        {
            now.Position = Vector3.Lerp(now.Position, then.Position, mix);
            now.Yaw = Mathf.LerpAngle(now.Yaw, then.Yaw, mix);
            now.Motion.Pitch = Mathf.Lerp(now.Motion.Pitch, then.Motion.Pitch, mix);
        }
        now.Unseen = Scoped && slot == killer;
        return now;
    }

    void Show(Happening h)
    {
        Bird by = h.kind == Kind.Blast ? null : Bird.BySlot(h.by);
        switch (h.kind)
        {
            case Kind.Shot:
                if (by != null) by.ShowFired(h.gun, h.to);
                if (h.victim >= 0) Effects.Puff(h.to);
                else if (h.stopped) Effects.Impact(h.to, (Look(h.by).GunPoint - h.to).normalized);
                break;
            case Kind.Rocket:
                if (by != null) by.ShowFired(Weapon.Rocket, h.from + h.to);
                rockets.Add(new Flying { at = h.from, direction = h.to, view = Effects.NewRocket(h.from, h.to) });
                break;
            default:
                Flying nearest = null;
                foreach (Flying r in rockets) if (nearest == null || (r.at - h.to).sqrMagnitude < (nearest.at - h.to).sqrMagnitude) nearest = r;
                if (nearest != null) { if (nearest.view != null) Destroy(nearest.view); rockets.Remove(nearest); }
                Effects.Explode(h.to);
                PlayerControls.Instance.Shake(h.to, 0.7f, 22f);
                break;
        }
    }

    void MoveRockets(float dt)
    {
        for (int i = rockets.Count - 1; i >= 0; i--)
        {
            Flying r = rockets[i];
            r.age += dt;
            r.at += r.direction * (Weapons.RocketSpeed * dt);
            if (r.view != null) r.view.transform.position = r.at;
            Effects.Trail(r.at - r.direction * 0.3f, dt);
            if (r.age < 5f) continue;
            if (r.view != null) Destroy(r.view);
            rockets.RemoveAt(i);
        }
    }
}
