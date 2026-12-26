using Unity.Netcode;
using UnityEngine;

public enum Weapon : byte { None, Pistol, Rocket, Sniper }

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
    /// <summary>The gun this bird has out, for everyone to see.</summary>
    public readonly NetworkVariable<Weapon> Armed = new();

    /// <summary>Raised on every machine when this bird pecks.</summary>
    public event System.Action Pecked;

    // Server only. Never replicate these: they would unmask players.
    /// <summary>Set before spawning; it becomes <see cref="Slot"/>.</summary>
    public byte SlotToTake { get; set; }
    public IBirdBrain Brain { get; set; }
    /// <summary>A joined player's machine flies this bird and reports back.</summary>
    public bool FlownRemotely { get; set; }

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
    BirdMotion heard;
    Vector3 lag;
    float heardAt;
    bool hasHeard;

    /// <summary>Client side lookup; null while that bird has not spawned here.</summary>
    public static Bird BySlot(int slot) => slots[slot];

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
                    Mode = flight.Mode, Flapping = flight.Flapping, Pecks = pecks,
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
        if (!IsServer) slots[Slot.Value] = this;
    }

    public override void OnNetworkDespawn()
    {
        if (!IsServer && slots[Slot.Value] == this) slots[Slot.Value] = null;
    }

    void Update()
    {
        if (!IsSpawned) return;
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
        Input = default;
        Brain = new FlockBrain();
    }
}
