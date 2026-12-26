using Unity.Netcode;
using UnityEngine;

/// <summary>What one machine tells another about a bird: enough to keep it moving until told otherwise.</summary>
public struct BirdMotion : INetworkSerializable
{
    public Vector3 Position, Velocity;
    public float Facing;
    public BirdMode Mode;
    public bool Flapping;
    public int Pecks; // a small wrapping count, so a repeated packet does not peck twice
    /// <summary>Only while a gun is out: how far up it points, in degrees.</summary>
    public bool Aiming;
    public float Pitch;

    public Vector3 At(float age) => Position + Velocity * age;

    // 13 bits over 88 m is 1.1 cm steps; 12 bits over 50 m of height is 1.2 cm.
    const float CentreX = 8f, CentreZ = -15f, HalfFlat = 44f, LowY = -18f, HighY = 32f, TopSpeed = 13f;
    const int FlatBits = 13, HeightBits = 12, AngleBits = 8, SpeedBits = 7, PeckBits = 2, PitchBits = 6;
    const float MaxPitch = 70f;
    const int PointBits = FlatBits * 2 + HeightBits;
    public const int PeckMask = (1 << PeckBits) - 1;
    /// <summary>The most room one bird can take, in bits.</summary>
    public const int MaxBits = PointBits + AngleBits + PeckBits + 5 + PitchBits + SpeedBits * 3;

    /// <summary>Points outside this box can't be packed.</summary>
    public static readonly Bounds Room = new(new Vector3(CentreX, (LowY + HighY) / 2f, CentreZ), new Vector3(HalfFlat * 2f, HighY - LowY, HalfFlat * 2f));

    public static void WritePoint(ref Bits bits, Vector3 p)
    {
        bits.Write(Pack(p.x, CentreX - HalfFlat, CentreX + HalfFlat, FlatBits), FlatBits);
        bits.Write(Pack(p.z, CentreZ - HalfFlat, CentreZ + HalfFlat, FlatBits), FlatBits);
        bits.Write(Pack(p.y, LowY, HighY, HeightBits), HeightBits);
    }

    public static Vector3 ReadPoint(ref Bits bits)
    {
        Vector3 p;
        p.x = Unpack(bits.Read(FlatBits), CentreX - HalfFlat, CentreX + HalfFlat, FlatBits);
        p.z = Unpack(bits.Read(FlatBits), CentreZ - HalfFlat, CentreZ + HalfFlat, FlatBits);
        p.y = Unpack(bits.Read(HeightBits), LowY, HighY, HeightBits);
        return p;
    }

    public void Write(ref Bits bits)
    {
        WritePoint(ref bits, Position);
        bits.Write(PackAngle(Facing), AngleBits);
        bits.Write(Pecks, PeckBits);
        bits.Write((int)Mode, 2);
        bits.Write(Flapping ? 1 : 0, 1);
        bits.Write(Aiming ? 1 : 0, 1);
        if (Aiming) bits.Write(Pack(Pitch, -MaxPitch, MaxPitch, PitchBits), PitchBits);
        int x = PackSpeed(Velocity.x), y = PackSpeed(Velocity.y), z = PackSpeed(Velocity.z), still = PackSpeed(0f);
        bool moving = x != still || y != still || z != still;
        bits.Write(moving ? 1 : 0, 1);
        if (!moving) return;
        bits.Write(x, SpeedBits);
        bits.Write(z, SpeedBits);
        bits.Write(y, SpeedBits);
    }

