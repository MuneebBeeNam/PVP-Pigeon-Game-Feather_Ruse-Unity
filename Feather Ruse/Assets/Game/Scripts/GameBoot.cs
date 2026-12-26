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
    [SerializeField] GameObject titleCamera, playCamera, titleBird;

    // The home screen's view: the bird right of the words, the length of the roof behind it.
    static readonly Vector3 stage = new(2.5f, 0f, 7f);
    const float stageYaw = 187f;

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
        if (loadedMap >= 0)
        {
            // A joined player who had another map open has already been sent the match, and it was created in the map
            // that is about to go. Move it to safety first.
            Scene old = SceneManager.GetSceneByName(catalog.maps[loadedMap].sceneName);
            SceneManager.SetActiveScene(gameObject.scene);
            foreach (GameObject root in old.GetRootGameObjects())
                if (root.TryGetComponent(out NetworkObject _)) SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            yield return SceneManager.UnloadSceneAsync(old);
        }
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
        bool playing = PlayerAgent.Local != null && PlayerAgent.Local.Joined;
        if (titleCamera.activeSelf == playing) titleCamera.SetActive(!playing);
        if (playCamera.activeSelf != playing) playCamera.SetActive(playing);
        // Back from somebody else's match: show the player's own choice again.
        if (!playing && !loading && loadedMap >= 0 && loadedMap != ChosenMap && MatchManager.Instance == null && !NetworkManager.Singleton.IsListening)
            StartCoroutine(LoadMap(ChosenMap));
        bool showBird = !playing && MapRoot.Current != null;
        if (titleBird.activeSelf != showBird) titleBird.SetActive(showBird);
        if (!showBird) return;
        Quaternion turn = Quaternion.Euler(0f, stageYaw + 5f * Mathf.Sin(Time.time * 0.25f), 0f);
        titleBird.transform.SetPositionAndRotation(stage, Quaternion.Euler(0f, stageYaw - 146f, 0f));
        titleCamera.transform.position = stage + turn * new Vector3(-0.62f, 0.72f, -2.1f);
        titleCamera.transform.rotation = turn * Quaternion.Euler(4f, 0f, 0f);
    }
}
