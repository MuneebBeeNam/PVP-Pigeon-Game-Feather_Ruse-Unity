using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public enum MatchState : byte { Lobby, Playing, Ended }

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
    /// <summary>Null while knocked out.</summary>
    public Bird Bird;
    public Arsenal Gear;
    public int Score;
    public float OutAt, BackAt;
}

/// <summary>
/// Owns match state and every rule. All of it runs on the server; clients send requests and draw results.
/// Spawned by the host, so clients receive it with the rest of the world.
/// </summary>
public class MatchManager : NetworkBehaviour
{
    const ulong BotIdBase = 1UL << 40;

    public static MatchManager Instance { get; private set; }
    public static event Action<MatchManager> Ready;
    /// <summary>Raised on every machine: winner, loser (NobodyIndex for an ordinary pigeon), gun. Numbers are places in Scores.</summary>
    public static event Action<int, int, Weapon> KnockedOut;
    public const int NobodyIndex = 255;

    [SerializeField] Bird birdPrefab;
    [Header("Tuning")]
    [Tooltip("Every pigeon on the map: players, computer rivals and ordinary birds together.")]
    public int birdCount = 20;
    public int minAgents = 4;
    public float matchSeconds = 300f;
    public int winScore = 20;
    [Tooltip("Seconds a knocked out player waits before becoming another pigeon.")]
    public float outSeconds = 3.5f;

    public readonly NetworkVariable<MatchState> State = new();
    public readonly NetworkVariable<double> EndsAt = new();
    public readonly NetworkVariable<int> MapIndex = new();
    public NetworkList<ScoreEntry> Scores;

    readonly List<Agent> agents = new();
    readonly List<Bird> birds = new();
    readonly List<(Bird bird, float at)> away = new();
    static readonly string[] BotNames = { "Bramble", "Flint", "Magpie", "Sable", "Rook", "Wren" };

    public float SecondsLeft => Mathf.Max(0f, (float)(EndsAt.Value - NetworkManager.ServerTime.Time));
    public IReadOnlyList<Agent> Agents => agents;
    public IReadOnlyList<Bird> Birds => birds;
    /// <summary>Practice uses the level picked on the title screen. Online, empty seats get the middle one.</summary>
    static BotLevel Level => OnlineSession.Online ? BotLevel.Normal : OnlineSession.PracticeLevel;
    public Agent AgentOf(Bird b) => agents.Find(a => a.Bird == b);

    void Awake() => Scores = new NetworkList<ScoreEntry>();

    public override void OnNetworkSpawn()
    {
        Instance = this;
        if (IsServer) MapIndex.Value = GameBoot.Instance.ChosenMap;
        Ready?.Invoke(this);
    }

    public override void OnNetworkDespawn()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------ server

