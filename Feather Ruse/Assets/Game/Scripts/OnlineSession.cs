using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Multiplayer;

/// <summary>Create, join and leave matches. The session service starts and stops netcode for online games.</summary>
public static class OnlineSession
{
    public const int MaxPlayers = 8;

    static ISession session;

    public static string Code => session?.Code;
    public static bool Online => session != null;
    /// <summary>Playing alone against computer rivals.</summary>
    public static bool Practising { get; private set; }

    /// <summary>How good the computer rivals are in practice. Kept on this device.</summary>
    public static BotLevel PracticeLevel
    {
        get => (BotLevel)UnityEngine.Mathf.Clamp(UnityEngine.PlayerPrefs.GetInt("bots", (int)BotLevel.Normal), 0, (int)BotLevel.Hard);
        set => UnityEngine.PlayerPrefs.SetInt("bots", (int)value);
    }

    public static async Task HostAsync()
    {
        await RequireSignIn();
        session = await MultiplayerService.Instance.CreateSessionAsync(NewOptions(isPrivate: true));
    }

    public static async Task JoinAsync(string code)
    {
        await RequireSignIn();
        session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant());
    }

    /// <summary>Join any open public match, or open one.</summary>
    public static async Task QuickMatchAsync()
    {
        await RequireSignIn();
        session = await MultiplayerService.Instance.MatchmakeSessionAsync(
            new QuickJoinOptions { CreateSession = true }, NewOptions(isPrivate: false));
    }

    /// <summary>Offline match against computer rivals.</summary>
    public static void Practice()
    {
        NetworkManager net = NetworkManager.Singleton;
        ((UnityTransport)net.NetworkConfig.NetworkTransport).SetConnectionData("127.0.0.1", 0, "127.0.0.1");
        Practising = true;
        if (!net.StartHost()) throw new InvalidOperationException("Could not start the practice match.");
    }

    public static async Task LeaveAsync()
    {
        ISession leaving = session;
        session = null;
        Practising = false;
        if (leaving != null)
        {
            // The session service shuts netcode down itself.
            try { await leaving.LeaveAsync(); }
            catch (SessionException) { /* already gone: the host left or the connection dropped */ }
        }
        NetworkManager net = NetworkManager.Singleton;
        if (net != null && net.IsListening && !net.ShutdownInProgress) net.Shutdown();
    }

    static SessionOptions NewOptions(bool isPrivate) =>
        new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = isPrivate, Name = "Feather Ruse" }.WithRelayNetwork();

    static async Task RequireSignIn()
    {
        if (!Agreement.Online) throw new InvalidOperationException("Online play isn't available here. Practice is!");
        if (!await PlayerAuthentication.SignedIn)
            throw new InvalidOperationException("Can't reach the online service. Check your connection, or try Practice.");
    }
}
