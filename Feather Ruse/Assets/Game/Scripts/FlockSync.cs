using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Sends every bird's movement in one small shared packet. The server works out what clients are already predicting
/// and only includes birds that have drifted from it. Each change is sent twice, and birds are also refreshed in rotation,
/// because packets are unreliable.
/// Player and flock birds go through exactly the same test, so a packet never says which is which.
/// </summary>
public class FlockSync : NetworkBehaviour
{
    public const int MaxBirds = 64;
    const float SendInterval = 1f / 6f;
    const int RefreshPerPacket = 1;
    const float ResendAfter = 0.3f;
    const float DriftMoving = 0.15f, DriftStill = 0.05f, TurnDegrees = 9f;

    // 26 m either way at 12 bits is 1.3 cm steps.
    const float Extent = 26f;
    const int SlotBits = 6, PositionBits = 12, AngleBits = 8, SpeedBits = 4, PeckBits = 2;
    public const int PeckMask = (1 << PeckBits) - 1;

    /// <summary>What a client knows about one bird: enough to keep it walking until told otherwise.</summary>
    public struct Motion
    {
        public Vector3 Position;
        public float Facing, Travel, Speed;
        public int Pecks; // a small wrapping count, so a repeated packet does not peck twice

        public Vector3 At(float age) => Position + Quaternion.Euler(0f, Travel, 0f) * Vector3.forward * (Speed * age);
    }

    class Track { public Motion Sent; public float SentAt, ResendAt; public Vector3 LastPosition; public bool Known; }

    readonly Dictionary<Bird, Track> tracks = new();
    readonly List<(int slot, Motion motion)> outgoing = new();
    readonly byte[] scratch = new byte[MaxBirds * 7 + 2];
    MatchManager match;
    float nextSend, lastSampleAt;
    int refresh;
    ushort sequence, received;
    bool any;

