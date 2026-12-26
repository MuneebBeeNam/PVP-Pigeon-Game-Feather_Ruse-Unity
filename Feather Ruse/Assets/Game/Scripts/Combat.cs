using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>Where a shot ended up.</summary>
public struct Shot
{
    public Vector3 End;
    /// <summary>Hit a bird or something solid rather than running out of range.</summary>
    public bool Stopped;
    public Bird Victim;
}

public enum HitKind : byte { Hit, Knockout, Ordinary }

/// <summary>
/// Shots, rockets, damage and gun pickups. The shooter's own machine shows a shot at once; the host decides what it did
/// and tells everyone else. Nothing here ever says which birds are players.
/// </summary>
public class Combat : NetworkBehaviour
{
    public static Combat Instance { get; private set; }

    const float BodyRadius = 0.3f, HealAfter = 5f, HealPerSecond = 14f, PadSeconds = 20f;
    const int NoSlot = FlockSync.MaxBirds;

    [SerializeField] WeaponPad padPrefab;

    /// <summary>One bit per pad that has a gun on it.</summary>
    readonly NetworkVariable<byte> padsUp = new();

    class Flying
    {
        public int Id = -1;
        public Bird Shooter;
        public Agent By; // server only
        public Vector3 At, Direction;
        public float Age;
        public bool Waiting; // reached a wall here; the host has yet to say so
        public GameObject View;
    }

    readonly List<Flying> rockets = new();
    readonly List<WeaponPad> pads = new();
    readonly float[] padBackAt = new float[8];
    MatchManager match;
    MapRoot padsFor;
    float padCheck, healCheck;
    byte nextRocket;

    void Awake() => match = GetComponent<MatchManager>();

    public override void OnNetworkSpawn() => Instance = this;

    public override void OnNetworkDespawn()
    {
        if (Instance == this) Instance = null;
        foreach (Flying r in rockets) if (r.View != null) Destroy(r.View);
        rockets.Clear();
        ClearPads();
    }

    // ------------------------------------------------------------ aiming

    /// <summary>How far a point is from a line that starts at from.</summary>
    public static float OffLine(Vector3 from, Vector3 direction, Vector3 point)
    {
        Vector3 to = point - from;
        return (to - direction * Mathf.Max(0f, Vector3.Dot(to, direction))).magnitude;
    }

    /// <summary>The first bird or solid thing along a line. slack widens the birds a little.</summary>
    public static Shot Trace(Vector3 from, Vector3 direction, float range, Bird self, float slack)
    {
        var shot = new Shot { End = from + direction * range };
        if (Physics.Raycast(from, direction, out RaycastHit hit, range, Layers.Solid))
        {
            shot.End = hit.point;
            shot.Stopped = true;
            range = hit.distance;
        }
        foreach (Bird b in Bird.All)
        {
            if (b == self || b.Out.Value) continue;
            if ((b.Centre - from).sqrMagnitude > (range + 2f) * (range + 2f)) continue;
            b.Spine(out Vector3 tail, out Vector3 head);
            float along = Nearest(from, direction, range, tail, head, out float off);
            if (off > BodyRadius + slack || along >= range) continue;
            range = along;
            shot.End = from + direction * along;
            shot.Stopped = true;
            shot.Victim = b;
        }
        return shot;
    }

    /// <summary>Distance along the line to where it passes closest to the segment a-b.</summary>
    static float Nearest(Vector3 from, Vector3 direction, float range, Vector3 a, Vector3 b, out float off)
    {
        Vector3 ab = b - a, w = from - a;
        float d = Vector3.Dot(direction, ab), e = ab.sqrMagnitude, f = Vector3.Dot(direction, w), g = Vector3.Dot(ab, w);
        float bottom = e - d * d;
        float t = bottom > 0.0001f ? Mathf.Clamp01((g - d * f) / bottom) : 0.5f;
        Vector3 on = a + ab * t;
        float along = Mathf.Clamp(Vector3.Dot(on - from, direction), 0f, range);
        off = (from + direction * along - on).magnitude;
        return along;
    }

    public static Vector3 Scatter(Vector3 direction, float degrees)
    {
        if (degrees <= 0f) return direction;
        Vector2 r = UnityEngine.Random.insideUnitCircle * degrees;
        Quaternion q = Quaternion.LookRotation(direction);
        return q * Quaternion.Euler(r.x, r.y, 0f) * Vector3.forward;
    }

    // ------------------------------------------------------------ shooting

