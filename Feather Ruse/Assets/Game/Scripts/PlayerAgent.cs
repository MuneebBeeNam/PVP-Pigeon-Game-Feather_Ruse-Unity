using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A connected player: an invisible object that carries requests to the server. The bird they fly is a separate
/// server-owned object, and only the owner is told which one that is.
/// </summary>
public class PlayerAgent : NetworkBehaviour
{
    public static PlayerAgent Local { get; private set; }

    const float SendInterval = 0.08f, KeepAlive = 0.5f;

    readonly NetworkVariable<NetworkObjectReference> bird = new(readPerm: NetworkVariableReadPermission.Owner);
    readonly NetworkVariable<byte> health = new((byte)Weapons.MaxHealth, NetworkVariableReadPermission.Owner);

    /// <summary>Raised on the player's own machine.</summary>
    public static event System.Action<Vector3> Hurt;
    public static event System.Action<HitKind> Confirmed;
    public static event System.Action<Weapon> PickedUp;

    Agent agent; // server only
    readonly MotionTrack track = new();
    Bird tracked;
    float lastSend, heardAt;
    ushort sequence, received;
    NetworkObject birdObject;
    Bird current, geared;
    Weapon told;

    /// <summary>The pigeon this player is right now, or null while knocked out.</summary>
    public Bird Bird
    {
        get
        {
            NetworkObject now = !IsSpawned ? null : bird.Value.TryGet(out NetworkObject o, NetworkManager) ? o : null;
            if (now != birdObject || current == null) { birdObject = now; current = now != null ? now.GetComponent<Bird>() : null; }
            return current;
        }
    }
    /// <summary>True from the first bird on, so the view doesn't fall back to the title while knocked out.</summary>
    public bool Joined { get; private set; }
    public Arsenal Gear { get; } = new();
    public float Health => health.Value;

    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return;
        Local = this;
        SetNameRpc(PlayerProfile.Name);
    }

    public override void OnNetworkDespawn()
    {
        if (Local == this) Local = null;
        if (IsServer && agent != null && MatchManager.Instance != null) MatchManager.Instance.ServerRemove(agent);
        agent = null;
    }

    void Update()
    {
        // The match object may spawn just after the host's own player.
        if (IsSpawned && IsServer && agent == null && MatchManager.Instance != null)
            agent = MatchManager.Instance.ServerAddPlayer(this, OwnerClientId);
        if (!IsSpawned || !IsOwner) return;
        Bird mine = Bird;
        if (mine != geared)
        {
            geared = mine;
            Gear.Reset();
            told = Weapon.None;
        }
        if (mine == null) return;
        Joined = true;
        if (Gear.Tick()) GameAudio.Reload(Gear.Held);
        if (Gear.Held == told) return;
        told = Gear.Held;
        if (IsServer) mine.Armed.Value = told;
        else ArmRpc(told);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void ArmRpc(Weapon w)
    {
        if (agent?.Bird == null || w > Weapon.Sniper || !agent.Gear.Has(w)) return;
        agent.Gear.Select(w);
        agent.Bird.Armed.Value = w;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    public void FireRpc(Weapon w, Vector3 from, Vector3 direction, byte slot)
    {
        if (agent != null && w <= Weapon.Sniper) Combat.Instance.ServerRemoteFire(agent, w, from, direction, slot);
    }

    /// <summary>Tell the player how much limited ammunition they have. The host's own player shares the same count.</summary>
    public void ServerSendGear(Weapon pickedUp = Weapon.None) =>
        GearRpc((byte)agent.Gear.Total(Weapon.Rocket), (byte)agent.Gear.Total(Weapon.Sniper), pickedUp);

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void GearRpc(byte rockets, byte rounds, Weapon pickedUp)
    {
        if (!IsServer)
        {
            Gear.SetTotal(Weapon.Rocket, rockets);
            Gear.SetTotal(Weapon.Sniper, rounds);
        }
        if (pickedUp != Weapon.None) PickedUp?.Invoke(pickedUp);
    }

    public void ServerSetHealth(float value)
    {
        byte now = (byte)Mathf.Clamp(Mathf.CeilToInt(value), 0, 255);
        if (health.Value != now) health.Value = now;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    public void HurtRpc(Vector3 from, Vector3 push)
    {
        if (push != Vector3.zero && Bird != null) Bird.Shove(push);
        Hurt?.Invoke(from);
    }

    /// <summary>Only the loser is told which bird it was, and only once it is over.</summary>
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    public void ReplayRpc(byte shooter, byte victim, Weapon w)
    {
        if (shooter < FlockSync.MaxBirds && victim < FlockSync.MaxBirds) Replay.Begin(shooter, victim, w);
    }

    public void SkipReplay()
    {
        Replay.Stop();
        HurryRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void HurryRpc()
    {
        if (agent != null) MatchManager.Instance.ServerHurry(agent);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    public void ConfirmRpc(HitKind kind) => Confirmed?.Invoke(kind);

    /// <summary>A joined player flies on their own machine and tells the host where they are.</summary>
    void LateUpdate()
    {
        if (!IsSpawned || !IsOwner || IsServer || Time.time - lastSend < SendInterval) return;
        Bird mine = Bird;
        if (mine == null) return;
        if (mine != tracked) { tracked = mine; track.Known = false; }
        BirdMotion now = mine.Motion.Rounded();
        if (!track.Due(now, Time.time - lastSend > KeepAlive)) return;
        lastSend = Time.time;
        ReportRpc(++sequence, mine.Slot.Value, now);
    }

    public void ServerSync(Agent a)
    {
        heardAt = 0f;
        if (a.Bird == null) { bird.Value = new NetworkObjectReference((NetworkObject)null); return; }
        a.Bird.FlownRemotely = !IsOwner;
        health.Value = (byte)Weapons.MaxHealth;
        bird.Value = a.Bird.NetworkObject;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
    void ReportRpc(ushort number, byte slot, BirdMotion motion)
    {
        if (agent?.Bird == null || agent.Bird.Slot.Value != slot || (short)(number - received) <= 0) return;
        received = number;
        Vector3 from = agent.Bird.transform.position;
        float elapsed = heardAt > 0f ? Time.time - heardAt : 1f;
        // Allow for late packets, but not for moving faster than a bird can.
        if (Vector3.Distance(from, motion.Position) > BirdFlight.AirSpeed * 1.4f * (elapsed + 0.5f) + 1f)
        {
            PutBackRpc(from);
            return;
        }
        heardAt = Time.time;
        agent.Bird.Hear(motion);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void PutBackRpc(Vector3 at)
    {
        if (Bird is not Bird mine) return;
        mine.transform.position = at;
        Physics.SyncTransforms();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void SetNameRpc(FixedString32Bytes wanted)
    {
        string clean = PlayerProfile.Clean(wanted.ToString());
        if (agent == null && MatchManager.Instance != null) agent = MatchManager.Instance.ServerAddPlayer(this, OwnerClientId);
        if (agent != null) MatchManager.Instance.ServerRename(agent, clean);
        else StartCoroutine(RenameWhenReady(clean));
    }

    System.Collections.IEnumerator RenameWhenReady(string clean)
    {
        while (agent == null) yield return null;
        MatchManager.Instance.ServerRename(agent, clean);
    }
}

/// <summary>The player's chosen name, kept on this device.</summary>
public static class PlayerProfile
{
    const string Key = "player.name";

    public static string Name
    {
        get
        {
            string saved = PlayerPrefs.GetString(Key, "");
            if (saved.Length == 0) PlayerPrefs.SetString(Key, saved = $"Pigeon{Random.Range(100, 1000)}");
            return saved;
        }
        set => PlayerPrefs.SetString(Key, Clean(value));
    }

    /// <summary>Letters, digits, spaces, - and _ only, so a name can't inject text markup.</summary>
    public static string Clean(string raw)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in raw ?? "")
            if (sb.Length < 12 && (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_')) sb.Append(c);
        while (System.Text.Encoding.UTF8.GetByteCount(sb.ToString()) > 29) sb.Length--;
        string s = sb.ToString().Trim();
        return s.Length == 0 ? "Pigeon" : s;
    }
}
