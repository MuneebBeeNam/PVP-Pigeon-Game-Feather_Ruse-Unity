using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public enum MatchState : byte { Lobby, Playing, Ended }

public enum MatchEvent : byte { Banked, Unmasked, HitInnocent }

public struct ScoreEntry : INetworkSerializable, IEquatable<ScoreEntry>
{
    public ulong Id;
    public FixedString32Bytes Name;
    public int Score;

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Id);
        s.SerializeValue(ref Name);
        s.SerializeValue(ref Score);
    }

    public bool Equals(ScoreEntry o) => Id == o.Id && Score == o.Score && Name.Equals(o.Name);
}

/// <summary>A competitor, human or computer. Lives on the server only.</summary>
public class Agent
{
    public ulong Id;
    public string Name;
    public PlayerAgent Player; // null for computer rivals
    public Bird Bird;
    public int Score;
    public int Carrying;
    public float NextPeck, NextShot, RedisguiseAt;
}

/// <summary>
/// Owns match state and every rule. All of it runs on the server; clients send requests and draw results.
/// Spawned by the host, so clients receive it with the rest of the world.
/// </summary>
public class MatchManager : NetworkBehaviour
{
    public const int MaxCarry = 3;
    public const int BankPoints = 2, UnmaskPoints = 3, InnocentPenalty = 2;
    public const float ShotCooldown = 2f, PeckCooldown = 0.5f;
    const float PeckReach = 1.7f, SledReach = 3.4f;
    const float SnowballSpeed = 17f, SnowballGravity = 7f, SnowballRadius = 0.16f, SnowballLife = 2.5f;
    const ulong BotIdBase = 1UL << 40;

    public static MatchManager Instance { get; private set; }
    public static event Action<MatchManager> Ready;

    [SerializeField] Bird birdPrefab;
    [SerializeField] Present presentPrefab;
    [Header("Tuning")]
    public int flockSize = 30;
    public int presentCount = 9;
    public int minAgents = 4;
    public float matchSeconds = 240f;

    public readonly NetworkVariable<MatchState> State = new();
    public readonly NetworkVariable<double> EndsAt = new();
    public readonly NetworkVariable<int> MapIndex = new();
    public NetworkList<ScoreEntry> Scores;

    public event Action<MatchEvent, string, string> Happened;
    public event Action<Vector3, Vector3> SnowballFired;
    public event Action<Vector3> SnowballLanded;

    readonly List<Agent> agents = new();
    readonly List<Bird> birds = new();
    readonly List<Present> presents = new();
    readonly List<Shot> shots = new();
    readonly List<float> restocks = new();
    static readonly string[] BotNames = { "Pip", "Clove", "Bramble", "Nutmeg", "Tinsel", "Figgy" };

    class Shot
    {
        public Agent Owner;
        public Vector3 Position, Velocity;
        public float Age;
    }

    public float SecondsLeft => Mathf.Max(0f, (float)(EndsAt.Value - NetworkManager.ServerTime.Time));
    public IReadOnlyList<Agent> Agents => agents;
    public IReadOnlyList<Bird> Birds => birds;

    void Awake() => Scores = new NetworkList<ScoreEntry>();

    public override void OnNetworkSpawn()
    {
        Instance = this;
        Ready?.Invoke(this);
    }

    public override void OnNetworkDespawn()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------ server: setup

