using UnityEngine;

/// <summary>Server-side steering for a bird that no human controls.</summary>
public interface IBirdBrain
{
    void Tick(Bird bird, float dt);
}

/// <summary>Shared travelling: walk or fly to a point, and give up when it takes too long.</summary>
public abstract class TravellingBrain : IBirdBrain
{
    protected const float Stroll = BirdFlight.WalkPush;

    protected Vector3 target;
    bool byAir, left, blocked, climbing;
    float since, stuck, look, dodge, bumped;
    Vector3 last;

    public abstract void Tick(Bird bird, float dt);

    /// <summary>The bird was hit. by is null when nobody in particular did it.</summary>
    public virtual void OnHurt(Bird bird, Vector3 from, Bird by) { }

    /// <summary>A shot or a blast close by.</summary>
    public virtual void Scare(Bird bird, Vector3 from) { }

    protected void Go(Bird bird, Vector3 to, bool fly)
    {
        target = to;
        byAir = fly;
        left = blocked = climbing = false;
        since = stuck = look = dodge = bumped = 0f;
        last = bird.transform.position;
    }

    /// <summary>True on arrival, or after giving up.</summary>
    protected bool Travel(Bird bird, float dt)
    {
        since += dt;
        Vector3 at = bird.transform.position, to = target - at;
        float height = to.y;
        to.y = 0f;
        float distance = to.magnitude;
        Vector3 way = distance > 0.01f ? to / distance : Vector3.zero;
        BirdMode mode = bird.Motion.Mode;
        bird.Input = default;

        if (!byAir)
        {
            stuck = (at - last).magnitude < BirdFlight.WalkSpeed * 0.3f * dt ? stuck + dt : 0f;
            last = at;
            if (distance < 0.4f || stuck > 0.6f || since > 8f || mode == BirdMode.Air) return true;
            bird.Input.Move = way * Stroll;
            return false;
        }

        if (mode != BirdMode.Air)
        {
            if (left) return true;
            bird.Input.Flap = since > 0.05f; // the wing beat has to start fresh
            return false;
        }
        left = true;
        if (since > 15f) return false; // lost: hang still and drop onto whatever is below

        // Look where it is going, and climb over or slip round whatever is in the way.
        look -= dt;
        if (look <= 0f)
        {
            look = 0.2f;
            blocked = distance > 2.5f && Physics.SphereCast(at + Vector3.up * 0.5f, 0.45f, way, out RaycastHit _, Mathf.Min(distance - 1.5f, 6f), Layers.Solid);
            if (blocked && since > 5f && dodge == 0f) dodge = Random.value < 0.5f ? -70f : 70f;
            if (!blocked) dodge = 0f;
        }
        float cruise = target.y + Mathf.Clamp(distance * 0.3f, 1.4f, 6f);
        if (at.y < cruise - 0.8f || blocked) climbing = true;
        if (at.y > cruise + 0.6f && !blocked) climbing = false;
        bool arriving = distance < 1.1f;

        // Beating its wings without rising means its head is under a ledge: back out from below it.
        stuck = climbing && !arriving && at.y - last.y < 0.5f * dt ? stuck + dt : 0f;
        last = at;
        if (stuck > 0.5f) bumped = 0.8f;
        if (bumped > 0f)
        {
            bumped -= dt;
            bird.Input.Move = -way * 0.6f;
            return false;
        }
        bird.Input.Flap = climbing && (!arriving || height > 0.2f);
        bird.Input.Move = arriving ? Vector3.zero : Quaternion.Euler(0f, dodge, 0f) * way * Mathf.Clamp(distance / 5f, 0.25f, 0.85f);
        return false;
    }

    /// <summary>Somewhere to stroll to on the same level.</summary>
    protected static bool FindStroll(Bird bird, out Vector3 to)
    {
        Vector3 at = bird.transform.position;
        for (int i = 0; i < 6; i++)
        {
            to = at + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(1.5f, 6f);
            if (Physics.Raycast(to + Vector3.up * 0.8f, Vector3.down, out RaycastHit hit, 1.4f, Layers.Solid) && hit.normal.y > 0.8f) return true;
        }
        to = at;
        return false;
    }

    protected static Vector3 RandomPerch()
    {
        MapRoot map = MapRoot.Current;
        for (int i = 0; i < 10 && map.perches.Length > 0; i++)
        {
            Perch p = map.perches[Random.Range(0, map.perches.Length)];
            Vector3 at = p.At(p.Length * Random.Range(0.08f, 0.92f));
            if (map.air.Contains(at)) return at;
        }
        return map.RandomSpot();
    }
}

/// <summary>
/// An ordinary pigeon. It strolls, pecks, flies between roofs and sits on the wires. Players hide among these,
/// so anything a player does without a gun has to look like something they do too.
/// </summary>
public class FlockBrain : TravellingBrain
{
    int pecksLeft;
    float calmUntil;
    bool travelling;
    float wait = Random.Range(0f, 3f);

    public override void Tick(Bird bird, float dt)
    {
        if (travelling)
        {
            if (!Travel(bird, dt)) return;
            travelling = false;
            bool sitting = bird.Motion.Mode == BirdMode.Perch;
            pecksLeft = sitting ? 0 : Random.Range(0, 4);
            wait = sitting ? Random.Range(4f, 14f) : Random.Range(0.4f, 1.8f);
        }
        bird.Input = default;
        wait -= dt;
        if (wait > 0f || MapRoot.Current == null) return;
        if (pecksLeft-- > 0)
        {
            bird.Peck();
            wait = Random.Range(0.6f, 1.4f);
            return;
        }
        float roll = Random.value;
        if (roll < 0.68f && bird.Motion.Mode == BirdMode.Ground && FindStroll(bird, out Vector3 to)) Go(bird, to, false);
        else Go(bird, roll < 0.85f ? MapRoot.Current.RandomSpot() : RandomPerch(), true);
        travelling = true;
    }

    /// <summary>A shot landed close by: usually fly off, sometimes sit tight.</summary>
    public override void Scare(Bird bird, Vector3 from)
    {
        if (Time.time < calmUntil) return;
        calmUntil = Time.time + Random.Range(3f, 6f);
        if (Random.value < 0.35f) return;
        Vector3 best = MapRoot.Current.RandomSpot();
        for (int i = 0; i < 4; i++) // the farther from the noise the better
        {
            Vector3 other = Random.value < 0.7f ? MapRoot.Current.RandomSpot() : RandomPerch();
            if ((other - from).sqrMagnitude > (best - from).sqrMagnitude && (other - bird.transform.position).magnitude < 30f) best = other;
        }
        Go(bird, best, true);
        travelling = true;
    }

    public override void OnHurt(Bird bird, Vector3 from, Bird by)
    {
        calmUntil = 0f;
        Scare(bird, from);
    }
}
