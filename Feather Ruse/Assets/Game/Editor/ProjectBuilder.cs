using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Cinemachine;
using Unity.Netcode;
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
using Object = UnityEngine.Object;

/// <summary>
/// Builds materials, prefabs, both rooftop maps and the core scene from the Blender art.
/// Rebuilding overwrites those generated assets, so make hand edits in new scenes or prefabs, or here.
/// </summary>
public static class ProjectBuilder
{
    const string Art = "Assets/Art/Shooter/", Mats = Art + "Materials/", Prefabs = "Assets/Game/Prefabs/", Scenes = "Assets/Game/Scenes/", Data = "Assets/Game/Data/";
    const string CoreScene = Scenes + "Core.unity";
    const string Actions = "Assets/InputSystem_Actions.inputactions";

    /// <summary>What differs between the two versions of the rooftop.</summary>
    class Theme
    {
        public string Name, Title;
        public bool Snow;
        public Vector3 Sun;
        public Color SunColor, Fog;
        public float SunPower, SkyPower, FogStart, FogEnd;
    }

    static readonly Theme[] Themes =
    {
        new() { Name = "Xmas", Title = "Christmas", Snow = true, Sun = new Vector3(1f, 0.42f, 0.5f), SunColor = new Color(1f, 0.6f, 0.42f), SunPower = 1.3f, SkyPower = 1.25f,
            Fog = Hex("7D5A62"), FogStart = 60f, FogEnd = 400f },
        new() { Name = "Day", Title = "Daytime", Sun = new Vector3(0.55f, 0.95f, 0.75f), SunColor = new Color(1f, 0.94f, 0.84f), SunPower = 2.1f, SkyPower = 1.05f,
            Fog = Hex("93A9BA"), FogStart = 80f, FogEnd = 420f },
    };

    [MenuItem("Feather Ruse/Rebuild Everything")]
    public static void BuildAll()
    {
        BuildGame();
        BuildMaps();
        EditorSceneManager.OpenScene(CoreScene);
    }

    /// <summary>Prefabs and the core scene. Quick.</summary>
    [MenuItem("Feather Ruse/Rebuild Game")]
    public static void BuildGame()
    {
        Folders();
        NameLayers();
        BuildInput();
        GameObject bird = BuildBird();
        GameObject match = BuildMatch(bird);
        GameObject player = BuildPlayer();
        BuildCore(new[] { bird, match, player }, match, player);
        EditorBuildSettings.scenes = new[] { CoreScene }.Concat(Themes.Select(t => Scenes + "Rooftop" + t.Name + ".unity"))
            .Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
        ConfigurePlayer();
        AssetDatabase.SaveAssets();
    }

    /// <summary>Both rooftops, including the light bake.</summary>
    [MenuItem("Feather Ruse/Rebuild Maps")]
    public static void BuildMaps()
    {
        foreach (Theme t in Themes) BuildMap(t.Name);
    }

    static void Folders()
    {
        foreach (string path in new[] { Mats, Prefabs, Scenes, Data })
        {
            string dir = path.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(dir[..dir.LastIndexOf('/')], dir[(dir.LastIndexOf('/') + 1)..]);
        }
    }

    static void NameLayers()
    {
        var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tags.FindProperty("layers");
        layers.GetArrayElementAtIndex(Layers.Bird).stringValue = "Bird";
        layers.GetArrayElementAtIndex(Layers.Fence).stringValue = "Fence";
        tags.ApplyModifiedPropertiesWithoutUndo();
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

        // Nothing may be contacted before the player agrees, and the engine's own statistics start by themselves.
        UnityEditor.Analytics.AnalyticsSettings.initializeOnStartup = false;
        UnityEditor.Analytics.AnalyticsSettings.enabled = false;
        UnityEditor.EngineDiagnostics.EngineDiagnosticsSettings.enabled = false;
        SetAppIcon();

        var mobile = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        mobile.supportsHDR = true;
        mobile.renderScale = 1f; // Sharpness lowers the whole screen instead, which costs phones much less
        mobile.shadowDistance = 28f;
        mobile.msaaSampleCount = 2;
        EditorUtility.SetDirty(mobile);
    }

