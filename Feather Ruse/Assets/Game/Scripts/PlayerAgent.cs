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

    Agent agent; // server only
    readonly MotionTrack track = new();
    Bird tracked;
    float lastSend, heardAt;
    ushort sequence, received;

    public Bird Bird => bird.Value.TryGet(out NetworkObject o, NetworkManager) ? o.GetComponent<Bird>() : null;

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
    }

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
        if (a.Bird == null) return;
        a.Bird.FlownRemotely = !IsOwner;
        heardAt = 0f;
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
