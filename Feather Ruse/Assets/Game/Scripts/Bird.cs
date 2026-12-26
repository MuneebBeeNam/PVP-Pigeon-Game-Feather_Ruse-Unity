using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// One pigeon. Players and flock birds are the same server-owned prefab and replicate the same data,
/// so nothing on the network says which birds are players.
/// Each bird is flown by one machine: the player's own, or the host for everyone else. The rest follow along.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class Bird : NetworkBehaviour
{
    /// <summary>Short id used by <see cref="FlockSync"/> packets.</summary>
    public readonly NetworkVariable<byte> Slot = new();
    /// <summary>The gun this bird has out, for everyone to see. None looks exactly like an ordinary pigeon.</summary>
    public readonly NetworkVariable<Weapon> Armed = new();
    /// <summary>Knocked out: gone from the roof until it comes back somewhere else.</summary>
    public readonly NetworkVariable<bool> Out = new();

    /// <summary>Raised on every machine when this bird pecks.</summary>
    public event System.Action Pecked;
    /// <summary>Raised on every machine when this bird fires, with the point the shot ended at.</summary>
    public event System.Action<Weapon, Vector3> Fired;

    /// <summary>Every bird that exists on this machine.</summary>
    public static readonly List<Bird> All = new();

    // Server only. Never replicate these: they would unmask players.
    /// <summary>Set before spawning; it becomes <see cref="Slot"/>.</summary>
    public byte SlotToTake { get; set; }
    public IBirdBrain Brain { get; set; }
    /// <summary>A joined player's machine flies this bird and reports back.</summary>
    public bool FlownRemotely { get; set; }
    public float Health { get; set; } = Weapons.MaxHealth;
    public float HurtAt { get; set; }

    /// <summary>Used by the machine that flies this bird.</summary>
    public BirdInput Input;

    CharacterController body;
    BirdFlight flight;
    bool wasFlying;
    int pecks;

    // What the flying machine last said, and how far the drawn bird still is from it.
    static readonly Bird[] slots = new Bird[FlockSync.MaxBirds];
    /// <summary>When this client last heard about any bird. Birds stop on their own if it goes quiet.</summary>
    public static float HeardAnyAt { get; set; }
    // Server only: where this bird has just been, to judge shots from players who see it a moment late.
    readonly Vector3[] trail = new Vector3[16];
    const float TrailStep = 0.04f;
    int trailCount;
    float trailAt;

    BirdMotion heard;
    Vector3 lag;
    float heardAt;
    bool hasHeard;

    /// <summary>Client side lookup; null while that bird has not spawned here.</summary>
    public static Bird BySlot(int slot) => slots[slot];

    /// <summary>The gun to draw. The player's own switches at once, without waiting for the host.</summary>
    public Weapon Gun => Mine ? PlayerAgent.Local.Gear.Held : Armed.Value;
    /// <summary>Not drawn on this machine: the player is looking through their own scope.</summary>
    public bool Unseen { get; set; }

    public Vector3 Centre => transform.position + Vector3.up * 0.5f;
    /// <summary>Where shots start: just above the back, where the gun sits.</summary>
    public Vector3 GunPoint => transform.position + Vector3.up * 0.85f;

    public bool Mine => PlayerAgent.Local != null && PlayerAgent.Local.Bird == this;
    bool FlownHere => IsServer ? !FlownRemotely : Mine;

    /// <summary>Wing energy of a bird that is flown on this machine.</summary>
    public float Energy => flight.Energy;

    /// <summary>Everything others need to know about how this bird moves right now.</summary>
    public BirdMotion Motion
    {
        get
        {
            if (wasFlying || !hasHeard)
                return new BirdMotion
                {
                    Position = transform.position, Velocity = flight.Velocity, Facing = flight.Facing,
                    Mode = flight.Mode, Flapping = flight.Flapping, Pecks = pecks, Aiming = Input.Aiming, Pitch = Input.Pitch,
                };
            BirdMotion m = heard;
            m.Position = transform.position;
            m.Pecks = pecks;
            return m;
        }
    }

    void Awake()
    {
        body = GetComponent<CharacterController>();
        flight = new BirdFlight(body);
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer) Slot.Value = SlotToTake;
        // The collider stays on everywhere: aiming needs to hit birds.
        flight.Begin(BirdMode.Air, Vector3.zero, transform.eulerAngles.y);
        hasHeard = wasFlying = false;
        slots[Slot.Value] = this;
        All.Add(this);
        Out.OnValueChanged += OnOut;
    }

    public override void OnNetworkDespawn()
    {
        if (slots[Slot.Value] == this) slots[Slot.Value] = null;
        All.Remove(this);
        Out.OnValueChanged -= OnOut;
    }

    void OnOut(bool _, bool isOut)
    {
        if (isOut) Effects.KnockOut(Centre);
    }

    void Update()
    {
        if (!IsSpawned) return;
        if (IsServer) Remember();
        if (Out.Value && !FlownRemotely) return;
        bool here = FlownHere;
        if (here && !wasFlying && hasHeard)
        {
            flight.Begin(heard.Mode, heard.Velocity, heard.Facing);
            Input = default;
        }
        if (!here && wasFlying)
        {
            // Hold still until the new pilot's first report.
            flight.Begin(flight.Mode, Vector3.zero, flight.Facing);
            hasHeard = false;
        }
        wasFlying = here;
        if (!here) { Follow(); return; }
        if (IsServer) Brain?.Tick(this, Time.deltaTime);
        flight.Step(Input, Time.deltaTime);
    }

    void Remember()
    {
        if (Time.time < trailAt) return;
        trailAt = Time.time + TrailStep;
        trail[trailCount++ % trail.Length] = Centre;
    }

    /// <summary>Server only: how close a line came to anywhere this bird has been in the last half second or so.</summary>
    public float ClosestLately(Vector3 from, Vector3 direction)
    {
        float best = Combat.OffLine(from, direction, Centre);
        for (int i = 0; i < Mathf.Min(trailCount, trail.Length); i++) best = Mathf.Min(best, Combat.OffLine(from, direction, trail[i]));
        return best;
    }

    /// <summary>The middle of the body from tail to head. Shots test their distance to this line.</summary>
    public void Spine(out Vector3 tail, out Vector3 head)
    {
        Vector3 at = transform.position, ahead = transform.forward;
        tail = at - ahead * 0.28f + Vector3.up * 0.42f;
        head = at + ahead * 0.26f + Vector3.up * 0.72f;
    }

    public void ShowFired(Weapon w, Vector3 end) => Fired?.Invoke(w, end);

    /// <summary>Called on the machine that flies this bird.</summary>
    public void Shove(Vector3 push) => flight.Shove(push);

    /// <summary>Server only: put a bird the host flies somewhere else.</summary>
    public void ServerMove(Vector3 to)
    {
        body.enabled = false;
        transform.position = to;
        body.enabled = true;
        flight.Begin(BirdMode.Air, Vector3.zero, transform.eulerAngles.y);
        trailCount = 0;
        wasFlying = true;
        hasHeard = false;
        Input = default;
    }

    /// <summary>News from the machine that flies this bird. Keep it where it is drawn and close the gap smoothly.</summary>
    public void Hear(BirdMotion motion)
    {
        bool pecked = hasHeard && motion.Pecks != heard.Pecks;
        lag = transform.position - motion.Position;
        if (!hasHeard || lag.magnitude > 4f) lag = Vector3.zero;
        heard = motion;
        heardAt = Time.time;
        hasHeard = true;
        if (FlownHere) return;
        pecks = motion.Pecks;
        if (pecked) Pecked?.Invoke();
    }

    /// <summary>Between reports, keep moving the way the last one described.</summary>
    void Follow()
    {
        if (!hasHeard) return;
        float until = Mathf.Min(Time.time, IsServer ? heardAt + 1f : Mathf.Max(heardAt, HeardAnyAt) + 0.6f);
        lag *= Mathf.Exp(-10f * Time.deltaTime);
        transform.SetPositionAndRotation(heard.At(until - heardAt) + lag,
            Quaternion.Euler(0f, Mathf.MoveTowardsAngle(transform.eulerAngles.y, heard.Facing, 480f * Time.deltaTime), 0f));
    }

    /// <summary>Called on the machine that flies this bird. The count travels with its movement.</summary>
    public void Peck()
    {
        if (flight.Mode == BirdMode.Air) return;
        pecks = (pecks + 1) & BirdMotion.PeckMask;
        Pecked?.Invoke();
    }

    /// <summary>Back to an ordinary flock bird.</summary>
    public void ServerRelease()
    {
        FlownRemotely = false;
        Armed.Value = Weapon.None;
        Health = Weapons.MaxHealth;
        Input = default;
        Brain = new FlockBrain();
    }
}