    /// <summary>Fill the roof once the map is loaded.</summary>
    public void ServerPopulate()
    {
        if (!IsServer || birds.Count > 0) return;
        for (int i = 0; i < Mathf.Min(birdCount, FlockSync.MaxBirds); i++)
        {
            Bird b = Instantiate(birdPrefab, MapRoot.Current.RandomSpot(), Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            b.SlotToTake = (byte)i;
            b.Brain = new FlockBrain();
            b.NetworkObject.Spawn(true);
            birds.Add(b);
        }
        foreach (Agent a in agents) if (a.Bird == null) TakeBird(a);
    }

    public Agent ServerAddPlayer(PlayerAgent player, ulong clientId)
    {
        var a = new Agent { Id = clientId, Name = $"Player {clientId + 1}", Player = player, Gear = player.IsOwner ? player.Gear : new Arsenal() };
        // Somebody real takes a computer rival's seat.
        Agent bot = State.Value == MatchState.Playing && agents.Count >= minAgents ? agents.FindLast(x => x.Player == null) : null;
        if (bot != null) ServerRemove(bot);
        agents.Add(a);
        if (birds.Count > 0) TakeBird(a);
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
        LeaveBird(a);
        if (IsSpawned) WriteScores();
    }

    public void ServerStartMatch()
    {
        if (!IsServer || State.Value == MatchState.Playing || birds.Count == 0) return;
        foreach (Agent bot in agents.FindAll(a => a.Player == null)) ServerRemove(bot);
        for (int i = 0; agents.Count < minAgents; i++)
            agents.Add(new Agent { Id = BotIdBase + (ulong)i, Name = BotNames[i % BotNames.Length], Gear = new Arsenal() });
        foreach (Agent a in agents)
        {
            a.Score = 0;
            LeaveBird(a);
        }
        for (int i = away.Count - 1; i >= 0; i--) Return(i);
        Combat.Instance.ServerResetPads();
        foreach (Agent a in agents) TakeBird(a);
        WriteScores();
        EndsAt.Value = NetworkManager.ServerTime.Time + matchSeconds;
        State.Value = MatchState.Playing;
    }

    void Update()
    {
        if (!IsSpawned || !IsServer) return;
        if (State.Value == MatchState.Playing && NetworkManager.ServerTime.Time >= EndsAt.Value) State.Value = MatchState.Ended;
        // Practice has nobody to wait for.
        if (State.Value == MatchState.Lobby && OnlineSession.Practising && birds.Count > 0 && agents.Count > 0) ServerStartMatch();
        for (int i = away.Count - 1; i >= 0; i--) if (Time.time >= away[i].at) Return(i);
        foreach (Agent a in agents) if (a.Bird == null && birds.Count > 0 && Time.time >= a.BackAt) TakeBird(a);
    }

    /// <summary>A bird ran out of health. free is true when this one should not cost the shooter a point.</summary>
    public void ServerKnockOut(Bird bird, Agent loser, Agent winner, Bird shooter, Weapon w, bool free)
    {
        if (loser != null)
        {
            loser.Bird = null;
            loser.OutAt = Time.time;
            loser.BackAt = Time.time + outSeconds;
            if (loser.Player != null)
            {
                loser.Player.ServerSync(loser);
                if (shooter != null && shooter != bird)
                {
                    // They see it again through the shooter's eyes first.
                    loser.BackAt = Time.time + Replay.Total + 0.1f;
                    loser.Player.ReplayRpc(shooter.Slot.Value, bird.Slot.Value, w);
                }
            }
        }
        bird.ServerRelease();
        bird.Out.Value = true;
        away.Add((bird, Time.time + UnityEngine.Random.Range(5f, 8f)));

        bool counts = State.Value == MatchState.Playing && winner != null && winner != loser && !free;
        if (counts) winner.Score = Mathf.Max(0, winner.Score + (loser != null ? 1 : -1));
        if (loser != null || counts) KnockOutRpc(Place(winner == loser ? null : winner), Place(loser), w);
        WriteScores();
        if (counts && winner.Score >= winScore) State.Value = MatchState.Ended;
    }

    /// <summary>They skipped the replay, but still wait as long as anybody else.</summary>
    public void ServerHurry(Agent a)
    {
        if (a.Bird == null) a.BackAt = Mathf.Min(a.BackAt, a.OutAt + outSeconds);
    }

    byte Place(Agent a) => (byte)(a == null ? NobodyIndex : agents.IndexOf(a));

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void KnockOutRpc(byte winner, byte loser, Weapon w) => KnockedOut?.Invoke(winner, loser, w);

    /// <summary>A knocked out bird flies back in somewhere else, as an ordinary pigeon.</summary>
    void Return(int index)
    {
        Bird b = away[index].bird;
        away.RemoveAt(index);
        if (b == null || !b.IsSpawned) return;
        b.ServerMove(MapRoot.Current.RandomSpot() + Vector3.up * UnityEngine.Random.Range(2f, 5f));
        b.Out.Value = false;
    }

    /// <summary>Become one of the flock birds, away from other players. The old bird rejoins the flock.</summary>
    void TakeBird(Agent a)
    {
        LeaveBird(a);
        Bird best = null;
        float bestScore = float.MinValue;
        foreach (Bird b in birds)
        {
            if (b == null || b.Out.Value || agents.Exists(x => x.Bird == b)) continue;
            float nearest = 30f;
            foreach (Agent o in agents)
                if (o.Bird != null) nearest = Mathf.Min(nearest, Vector3.Distance(o.Bird.transform.position, b.transform.position));
            float score = nearest + UnityEngine.Random.Range(0f, 10f);
            if (score > bestScore) { bestScore = score; best = b; }
        }
        if (best == null) return;
        best.ServerRelease();
        a.Gear.Reset();
        best.Brain = a.Player == null ? new RivalBrain(a.Gear, Level) : null;
        a.Bird = best;
        if (a.Player != null) a.Player.ServerSync(a);
    }

    static void LeaveBird(Agent a)
    {
        Bird b = a.Bird;
        a.Bird = null;
        if (b != null && b.IsSpawned) b.ServerRelease();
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
}