    /// <summary>When this client last heard from the server. Birds stop walking on their own if it goes quiet.</summary>
    public static float LastPacketAt { get; private set; }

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
        foreach (Track t in tracks.Values) t.Known = false;
    }

    void LateUpdate()
    {
        if (!IsSpawned || !IsServer || Time.time < nextSend || NetworkManager.ConnectedClientsIds.Count < 2) return;
        float elapsed = Mathf.Max(0.001f, Time.time - lastSampleAt);
        nextSend = Time.time + SendInterval;
        lastSampleAt = Time.time;

        IReadOnlyList<Bird> birds = match.Birds;
        if (birds.Count == 0) return;
        outgoing.Clear();
        for (int i = 0; i < birds.Count; i++)
        {
            Bird b = birds[i];
            if (!tracks.TryGetValue(b, out Track t)) tracks[b] = t = new Track { LastPosition = b.transform.position };
            Vector3 step = b.transform.position - t.LastPosition;
            step.y = 0f;
            t.LastPosition = b.transform.position;
            bool turn = (i - refresh + birds.Count) % birds.Count < RefreshPerPacket;
            Motion now = Quantize(new Motion
            {
                Position = b.transform.position,
                Facing = b.ServerFacing,
                Speed = step.magnitude / elapsed,
                Pecks = b.ServerPecks,
                Travel = step.sqrMagnitude > 0.0004f ? Quaternion.LookRotation(step).eulerAngles.y : b.ServerFacing,
            });
            bool changed = !t.Known || Drifted(t, now);
            bool resend = t.ResendAt > 0f && Time.time >= t.ResendAt;
            if (!changed && !resend && !turn) continue;
            t.ResendAt = changed ? Time.time + ResendAfter : resend ? 0f : t.ResendAt;
            t.Sent = now;
            t.SentAt = Time.time;
            t.Known = true;
            outgoing.Add((b.Slot.Value, now));
        }
        refresh = (refresh + RefreshPerPacket) % birds.Count;
        if (outgoing.Count == 0) return;
        var bits = new Bits(scratch);
        bits.Write(outgoing.Count, 7);
        foreach ((int slot, Motion motion) in outgoing) Write(ref bits, slot, motion);
        var packet = new byte[bits.ByteLength];
        Array.Copy(scratch, packet, packet.Length);
        FlockRpc(++sequence, packet);
    }

    static bool Drifted(Track t, Motion now)
    {
        if ((now.Speed == 0f) != (t.Sent.Speed == 0f) || now.Pecks != t.Sent.Pecks) return true;
        Vector3 off = now.Position - t.Sent.At(Time.time - t.SentAt);
        off.y = 0f;
        return off.magnitude > (now.Speed == 0f ? DriftStill : DriftMoving)
            || Mathf.Abs(Mathf.DeltaAngle(now.Facing, t.Sent.Facing)) > TurnDegrees;
    }

    [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server, Delivery = RpcDelivery.Unreliable)]
    void FlockRpc(ushort number, byte[] packet)
    {
        // Unreliable packets can arrive late; an older one must not undo a newer one.
        if (any && (short)(number - received) <= 0) return;
        any = true;
        received = number;
        LastPacketAt = Time.time;
        var bits = new Bits(packet);
        int count = bits.Read(7);
        for (int i = 0; i < count; i++)
        {
            int slot = Read(ref bits, out Motion m);
            if (Bird.BySlot(slot) is Bird b) b.ClientReceive(m);
        }
    }

    // ------------------------------------------------------------ packing

    static void Write(ref Bits bits, int slot, Motion m)
    {
        bits.Write(slot, SlotBits);
        bits.Write(Pack(m.Position.x), PositionBits);
        bits.Write(Pack(m.Position.z), PositionBits);
        bits.Write(PackAngle(m.Facing), AngleBits);
        bits.Write(m.Pecks, PeckBits);
        bits.Write(PackSpeed(m.Speed), SpeedBits);
        if (m.Speed == 0f) return;
        bool sideways = PackAngle(m.Travel) != PackAngle(m.Facing);
        bits.Write(sideways ? 1 : 0, 1);
        if (sideways) bits.Write(PackAngle(m.Travel), AngleBits);
    }

    static int Read(ref Bits bits, out Motion m)
    {
        int slot = bits.Read(SlotBits);
        m = new Motion { Position = new Vector3(Unpack(bits.Read(PositionBits)), 0f, Unpack(bits.Read(PositionBits))) };
        m.Facing = m.Travel = UnpackAngle(bits.Read(AngleBits));
        m.Pecks = bits.Read(PeckBits);
        m.Speed = UnpackSpeed(bits.Read(SpeedBits));
        if (m.Speed > 0f && bits.Read(1) == 1) m.Travel = UnpackAngle(bits.Read(AngleBits));
        return slot;
    }

    static Motion Quantize(Motion m) => new()
    {
        Position = new Vector3(Unpack(Pack(m.Position.x)), 0f, Unpack(Pack(m.Position.z))),
        Facing = UnpackAngle(PackAngle(m.Facing)),
        Travel = UnpackAngle(PackAngle(m.Travel)),
        Speed = UnpackSpeed(PackSpeed(m.Speed)),
        Pecks = m.Pecks,
    };

    const int PositionMax = (1 << PositionBits) - 1, AngleSteps = 1 << AngleBits;
    // An even number of steps, so walking and sprinting speed are both exact.
    const int SpeedMax = (1 << SpeedBits) - 2;
    static int Pack(float v) => Mathf.RoundToInt(Mathf.Clamp01((v + Extent) / (2f * Extent)) * PositionMax);
    static float Unpack(int v) => (float)v / PositionMax * 2f * Extent - Extent;
    static int PackAngle(float a) => Mathf.RoundToInt(Mathf.Repeat(a, 360f) / 360f * AngleSteps) % AngleSteps;
    static float UnpackAngle(int a) => a * 360f / AngleSteps;
    static int PackSpeed(float s) => Mathf.Clamp(Mathf.RoundToInt(s / Bird.SprintSpeed * SpeedMax), 0, SpeedMax);
    static float UnpackSpeed(int s) => Mathf.Min(1f, (float)s / SpeedMax) * Bird.SprintSpeed;

    /// <summary>Reads and writes whole numbers a few bits at a time.</summary>
    struct Bits
    {
        readonly byte[] data;
        int at;

        public Bits(byte[] data) { this.data = data; at = 0; }
        public int ByteLength => (at + 7) / 8;

        public void Write(int value, int count)
        {
            for (int i = 0; i < count; i++, at++)
            {
                if ((at & 7) == 0) data[at >> 3] = 0;
                if ((value >> i & 1) != 0) data[at >> 3] |= (byte)(1 << (at & 7));
            }
        }

        public int Read(int count)
        {
            int value = 0;
            for (int i = 0; i < count; i++, at++)
                if (at >> 3 < data.Length && (data[at >> 3] >> (at & 7) & 1) != 0) value |= 1 << i;
            return value;
        }
    }
}
