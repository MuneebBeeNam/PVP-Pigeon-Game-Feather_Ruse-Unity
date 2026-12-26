using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using UnityEngine;

/// <summary>
/// Whether the player has accepted the terms and privacy policy, and whether they may play online. Nobody is signed in
/// or connected to anything before that. Unity's sign-in is not meant for children, so under-13s play offline only.
/// </summary>
public static class Agreement
{
    /// <summary>Raise this when the documents change in a way that matters, and everybody is asked again.</summary>
    const int Version = 1;
    const int OnlineAge = 13;

    public static bool Accepted => PlayerPrefs.GetInt("legal.version", 0) >= Version;
    public static bool Online => Accepted && PlayerPrefs.GetInt("legal.online", 0) == 1;

    /// <summary>The engine has statistics of its own that would call home at startup. The game doesn't use them.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void NoStatistics()
    {
        UnityEngine.Analytics.Analytics.initializeOnStartup = false;
        UnityEngine.Analytics.Analytics.enabled = false;
        UnityEngine.Analytics.Analytics.deviceStatsEnabled = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void SignInAtStartup()
    {
        if (Online) PlayerAuthentication.SignIn();
    }

    public static bool Plausible(int birthYear) => birthYear > DateTime.Now.Year - 120 && birthYear <= DateTime.Now.Year;

    /// <summary>Only the outcome is kept, never the year itself. In the year somebody turns 13 they may still be 12.</summary>
    public static void Accept(int birthYear)
    {
        PlayerPrefs.SetInt("legal.version", Version);
        PlayerPrefs.SetInt("legal.online", DateTime.Now.Year - birthYear > OnlineAge ? 1 : 0);
        PlayerPrefs.Save();
        if (Online) PlayerAuthentication.SignIn();
    }

    /// <summary>Deletes the anonymous player ID and everything kept on this device.</summary>
    public static async Task ForgetAsync()
    {
        if (Online)
        {
            if (!await PlayerAuthentication.SignedIn) throw new InvalidOperationException("Connect to the internet, start the game again, and then try once more.");
            await AuthenticationService.Instance.DeleteAccountAsync();
        }
        PlayerPrefs.DeleteAll();
        PlayerPrefs.Save();
        PlayerAuthentication.Forget();
    }

    /// <summary>The documents are published with these blanks filled in. Until then the game points to its project page.</summary>
    public static string Fill(string document) => document
        .Replace("[YOUR NAME OR COMPANY]", "the developer of Feather Ruse")
        .Replace("[YOUR EMAIL]", "the Issues page at github.com/MuneebBeeNam/PVP-Pigeon-Game-Feather_Ruse-Unity")
        .Replace("[YOUR COUNTRY]", "the country where the developer is based");
}
