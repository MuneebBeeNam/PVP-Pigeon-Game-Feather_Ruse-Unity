using UnityEngine;

public enum BirdMode : byte { Ground, Air, Perch }

/// <summary>What whoever is in charge of a bird wants it to do this frame.</summary>
public struct BirdInput
{
    /// <summary>World direction. A length up to <see cref="BirdFlight.WalkPush"/> walks, more runs.</summary>
    public Vector3 Move;
    /// <summary>Tap to take off, hold to climb, let go to glide.</summary>
    public bool Flap;
    /// <summary>With a gun out the bird faces where it aims instead of where it goes.</summary>
    public bool Aiming;
    public float Yaw, Pitch;
}

/// <summary>
/// Walking, flying and perching. Runs on the machine that is in charge of the bird, so it feels immediate for players.
/// Steering glides flat and fast; letting go of everything drops down to land.
/// </summary>
public class BirdFlight
{
    public const float WalkSpeed = 2.3f, RunSpeed = 5.4f, AirSpeed = 9.5f, WalkPush = 0.7f;
    const float TakeoffSpeed = 5.5f, ClimbSpeed = 5.8f, GlideSink = 1.5f, DropSink = 5.5f;
    const float ClimbSeconds = 4.5f, RestSeconds = 1.3f, GlideRestSeconds = 14f;

    readonly CharacterController body;
    Perch perch;
    float along, falling, sinceTakeoff = 1f, leaning;
    bool flapHeld, lifted;

    public BirdMode Mode { get; private set; }
    public Vector3 Velocity { get; private set; }
    public float Facing { get; private set; }
    public bool Flapping { get; private set; }
    /// <summary>Wing energy, 0 to 1. Climbing uses it up, landing refills it.</summary>
    public float Energy { get; private set; } = 1f;

    public BirdFlight(CharacterController body) => this.body = body;

    /// <summary>Take over a bird that something else was moving.</summary>
    public void Begin(BirdMode mode, Vector3 velocity, float facing)
    {
        Mode = mode == BirdMode.Perch ? BirdMode.Air : mode; // it finds its perch again at once
        Velocity = velocity;
        Facing = facing;
        Energy = 1f;
        sinceTakeoff = 1f;
        perch = null;
    }

    public void Step(BirdInput input, float dt)
    {
        if (dt <= 0f) return;
        input.Move.y = 0f;
        input.Move = Vector3.ClampMagnitude(input.Move, 1f);
        bool pressed = input.Flap && !flapHeld;
        flapHeld = input.Flap;
        sinceTakeoff += dt;

        switch (Mode)
        {
            case BirdMode.Ground: Walk(input, pressed, dt); break;
            case BirdMode.Perch: Sit(input, pressed, dt); break;
            default: Fly(input, pressed, dt); break;
        }
        if (Mode != BirdMode.Air) Energy = Mathf.Min(1f, Energy + dt / RestSeconds);

        Vector3 way = Mode == BirdMode.Perch ? input.Move : new Vector3(Velocity.x, 0f, Velocity.z);
        if (input.Aiming) Facing = Mathf.MoveTowardsAngle(Facing, input.Yaw, 900f * dt);
        else if (way.sqrMagnitude > 0.09f)
            Facing = Mathf.MoveTowardsAngle(Facing, Quaternion.LookRotation(way).eulerAngles.y, (Mode == BirdMode.Air ? 270f : 480f) * dt);
        body.transform.rotation = Quaternion.Euler(0f, Facing, 0f);
    }

    /// <summary>Thrown by a blast.</summary>
    public void Shove(Vector3 push)
    {
        Velocity += push;
        if (push.y < 1.5f) return;
        Mode = BirdMode.Air;
        perch = null;
        sinceTakeoff = 0f;
    }

    static float GroundSpeed(float push) => push <= WalkPush
        ? push / WalkPush * WalkSpeed
        : Mathf.Lerp(WalkSpeed, RunSpeed, (push - WalkPush) / (1f - WalkPush));

    void Walk(BirdInput input, bool pressed, float dt)
    {
        Flapping = false;
        if (pressed) { TakeOff(TakeoffSpeed); return; }
        Vector3 want = input.Move.normalized * GroundSpeed(input.Move.magnitude);
        Vector3 flat = Vector3.MoveTowards(new Vector3(Velocity.x, 0f, Velocity.z), want, 30f * dt);
        Vector3 before = body.transform.position;
        body.Move((flat + Vector3.down * 3f) * dt);
        Vector3 moved = (body.transform.position - before) / dt;
        Velocity = new Vector3(moved.x, 0f, moved.z);
        falling = body.isGrounded ? 0f : falling + dt;
        if (falling < 0.1f) return;
        // Walked off an edge: open the wings and glide.
        falling = 0f;
        Mode = BirdMode.Air;
        sinceTakeoff = 1f;
    }