    /// <summary>The launcher icon and the picture on the start screen, both drawn by icons.py in Blender.</summary>
    static void SetAppIcon()
    {
        Texture2D Picture(string name)
        {
            string path = "Assets/Art/App/" + name + ".png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter t) throw new FileNotFoundException("Missing Blender picture " + path);
            if (t.textureCompression != TextureImporterCompression.Uncompressed)
            {
                t.textureType = TextureImporterType.Sprite;
                t.spriteImportMode = SpriteImportMode.Single;
                t.alphaIsTransparency = true;
                t.mipmapEnabled = false;
                t.maxTextureSize = 512;
                t.textureCompression = TextureImporterCompression.Uncompressed;
                t.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        Texture2D back = Picture("AppBack"), front = Picture("AppFront"), square = Picture("AppIcon"), round = Picture("AppIconRound"), mono = Picture("AppMono");
        var android = UnityEditor.Build.NamedBuildTarget.Android;
        PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { square }, IconKind.Any);
        foreach (PlatformIconKind kind in PlayerSettings.GetSupportedIconKinds(android))
        {
            PlatformIcon[] sizes = PlayerSettings.GetPlatformIcons(android, kind);
            foreach (PlatformIcon icon in sizes)
            {
                if (icon.maxLayerCount >= 3) icon.SetTextures(back, front, mono);
                else if (icon.maxLayerCount == 2) icon.SetTextures(back, front);
                else icon.SetTexture(kind.ToString().Contains("Round") ? round : square);
            }
            PlayerSettings.SetPlatformIcons(android, kind, sizes);
        }
        var logo = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/App/AppIconRound.png");
        PlayerSettings.SplashScreen.logos = new[] { PlayerSettings.SplashScreenLogo.Create(2.5f, logo) };
        PlayerSettings.SplashScreen.backgroundColor = Palette.Ink;
    }

    // ------------------------------------------------------------ materials and input

    // The files Blender writes next to each model.
    [Serializable] class Spec { public string name, texture, color, glowTexture, glowColor; public float smooth, metal, glow; }
    [Serializable] class Line { public string kind; public float[] points; }
    [Serializable] class Sheet { public Spec[] materials; public Line[] perches, poles, muzzles; }

    static Sheet Read(string path) => JsonUtility.FromJson<Sheet>(File.ReadAllText(Art + path));

    static Vector3[] Points(Line l) => Enumerable.Range(0, l.points.Length / 3).Select(i => new Vector3(l.points[i * 3], l.points[i * 3 + 1], l.points[i * 3 + 2])).ToArray();

    static Texture2D Tex(string name, string folder) =>
        AssetDatabase.LoadAssetAtPath<Texture2D>(Art + folder + "/" + name + ".png") ?? AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "Shared/" + name + ".png")
        ?? throw new FileNotFoundException("Missing Blender texture " + name);

    static Color Hex(string rgb) => ColorUtility.TryParseHtmlString("#" + rgb, out Color c) ? c : Color.white;

