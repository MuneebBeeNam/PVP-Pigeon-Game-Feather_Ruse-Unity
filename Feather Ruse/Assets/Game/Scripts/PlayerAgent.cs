using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A connected player: an invisible object that carries input to the server. The bird it drives is a separate
/// server-owned object, and only the owner is told which one that is.
/// </summary>
public class PlayerAgent : NetworkBehaviour
{
    public static PlayerAgent Local { get; private set; }

    const float SendInterval = 1f / 20f;

    readonly NetworkVariable<NetworkObjectReference> bird = new(readPerm: NetworkVariableReadPermission.Owner);
    readonly NetworkVariable<byte> carrying = new(readPerm: NetworkVariableReadPermission.Owner);

    Agent agent; // server only
    Vector3 lastMove;
    bool lastSprint;
    float nextSend, nextShot;

    public int Carrying => carrying.Value;
    public float ShotReady01 => Mathf.Clamp01(1f - (nextShot - Time.time) / MatchManager.ShotCooldown);
    public Bird Bird => bird.Value.TryGet(out NetworkObject o, NetworkManager) ? o.GetComponent<Bird>() : null;

    public override void OnNetworkSpawn()
    {
        if (IsOwner)
        {
            Local = this;
            SetNameRpc(PlayerProfile.Name);
        }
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

    /// <summary>World-space steering, called every frame by the local controls.</summary>
    public void Steer(Vector3 move, bool sprint)
    {
        if (Time.unscaledTime < nextSend) return;
        bool changed = (move - lastMove).sqrMagnitude > 0.0004f || sprint != lastSprint;
        // Repeat slowly even when unchanged, because steering is sent unreliably.
        if (!changed && Time.unscaledTime < nextSend + 0.2f) return;
        nextSend = Time.unscaledTime + SendInterval;
        lastMove = move;
        lastSprint = sprint;
        SteerRpc(new Vector2(move.x, move.z), sprint);
    }

    public void Peck() => PeckRpc();

    public bool Shoot(Vector3 aim)
    {
        if (Time.time < nextShot || MatchManager.Instance == null || MatchManager.Instance.State.Value != MatchState.Playing) return false;
        nextShot = Time.time + MatchManager.ShotCooldown;
        ShootRpc(aim);
        return true;
    }

    public void ServerSync(Agent a)
    {
        carrying.Value = (byte)a.Carrying;
        if (a.Bird != null) bird.Value = a.Bird.NetworkObject;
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

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
    void SteerRpc(Vector2 move, bool sprint)
    {
        if (agent?.Bird == null || !float.IsFinite(move.x + move.y)) return;
        move = Vector2.ClampMagnitude(move, 1f);
        agent.Bird.Move = new Vector3(move.x, 0f, move.y);
        agent.Bird.Sprint = sprint;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void PeckRpc()
    {
        if (agent != null) MatchManager.Instance.TryPeck(agent);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void ShootRpc(Vector3 aim)
    {
        if (agent != null) MatchManager.Instance.TryShoot(agent, aim);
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