    /// <summary>Called on the machine that pulls the trigger: a player's own, or the host for computer rivals.</summary>
    public void Fire(Bird shooter, Agent rival, Weapon w, Vector3 direction, float slack)
    {
        Vector3 from = shooter.GunPoint;
        if (w == Weapon.Rocket)
        {
            Launch(shooter, from, direction);
            if (IsServer) ServerLaunch(rival ?? match.AgentOf(shooter), rockets[^1]);
            else PlayerAgent.Local.FireRpc(w, from, direction, NoSlot);
            return;
        }
        Shot shot = Trace(from, direction, Weapons.Of(w).Range, shooter, slack);
        Show(shooter, w, shot);
        if (IsServer) ServerStrike(rival ?? match.AgentOf(shooter), shooter, w, from, shot);
        else PlayerAgent.Local.FireRpc(w, from, direction, (byte)(shot.Victim != null ? shot.Victim.Slot.Value : NoSlot));
    }

    static void Show(Bird shooter, Weapon w, Shot shot)
    {
        Replay.SawShot(shooter, w, shot);
        shooter.ShowFired(w, shot.End);
        if (shot.Victim != null) Effects.Puff(shot.End);
        else if (shot.Stopped) Effects.Impact(shot.End, (shooter.GunPoint - shot.End).normalized);
    }

    /// <summary>A joined player says they fired and what they saw it hit. They saw birds slightly in the past, so allow for that.</summary>
    public void ServerRemoteFire(Agent by, Weapon w, Vector3 from, Vector3 direction, int slot)
    {
        Bird shooter = by.Bird;
        if (shooter == null || shooter.Out.Value || direction.sqrMagnitude < 0.5f) return;
        if (!by.Gear.Accept(w)) { by.Player.ServerSendGear(); return; }
        if (shooter.Armed.Value != w) shooter.Armed.Value = w;
        direction.Normalize();
        if ((from - shooter.GunPoint).sqrMagnitude > 9f) from = shooter.GunPoint;
        if (w == Weapon.Rocket)
        {
            Launch(shooter, from, direction);
            ServerLaunch(by, rockets[^1]);
            return;
        }
        float range = Weapons.Of(w).Range;
        Bird victim = slot < NoSlot ? Bird.BySlot(slot) : null;
        var shot = new Shot { End = from + direction * range };
        if (Physics.Raycast(from, direction, out RaycastHit wall, range, Layers.Solid)) { shot.End = wall.point; shot.Stopped = true; range = wall.distance; }
        if (victim != null && victim != shooter && !victim.Out.Value && victim.ClosestLately(from, direction) < 0.95f)
        {
            float along = Vector3.Dot(victim.Centre - from, direction);
            if (along < range + 0.8f)
                shot = new Shot { End = from + direction * Mathf.Max(0f, along), Stopped = true, Victim = victim };
        }
        Show(shooter, w, shot);
        ServerStrike(by, shooter, w, from, shot);
    }

    void ServerStrike(Agent by, Bird shooter, Weapon w, Vector3 from, Shot shot)
    {
        if (NetworkManager.ConnectedClientsIds.Count > 1) ShotRpc(Pack(shooter, w, from, shot));
        Scare(shot.End, 3.5f);
        Scare(from, 3f);
        if (shot.Victim != null)
            Hurt(shot.Victim, Weapons.DamageAt(w, Vector3.Distance(from, shot.End)), by, shooter, w, from, Vector3.zero);
    }

    // A shot in eight bytes: who, which gun, where it ended, and what it hit.
    static ulong Pack(Bird shooter, Weapon w, Vector3 from, Shot shot)
    {
        // A shot into the sky is drawn as far as the edge of the packable box.
        Vector3 end = shot.End, way = end - from, low = BirdMotion.Room.min - from, high = BirdMotion.Room.max - from;
        float keep = 1f;
        for (int i = 0; i < 3; i++)
            if (Mathf.Abs(way[i]) > 0.001f) keep = Mathf.Min(keep, Mathf.Max(low[i] / way[i], high[i] / way[i]));
        var data = new byte[8];
        var bits = new Bits(data);
        bits.Write(shooter.Slot.Value, 5);
        bits.Write((int)w, 2);
        BirdMotion.WritePoint(ref bits, from + way * Mathf.Max(0f, keep));
        bits.Write(shot.Victim != null ? shot.Victim.Slot.Value : NoSlot, 6);
        bits.Write(shot.Stopped ? 1 : 0, 1);
        return BitConverter.ToUInt64(data, 0);
    }

