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
    public Bird Bird;
    public int Score;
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

    [SerializeField] Bird birdPrefab;
    [Header("Tuning")]
    [Tooltip("Every pigeon on the map: players, computer rivals and ordinary birds together.")]
    public int birdCount = 20;
    public int minAgents = 4;
    public float matchSeconds = 300f;

    public readonly NetworkVariable<MatchState> State = new();
    public readonly NetworkVariable<double> EndsAt = new();
    public readonly NetworkVariable<int> MapIndex = new();
    public NetworkList<ScoreEntry> Scores;

    readonly List<Agent> agents = new();
    readonly List<Bird> birds = new();
    static readonly string[] BotNames = { "Bramble", "Flint", "Magpie", "Sable", "Rook", "Wren" };

    public float SecondsLeft => Mathf.Max(0f, (float)(EndsAt.Value - NetworkManager.ServerTime.Time));
    public IReadOnlyList<Agent> Agents => agents;
    public IReadOnlyList<Bird> Birds => birds;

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
        var a = new Agent { Id = clientId, Name = $"Player {clientId + 1}", Player = player };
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
            agents.Add(new Agent { Id = BotIdBase + (ulong)i, Name = BotNames[i % BotNames.Length] });
        foreach (Agent a in agents)
        {
            a.Score = 0;
            LeaveBird(a);
        }
        foreach (Agent a in agents) TakeBird(a);
        WriteScores();
        EndsAt.Value = NetworkManager.ServerTime.Time + matchSeconds;
        State.Value = MatchState.Playing;
    }

    void Update()
    {
        if (!IsSpawned || !IsServer) return;
        if (State.Value == MatchState.Playing && NetworkManager.ServerTime.Time >= EndsAt.Value) State.Value = MatchState.Ended;
    }

    /// <summary>Become one of the flock birds, away from other players. The old bird rejoins the flock.</summary>
    void TakeBird(Agent a)
    {
        LeaveBird(a);
        Bird best = null;
        float bestScore = float.MinValue;
        foreach (Bird b in birds)
        {
            if (b == null || agents.Exists(x => x.Bird == b)) continue;
            float nearest = 30f;
            foreach (Agent o in agents)
                if (o.Bird != null) nearest = Mathf.Min(nearest, Vector3.Distance(o.Bird.transform.position, b.transform.position));
            float score = nearest + UnityEngine.Random.Range(0f, 10f);
            if (score > bestScore) { bestScore = score; best = b; }
        }
        if (best == null) return;
        best.ServerRelease();
        best.Brain = a.Player == null ? new RivalBrain() : null;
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
