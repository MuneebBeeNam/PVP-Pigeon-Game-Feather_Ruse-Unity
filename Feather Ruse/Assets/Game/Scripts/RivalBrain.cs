using UnityEngine;

public enum BotLevel : byte { Easy, Normal, Hard }

/// <summary>
/// A computer rival. It plays by the same rules as a person: it only goes after pigeons it can see holding a gun, or
/// one that has just shot it, so hiding works against it. It hides too, blending in with the flock when it is hurt or bored.
/// </summary>
public class RivalBrain : TravellingBrain
{
    /// <summary>What a level changes. Damage and health are the same for everyone.</summary>
    class Skill
    {
        public float Sight;             // metres it notices a gun from
        public float React;             // seconds from seeing to shooting
        public float Error, Turn;       // degrees off target, and how fast it can swing round
        public float Pace;              // how much slower than the gun it fires
        public float Settle;            // seconds between moves in a fight
        public float Hide, HideBelow;   // chance of blending in when idle, and the health it runs away at
        public float Fetch;             // chance of going for a better gun
    }

    static readonly Skill[] skills =
    {
        new() { Sight = 26f, React = 1.4f, Error = 6.5f, Turn = 120f, Pace = 3f, Settle = 3.5f, Hide = 0.2f, HideBelow = 0f, Fetch = 0.15f },
        new() { Sight = 36f, React = 0.9f, Error = 3.5f, Turn = 200f, Pace = 2f, Settle = 2.4f, Hide = 0.35f, HideBelow = 30f, Fetch = 0.35f },
        new() { Sight = 55f, React = 0.5f, Error = 2.3f, Turn = 320f, Pace = 1.4f, Settle = 1.3f, Hide = 0.3f, HideBelow = 40f, Fetch = 0.7f },
    };

    enum Mood { Hunt, Blend, Fight }

    readonly Arsenal gear;
    readonly Skill skill;
    readonly FlockBrain disguise = new();
    readonly float seed = Random.value * 100f;
    Mood mood = Mood.Blend;
    float moodUntil = Time.time + Random.Range(1.5f, 5f), lookAt, seenFor, lostAt, grudgeUntil, moveAt, fireAt, wait, yaw, pitch;
    bool travelling, inSight;
    Bird target, grudge;

    public RivalBrain(Arsenal gear, BotLevel level)
    {
        this.gear = gear;
        skill = skills[(int)level];
    }

    public override void Tick(Bird bird, float dt)
    {
        if (MapRoot.Current == null) return;
        gear.Tick();
        lookAt -= dt;
        if (lookAt <= 0f) { lookAt = 0.2f; Look(bird); }

        switch (mood)
        {
            case Mood.Fight: Fight(bird, dt); break;
            case Mood.Blend: Blend(bird, dt); break;
            default: Hunt(bird, dt); break;
        }
        if (bird.Armed.Value != gear.Held) bird.Armed.Value = gear.Held;
        if (gear.Held == Weapon.None) return;
        bird.Input.Aiming = true;
        bird.Input.Yaw = yaw;
        bird.Input.Pitch = pitch;
    }

    public override void OnHurt(Bird bird, Vector3 from, Bird by)
    {
        if (by != null && by != bird)
        {
            grudge = by;
            grudgeUntil = Time.time + 4f;
        }
        if (bird.Health < skill.HideBelow && (mood == Mood.Fight || mood == Mood.Hunt)) { RunAndHide(bird, from); return; }
        if (mood == Mood.Blend && travelling) return; // already getting away
        mood = Mood.Hunt;
        moodUntil = Time.time + 8f;
        lookAt = 0f;
    }

    /// <summary>In disguise it jumps at noises like the rest of the flock.</summary>
    public override void Scare(Bird bird, Vector3 from)
    {
        if (mood == Mood.Blend && !travelling) disguise.Scare(bird, from);
    }

    // ------------------------------------------------------------ choosing what to do

    static bool CanSee(Vector3 from, Bird other) => !Physics.Linecast(from, other.Centre, Layers.Solid);

