using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Sends every bird's movement in one small shared packet. The server works out what clients are already predicting
/// and only includes birds that have drifted from it. Birds are also refreshed in rotation, because packets are unreliable.
/// Player and flock birds go through exactly the same test, so a packet never says which is which.
/// </summary>
public class FlockSync : NetworkBehaviour
{
    public const int MaxBirds = 32;
    const int SlotBits = 5;
    const float SendInterval = 0.1f;

    readonly Dictionary<Bird, MotionTrack> tracks = new();
    readonly List<(int slot, BirdMotion motion)> outgoing = new();
    readonly byte[] scratch = new byte[MaxBirds * (BirdMotion.MaxBits + SlotBits) / 8 + 2];
    MatchManager match;
    float nextSend;
    int refresh;
    ushort sequence, received;
    bool any;

    void Awake() => match = GetComponent<MatchManager>();

    public override void OnNetworkSpawn()
    {
        if (IsServer) NetworkManager.OnClientConnectedCallback += OnClientConnected;
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer) NetworkManager.OnClientConnectedCallback -= OnClientConnected;
    }

    /// <summary>A newcomer knows no bird's motion yet, so send them all again.</summary>
    void OnClientConnected(ulong _)
    {
        foreach (MotionTrack t in tracks.Values) t.Known = false;
    }

    void LateUpdate()
    {
        if (!IsSpawned || !IsServer || Time.time < nextSend || NetworkManager.ConnectedClientsIds.Count < 2) return;
        nextSend = Time.time + SendInterval;
        IReadOnlyList<Bird> birds = match.Birds;
        if (birds.Count == 0) return;
        outgoing.Clear();
        refresh = (refresh + 1) % birds.Count;
        for (int i = 0; i < birds.Count; i++)
        {
            Bird b = birds[i];
            if (!tracks.TryGetValue(b, out MotionTrack t)) tracks[b] = t = new MotionTrack();
            BirdMotion now = b.Motion.Rounded();
            if (t.Due(now, i == refresh)) outgoing.Add((b.Slot.Value, now));
        }
        if (outgoing.Count == 0) return;
        var bits = new Bits(scratch);
        bits.Write(outgoing.Count, 6);
        foreach ((int slot, BirdMotion motion) in outgoing)
        {
            bits.Write(slot, SlotBits);
            motion.Write(ref bits);
        }
        var packet = new byte[bits.ByteLength];
        Array.Copy(scratch, packet, packet.Length);
        FlockRpc(++sequence, packet);
    }

    [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server, Delivery = RpcDelivery.Unreliable)]
    void FlockRpc(ushort number, byte[] packet)
    {
        // Unreliable packets can arrive late; an older one must not undo a newer one.
        if (any && (short)(number - received) <= 0) return;
        any = true;
        received = number;
        Bird.HeardAnyAt = Time.time;
        var bits = new Bits(packet);
        int count = bits.Read(6);
        for (int i = 0; i < count; i++)
        {
            int slot = bits.Read(SlotBits);
            BirdMotion m = BirdMotion.Read(ref bits);
            if (Bird.BySlot(slot) is Bird b) b.Hear(m);
        }
    }
}
