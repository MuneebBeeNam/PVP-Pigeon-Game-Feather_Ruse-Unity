using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Loads the current map, spawns the match object when hosting, and turns the title camera.</summary>
public class GameBoot : MonoBehaviour
{
    public static GameBoot Instance { get; private set; }

    [SerializeField] MapCatalog catalog;
    [SerializeField] MatchManager matchPrefab;
    [SerializeField] GameObject titleCamera, playCamera;

    int loadedMap = -1;
    bool loading;

    public MapCatalog Catalog => catalog;
    /// <summary>The map the next hosted match uses.</summary>
    public int ChosenMap { get; set; }

    void Awake()
    {
        Instance = this;
        Application.targetFrameRate = 60;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
    }

    void Start()
    {
        NetworkManager.Singleton.OnServerStarted += OnServerStarted;
        MatchManager.Ready += OnMatchReady;
        StartCoroutine(LoadMap(ChosenMap));
    }

    void OnDestroy()
    {
        MatchManager.Ready -= OnMatchReady;
        if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnServerStarted -= OnServerStarted;
    }

    void OnServerStarted()
    {
        MatchManager match = Instantiate(matchPrefab);
        match.MapIndex.Value = ChosenMap;
        match.NetworkObject.Spawn();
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
        Quaternion turn = Quaternion.Euler(0f, 205f + Time.time * 4f, 0f);
        titleCamera.transform.position = focus + turn * new Vector3(0f, 8.2f, -22.5f);
        titleCamera.transform.LookAt(focus + Vector3.up * 6.4f);
        titleCamera.transform.Rotate(0f, -7f, 0f, Space.World); // keep the tree clear of the menu panel
    }
}