    void Look(Bird bird)
    {
        Bird best = null;
        float bestDistance = skill.Sight;
        foreach (Bird b in Bird.All)
        {
            if (b == bird || b.Out.Value) continue;
            bool known = b == grudge && Time.time < grudgeUntil;
            if (b.Armed.Value == Weapon.None && !known) continue;
            float d = Vector3.Distance(b.Centre, bird.Centre) - (known ? 12f : 0f) - (b == target ? 5f : 0f);
            if (d < bestDistance && CanSee(bird.GunPoint, b)) { bestDistance = d; best = b; }
        }
        inSight = best != null;
        if (best != null)
        {
            if (best != target) seenFor = 0f;
            target = best;
            lostAt = Time.time;
            // Hiding or running away comes first, unless somebody knows who it is anyway.
            if (mood == Mood.Hunt || mood == Mood.Blend && !travelling && bird.Health > skill.HideBelow && bestDistance < skill.Sight * 0.6f) mood = Mood.Fight;
        }
        else if (target != null && (target.Out.Value || Time.time - lostAt > 2.5f))
        {
            target = null;
            if (mood == Mood.Fight) Rest(bird);
        }
    }

    /// <summary>Nothing to shoot at: go looking with the gun out, or put it away and be a pigeon for a while.</summary>
    void Rest(Bird bird)
    {
        travelling = false;
        wait = Random.Range(0.3f, 1.5f);
        bool hide = Random.value < skill.Hide;
        mood = hide ? Mood.Blend : Mood.Hunt;
        moodUntil = Time.time + (hide ? Random.Range(6f, 14f) : Random.Range(9f, 18f));
        if (hide) gear.Select(Weapon.None);
    }

