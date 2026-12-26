using Unity.Netcode;
using UnityEngine;

/// <summary>
/// One pigeon. Agents and flock birds are the same server-owned prefab and replicate the same data,
/// so nothing on the network says which birds are players.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class Bird : NetworkBehaviour
{
    public const float WalkSpeed = 2.3f;
    public const float SprintSpeed = 4.6f;
    const float TurnSpeed = 420f;

    /// <summary>Short id used by <see cref="FlockSync"/> packets.</summary>
    public readonly NetworkVariable<byte> Slot = new();
    public readonly NetworkVariable<byte> Scarf = new();
    public readonly NetworkVariable<bool> LauncherOut = new();
    public readonly NetworkVariable<bool> Exposed = new();
    public readonly NetworkVariable<bool> Snowed = new();

    /// <summary>Raised on every machine when this bird pecks.</summary>
    public event System.Action Pecked;

    // Server only from here down. Never replicate these: they would unmask agents.
    public IBirdBrain Brain { get; set; }
    public Vector3 Move { get; set; }
    public bool Sprint { get; set; }
    public float ServerFacing => facing;
    public int ServerPecks { get; private set; }

    CharacterController body;
    float launcherUntil, exposedUntil, snowedUntil, facing;
    bool hasFacing;

    // Client only: what the server last said, and how far the drawn bird still is from it.
    static readonly Bird[] slots = new Bird[FlockSync.MaxBirds];
    FlockSync.Motion heard;
    Vector3 lag;
    float heardAt;
    bool hasHeard;

    /// <summary>Client side lookup; null while that bird has not spawned here.</summary>
    public static Bird BySlot(int slot) => slots[slot];

    void Awake() => body = GetComponent<CharacterController>();

    public override void OnNetworkSpawn()
    {
        // The collider stays on for clients too: aiming needs to hit birds.
        facing = transform.eulerAngles.y;
        hasHeard = false;
        if (!IsServer) slots[Slot.Value] = this;
    }

    public override void OnNetworkDespawn()
    {
        if (!IsServer && slots[Slot.Value] == this) slots[Slot.Value] = null;
    }

    void Update()
    {
        if (!IsSpawned) return;
        if (!IsServer) { ClientMove(); return; }
        float now = Time.time;
        if (LauncherOut.Value && now > launcherUntil) LauncherOut.Value = false;
        if (Exposed.Value && now > exposedUntil) Exposed.Value = false;
        if (Snowed.Value && now > snowedUntil) Snowed.Value = false;

        Brain?.Tick(this, Time.deltaTime);

        Vector3 dir = Snowed.Value ? Vector3.zero : Vector3.ClampMagnitude(new Vector3(Move.x, 0f, Move.z), 1f);
        MapRoot map = MapRoot.Current;
        if (map != null)
        {
            Vector3 fromCentre = transform.position - map.transform.position;
            fromCentre.y = 0f;
            float outward = Vector3.Dot(dir, fromCentre.normalized);
            if (fromCentre.magnitude > map.playRadius && outward > 0f) dir -= fromCentre.normalized * outward;
        }

        if (dir.sqrMagnitude > 0.01f && !hasFacing) facing = Quaternion.LookRotation(dir).eulerAngles.y;
        if (hasFacing && now > launcherUntil) hasFacing = false;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, facing, 0f), TurnSpeed * Time.deltaTime);
        body.Move((dir * (Sprint ? SprintSpeed : WalkSpeed) + Vector3.down * 4f) * Time.deltaTime);
    }

    /// <summary>The server corrected this bird. Keep it where it is drawn and close the gap smoothly.</summary>
    public void ClientReceive(FlockSync.Motion motion)
    {
        lag = transform.position - motion.Position;
        lag.y = 0f;
        if (!hasHeard || lag.magnitude > 3f) lag = Vector3.zero;
        bool pecked = hasHeard && motion.Pecks != heard.Pecks;
        heard = motion;
        heardAt = Time.time;
        hasHeard = true;
        if (pecked) Pecked?.Invoke();
    }

    /// <summary>Between corrections, keep walking the way the server last described.</summary>
    void ClientMove()
    {
        if (!hasHeard) return;
        float until = Mathf.Min(Time.time, FlockSync.LastPacketAt + 0.6f);
        lag *= Mathf.Exp(-9f * Time.deltaTime);
        Vector3 at = heard.At(Mathf.Max(0f, until - heardAt)) + lag;
        at.y = transform.position.y;
        transform.SetPositionAndRotation(at,
            Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, heard.Facing, 0f), TurnSpeed * Time.deltaTime));
    }

    /// <summary>Clients see the count change in the next <see cref="FlockSync"/> packet.</summary>
    public void ServerPeck()
    {
        if (Snowed.Value) return;
        ServerPecks = (ServerPecks + 1) & FlockSync.PeckMask;
        Pecked?.Invoke();
    }

    public void ServerDrawLauncher(Vector3 aim, float seconds)
    {
        LauncherOut.Value = true;
        launcherUntil = Time.time + seconds;
        aim.y = 0f;
        if (aim.sqrMagnitude < 0.001f) return;
        facing = Quaternion.LookRotation(aim).eulerAngles.y;
        hasFacing = true;
    }

    public void ServerExpose(float seconds)
    {
        Exposed.Value = true;
        exposedUntil = Time.time + seconds;
    }

    public void ServerSnow(float seconds)
    {
        Snowed.Value = true;
        snowedUntil = Time.time + seconds;
    }

    /// <summary>Back to an ordinary flock bird.</summary>
    public void ServerReset()
    {
        Move = Vector3.zero;
        Sprint = false;
        LauncherOut.Value = false;
        Exposed.Value = false;
        hasFacing = false;
    }
}