    public static BirdMotion Read(ref Bits bits)
    {
        var m = new BirdMotion();
        m.Position = ReadPoint(ref bits);
        m.Facing = bits.Read(AngleBits) * 360f / (1 << AngleBits);
        m.Pecks = bits.Read(PeckBits);
        m.Mode = (BirdMode)Mathf.Min(bits.Read(2), 2);
        m.Flapping = bits.Read(1) == 1;
        m.Aiming = bits.Read(1) == 1;
        if (m.Aiming) m.Pitch = Unpack(bits.Read(PitchBits), -MaxPitch, MaxPitch, PitchBits);
        if (bits.Read(1) == 0) return m;
        m.Velocity.x = UnpackSpeed(bits.Read(SpeedBits));
        m.Velocity.z = UnpackSpeed(bits.Read(SpeedBits));
        m.Velocity.y = UnpackSpeed(bits.Read(SpeedBits));
        return m;
    }

    /// <summary>As the other side will see it.</summary>
    public BirdMotion Rounded()
    {
        var bits = new Bits(new byte[MaxBits / 8 + 1]);
        Write(ref bits);
        bits.Rewind();
        return Read(ref bits);
    }

    /// <summary>On its own, for a player's report to the host.</summary>
    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        var data = new byte[MaxBits / 8 + 1];
        var bits = new Bits(data);
        if (s.IsWriter) Write(ref bits);
        byte length = (byte)bits.ByteLength;
        s.SerializeValue(ref length);
        for (int i = 0; i < length && i < data.Length; i++) s.SerializeValue(ref data[i]);
        if (s.IsReader) this = Read(ref bits);
    }

    static int Pack(float v, float min, float max, int count) => Mathf.RoundToInt(Mathf.InverseLerp(min, max, v) * ((1 << count) - 1));
    static float Unpack(int v, float min, float max, int count) => Mathf.Lerp(min, max, (float)v / ((1 << count) - 1));
    static int PackAngle(float a) => Mathf.RoundToInt(Mathf.Repeat(a, 360f) / 360f * (1 << AngleBits)) & ((1 << AngleBits) - 1);
    // An even number of steps, so standing still is exact.
    const int SpeedMax = (1 << SpeedBits) - 2;
    static int PackSpeed(float s) => Mathf.RoundToInt(Mathf.InverseLerp(-TopSpeed, TopSpeed, s) * SpeedMax);
    static float UnpackSpeed(int s) => ((float)s / SpeedMax * 2f - 1f) * TopSpeed;
}

/// <summary>Decides when the other side's guess about a bird has drifted enough to be worth a correction.</summary>
public class MotionTrack
{
    const float ResendAfter = 0.25f, TurnDegrees = 9f;

    BirdMotion sent;
    float sentAt, resendAt;
    public bool Known;

    /// <summary>Each change is sent twice, because the packets can get lost.</summary>
    public bool Due(BirdMotion now, bool refresh)
    {
        bool changed = !Known || Drifted(now);
        bool resend = resendAt > 0f && Time.time >= resendAt;
        if (!changed && !resend && !refresh) return false;
        resendAt = changed ? Time.time + ResendAfter : resend ? 0f : resendAt;
        sent = now;
        sentAt = Time.time;
        Known = true;
        return true;
    }

    bool Drifted(BirdMotion now)
    {
        if (now.Mode != sent.Mode || now.Pecks != sent.Pecks || now.Flapping != sent.Flapping || now.Aiming != sent.Aiming) return true;
        bool still = now.Velocity == Vector3.zero;
        if (still != (sent.Velocity == Vector3.zero)) return true;
        float slack = still ? 0.06f : now.Mode == BirdMode.Air ? 0.22f : 0.15f;
        return (now.Position - sent.At(Time.time - sentAt)).sqrMagnitude > slack * slack
            || Mathf.Abs(Mathf.DeltaAngle(now.Facing, sent.Facing)) > TurnDegrees
            || Mathf.Abs(now.Pitch - sent.Pitch) > TurnDegrees;
    }
}

/// <summary>Reads and writes whole numbers a few bits at a time.</summary>
public struct Bits
{
    readonly byte[] data;
    int at;

    public Bits(byte[] data) { this.data = data; at = 0; }
    public int ByteLength => (at + 7) / 8;
    public void Rewind() => at = 0;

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