    /// <summary>Fill the market once the map is loaded.</summary>
    public void ServerPopulate()
    {
        if (!IsServer || birds.Count > 0) return;
        for (int i = 0; i < Mathf.Min(flockSize, FlockSync.MaxBirds); i++)
        {
            Bird b = Instantiate(birdPrefab, MapRoot.Current.RandomPoint(), Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            b.Slot.Value = (byte)i;
            b.Scarf.Value = (byte)UnityEngine.Random.Range(0, Palette.Scarves.Length);
            b.Brain = new FlockBrain();
            b.NetworkObject.Spawn(true);
            birds.Add(b);
        }
        foreach (Agent a in agents) if (a.Bird == null) TakeDisguise(a);
    }

    public Agent ServerAddPlayer(PlayerAgent player, ulong clientId)
    {
        var a = new Agent { Id = clientId, Name = $"Agent {clientId + 1}", Player = player };
        agents.Add(a);
        if (birds.Count > 0) TakeDisguise(a);
        WriteScores();
        return a;
    }

    public void ServerRename(Agent a, string name)
    {
        a.Name = name;
        WriteScores();
    }

    public void ServerRemove(Agent a)
    {
        if (!agents.Remove(a)) return;
        ReleaseBird(a);
        if (IsSpawned) WriteScores();
    }

    public void ServerStartMatch()
    {
        if (!IsServer || State.Value == MatchState.Playing || birds.Count == 0) return;
        foreach (Agent bot in agents.FindAll(a => a.Player == null)) ServerRemove(bot);
        for (int i = 0; agents.Count < minAgents; i++)
            agents.Add(new Agent { Id = BotIdBase + (ulong)i, Name = BotNames[i % BotNames.Length] });

        shots.Clear();
        restocks.Clear();
        foreach (Present p in presents) if (p != null && p.IsSpawned) p.NetworkObject.Despawn();
        presents.Clear();
        for (int i = 0; i < presentCount; i++) SpawnPresentAtFreeSpot();
        foreach (Agent a in agents)
        {
            a.Score = 0;
            a.Carrying = 0;
            a.RedisguiseAt = 0f;
            ReleaseBird(a);
        }
        foreach (Agent a in agents) TakeDisguise(a);
        WriteScores();
        EndsAt.Value = NetworkManager.ServerTime.Time + matchSeconds;
        State.Value = MatchState.Playing;
    }

    // ------------------------------------------------------------ server: loop

    void Update()
    {
        if (!IsSpawned || !IsServer) return;
        if (State.Value == MatchState.Playing && NetworkManager.ServerTime.Time >= EndsAt.Value)
        {
            State.Value = MatchState.Ended;
            shots.Clear();
        }
        foreach (Agent a in agents)
        {
            if (a.RedisguiseAt <= 0f || Time.time < a.RedisguiseAt) continue;
            a.RedisguiseAt = 0f;
            TakeDisguise(a);
        }
        for (int i = restocks.Count - 1; i >= 0; i--)
        {
            if (Time.time < restocks[i]) continue;
            restocks.RemoveAt(i);
            if (State.Value == MatchState.Playing) SpawnPresentAtFreeSpot();
        }
    }

    void FixedUpdate()
    {
        if (!IsSpawned || !IsServer) return;
        float dt = Time.fixedDeltaTime;
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            Shot s = shots[i];
            Vector3 step = s.Velocity * dt;
            s.Velocity += Vector3.down * (SnowballGravity * dt);
            s.Age += dt;
            if (Physics.SphereCast(s.Position, SnowballRadius, step.normalized, out RaycastHit hit, step.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                Bird target = hit.collider.GetComponentInParent<Bird>();
                if (target != null && target == s.Owner.Bird) { s.Position += step; continue; }
                shots.RemoveAt(i);
                SnowballLandedRpc(hit.point);
                if (target != null) ResolveHit(s.Owner, target);
            }
            else if (s.Age > SnowballLife) shots.RemoveAt(i);
            else s.Position += step;
        }
    }

    // ------------------------------------------------------------ server: actions

    public void TryPeck(Agent a)
    {
        if (a.Bird == null || a.Bird.Snowed.Value || Time.time < a.NextPeck) return;
        a.NextPeck = Time.time + PeckCooldown;
        a.Bird.ServerPeck();
        if (State.Value != MatchState.Playing) return;

        Vector3 at = a.Bird.transform.position;
        Transform sled = MapRoot.Current.NearestSled(at);
        if (a.Carrying > 0 && sled != null && Flat(sled.position - at) < SledReach)
        {
            a.Score += a.Carrying * BankPoints;
            a.Carrying = 0;
            Sync(a);
            WriteScores();
            HappenedRpc(MatchEvent.Banked, a.Name, default);
            return;
        }
        Present p = NearestPresent(at);
        if (p == null || a.Carrying >= MaxCarry || Flat(p.transform.position - at) > PeckReach) return;
        presents.Remove(p);
        p.NetworkObject.Despawn();
        restocks.Add(Time.time + UnityEngine.Random.Range(5f, 12f));
        a.Carrying++;
        Sync(a);
    }

    public void TryShoot(Agent a, Vector3 aim)
    {
        if (State.Value != MatchState.Playing || a.Bird == null || a.Bird.Snowed.Value || Time.time < a.NextShot) return;
        if (!float.IsFinite(aim.x + aim.y + aim.z) || aim.sqrMagnitude < 0.01f) return;
        a.NextShot = Time.time + ShotCooldown;
        aim.Normalize();
        aim.y = Mathf.Clamp(aim.y, -0.5f, 0.7f);
        a.Bird.ServerDrawLauncher(aim, 2.5f);
        Vector3 from = a.Bird.transform.position + Vector3.up * 0.75f;
        shots.Add(new Shot { Owner = a, Position = from, Velocity = aim * SnowballSpeed });
        SnowballFiredRpc(from, aim * SnowballSpeed);
    }

    void ResolveHit(Agent shooter, Bird target)
    {
        if (State.Value != MatchState.Playing || target.Snowed.Value) return;
        Agent victim = agents.Find(x => x.Bird == target);
        if (victim == null)
        {
            shooter.Score = Mathf.Max(0, shooter.Score - InnocentPenalty);
            target.ServerSnow(1.6f);
            if (shooter.Bird != null) shooter.Bird.ServerExpose(5f);
            HappenedRpc(MatchEvent.HitInnocent, shooter.Name, default);
        }
        else
        {
            shooter.Score += UnmaskPoints;
            for (int i = 0; i < victim.Carrying; i++) restocks.Add(Time.time + 0.5f * i);
            victim.Carrying = 0;
            target.ServerSnow(2.5f);
            target.Move = Vector3.zero;
            victim.RedisguiseAt = Time.time + 2.6f;
            Sync(victim);
            HappenedRpc(MatchEvent.Unmasked, shooter.Name, victim.Name);
        }
        WriteScores();
    }

    // ------------------------------------------------------------ server: disguises and presents

    /// <summary>Slip into a random flock bird, away from other agents. The old bird rejoins the flock.</summary>
    void TakeDisguise(Agent a)
    {
        ReleaseBird(a);
        Bird best = null;
        float bestScore = float.MinValue;
        foreach (Bird b in birds)
        {
            if (b == null || b.Snowed.Value || agents.Exists(x => x.Bird == b)) continue;
            float nearest = 15f;
            foreach (Agent o in agents)
                if (o.Bird != null) nearest = Mathf.Min(nearest, Flat(o.Bird.transform.position - b.transform.position));
            float score = nearest + UnityEngine.Random.Range(0f, 8f);
            if (score > bestScore) { bestScore = score; best = b; }
        }
        if (best == null) { a.RedisguiseAt = Time.time + 0.5f; return; }
        best.ServerReset();
        best.Brain = a.Player == null ? new RivalBrain(a) : null;
        a.Bird = best;
        Sync(a);
    }

    void ReleaseBird(Agent a)
    {
        Bird b = a.Bird;
        a.Bird = null;
        if (b == null || !b.IsSpawned) return;
        b.ServerReset();
        b.Brain = new FlockBrain();
    }

    void SpawnPresentAtFreeSpot()
    {
        Transform[] spots = MapRoot.Current.presentSpots;
        int start = UnityEngine.Random.Range(0, spots.Length);
        for (int i = 0; i < spots.Length; i++)
        {
            Transform spot = spots[(start + i) % spots.Length];
            if (presents.Exists(p => p.Spot == spot)) continue;
            Present present = Instantiate(presentPrefab, spot.position, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            present.Kind.Value = (byte)UnityEngine.Random.Range(0, 3);
            present.Spot = spot;
            present.NetworkObject.Spawn(true);
            presents.Add(present);
            return;
        }
    }

    public Present NearestPresent(Vector3 from)
    {
        Present best = null;
        float bestDistance = float.MaxValue;
        foreach (Present p in presents)
        {
            float d = Flat(p.transform.position - from);
            if (d < bestDistance) { bestDistance = d; best = p; }
        }
        return best;
    }

    /// <summary>A bird that has visibly given itself away. Computer rivals only react to what a player could see.</summary>
    public Bird FindSuspect(Bird self, float range)
    {
        foreach (Bird b in birds)
            if (b != self && !b.Snowed.Value && (b.LauncherOut.Value || b.Exposed.Value)
                && Flat(b.transform.position - self.transform.position) < range) return b;
        return null;
    }

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

    void Sync(Agent a)
    {
        if (a.Player != null) a.Player.ServerSync(a);
    }

    void WriteScores()
    {
        if (!IsSpawned) return;
        for (int i = Scores.Count - 1; i >= agents.Count; i--) Scores.RemoveAt(i);
        for (int i = 0; i < agents.Count; i++)
        {
            var e = new ScoreEntry { Id = agents[i].Id, Name = agents[i].Name, Score = agents[i].Score };
            if (i >= Scores.Count) Scores.Add(e);
            else if (!Scores[i].Equals(e)) Scores[i] = e;
        }
    }

    // ------------------------------------------------------------ everyone

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    void HappenedRpc(MatchEvent what, FixedString32Bytes who, FixedString32Bytes other)
        => Happened?.Invoke(what, who.ToString(), other.ToString());

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    void SnowballFiredRpc(Vector3 from, Vector3 velocity) => SnowballFired?.Invoke(from, velocity);

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    void SnowballLandedRpc(Vector3 at) => SnowballLanded?.Invoke(at);
}