    void Sit(BirdInput input, bool pressed, float dt)
    {
        Flapping = false;
        if (pressed || perch == null) { TakeOff(TakeoffSpeed); return; }
        Vector3 line = perch.Direction(along);
        float push = Vector3.Dot(input.Move, line);
        // Pushing off sideways for a moment hops down.
        leaning = (input.Move - line * push).magnitude > 0.8f ? leaning + dt : 0f;
        if (leaning > 0.25f) { TakeOff(1.5f); return; }
        float speed = Mathf.Sign(push) * GroundSpeed(Mathf.Min(Mathf.Abs(push), WalkPush));
        along = Mathf.Clamp(along + speed * dt, 0.2f, Mathf.Max(0.2f, perch.Length - 0.2f));
        Vector3 before = body.transform.position;
        body.Move(Vector3.MoveTowards(before, perch.At(along), 7f * dt) - before);
        Velocity = (body.transform.position - before) / dt;
    }

    void TakeOff(float up)
    {
        Mode = BirdMode.Air;
        perch = null;
        leaning = 0f;
        sinceTakeoff = 0f;
        Energy = Mathf.Max(0f, Energy - 0.04f);
        Velocity = new Vector3(Velocity.x, up, Velocity.z);
    }

    void Fly(BirdInput input, bool pressed, float dt)
    {
        MapRoot map = MapRoot.Current;
        bool steering = input.Move.sqrMagnitude > 0.02f;
        Flapping = input.Flap && Energy > 0f;
        Vector3 v = Velocity;

        Vector3 flat = Vector3.MoveTowards(new Vector3(v.x, 0f, v.z), input.Move * AirSpeed, (steering ? 17f : 9f) * dt);
        float up = v.y;
        if (Flapping)
        {
            if (pressed) { up = Mathf.Max(up, 3.6f); Energy -= 0.03f; } // each separate beat gives a little kick
            Energy = Mathf.Max(0f, Energy - dt / ClimbSeconds);
            up = Mathf.MoveTowards(up, ClimbSpeed, 26f * dt);
        }
        else
        {
            Energy = Mathf.Min(1f, Energy + dt / GlideRestSeconds);
            up = Mathf.MoveTowards(up, steering ? -GlideSink : -DropSink, (up > 0f ? 13f : 9f) * dt);
        }

        Vector3 at = body.transform.position;
        if (map != null)
        {
            if (at.y < map.updraft) lifted = true;
            else if (at.y > map.updraft + 9f) lifted = false;
            if (lifted)
            {
                up = Mathf.MoveTowards(up, 8f, 40f * dt);
                Energy = Mathf.Min(1f, Energy + 0.5f * dt);
            }
            flat.x = Contain(flat.x, at.x, map.air.min.x, map.air.max.x);
            flat.z = Contain(flat.z, at.z, map.air.min.z, map.air.max.z);
            up = Mathf.Min(up, (map.air.max.y - at.y) * 2f);

            if (!Flapping && !lifted && up < 1f && sinceTakeoff > 0.35f && input.Move.magnitude < 0.5f)
            {
                // Letting go near a perch: drift onto it, then hold on.
                Perch near = map.FindPerch(at, 0.45f, 0.5f, 0.4f, out float a);
                if (near != null)
                {
                    perch = near;
                    along = a;
                    Mode = BirdMode.Perch;
                    Velocity = Vector3.zero;
                    return;
                }
                near = map.FindPerch(at, 2.4f, 5f, -0.2f, out a);
                if (near != null)
                {
                    Vector3 off = near.At(a) - at;
                    float time = Mathf.Max(0.15f, off.y / Mathf.Min(up, -1.5f));
                    flat = Vector3.MoveTowards(flat, Vector3.ClampMagnitude(new Vector3(off.x, 0f, off.z) / time, 6f), 40f * dt);
                }
            }
        }

        CollisionFlags hit = body.Move((flat + Vector3.up * up) * dt);
        Vector3 moved = (body.transform.position - at) / dt;
        if ((hit & CollisionFlags.Sides) != 0) { flat.x = moved.x; flat.z = moved.z; }
        if ((hit & CollisionFlags.Above) != 0) up = Mathf.Min(up, 0f);
        Velocity = new Vector3(flat.x, up, flat.z);
        if ((hit & CollisionFlags.Below) == 0 || Flapping || up > 0f) return;
        Mode = BirdMode.Ground;
        Flapping = false;
        falling = 0f;
        Velocity = flat;
    }

    static float Contain(float v, float at, float min, float max) =>
        at < min ? Mathf.Max(v, (min - at) * 3f) : at > max ? Mathf.Min(v, (max - at) * 3f) : v;
}
