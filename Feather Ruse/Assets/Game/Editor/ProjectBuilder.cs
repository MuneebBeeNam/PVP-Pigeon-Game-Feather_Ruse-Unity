using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds materials, prefabs, the Christmas map and the core scene from the Blender models.
/// Rebuilding overwrites those generated assets, so make hand edits in new scenes or prefabs, or here.
/// </summary>
public static class ProjectBuilder
{
    const string Models = "Assets/Art/Models/", Mats = "Assets/Art/Materials/", Prefabs = "Assets/Game/Prefabs/";
    const string CoreScene = "Assets/Game/Scenes/Core.unity", XmasScene = "Assets/Game/Scenes/XmasMarket.unity";
    const string Actions = "Assets/InputSystem_Actions.inputactions";

    static Material palette, glow;

    [MenuItem("Feather Ruse/Rebuild Everything")]
    public static void BuildAll()
    {
        foreach (string dir in new[] { "Assets/Art/Materials", "Assets/Game/Prefabs", "Assets/Game/Scenes", "Assets/Game/Data" })
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder(dir[..dir.LastIndexOf('/')], dir[(dir.LastIndexOf('/') + 1)..]);
        BuildMaterials();
        BuildInput();
        GameObject bird = BuildBird();
        GameObject present = BuildPresent();
        GameObject match = BuildMatch(bird, present);
        GameObject player = BuildPlayer();
        BuildXmasMap();
        BuildCore(new[] { bird, present, match, player }, match, player);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(CoreScene, true), new EditorBuildSettingsScene(XmasScene, true) };
        ConfigurePlayer();
        AssetDatabase.SaveAssets();
    }

    static void ConfigurePlayer()
    {
        PlayerSettings.productName = "Feather Ruse";
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.allowedAutorotateToPortrait = PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.featherruse.game");
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.forceInternetPermission = true;

        var mobile = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        mobile.supportsHDR = true;
        mobile.renderScale = 0.85f;
        mobile.shadowDistance = 28f;
        mobile.msaaSampleCount = 2;
        EditorUtility.SetDirty(mobile);
    }

    // ------------------------------------------------------------ materials and input

    static Material Mat(string name, string shader, System.Action<Material> setup)
    {
        string path = Mats + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find(shader)), path);
        m.shader = Shader.Find(shader);
        setup(m);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static void BuildMaterials()
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Models + "FR_Palette.png");
        palette = Mat("FR_Palette", "Universal Render Pipeline/Simple Lit", m => m.SetTexture("_BaseMap", tex));
        glow = Mat("FR_Glow", "Universal Render Pipeline/Simple Lit", m =>
        {
            m.SetTexture("_BaseMap", tex);
            m.SetTexture("_EmissionMap", tex);
            m.SetColor("_EmissionColor", Color.white * 1.9f);
            // URP switches emission off again on materials that don't declare a GI contribution.
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.EnableKeyword("_EMISSION");
        });
        for (int i = 0; i < Palette.Scarves.Length; i++)
        {
            Color c = Palette.Scarves[i];
            Mat("FR_Scarf_" + i, "Universal Render Pipeline/Simple Lit", m => m.SetColor("_BaseColor", c));
        }
        Mat("FR_Snowfall", "Universal Render Pipeline/Particles/Unlit", m =>
        {
            m.SetColor("_BaseColor", Palette.Snow);
            m.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd"));
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        });
    }

    /// <summary>The template binds taps and pointer drags to gameplay. The HUD owns touch, so those would fire twice.</summary>
    static void BuildInput()
    {
        var asset = InputActionAsset.FromJson(System.IO.File.ReadAllText(Actions));
        InputActionMap map = asset.FindActionMap("Player", true);
        void Drop(string action, string path)
        {
            InputAction a = map.FindAction(action, true);
            int i = a.bindings.ToList().FindIndex(b => b.path == path);
            if (i >= 0) a.ChangeBinding(i).Erase();
        }
        void Ensure(string action, string path)
        {
            InputAction a = map.FindAction(action, true);
            if (a.bindings.All(b => b.path != path)) a.AddBinding(path, groups: path.StartsWith("<Keyboard>") ? "Keyboard&Mouse" : "Gamepad");
        }
        Drop("Look", "<Pointer>/delta");
        Drop("Attack", "<Mouse>/leftButton");
        Drop("Attack", "<Touchscreen>/primaryTouch/tap");
        Ensure("Attack", "<Keyboard>/f");
        string json = asset.ToJson().Replace("\"interactions\": \"Hold\"", "\"interactions\": \"\"");
        System.IO.File.WriteAllText(Actions, json);
        AssetDatabase.ImportAsset(Actions);
    }

    // ------------------------------------------------------------ prefabs

    static GameObject Model(string name, Transform parent = null, Vector3 at = default, float yaw = 0f, float scale = 1f)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(Models + name + ".fbx");
        if (src == null) throw new System.IO.FileNotFoundException("Missing Blender model " + name);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        go.transform.SetParent(parent, false);
        go.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = Vector3.one * scale;
        foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>())
        {
            // Blender writes the palette slot first and the glow slot second.
            r.sharedMaterials = r.sharedMaterials.Length > 1 ? new[] { palette, glow } : new[] { palette };
        }
        return go;
    }

    static GameObject SavePrefab(GameObject go, string name)
    {
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + name + ".prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    static void Set(Object target, params (string field, object value)[] values)
    {
        var so = new SerializedObject(target);
        foreach ((string field, object value) in values)
        {
            SerializedProperty p = so.FindProperty(field) ?? throw new System.MissingFieldException(target.GetType().Name, field);
            if (value is Object[] list)
            {
                p.arraySize = list.Length;
                for (int i = 0; i < list.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
            }
            else p.objectReferenceValue = (Object)value;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static GameObject BuildBird()
    {
        var go = new GameObject("Bird");
        go.AddComponent<NetworkObject>();
        var cc = go.AddComponent<CharacterController>();
        cc.center = new Vector3(0f, 0.52f, 0f);
        cc.height = 1f;
        cc.radius = 0.3f;
        cc.stepOffset = 0.2f;
        var nt = go.AddComponent<NetworkTransform>();
        nt.SyncPositionY = nt.SyncRotAngleX = nt.SyncRotAngleZ = false;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.UseHalfFloatPrecision = true;
        var bird = go.AddComponent<Bird>();

        GameObject model = Model("Bird", go.transform);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        Transform Part(string n) => model.GetComponentsInChildren<Transform>().First(t => t.name == n);
        Transform head = Part("Head");
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        Part("Body").GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
        head.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;

        GameObject launcher = Model("SnowLauncher", model.transform, new Vector3(0.3f, 0.55f, 0.25f));
        GameObject mark = Model("Snowball", model.transform, new Vector3(0f, 1.62f, 0f), 45f, 1.1f);
        mark.name = "ExposedMark";
        mark.GetComponentInChildren<MeshRenderer>().sharedMaterial = Mat("FR_Exposed", "Universal Render Pipeline/Unlit", m => m.SetColor("_BaseColor", Palette.Gold * 1.5f));
        GameObject pile = Model("SnowDrift", go.transform, new Vector3(0f, 0.05f, 0f), 20f, 0.42f);
        pile.name = "SnowPile";

        var visual = go.AddComponent<BirdVisual>();
        var scarves = Enumerable.Range(0, Palette.Scarves.Length)
            .Select(i => (Object)AssetDatabase.LoadAssetAtPath<Material>(Mats + $"FR_Scarf_{i}.mat")).ToArray();
        // The head carries nothing else; the scarf stays with the body so the head can bob above it.
        Set(visual, ("bird", bird), ("root", model.transform), ("body", Part("Body")), ("head", head), ("tail", Part("Tail")),
            ("wingL", Part("WingL")), ("wingR", Part("WingR")), ("legL", Part("LegL")), ("legR", Part("LegR")),
            ("scarf", Part("Scarf").GetComponent<Renderer>()), ("launcher", launcher), ("exposedMark", mark), ("snowPile", pile),
            ("scarfMaterials", scarves));
        Part("Scarf").GetComponent<Renderer>().sharedMaterials = new[] { (Material)scarves[0], palette }; // wool, pom-pom
        launcher.SetActive(false);
        mark.SetActive(false);
        pile.SetActive(false);
        return SavePrefab(go, "Bird");
    }

    static GameObject BuildPresent()
    {
        var go = new GameObject("Present");
        go.AddComponent<NetworkObject>();
        var present = go.AddComponent<Present>();
        var looks = new[] { "PresentBox", "PresentRound", "PresentTall" }.Select(n => (Object)Model(n, go.transform, default, 0f, 1.25f)).ToArray();
        Set(present, ("looks", looks));
        return SavePrefab(go, "Present");
    }

    static GameObject BuildMatch(GameObject bird, GameObject present)
    {
        var go = new GameObject("Match");
        go.AddComponent<NetworkObject>();
        Set(go.AddComponent<MatchManager>(), ("birdPrefab", bird.GetComponent<Bird>()), ("presentPrefab", present.GetComponent<Present>()));
        return SavePrefab(go, "Match");
    }

    static GameObject BuildPlayer()
    {
        var go = new GameObject("PlayerAgent");
        go.AddComponent<NetworkObject>();
        go.AddComponent<PlayerAgent>();
        return SavePrefab(go, "PlayerAgent");
    }

    // ------------------------------------------------------------ the Christmas market

    static void BuildXmasMap()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Transform root = new GameObject("XmasMarket").transform;
        Transform set = new GameObject("Set").transform;
        set.SetParent(root);
        var spots = new List<Transform>();
        var sleds = new List<Transform>();

        Vector3 Polar(float degrees, float r) => Quaternion.Euler(0f, degrees, 0f) * Vector3.forward * r;
        GameObject Put(string model, Vector3 at, float yaw, float scale = 1f) => Model(model, set, at, yaw, scale);
        void Box(GameObject go, Vector3 centre, Vector3 size)
        {
            var c = go.AddComponent<BoxCollider>();
            c.center = centre;
            c.size = size;
        }
        void Pole(GameObject go, float radius, float height)
        {
            var c = go.AddComponent<CapsuleCollider>();
            c.radius = radius;
            c.height = height;
            c.center = Vector3.up * height / 2f;
        }
        void Spot(Vector3 at)
        {
            Transform t = new GameObject("PresentSpot").transform;
            t.SetParent(root);
            t.position = at;
            spots.Add(t);
        }

        Box(Put("PlazaGround", Vector3.zero, 0f), new Vector3(0f, -0.5f, 0f), new Vector3(72f, 1f, 72f));

        GameObject tree = Put("GrandTree", Vector3.zero, 0f);
        Pole(tree, 2.5f, 12f);
        for (int i = 0; i < 4; i++) Spot(Polar(45 + i * 90, 4f));

        // Stalls in two loose arcs with their counters facing the tree, leaving lanes to slip through.
        string[] stalls = { "StallBakery", "StallToys", "StallKnits" };
        float[] stallAngles = { 35, 80, 125, 215, 260, 305 };
        for (int i = 0; i < stallAngles.Length; i++)
        {
            float a = stallAngles[i], r = i % 2 == 0 ? 12.5f : 14.5f;
            Vector3 at = Polar(a, r);
            GameObject s = Put(stalls[i % 3], at, a + 180f);
            Box(s, new Vector3(0f, 0.7f, 1.2f), new Vector3(4.7f, 1.4f, 0.9f));
            Box(s, new Vector3(0f, 1.75f, -1.25f), new Vector3(4.4f, 3.5f, 0.25f));
            Quaternion face = Quaternion.Euler(0f, a + 180f, 0f);
            Spot(at + face * new Vector3(1.2f, 0f, 2.7f));
            Spot(at + face * new Vector3(-0.8f, 0f, 0f));
            GameObject crate = Put("Crate", at + face * new Vector3(3.2f, 0f, 0.4f), a + 12f, 0.95f);
            Box(crate, new Vector3(0f, 0.55f, 0f), new Vector3(1.05f, 1.1f, 1.05f));
            Pole(Put("Barrel", at + face * new Vector3(-3.1f, 0f, 0.1f), a), 0.5f, 1.3f);
        }

        foreach (float a in new[] { 150f, 330f })
        {
            Vector3 at = Polar(a, 17f);
            GameObject sled = Put("LootSled", at, a + 90f, 1.1f);
            Box(sled, new Vector3(0f, 0.7f, 0f), new Vector3(1.8f, 1.4f, 3.1f));
            sleds.Add(sled.transform);
        }

        GameObject fountain = Put("FrozenFountain", Polar(180, 13f), 0f);
        Pole(fountain, 2.35f, 4.7f);
        Spot(Polar(180, 13f) + Vector3.right * 3.2f);

        for (int i = 0; i < 8; i++)
        {
            float a = 22.5f + i * 45f;
            Pole(Put("LampPost", Polar(a, 9f), a), 0.22f, 4.8f);
            Vector3 from = Polar(a, 9f) + Vector3.up * 4.1f, to = Polar(a + 45f, 9f) + Vector3.up * 4.1f;
            GameObject lights = Put("LightString", from, Quaternion.LookRotation(to - from).eulerAngles.y - 90f);
            // Blender +X arrives as Unity -X, so turn the string until it spans the two posts.
            lights.transform.rotation = Quaternion.LookRotation(to - from) * Quaternion.Euler(0f, 90f, 0f);
            lights.transform.localScale = new Vector3(Vector3.Distance(from, to) / 8f, 1f, 1f);
        }

        foreach (float a in new[] { 10f, 100f, 190f, 280f, 350f })
        {
            GameObject b = Put("Bench", Polar(a, 7f), a);
            Box(b, new Vector3(0f, 0.6f, -0.05f), new Vector3(2.4f, 1.2f, 0.7f));
            Spot(Polar(a + 14f, 7.4f));
        }

        foreach ((float a, float r) in new[] { (60f, 18.5f), (170f, 19.5f), (240f, 19f), (285f, 20f) })
            Pole(Put("Snowman", Polar(a, r), a + 180f), 0.75f, 2.3f);
        foreach ((float a, float r) in new[] { (15f, 18f), (105f, 19f), (195f, 20f), (232f, 15.5f), (318f, 20.5f) })
        {
            Pole(Put("SmallPine", Polar(a, r), a * 3f), 0.3f, 4f);
            Spot(Polar(a + 5f, r - 1.4f));
        }
        for (int i = 0; i < 9; i++) Put("CookieCrumbs", Polar(i * 41f + 8f, 5.5f + i * 1.6f), i * 70f, 1.2f);

        // The edge of the square.
        GameObject gate = Put("ClockGate", new Vector3(0f, 0f, 27f), 180f);
        Box(gate, new Vector3(-3.2f, 3.2f, 0f), new Vector3(2.5f, 6.4f, 2.8f));
        Box(gate, new Vector3(3.2f, 3.2f, 0f), new Vector3(2.5f, 6.4f, 2.8f));
        string[] houses = { "HouseCream", "HouseTeal", "HouseRose" };
        for (int i = 0; i < 13; i++)
        {
            float a = 25f + i * 25.8f;
            GameObject h = Put(houses[i % 3], Polar(a, 29.5f), a + 180f);
            Box(h, new Vector3(0f, 4f, 0f), new Vector3(8.5f, 8f, 6.4f));
        }
        for (int i = 0; i < 26; i++)
        {
            float a = i * 360f / 26f;
            if (Mathf.Abs(Mathf.DeltaAngle(a, 0f)) < 9f) continue;
            if (i % 2 == 0) Put("FenceSection", Polar(a, 24.6f), a);
            else Put("SnowDrift", Polar(a, 25f), a, 1.25f);
        }

        foreach (Transform t in set.GetComponentsInChildren<Transform>())
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);

        BuildDusk(root);
        var map = root.gameObject.AddComponent<MapRoot>();
        Set(map, ("sleds", sleds.ToArray()), ("presentSpots", spots.ToArray()), ("titleFocus", root));
        EditorSceneManager.SaveScene(scene, XmasScene);
    }

    static void BuildDusk(Transform root)
    {
        // Low cool moon as the key; lanterns and windows give the warmth.
        var sun = new GameObject("Moon").AddComponent<Light>();
        sun.transform.SetParent(root);
        sun.transform.rotation = Quaternion.Euler(42f, -38f, 0f);
        sun.type = LightType.Directional;
        sun.color = Color.Lerp(Palette.Lantern, Palette.Snow, 0.45f);
        sun.intensity = 1.15f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.75f;
        foreach (float a in new[] { 45f, 165f, 285f })
        {
            var l = new GameObject("LanternPool").AddComponent<Light>();
            l.transform.SetParent(root);
            l.transform.position = Quaternion.Euler(0f, a, 0f) * Vector3.forward * 11f + Vector3.up * 4f;
            l.type = LightType.Point;
            l.color = Palette.Lantern;
            l.intensity = 14f;
            l.range = 13f;
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Color.Lerp(Palette.Dusk, Palette.Snow, 0.25f);
        RenderSettings.ambientEquatorColor = Palette.Dusk;
        RenderSettings.ambientGroundColor = Palette.DuskGround;
        RenderSettings.skybox = null;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = Palette.Dusk;
        RenderSettings.fogStartDistance = 26f;
        RenderSettings.fogEndDistance = 78f;

        var snow = new GameObject("Snowfall").AddComponent<ParticleSystem>();
        snow.transform.SetParent(root);
        snow.transform.position = Vector3.up * 15f;
        ParticleSystem.MainModule main = snow.main;
        main.startLifetime = 9f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        main.gravityModifier = 0f;
        main.maxParticles = 700;
        main.prewarm = true;
        ParticleSystem.EmissionModule emission = snow.emission;
        emission.rateOverTime = 75f;
        ParticleSystem.ShapeModule shape = snow.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(56f, 1f, 56f);
        ParticleSystem.VelocityOverLifetimeModule v = snow.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(-0.4f, 0.6f);
        v.y = new ParticleSystem.MinMaxCurve(-2f, -1.4f);
        v.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        snow.GetComponent<ParticleSystemRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Mats + "FR_Snowfall.mat");
    }

    // ------------------------------------------------------------ core scene

    static void BuildCore(GameObject[] networkPrefabs, GameObject match, GameObject player)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var net = new GameObject("NetworkManager").AddComponent<NetworkManager>();
        var transport = net.gameObject.AddComponent<UnityTransport>();
        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        foreach (GameObject p in networkPrefabs)
            if (!list.Contains(p)) list.Add(new NetworkPrefab { Prefab = p });
        EditorUtility.SetDirty(list);
        net.NetworkConfig ??= new NetworkConfig();
        net.NetworkConfig.NetworkTransport = transport;
        net.NetworkConfig.PlayerPrefab = player;
        net.NetworkConfig.TickRate = 30;
        // Maps hold no network objects; GameBoot loads them from the replicated map index.
        net.NetworkConfig.EnableSceneManagement = false;
        net.NetworkConfig.Prefabs.NetworkPrefabsLists = new List<NetworkPrefabsList> { list };
        net.RunInBackground = true;
        EditorUtility.SetDirty(net);

        var cam = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        cam.gameObject.AddComponent<AudioListener>();
        cam.gameObject.AddComponent<CinemachineBrain>().DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.8f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Palette.Dusk;
        cam.farClipPlane = 110f;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

        Transform target = new GameObject("CameraTarget").transform;
        var title = new GameObject("TitleCamera").AddComponent<CinemachineCamera>();
        title.Lens.FieldOfView = 50f;
        title.Lens.FarClipPlane = 110f;
        var play = new GameObject("PlayCamera").AddComponent<CinemachineCamera>();
        play.Follow = target;
        play.Lens.FieldOfView = 55f;
        play.Lens.FarClipPlane = 110f;
        var follow = play.gameObject.AddComponent<CinemachineThirdPersonFollow>();
        follow.ShoulderOffset = new Vector3(0.45f, 0.25f, 0f);
        follow.VerticalArmLength = 0.3f;
        follow.CameraDistance = 3.6f;
        follow.CameraSide = 1f;
        follow.Damping = new Vector3(0.1f, 0.25f, 0.15f);
        play.gameObject.SetActive(false);

        var volume = new GameObject("PostProcessing").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = BuildVolume();

        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        new GameObject("Audio").AddComponent<GameAudio>();
        var controls = new GameObject("Controls").AddComponent<PlayerControls>();
        Set(controls, ("actions", AssetDatabase.LoadAssetAtPath<InputActionAsset>(Actions)), ("cameraTarget", target), ("view", cam));

        var view = new GameObject("Snowballs").AddComponent<SnowballView>();
        Set(view, ("snowballPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "Snowball.prefab") ?? SavePrefab(Model("Snowball"), "Snowball")),
            ("splat", BuildSplat(view.transform)));

        var catalog = AssetDatabase.LoadAssetAtPath<MapCatalog>("Assets/Game/Data/Maps.asset");
        if (catalog == null) AssetDatabase.CreateAsset(catalog = ScriptableObject.CreateInstance<MapCatalog>(), "Assets/Game/Data/Maps.asset");
        if (catalog.maps.Length == 0) catalog.maps = new[] { new MapCatalog.Map { displayName = "Christmas Market", sceneName = "XmasMarket" } };
        EditorUtility.SetDirty(catalog);
        Set(new GameObject("Game").AddComponent<GameBoot>(), ("catalog", catalog), ("matchPrefab", match.GetComponent<MatchManager>()),
            ("titleCamera", title.gameObject), ("playCamera", play.gameObject));
        new GameObject("UI").AddComponent<GameUI>();
        EditorSceneManager.SaveScene(scene, CoreScene);
    }

    static ParticleSystem BuildSplat(Transform parent)
    {
        var p = new GameObject("Splat").AddComponent<ParticleSystem>();
        p.transform.SetParent(parent);
        ParticleSystem.MainModule main = p.main;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.24f);
        main.gravityModifier = 1.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 160;
        ParticleSystem.EmissionModule e = p.emission;
        e.enabled = false;
        ParticleSystem.ShapeModule s = p.shape;
        s.shapeType = ParticleSystemShapeType.Sphere;
        s.radius = 0.12f;
        p.GetComponent<ParticleSystemRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Mats + "FR_Snowfall.mat");
        return p;
    }

    static VolumeProfile BuildVolume()
    {
        const string path = "Assets/Game/Data/MarketVolume.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        T Add<T>() where T : VolumeComponent
        {
            T c = profile.Add<T>(true);
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }
        Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
        var bloom = Add<Bloom>();
        bloom.intensity.Override(0.55f);
        bloom.threshold.Override(1.05f);
        var vignette = Add<Vignette>();
        vignette.intensity.Override(0.22f);
        vignette.color.Override(Palette.Night);
        var grade = Add<ColorAdjustments>();
        grade.saturation.Override(10f);
        grade.contrast.Override(6f);
        EditorUtility.SetDirty(profile);
        return profile;
    }
}