    [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server, Delivery = RpcDelivery.Unreliable)]
    void ShotRpc(ulong packed)
    {
        var bits = new Bits(BitConverter.GetBytes(packed));
        Bird shooter = Bird.BySlot(bits.Read(5));
        var w = (Weapon)bits.Read(2);
        var shot = new Shot { End = BirdMotion.ReadPoint(ref bits) };
        int victim = bits.Read(6);
        shot.Stopped = bits.Read(1) == 1;
        if (victim < NoSlot) shot.Victim = Bird.BySlot(victim);
        if (shooter != null && !shooter.Mine) Show(shooter, w, shot); // the shooter has already seen it
    }

    // ------------------------------------------------------------ rockets

    void Launch(Bird shooter, Vector3 from, Vector3 direction)
    {
        Replay.SawRocket(shooter, from, direction);
        shooter.ShowFired(Weapon.Rocket, from + direction);
        rockets.Add(new Flying { Shooter = shooter, At = from, Direction = direction, View = Effects.NewRocket(from, direction) });
    }

    void ServerLaunch(Agent by, Flying rocket)
    {
        rocket.By = by;
        rocket.Id = nextRocket++;
        RocketRpc((byte)rocket.Id, rocket.Shooter.Slot.Value, rocket.At, rocket.Direction);
        Scare(rocket.At, 4f);
    }

    [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
    void RocketRpc(byte id, byte slot, Vector3 from, Vector3 direction)
    {
        Bird shooter = Bird.BySlot(slot);
        if (shooter == null) return;
        // The shooter's own rocket is already flying; it only needs its number.
        Flying mine = shooter.Mine ? rockets.Find(r => r.Id < 0) : null;
        if (mine == null) { Launch(shooter, from, direction); mine = rockets[^1]; }
        mine.Id = id;
    }

    void MoveRockets(float dt)
    {
        for (int i = rockets.Count - 1; i >= 0; i--)
        {
            Flying r = rockets[i];
            r.Age += dt;
            if (!r.Waiting)
            {
                float step = Weapons.RocketSpeed * dt;
                Shot shot = Trace(r.At, r.Direction, step, r.Shooter, 0.15f);
                r.At = shot.End;
                if (r.View != null) { r.View.SetActive(!Replay.Playing); r.View.transform.position = r.At; Effects.Trail(r.At - r.Direction * 0.3f, dt); }
                if (shot.Stopped && IsServer) { rockets.RemoveAt(i); ServerExplode(r, shot.Victim); continue; }
                if (shot.Stopped) { r.Waiting = true; r.Age = 0f; if (r.View != null) r.View.SetActive(false); }
            }
            if (r.Age < (r.Waiting ? 1.5f : 5f)) continue;
            rockets.RemoveAt(i); // flew off, or the host never confirmed it
            if (r.View != null) Destroy(r.View);
        }
    }

    void ServerExplode(Flying r, Bird direct)
    {
        Boom(r, r.At);
        ExplodeRpc((byte)r.Id, r.At);
        Vector3 from = r.At - r.Direction * 0.35f;
        bool charged = false; // one blast costs at most one point, however many ordinary pigeons it catches
        foreach (Bird b in Bird.All.ToArray())
        {
            if (b.Out.Value) continue;
            Vector3 way = b.Centre - from;
            float off = Mathf.Max(0f, way.magnitude - 0.4f);
            if (b != direct && (off > Weapons.BlastRadius || Physics.Linecast(from, b.Centre, Layers.Solid))) continue;
            float near = b == direct ? 1f : 1f - off / Weapons.BlastRadius;
            float damage = Mathf.Lerp(Weapons.BlastEdge, Weapons.Of(Weapon.Rocket).Damage, near) + (b == direct ? 10f : 0f);
            if (b == r.Shooter) damage *= 0.45f;
            bool ordinary = match.AgentOf(b) == null;
            Hurt(b, damage, r.By, r.Shooter, Weapon.Rocket, r.At, way.normalized * (7f * near) + Vector3.up * (2f + 4f * near), ordinary && charged);
            charged |= ordinary && b.Out.Value;
        }
        Scare(r.At, 9f);
    }

    [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
    void ExplodeRpc(byte id, Vector3 at)
    {
        Flying r = rockets.Find(x => x.Id == id);
        rockets.Remove(r);
        Boom(r, at);
    }

    static void Boom(Flying r, Vector3 at)
    {
        if (r?.View != null) Destroy(r.View);
        Replay.SawBlast(at);
        Effects.Explode(at);
        if (!Replay.Muted && PlayerControls.Instance != null) PlayerControls.Instance.Shake(at, 0.7f, 22f);
    }

    // ------------------------------------------------------------ damage, on the host

    void Hurt(Bird victim, float damage, Agent by, Bird shooter, Weapon w, Vector3 from, Vector3 push, bool free = false)
    {
        if (victim.Out.Value || match.State.Value == MatchState.Ended) return;
        victim.Health -= damage;
        victim.HurtAt = Time.time;
        Agent owner = match.AgentOf(victim);
        bool down = victim.Health <= 0f;
        if (!victim.FlownRemotely && push != Vector3.zero) victim.Shove(push);
        if (owner?.Player != null)
        {
            owner.Player.ServerSetHealth(victim.Health);
            owner.Player.HurtRpc(from, victim.FlownRemotely ? push : Vector3.zero);
        }
        else (victim.Brain as TravellingBrain)?.OnHurt(victim, from, by?.Bird);
        if (by?.Player != null && by.Bird != victim)
            by.Player.ConfirmRpc(!down ? HitKind.Hit : owner != null ? HitKind.Knockout : HitKind.Ordinary);
        if (down) match.ServerKnockOut(victim, owner, by, shooter, w, free);
    }

    /// <summary>Ordinary pigeons near a shot take off, as real ones would.</summary>
    void Scare(Vector3 at, float reach)
    {
        foreach (Bird b in Bird.All)
            if (!b.Out.Value && b.Brain is TravellingBrain brain && (b.transform.position - at).sqrMagnitude < reach * reach) brain.Scare(b, at);
    }

    void Heal(float dt)
    {
        foreach (Bird b in Bird.All)
            if (!b.Out.Value && b.Health < Weapons.MaxHealth && Time.time - b.HurtAt > HealAfter)
                b.Health = Mathf.Min(Weapons.MaxHealth, b.Health + HealPerSecond * dt);
        foreach (Agent a in match.Agents)
            if (a.Player != null && a.Bird != null) a.Player.ServerSetHealth(a.Bird.Health);
    }

    // ------------------------------------------------------------ gun pickups

    void ClearPads()
    {
        foreach (WeaponPad p in pads) if (p != null) Destroy(p.gameObject);
        pads.Clear();
        padsFor = null;
    }

    public void ServerResetPads()
    {
        if (MapRoot.Current != null) padsUp.Value = (byte)((1 << MapRoot.Current.pads.Length) - 1);
    }

    public bool PadIsUp(int index) => (padsUp.Value >> index & 1) != 0;

    void ServerCheckPads()
    {
        PadSpot[] spots = MapRoot.Current.pads;
        for (int i = 0; i < spots.Length; i++)
        {
            if (!PadIsUp(i))
            {
                if (Time.time >= padBackAt[i]) padsUp.Value |= (byte)(1 << i);
                continue;
            }
            foreach (Agent a in match.Agents)
            {
                if (a.Bird == null || a.Gear.Total(spots[i].weapon) >= Weapons.Of(spots[i].weapon).Most) continue;
                Vector3 off = a.Bird.transform.position - spots[i].position;
                if (Mathf.Abs(off.y) > 1.6f || new Vector2(off.x, off.z).sqrMagnitude > 1.4f) continue;
                a.Gear.PickUp(spots[i].weapon);
                if (a.Player != null) a.Player.ServerSendGear(spots[i].weapon);
                padsUp.Value &= (byte)~(1 << i);
                padBackAt[i] = Time.time + PadSeconds;
                break;
            }
        }
    }

    void Update()
    {
        if (!IsSpawned) return;
        MoveRockets(Time.deltaTime);
        MapRoot map = MapRoot.Current;
        if (map != padsFor)
        {
            ClearPads();
            padsFor = map;
            if (map != null)
                foreach (PadSpot spot in map.pads) pads.Add(Instantiate(padPrefab, spot.position, Quaternion.identity).Holding(spot.weapon));
            if (IsServer) ServerResetPads();
        }
        for (int i = 0; i < pads.Count; i++) pads[i].Up = PadIsUp(i);
        if (!IsServer || map == null) return;
        if (Time.time >= padCheck) { padCheck = Time.time + 0.1f; ServerCheckPads(); }
        if (Time.time >= healCheck) { healCheck = Time.time + 0.25f; Heal(0.25f); }
    }
}