    static Material Mat(string name, string shader, Action<Material> setup)
    {
        string path = Mats + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find(shader)), path);
        m.shader = Shader.Find(shader);
        setup(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>One Unity material per Blender material. Maps use their own cheap shader, because their light is baked.</summary>
    static Dictionary<string, Material> Materials(Sheet sheet, string folder)
    {
        var all = new Dictionary<string, Material>();
        foreach (Spec s in sheet.materials)
        {
            bool shiny = s.metal > 0.15f;
            bool still = folder != "Birds";
            all[s.name] = Mat(folder + "_" + s.name, still ? "Feather Ruse/Rooftop" : shiny ? "Universal Render Pipeline/Lit" : "Universal Render Pipeline/Simple Lit", m =>
            {
                m.SetTexture("_BaseMap", s.texture == "" ? null : Tex(s.texture, folder));
                m.SetColor("_BaseColor", s.color == "" ? Color.white : Hex(s.color));
                if (still)
                {
                    m.shaderKeywords = null;
                    m.SetFloat("_Reflective", shiny ? 1f : 0f);
                    if (shiny) m.EnableKeyword("_REFLECTIVE");
                    m.SetFloat("_Metallic", s.metal);
                    m.SetFloat("_Smoothness", s.smooth);
                }
                else if (shiny) { m.SetFloat("_Metallic", s.metal); m.SetFloat("_Smoothness", s.smooth); }
                else { m.SetFloat("_SpecularHighlights", 0f); m.SetColor("_SpecColor", Color.black); m.DisableKeyword("_SPECULAR_COLOR"); }
                if (s.glow <= 0f) { m.DisableKeyword("_EMISSION"); return; }
                m.EnableKeyword("_EMISSION");
                m.SetTexture("_EmissionMap", s.glowTexture == "" ? null : Tex(s.glowTexture, folder));
                m.SetColor("_EmissionColor", (s.glowColor == "" ? new Color(1f, 0.8f, 0.58f) : Hex(s.glowColor)) * Mathf.Min(s.glow, 1.7f));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmission | MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
            });
        }
        return all;
    }

    static void Dress(GameObject go, Dictionary<string, Material> materials)
    {
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            r.sharedMaterials = r.sharedMaterials.Select(m => materials.TryGetValue(m.name, out Material mine) ? mine : throw new KeyNotFoundException("No material " + m.name)).ToArray();
    }

    static GameObject Import(string path)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(Art + path);
        if (src == null) throw new FileNotFoundException("Missing Blender model " + path);
        return (GameObject)PrefabUtility.InstantiatePrefab(src);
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
            if (a.bindings.All(b => b.path != path)) a.AddBinding(path, groups: path.StartsWith("<Gamepad>") ? "Gamepad" : "Keyboard&Mouse");
        }
        Drop("Look", "<Pointer>/delta");
        Drop("Attack", "<Mouse>/leftButton");
        Drop("Attack", "<Touchscreen>/primaryTouch/tap");
        Drop("Attack", "<Keyboard>/enter");
        Drop("Attack", "<Gamepad>/buttonWest");
        Drop("Previous", "<Keyboard>/1");
        Drop("Next", "<Keyboard>/2");
        Ensure("Attack", "<Keyboard>/f");
        Ensure("Attack", "<Gamepad>/rightTrigger");
        foreach (string name in new[] { "Zoom", "Reload", "Hide", "Pistol", "Rocket", "Sniper" })
            if (map.FindAction(name) == null) map.AddAction(name, InputActionType.Button);
        Ensure("Zoom", "<Mouse>/rightButton");
        Ensure("Zoom", "<Gamepad>/leftTrigger");
        Ensure("Reload", "<Keyboard>/r");
        Ensure("Reload", "<Gamepad>/buttonWest");
        Ensure("Hide", "<Keyboard>/q");
        Ensure("Hide", "<Gamepad>/dpad/down");
        Ensure("Pistol", "<Keyboard>/1");
        Ensure("Pistol", "<Gamepad>/dpad/left");
        Ensure("Rocket", "<Keyboard>/2");
        Ensure("Rocket", "<Gamepad>/dpad/up");
        Ensure("Sniper", "<Keyboard>/3");
        Ensure("Sniper", "<Gamepad>/dpad/right");
        string json = asset.ToJson().Replace("\"interactions\": \"Hold\"", "\"interactions\": \"\"");
        System.IO.File.WriteAllText(Actions, json);
        AssetDatabase.ImportAsset(Actions);
    }

    // ------------------------------------------------------------ prefabs

    static GameObject SavePrefab(GameObject go, string name)
    {
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + name + ".prefab");
        Object.DestroyImmediate(go);
        if (prefab.TryGetComponent(out NetworkObject net)) GiveNetworkId(net);
        return prefab;
    }

    /// <summary>
    /// Netcode works out a prefab's network id when the asset is validated, which is too late for one saved from code:
    /// the file keeps the id every new object starts with. The Editor corrects it in memory, but a phone build would not.
    /// </summary>
    static void GiveNetworkId(NetworkObject prefab)
    {
        typeof(NetworkObject).GetMethod("OnValidate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(prefab, null);
        EditorUtility.SetDirty(prefab);
        AssetDatabase.SaveAssetIfDirty(prefab.gameObject);
    }

    [MenuItem("Feather Ruse/Repair Network Ids")]
    public static void RepairNetworkIds()
    {
        foreach (string name in new[] { "Bird", "Match", "PlayerAgent" })
            GiveNetworkId(AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + name + ".prefab").GetComponent<NetworkObject>());
    }

    /// <summary>Two prefabs with one id break every online match, but only between real phones. So no build without this check.</summary>
    class NetworkIdCheck : UnityEditor.Build.IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            // Read from the files, because that is what the build uses.
            string[] ids = new[] { "Bird", "Match", "PlayerAgent" }.Select(n => File.ReadLines(Prefabs + n + ".prefab").First(l => l.Contains(" GlobalObjectIdHash:")).Trim()).ToArray();
            if (ids.Distinct().Count() < ids.Length) throw new UnityEditor.Build.BuildFailedException("Network prefabs share an id. Run Feather Ruse > Repair Network Ids.");
        }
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
        var go = new GameObject("Bird") { layer = Layers.Bird };
        go.AddComponent<NetworkObject>();
        var cc = go.AddComponent<CharacterController>();
        cc.center = new Vector3(0f, 0.45f, 0f);
        cc.height = 0.86f;
        cc.radius = 0.3f;
        cc.skinWidth = 0.03f;
        cc.stepOffset = 0.3f;
        cc.slopeLimit = 55f;
        cc.minMoveDistance = 0f;
        var bird = go.AddComponent<Bird>();

        Sheet sheet = Read("Birds/Guns.json");
        Dictionary<string, Material> materials = Materials(sheet, "Birds");
        materials["Pigeon"] = Mat("Birds_Pigeon", "Universal Render Pipeline/Simple Lit", m =>
        {
            m.SetTexture("_BaseMap", Tex("Pigeon", "Birds"));
            m.SetFloat("_SpecularHighlights", 0f);
        });

        GameObject model = Import("Birds/Pigeon.fbx");
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        if (model.TryGetComponent(out Animator unused)) Object.DestroyImmediate(unused);
        model.transform.SetParent(go.transform, false);
        Dress(model, materials);
        SkinnedMeshRenderer Part(string n)
        {
            SkinnedMeshRenderer r = model.GetComponentsInChildren<SkinnedMeshRenderer>().First(x => x.name == n);
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.updateWhenOffscreen = false;
            r.localBounds = new Bounds(r.localBounds.center, r.localBounds.size + Vector3.one * 0.5f); // wing beats and pecks
            return r;
        }
        SkinnedMeshRenderer body = Part("PigeonBody"), wings = Part("PigeonWings"), harness = Part("PigeonHarness");
        harness.shadowCastingMode = ShadowCastingMode.Off;
        wings.enabled = harness.enabled = false;

        GameObject rack = GunRack();
        var guns = new List<Object>();
        foreach (string n in new[] { "Pistol", "RocketLauncher", "Sniper" })
        {
            GameObject holder = Gun(rack, n, go.transform);
            Transform muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(holder.transform, false);
            muzzle.localPosition = Points(sheet.muzzles.First(m => m.kind == n))[0];
            holder.SetActive(false);
            guns.Add(holder);
        }
        Object.DestroyImmediate(rack);
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layers.Bird;

        Set(go.AddComponent<BirdVisual>(), ("bird", bird), ("model", model.transform), ("body", body), ("wings", wings), ("harness", harness), ("guns", guns.ToArray()));
        return SavePrefab(go, "Bird");
    }

    /// <summary>One part of the gun sheet, on a holder that turns; the mesh keeps the rotation it came with.</summary>
    static GameObject Gun(GameObject rack, string name, Transform parent)
    {
        var holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        Transform gun = Object.Instantiate(rack.GetComponentsInChildren<MeshRenderer>(true).First(r => r.name == name).transform, holder.transform, false);
        gun.localPosition = Vector3.zero;
        gun.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        return holder;
    }

    static GameObject GunRack()
    {
        GameObject rack = Import("Birds/Guns.fbx");
        PrefabUtility.UnpackPrefabInstance(rack, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Dress(rack, Materials(Read("Birds/Guns.json"), "Birds"));
        return rack;
    }

    static GameObject BuildPad()
    {
        GameObject rack = GunRack(), go = new("Pad");
        Gun(rack, "Pad", go.transform);
        Transform turner = new GameObject("Turner").transform;
        turner.SetParent(go.transform, false);
        Object[] guns = { Gun(rack, "RocketLauncher", turner), Gun(rack, "Sniper", turner) };
        Object.DestroyImmediate(rack);
        Set(go.AddComponent<WeaponPad>(), ("guns", guns), ("turner", turner));
        return SavePrefab(go, "Pad");
    }

    static GameObject BuildRocket()
    {
        GameObject rack = GunRack(), go = new("Rocket");
        Gun(rack, "Rocket", go.transform);
        Object.DestroyImmediate(rack);
        return SavePrefab(go, "Rocket");
    }

    /// <summary>See-through picture that needs no light. Glowing ones add to what is behind them.</summary>
    static Material EffectMaterial(string name, string picture, bool adds) => Mat(name, "Universal Render Pipeline/Particles/Unlit", m =>
    {
        m.SetTexture("_BaseMap", picture == null ? AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd") : Tex(picture, "Birds"));
        m.SetColor("_BaseColor", Color.white * (adds ? 1.6f : 1f));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", adds ? 2f : 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)(adds ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", (float)CullMode.Off);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
    });

    const string Sounds = "Assets/Audio/";

    /// <summary>Hands every recording in Assets/Audio to the player. Names decide what each one is for: Name_1, Name_2 and so on.</summary>
    static void FillAudio(GameAudio audio)
    {
        AudioClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>(Sounds + name + ".wav") ?? AssetDatabase.LoadAssetAtPath<AudioClip>(Sounds + name + ".ogg");
        var so = new SerializedObject(audio);
        so.FindProperty("music").objectReferenceValue = Clip("Music_1");
        so.FindProperty("wind").objectReferenceValue = Clip("CityWind_1");
        so.FindProperty("rocketFly").objectReferenceValue = Clip("RocketFly_1");
        SerializedProperty list = so.FindProperty("sounds");
        var ids = (Sfx[])Enum.GetValues(typeof(Sfx));
        list.arraySize = ids.Length;
        for (int i = 0; i < ids.Length; i++)
        {
            SerializedProperty s = list.GetArrayElementAtIndex(i), takes = s.FindPropertyRelative("takes");
            s.FindPropertyRelative("id").intValue = (int)ids[i];
            AudioClip[] found = Enumerable.Range(1, 9).Select(n => Clip(ids[i] + "_" + n)).Where(c => c != null).ToArray();
            if (found.Length == 0) Debug.LogWarning("No recording for " + ids[i] + " in " + Sounds);
            takes.arraySize = found.Length;
            for (int k = 0; k < found.Length; k++) takes.GetArrayElementAtIndex(k).objectReferenceValue = found[k];
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static GameObject BuildMatch(GameObject bird)
    {
        var go = new GameObject("Match");
        go.AddComponent<NetworkObject>();
        Set(go.AddComponent<MatchManager>(), ("birdPrefab", bird.GetComponent<Bird>()));
        go.AddComponent<FlockSync>();
        Set(go.AddComponent<Combat>(), ("padPrefab", BuildPad().GetComponent<WeaponPad>()));
        return SavePrefab(go, "Match");
    }

    /// <summary>The same pigeon without anything to do with matches, for the home screen.</summary>
    static GameObject BuildTitleBird(GameObject bird)
    {
        GameObject go = Object.Instantiate(bird);
        go.name = "TitleBird";
        Object.DestroyImmediate(go.GetComponent<Bird>());
        Object.DestroyImmediate(go.GetComponent<NetworkObject>());
        Object.DestroyImmediate(go.GetComponent<CharacterController>());
        Set(go.AddComponent<TitleBird>(), ("visual", go.GetComponent<BirdVisual>()));
        go.SetActive(false);
        return go;
    }

    static GameObject BuildPlayer()
    {
        var go = new GameObject("PlayerAgent");
        go.AddComponent<NetworkObject>();
        go.AddComponent<PlayerAgent>();
        return SavePrefab(go, "PlayerAgent");
    }

    // ------------------------------------------------------------ the rooftop

    /// <summary>Builds, lights and bakes one version of the rooftop.</summary>
    public static void BuildMap(string name)
    {
        Theme theme = Themes.First(t => t.Name == name);
        Folders();
        NameLayers();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Transform root = new GameObject("Rooftop" + name).transform;
        Sheet sheet = Read(name + "/Rooftop.json");
        GameObject arena = Import(name + "/Rooftop.fbx");
        arena.name = "Arena";
        arena.transform.SetParent(root, false);
        Dress(arena, Materials(sheet, name));

        const StaticEditorFlags still = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic;
        foreach (MeshRenderer r in arena.GetComponentsInChildren<MeshRenderer>())
        {
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, still);
            // Lightmap detail goes where players are. Thin railings, wires and far buildings need very little.
            float detail = r.name switch { "City" => 0.05f, "Railings" or "WiresAndPoles" => 0.25f, "Christmas" => 0.5f, "MainBuilding" or "Equipment" => 1f, _ => 0.6f };
            var so = new SerializedObject(r);
            so.FindProperty("m_ScaleInLightmap").floatValue = detail;
            so.ApplyModifiedPropertiesWithoutUndo();
            r.reflectionProbeUsage = ReflectionProbeUsage.Simple;
            if (r.name is "MainBuilding" or "Equipment" or "NeighbourWest" or "NeighbourNorth" or "City") r.gameObject.AddComponent<MeshCollider>();
        }

        Transform walls = new GameObject("Colliders").transform;
        walls.SetParent(root, false);
        foreach (Line l in sheet.perches.Where(l => l.kind == "rail"))
        {
            Vector3[] p = Points(l);
            if (p[0].y > 10f) continue; // the billboard is solid already
            var fence = new GameObject("Fence") { layer = Layers.Fence };
            fence.transform.SetParent(walls, false);
            const float height = 3.4f;
            fence.transform.SetPositionAndRotation((p[0] + p[1]) / 2f + Vector3.down * (height / 2f + 0.06f), Quaternion.LookRotation(p[1] - p[0]));
            fence.AddComponent<BoxCollider>().size = new Vector3(0.12f, height, Vector3.Distance(p[0], p[1]));
        }
        void Post(Vector3 from, Vector3 to, float radius)
        {
            var c = new GameObject("Post").AddComponent<CapsuleCollider>();
            c.transform.SetParent(walls, false);
            c.transform.position = (from + to) / 2f;
            c.height = to.y - from.y;
            c.radius = radius;
        }
        foreach (Line l in sheet.poles) Post(Points(l)[0], Points(l)[1], 0.2f);
        if (theme.Snow) Post(new Vector3(-7.9f, 0f, -1.2f), new Vector3(-7.9f, 7f, -1.2f), 1.15f); // the tree

        var map = root.gameObject.AddComponent<MapRoot>();
        Transform focus = new GameObject("TitleFocus").transform;
        focus.SetParent(root, false);
        focus.SetPositionAndRotation(new Vector3(0f, 4f, 0f), Quaternion.Euler(0f, 205f, 0f));
        map.titleFocus = focus;
        map.perches = sheet.perches.Select(l => new Perch { points = Points(l) }).ToArray();
        Physics.SyncTransforms();
        map.spots = FindSpots(map);
        map.pads = FindPads();

        LightRoof(root, theme, map);
        string path = Scenes + "Rooftop" + name + ".unity";
        EditorSceneManager.SaveScene(scene, path);
        if (!Lightmapping.Bake()) throw new InvalidOperationException("The light bake failed for " + name);
        EditorSceneManager.SaveScene(scene, path);
        AssetDatabase.SaveAssets();
        Debug.Log($"Rooftop {name}: {map.spots.Length} spots, {map.perches.Length} perches, {LightmapSettings.lightmaps.Length} lightmaps");
    }

    /// <summary>The better guns lie where whoever fetches them can be seen from most of the map.</summary>
    static PadSpot[] FindPads() => new (Weapon gun, float x, float z)[]
    {
        (Weapon.Rocket, 0f, 5.5f),      // the open middle of the terrace
        (Weapon.Rocket, 31f, -1.5f),    // the low roof across the street
        (Weapon.Sniper, -13.5f, 1.5f),  // the edge of the stair block, above the terrace
        (Weapon.Sniper, -5.5f, -35f),   // in front of the billboard
    }.Select(p => Physics.Raycast(new Vector3(p.x, 28f, p.z), Vector3.down, out RaycastHit hit, 40f, Layers.Solid)
        ? new PadSpot { weapon = p.gun, position = hit.point } : throw new InvalidOperationException("No roof under a pickup")).ToArray();

    /// <summary>Moves the pickups in both saved maps without baking the light again.</summary>
    [MenuItem("Feather Ruse/Update Pickups")]
    public static void UpdatePads()
    {
        foreach (Theme t in Themes)
        {
            Scene scene = EditorSceneManager.OpenScene(Scenes + "Rooftop" + t.Name + ".unity", OpenSceneMode.Single);
            var map = Object.FindAnyObjectByType<MapRoot>();
            Physics.SyncTransforms();
            map.pads = FindPads();
            EditorUtility.SetDirty(map);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        EditorSceneManager.OpenScene(CoreScene);
    }

    /// <summary>Clear, level places on the roofs, spread out evenly.</summary>
    static Vector3[] FindSpots(MapRoot map)
    {
        var found = new List<Vector3>();
        Bounds b = map.air;
        for (float x = b.min.x; x < b.max.x; x += 1.5f)
            for (float z = b.min.z; z < b.max.z; z += 1.5f)
            {
                if (!Physics.Raycast(new Vector3(x, 26f, z), Vector3.down, out RaycastHit hit, 33f, Layers.Solid)) continue;
                if (hit.normal.y < 0.95f || hit.collider.name == "City" || hit.point.y > 13f) continue;
                bool roomy = !Physics.CheckSphere(hit.point + Vector3.up * 0.85f, 0.7f, Layers.Solid | 1 << Layers.Fence);
                for (int i = 0; i < 4 && roomy; i++) // no ledges
                    roomy = Physics.Raycast(hit.point + Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * 0.6f + Vector3.up, Vector3.down, 1.2f, Layers.Solid);
                if (roomy) found.Add(hit.point);
            }
        return found.ToArray();
    }

    static void LightRoof(Transform root, Theme theme, MapRoot map)
    {
        Texture2D sky = Tex("Sky", theme.Name);
        RenderSettings.skybox = Mat(theme.Name + "_Sky", "Skybox/Panoramic", m =>
        {
            m.SetTexture("_MainTex", sky);
            m.SetFloat("_Exposure", 1f);
            m.SetFloat("_Mapping", 1f);
            m.SetFloat("_ImageType", 0f);
        });
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.ambientIntensity = theme.SkyPower;
        RenderSettings.subtractiveShadowColor = theme.Snow ? new Color(0.36f, 0.36f, 0.52f) : new Color(0.42f, 0.5f, 0.6f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = theme.Fog;
        RenderSettings.fogStartDistance = theme.FogStart;
        RenderSettings.fogEndDistance = theme.FogEnd;

        // Roofs are lit entirely by the bake. The sun stays live only so that birds are lit and cast shadows.
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.transform.SetParent(root, false);
        sun.transform.rotation = Quaternion.LookRotation(-theme.Sun);
        sun.type = LightType.Directional;
        sun.color = theme.SunColor;
        sun.intensity = theme.SunPower;
        sun.shadows = LightShadows.Hard;
        sun.shadowStrength = 0.85f;
        sun.lightmapBakeType = LightmapBakeType.Mixed;
        RenderSettings.sun = sun;
        if (theme.Snow)
        {
            void Lamp(Vector3 at, float power, float range)
            {
                var l = new GameObject("Lamp").AddComponent<Light>();
                l.transform.SetParent(root, false);
                l.transform.position = at;
                l.type = LightType.Point;
                l.color = new Color(1f, 0.68f, 0.38f);
                l.intensity = power;
                l.range = range;
                l.shadows = LightShadows.Soft;
                l.lightmapBakeType = LightmapBakeType.Baked;
            }
            Lamp(new Vector3(-11.2f, 5.2f, 5f), 9f, 13f);
            Lamp(new Vector3(-5.4f, 3.4f, 2.8f), 6f, 10f);
            Lamp(new Vector3(0f, 3.2f, 12.8f), 5f, 11f);
            Lamp(new Vector3(11.3f, 3.2f, -2f), 5f, 11f);
            Lamp(new Vector3(-2f, 3.2f, -13f), 5f, 11f);
            Lamp(new Vector3(0f, 9f, -26f), 6f, 12f);
            BuildSnowfall(root);
        }

        // Birds take their light from these.
        var probes = new List<Vector3>();
        Bounds b = map.air;
        foreach (float y in new[] { -4.2f, -1f, 0.8f, 3f, 5.5f, 9f, 14f, 24f })
        {
            float step = y < 6f ? 4.5f : 9f;
            for (float x = b.min.x; x <= b.max.x; x += step)
                for (float z = b.min.z; z <= b.max.z; z += step)
                {
                    var p = new Vector3(x, y, z);
                    bool inside = Physics.CheckSphere(p, 0.25f, Layers.Solid) || Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out RaycastHit h, 39.5f, Layers.Solid) && Buried(h.point, p);
                    if (!inside) probes.Add(p);
                }
        }
        var group = new GameObject("LightProbes").AddComponent<LightProbeGroup>();
        group.transform.SetParent(root, false);
        group.probePositions = probes.ToArray();

        var mirror = new GameObject("Reflections").AddComponent<ReflectionProbe>();
        mirror.transform.SetParent(root, false);
        mirror.transform.position = new Vector3(0f, 6f, 0f);
        mirror.size = new Vector3(200f, 120f, 200f);
        mirror.resolution = 128;
        mirror.mode = ReflectionProbeMode.Baked;

        var volume = new GameObject("PostProcessing").AddComponent<Volume>();
        volume.transform.SetParent(root, false);
        volume.isGlobal = true;
        volume.sharedProfile = BuildVolume(theme);

        string path = Data + "Rooftop" + theme.Name + ".lighting";
        var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
        if (settings == null) AssetDatabase.CreateAsset(settings = new LightingSettings(), path);
        settings.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
        settings.bakedGI = true;
        settings.mixedBakeMode = MixedLightingMode.Subtractive;
        settings.directionalityMode = LightmapsMode.NonDirectional;
        settings.lightmapResolution = 9f;
        settings.lightmapMaxSize = 2048;
        settings.lightmapPadding = 3;
        settings.directSampleCount = 32;
        settings.indirectSampleCount = 384;
        settings.environmentSampleCount = 256;
        settings.maxBounces = 3;
        settings.ao = true;
        settings.aoMaxDistance = 1.4f;
        settings.aoExponentIndirect = 1.2f;
        EditorUtility.SetDirty(settings);
        Lightmapping.lightingSettings = settings;
    }

    /// <summary>True when p is under a roof whose surface is at top, inside the building.</summary>
    static bool Buried(Vector3 top, Vector3 p) => top.y > p.y && Physics.RaycastAll(p + Vector3.up * 0.01f, Vector3.up, 40f, Layers.Solid).Length == 0;

    static void BuildSnowfall(Transform root)
    {
        Material flake = Mat("Snowfall", "Universal Render Pipeline/Particles/Unlit", m =>
        {
            m.SetColor("_BaseColor", new Color(0.86f, 0.89f, 0.96f, 0.8f));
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
        var snow = new GameObject("Snowfall").AddComponent<ParticleSystem>();
        snow.transform.SetParent(root, false);
        snow.transform.position = new Vector3(4f, 20f, -10f);
        ParticleSystem.MainModule main = snow.main;
        main.startLifetime = 14f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
        main.maxParticles = 700;
        main.prewarm = true;
        ParticleSystem.EmissionModule emission = snow.emission;
        emission.rateOverTime = 50f;
        ParticleSystem.ShapeModule shape = snow.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(62f, 1f, 54f);
        ParticleSystem.VelocityOverLifetimeModule v = snow.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(-0.7f, 0.2f);
        v.y = new ParticleSystem.MinMaxCurve(-2f, -1.3f);
        v.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        var r = snow.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = flake;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    static VolumeProfile BuildVolume(Theme theme)
    {
        string path = Data + "Rooftop" + theme.Name + "Look.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null) AssetDatabase.CreateAsset(profile = ScriptableObject.CreateInstance<VolumeProfile>(), path);
        T Get<T>() where T : VolumeComponent
        {
            if (profile.TryGet(out T c)) return c;
            c = profile.Add<T>(true);
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }
        Get<Tonemapping>().mode.Override(TonemappingMode.Neutral);
        var bloom = Get<Bloom>();
        bloom.intensity.Override(theme.Snow ? 0.6f : 0.25f);
        bloom.threshold.Override(1.05f);
        var vignette = Get<Vignette>();
        vignette.intensity.Override(theme.Snow ? 0.22f : 0.16f);
        var grade = Get<ColorAdjustments>();
        grade.postExposure.Override(0f);
        grade.saturation.Override(4f);
        grade.contrast.Override(10f);
        EditorUtility.SetDirty(profile);
        return profile;
    }

    // ------------------------------------------------------------ core scene

    static void BuildCore(GameObject[] networkPrefabs, GameObject match, GameObject player)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var net = new GameObject("NetworkManager").AddComponent<NetworkManager>();
        var transport = net.gameObject.AddComponent<UnityTransport>();
        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
        foreach (NetworkPrefab gone in list.PrefabList.Where(p => p.Prefab == null).ToArray()) list.Remove(gone);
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
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

        Transform target = new GameObject("CameraTarget").transform;
        var title = new GameObject("TitleCamera").AddComponent<CinemachineCamera>();
        title.Lens.FieldOfView = 42f;
        title.Lens.FarClipPlane = 420f;
        var play = new GameObject("PlayCamera").AddComponent<CinemachineCamera>();
        play.Follow = target;
        play.Lens.FieldOfView = 60f;
        play.Lens.FarClipPlane = 420f;
        var follow = play.gameObject.AddComponent<CinemachineThirdPersonFollow>();
        follow.ShoulderOffset = new Vector3(0.6f, 0.12f, 0f);
        follow.VerticalArmLength = 0.2f;
        follow.CameraDistance = 4.3f;
        follow.CameraSide = 1f;
        follow.Damping = new Vector3(0.05f, 0.1f, 0.1f);
        follow.AvoidObstacles.Enabled = true;
        follow.AvoidObstacles.CollisionFilter = Layers.Solid;
        follow.AvoidObstacles.CameraRadius = 0.22f;
        play.gameObject.SetActive(false);

        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        FillAudio(new GameObject("Audio").AddComponent<GameAudio>());
        Set(new GameObject("Effects").AddComponent<Effects>(), ("feather", EffectMaterial("Fx_Feather", "Feather", false)), ("smoke", EffectMaterial("Fx_Smoke", "Smoke", false)),
            ("fire", EffectMaterial("Fx_Fire", "Smoke", true)), ("flash", EffectMaterial("Fx_Flash", "Flash", true)), ("glow", EffectMaterial("Fx_Glow", null, true)), ("rocketPrefab", BuildRocket()));
        var controls = new GameObject("Controls").AddComponent<PlayerControls>();
        Set(controls, ("actions", AssetDatabase.LoadAssetAtPath<InputActionAsset>(Actions)), ("cameraTarget", target), ("playCamera", play));

        var catalog = AssetDatabase.LoadAssetAtPath<MapCatalog>(Data + "Maps.asset");
        if (catalog == null) AssetDatabase.CreateAsset(catalog = ScriptableObject.CreateInstance<MapCatalog>(), Data + "Maps.asset");
        catalog.maps = Themes.Select(t => new MapCatalog.Map { displayName = t.Title, sceneName = "Rooftop" + t.Name }).ToArray();
        EditorUtility.SetDirty(catalog);
        Set(new GameObject("Game").AddComponent<GameBoot>(), ("catalog", catalog), ("matchPrefab", match.GetComponent<MatchManager>()),
            ("titleCamera", title.gameObject), ("playCamera", play.gameObject), ("titleBird", BuildTitleBird(networkPrefabs[0])));
        Object[] Icons(params string[] names) => names.Select(n => (Object)AssetDatabase.LoadAssetAtPath<Sprite>(Art + "Birds/Icon" + n + ".png")
            ?? throw new FileNotFoundException("Missing Blender icon " + n)).ToArray();
        Set(new GameObject("UI").AddComponent<GameUI>(), ("gunIcons", Icons("Pistol", "RocketLauncher", "Sniper")),
            ("icons", Icons("Hide", "Peck", "Flap", "Fire", "Reload", "Zoom", "Menu", "Skip", "Settings", "Tick")),
            ("privacyPolicy", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Legal/Privacy Policy.txt")), ("terms", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Legal/Terms and Conditions.txt")));
        new GameObject("Replay").AddComponent<Replay>();
        new GameObject("Sharpness").AddComponent<Sharpness>();
        EditorSceneManager.SaveScene(scene, CoreScene);
    }
}