    void RunAndHide(Bird bird, Vector3 from)
    {
        mood = Mood.Blend;
        moodUntil = Time.time + Random.Range(9f, 15f);
        target = null;
        gear.Select(Weapon.None);
        Vector3 best = MapRoot.Current.RandomSpot();
        float bestScore = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 spot = MapRoot.Current.RandomSpot();
            float score = Mathf.Min(30f, Vector3.Distance(spot, from)) - 0.4f * Vector3.Distance(spot, bird.transform.position)
                + (Physics.Linecast(from, spot + Vector3.up, Layers.Solid) ? 15f : 0f);
            if (score > bestScore) { bestScore = score; best = spot; }
        }
        Go(bird, best, true);
        travelling = true;
    }

    void Blend(Bird bird, float dt)
    {
        if (gear.Held != Weapon.None) gear.Select(Weapon.None);
        if (travelling) travelling = !Travel(bird, dt);
        else disguise.Tick(bird, dt);
        if (Time.time < moodUntil || travelling) return;
        mood = Mood.Hunt;
        moodUntil = Time.time + Random.Range(9f, 18f);
    }

    void Hunt(Bird bird, float dt)
    {
        if (gear.Held == Weapon.None) gear.Select(gear.Last);
        if (Time.time > moodUntil && !travelling) { Rest(bird); return; }
        if (travelling)
        {
            travelling = !Travel(bird, dt);
            if (!travelling) wait = Random.Range(0.4f, 2.2f);
        }
        else
        {
            bird.Input = default;
            wait -= dt;
            if (wait <= 0f)
            {
                Go(bird, NextStop(), true);
                travelling = true;
            }
        }
        // Look where it is going, and around while it waits.
        Vector3 way = bird.Input.Move;
        float want = way.sqrMagnitude > 0.05f ? Quaternion.LookRotation(way).eulerAngles.y : yaw + (Mathf.PerlinNoise(seed, Time.time * 0.3f) - 0.5f) * 160f * dt;
        yaw = Mathf.MoveTowardsAngle(yaw, want, skill.Turn * dt);
        pitch = Mathf.MoveTowards(pitch, 0f, 60f * dt);
    }

    Vector3 NextStop()
    {
        PadSpot[] pads = MapRoot.Current.pads;
        if (pads.Length > 0 && Random.value < skill.Fetch)
        {
            int i = Random.Range(0, pads.Length);
            if (Combat.Instance.PadIsUp(i) && gear.Total(pads[i].weapon) == 0) return pads[i].position;
        }
        return Random.value < 0.6f ? MapRoot.Current.RandomSpot() : RandomPerch();
    }

    // ------------------------------------------------------------ fighting

    void Fight(Bird bird, float dt)
    {
        if (target == null) { Rest(bird); return; }
        float distance = Vector3.Distance(target.Centre, bird.Centre);
        Weapon best = distance > 20f && gear.Has(Weapon.Sniper) ? Weapon.Sniper
            : distance is > 7f and < 32f && gear.Has(Weapon.Rocket) ? Weapon.Rocket : Weapon.Pistol;
        if (gear.Held == Weapon.None || gear.CanFire && gear.Held != best) gear.Select(best);

        // Keep moving: hop between places with a view of the target.
        if (travelling) travelling = !Travel(bird, dt);
        else bird.Input = default;
        moveAt -= dt;
        if (moveAt <= 0f)
        {
            moveAt = skill.Settle * Random.Range(0.7f, 1.6f);
            if (!travelling)
            {
                Go(bird, Vantage(bird), true);
                travelling = true;
            }
        }

        // Swing the gun round. The aim wanders by an amount that depends on the level.
        Vector3 gun = bird.GunPoint, aim = target.Centre;
        WeaponSpec spec = Weapons.Of(gear.Held);
        if (gear.Held == Weapon.Rocket) aim += target.Motion.Velocity * (distance / Weapons.RocketSpeed) + Vector3.down * 0.3f;
        Vector3 way = aim - gun;
        float wander = skill.Error * (gear.Held == Weapon.Sniper ? 0.45f : 1f);
        float offX = (Mathf.PerlinNoise(seed, Time.time * 1.3f) - 0.5f) * 3f * wander, offY = (Mathf.PerlinNoise(Time.time * 1.3f, seed) - 0.5f) * 2f * wander;
        Vector3 angles = Quaternion.LookRotation(way).eulerAngles;
        yaw = Mathf.MoveTowardsAngle(yaw, angles.y + offX, skill.Turn * dt);
        pitch = Mathf.MoveTowards(pitch, -Mathf.DeltaAngle(0f, angles.x) + offY, skill.Turn * dt);

        if (inSight) seenFor += dt; else seenFor = Mathf.Min(seenFor, skill.React * 0.5f);
        if (!inSight || seenFor < skill.React || Time.time < fireAt || MatchManager.Instance.State.Value != MatchState.Playing) return;
        Vector3 direction = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
        if (distance > spec.Range || Vector3.Angle(direction, way) > 3f + wander * 1.5f || !gear.TryFire()) return;
        fireAt = Time.time + spec.Interval * skill.Pace * Random.Range(0.8f, 1.5f) + (Random.value < 0.18f ? 0.5f * skill.Pace : 0f);
        Combat.Instance.Fire(bird, MatchManager.Instance.AgentOf(bird), gear.Held, Combat.Scatter(direction, wander * 0.35f), 0f);
    }

    /// <summary>Somewhere near by, at a good distance, that can see the target.</summary>
    Vector3 Vantage(Bird bird)
    {
        Vector3 to = bird.transform.position;
        float bestScore = float.MinValue, ideal = gear.Held == Weapon.Sniper ? 30f : 12f;
        for (int i = 0; i < 7; i++)
        {
            Vector3 spot = Random.value < 0.7f ? MapRoot.Current.RandomSpot() : RandomPerch();
            float away = Vector3.Distance(spot, target.Centre);
            float score = -Mathf.Abs(away - ideal) - 0.5f * Vector3.Distance(spot, bird.transform.position)
                - (Physics.Linecast(spot + Vector3.up * 0.8f, target.Centre, Layers.Solid) ? 14f : 0f) + Random.Range(0f, 5f);
            if (score > bestScore) { bestScore = score; to = spot; }
        }
        return to;
    }
}
