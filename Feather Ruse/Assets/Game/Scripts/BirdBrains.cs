using UnityEngine;

/// <summary>Server-side steering for a bird that no human controls.</summary>
public interface IBirdBrain
{
    void Tick(Bird bird, float dt);
}

/// <summary>Shared walking: head for a point, and give up when something is in the way.</summary>
public abstract class WalkingBrain : IBirdBrain
{
    protected Vector3 target;
    protected float wait;
    float stuck;
    Vector3 lastPosition;

    public abstract void Tick(Bird bird, float dt);

    /// <summary>True on arrival, or when the path is blocked.</summary>
    protected bool WalkTo(Bird bird, float reach, float dt)
    {
        Vector3 to = target - bird.transform.position;
        to.y = 0f;
        float moved = (bird.transform.position - lastPosition).magnitude;
        lastPosition = bird.transform.position;
        stuck = moved < Bird.WalkSpeed * dt * 0.3f ? stuck + dt : 0f;
        if (to.magnitude < reach || stuck > 0.7f)
        {
            Blocked = stuck > 0.7f;
            stuck = 0f;
            bird.Move = Vector3.zero;
            return true;
        }
        bird.Move = to.normalized;
        return false;
    }

    protected bool Blocked { get; private set; }
}

/// <summary>
/// An innocent bird. It strolls, dawdles, sprints now and then, and pecks around presents and sleds,
/// because everything an agent does has to look like something the flock does too.
/// </summary>
public class FlockBrain : WalkingBrain
{
    int pecksLeft;
    bool walking;

    public override void Tick(Bird bird, float dt)
    {
        if (walking)
        {
            if (!WalkTo(bird, 0.6f, dt)) return;
            walking = false;
            bird.Sprint = false;
            pecksLeft = Random.value < 0.7f ? Random.Range(1, 4) : 0;
            wait = Random.Range(0.3f, 1.4f);
            return;
        }

        bird.Move = Vector3.zero;
        wait -= dt;
        if (wait > 0f) return;
        if (pecksLeft-- > 0)
        {
            bird.ServerPeck();
            wait = Random.Range(0.55f, 1.3f);
            return;
        }

        MapRoot map = MapRoot.Current;
        if (map == null) return;
        float roll = Random.value;
        if (roll < 0.22f && map.presentSpots.Length > 0) target = Near(map.presentSpots[Random.Range(0, map.presentSpots.Length)], 1.1f);
        else if (roll < 0.36f && map.sleds.Length > 0) target = Near(map.sleds[Random.Range(0, map.sleds.Length)], 2.6f);
        else if (roll < 0.75f) target = bird.transform.position + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(2f, 7f);
        else target = map.RandomPoint();
        bird.Sprint = Random.value < 0.08f;
        walking = true;
    }

    static Vector3 Near(Transform t, float distance)
    {
        Vector2 c = Random.insideUnitCircle.normalized * distance;
        return t.position + new Vector3(c.x, 0f, c.y);
    }
}

/// <summary>A computer rival that fills empty seats: steals, banks, and shoots birds that give themselves away.</summary>
public class RivalBrain : WalkingBrain
{
    readonly Agent agent;
    bool hasTarget;
    float aimDelay;

    public RivalBrain(Agent agent) => this.agent = agent;

    public override void Tick(Bird bird, float dt)
    {
        MatchManager match = MatchManager.Instance;
        MapRoot map = MapRoot.Current;
        if (match == null || map == null) return;

        Bird suspect = match.State.Value == MatchState.Playing ? match.FindSuspect(bird, 11f) : null;
        aimDelay = suspect == null ? Random.Range(0.8f, 1.8f) : aimDelay - dt;
        if (suspect != null && aimDelay <= 0f)
        {
            Vector3 aim = suspect.transform.position - bird.transform.position;
            aim = Quaternion.Euler(0f, Random.Range(-7f, 7f), 0f) * aim;
            match.TryShoot(agent, aim.normalized + Vector3.up * (0.012f * aim.magnitude));
            aimDelay = Random.Range(1.5f, 3f);
        }

        wait -= dt;
        if (wait > 0f) { bird.Move = Vector3.zero; return; }

        if (!hasTarget)
        {
            Present present = agent.Carrying < MatchManager.MaxCarry ? match.NearestPresent(bird.transform.position) : null;
            if (agent.Carrying > 0 && (present == null || Random.value < 0.5f)) target = map.NearestSled(bird.transform.position).position;
            else if (present != null && Random.value < 0.7f) target = present.transform.position;
            else target = map.RandomPoint();
            hasTarget = true;
        }

        if (!WalkTo(bird, 1.1f, dt)) return;
        hasTarget = false;
        match.TryPeck(agent);
        wait = Random.Range(0.6f, 2.4f);
        if (Blocked) { target = map.RandomPoint(); hasTarget = true; }
    }
}
