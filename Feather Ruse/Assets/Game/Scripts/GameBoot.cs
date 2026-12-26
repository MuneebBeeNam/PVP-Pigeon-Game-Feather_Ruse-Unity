using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Loads the current map, spawns the match object when hosting, and turns the title camera.</summary>
[DefaultExecutionOrder(-100)]
public class GameBoot : MonoBehaviour
{
    public static GameBoot Instance { get; private set; }

    [SerializeField] MapCatalog catalog;
    [SerializeField] MatchManager matchPrefab;
    [SerializeField] GameObject titleCamera, playCamera;

    int loadedMap = -1;
    bool loading, started;

    public MapCatalog Catalog => catalog;
    /// <summary>The map the next hosted match uses. It also shows behind the title screen.</summary>
    public int ChosenMap
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt("map", 0), 0, catalog.maps.Length - 1);
        set
        {
            PlayerPrefs.SetInt("map", value);
            if (MatchManager.Instance == null && started) StartCoroutine(LoadMap(value));
        }
    }

    void Awake()
    {
        Instance = this;
        Application.targetFrameRate = 60;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        // Birds pass each other in the air instead of bumping.
        Physics.IgnoreLayerCollision(Layers.Bird, Layers.Bird);
    }

    void Start()
    {
        NetworkManager.Singleton.OnServerStarted += OnServerStarted;
        MatchManager.Ready += OnMatchReady;
        started = true;
        StartCoroutine(LoadMap(ChosenMap));
    }

    void OnDestroy()
    {
        MatchManager.Ready -= OnMatchReady;
        if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnServerStarted -= OnServerStarted;
    }

    void OnServerStarted()
    {
        Instantiate(matchPrefab).NetworkObject.Spawn();
    }

    void OnMatchReady(MatchManager match) => StartCoroutine(PrepareMatch(match));

    IEnumerator PrepareMatch(MatchManager match)
    {
        yield return LoadMap(match.MapIndex.Value);
        if (match != null && match.IsSpawned && match.IsServer) match.ServerPopulate();
    }

    IEnumerator LoadMap(int index)
    {
        while (loading) yield return null;
        if (index == loadedMap || index < 0 || index >= catalog.maps.Length) yield break;
        loading = true;
        if (loadedMap >= 0) yield return SceneManager.UnloadSceneAsync(catalog.maps[loadedMap].sceneName);
        string scene = catalog.maps[index].sceneName;
        yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Additive);
        // The map owns the fog, sky and ambient light.
        SceneManager.SetActiveScene(SceneManager.GetSceneByName(scene));
        Physics.SyncTransforms();
        loadedMap = index;
        loading = false;
    }

    void LateUpdate()
    {
        bool playing = PlayerAgent.Local != null && PlayerAgent.Local.Bird != null;
        if (titleCamera.activeSelf == playing) titleCamera.SetActive(!playing);
        if (playCamera.activeSelf != playing) playCamera.SetActive(playing);
        if (playing || MapRoot.Current == null) return;
        Vector3 focus = MapRoot.Current.titleFocus.position;
        Quaternion turn = Quaternion.Euler(0f, 24f * Mathf.Sin(Time.time * 0.06f), 0f);
        titleCamera.transform.position = focus + turn * MapRoot.Current.titleFocus.forward * -14f + Vector3.up * 0.6f;
        titleCamera.transform.LookAt(focus + Vector3.up * 0.4f);
        titleCamera.transform.Rotate(0f, -9f, 0f, Space.World); // keep the view clear of the menu panel
    }
}
