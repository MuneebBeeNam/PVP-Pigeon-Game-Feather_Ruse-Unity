using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.UI;

/// <summary>Title, HUD, menu and results. Built in code for landscape at 1920 x 1080, scaled to the screen height.</summary>
public partial class GameUI : MonoBehaviour
{
    enum Screen { Title, Busy, Play }

    public static bool MenuOpen { get; private set; }

    /// <summary>Show the stick and touch buttons. Off on desktop; the Editor can turn it on to test.</summary>
    public static bool TouchControls { get; set; }

    [Tooltip("Side views of the guns, in the order Pistol, Rocket, Sniper.")]
    [SerializeField] Sprite[] gunIcons;

    Sprite rounded, circle;
    RectTransform safe;
    // The two models are licensed on condition that their makers are named and the changes are mentioned.
    const string creditsText = "<b>Pigeon</b>\n\"Pigeon 3\" by <b>tomkranis</b>, licensed under Creative Commons Attribution 4.0 "
        + "(creativecommons.org/licenses/by/4.0). Changed: given a skeleton, open wings and a harness.\n\n"
        + "<b>Rooftop</b>\n\"School_[rooftop]\" by <b>yuuuusukeeee</b>, licensed under Creative Commons Attribution 4.0 "
        + "(creativecommons.org/licenses/by/4.0). Changed: rebuilt and enlarged from its layout, with new materials, wires and buildings.\n\n"
        + "<b>Sounds and music</b>\nRecordings released into the public domain (CC0) by their authors, with thanks. "
        + "\n\n<b>Everything else</b>\nMade for Feather Ruse in Blender and Unity.";

    GameObject title, busy, hud, touch, menu, results, startButton, codeBox;
    TMP_Text busyText, menuTitle, timer, goal, scores, toast, resultsTitle, resultsList, codeText, resultsWait;
    Image fade;
    CanvasGroup toastGroup;
    Button again, forgetButton, leaveButton, resumeButton;
    float toastUntil, fadeLevel = 1f;
    MatchState lastState;
    MatchManager match;
    bool working;

    void Awake()
    {
        TouchControls = UnityEngine.Device.Application.isMobilePlatform; // also true in the Editor's device simulator
        MenuOpen = false;
        rounded = Shape(64, 20f);
        circle = Shape(128, 64f);
        PaintStyle();
        Build();
        Show(Screen.Title);
    }

    void OnEnable()
    {
        MatchManager.Ready += Bind;
        ListenToCombat(true);
    }

    void OnDisable()
    {
        MatchManager.Ready -= Bind;
        ListenToCombat(false);
    }

    void Start() => NetworkManager.Singleton.OnClientStopped += OnStopped;

    void OnDestroy()
    {
        if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnClientStopped -= OnStopped;
    }

    void Bind(MatchManager m)
    {
        match = m;
        lastState = m.State.Value;
    }

    // ------------------------------------------------------------ flow

    async void Run(string message, Func<Task> work)
    {
        if (working) return;
        working = true;
        GameAudio.Play(Sfx.Click);
        PlayerProfile.Name = nameField.text;
        nameField.text = PlayerProfile.Name;
        notice.text = "";
        busyText.text = message;
        Show(Screen.Busy);
        try
        {
            await work();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"{message} {e.Message}");
            notice.text = e is InvalidOperationException ? e.Message : "That didn't work. Check the code and your connection, then try again.";
            Show(Screen.Title);
            try { await OnlineSession.LeaveAsync(); } catch (Exception) { /* nothing left to clean up */ }
        }
        working = false;
    }

    public void PlayPractice() => Run("Setting up the rooftop...", () => { OnlineSession.Practice(); return Task.CompletedTask; });
    public void PlayQuick() => Run("Finding a match...", OnlineSession.QuickMatchAsync);
    public void PlayHost() => Run("Opening a private match...", OnlineSession.HostAsync);

    public void PlayJoin(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) { notice.text = "Type the match code first."; return; }
        Run("Joining the match...", () => OnlineSession.JoinAsync(code));
    }

    public async void Leave()
    {
        GameAudio.Play(Sfx.Click);
        ToggleMenu(false);
        try { await OnlineSession.LeaveAsync(); }
        catch (Exception e) { Debug.LogWarning($"Leaving: {e.Message}"); }
    }

    async void OnStopped(bool wasHost)
    {
        if (this == null) return;
        if (OnlineSession.Online)
        {
            notice.text = "The match closed because the host left or the connection dropped.";
            try { await OnlineSession.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning($"Leaving: {e.Message}"); }
        }
        if (this == null || working) return;
        ToggleMenu(false);
        Show(Screen.Title);
    }

    public void StartMatch()
    {
        GameAudio.Play(Sfx.Click);
        if (match != null) match.ServerStartMatch();
    }

    public void ToggleMenu(bool open)
    {
        MenuOpen = open;
        menu.SetActive(open);
        // On the home screen the same panel is the settings.
        bool home = title.activeSelf;
        menuTitle.text = home ? "Settings" : "Menu";
        resumeButton.GetComponentInChildren<TMP_Text>().text = home ? "Done" : "Resume";
        leaveButton.gameObject.SetActive(!home);
        forgetButton.gameObject.SetActive(home);
        forgetButton.GetComponentInChildren<TMP_Text>().text = "Delete my data";
        sure = false;
        // An online match keeps running; only solo practice can really pause.
        bool solo = !OnlineSession.Online && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        Time.timeScale = open && solo ? 0f : 1f;
    }

    void Show(Screen s)
    {
        title.SetActive(s == Screen.Title);
        busy.SetActive(s == Screen.Busy);
        hud.SetActive(s == Screen.Play);
        if (s == Screen.Title) ShowPage(home);
        credits.SetActive(false);
        reader.SetActive(false);
        ResetCombat();
        if (s != Screen.Play) results.SetActive(false);
        fadeLevel = 1f;
    }

    void Update()
    {
        fadeLevel = Mathf.MoveTowards(fadeLevel, 0f, Time.unscaledDeltaTime / 0.3f);
        fade.color = Palette.Ink.Alpha(fadeLevel);
        fade.enabled = fadeLevel > 0f;

        PlayerAgent me = PlayerAgent.Local;
        bool inMatch = me != null && me.Joined && match != null && match.IsSpawned;
        if (inMatch && !hud.activeSelf) Show(Screen.Play);
        if (!inMatch) return;

        MatchState state = match.State.Value;
        if (state != lastState)
        {
            lastState = state;
            if (state == MatchState.Ended) GameAudio.Play(Sfx.MatchEnd);
            if (state == MatchState.Playing)
            {
                ResetCombat();
                Toast("You look like any pigeon until you draw a gun");
            }
        }
        bool touching = TouchControls && !Replay.Playing;
        if (touch.activeSelf != touching) touch.SetActive(touching);
        if (playing.activeSelf == Replay.Playing) playing.SetActive(!Replay.Playing);

        bool host = match.IsServer;
        startButton.SetActive(host && state == MatchState.Lobby);
        codeBox.SetActive(state == MatchState.Lobby && !string.IsNullOrEmpty(OnlineSession.Code));
        codeText.text = OnlineSession.Code;
        int left = Mathf.CeilToInt(match.SecondsLeft);
        timer.text = state == MatchState.Playing ? $"{left / 60}:{left % 60:00}" : state == MatchState.Lobby ? "Warm-up" : "Time!";
        timer.color = state == MatchState.Playing && left <= 20 ? Palette.Amber : Palette.Text;
        goal.text = state == MatchState.Lobby
            ? host ? "Start when everyone is in" : "Waiting for the host to start"
            : OnlineSession.Practising ? $"Most knockouts wins  -  {OnlineSession.PracticeLevel} rivals" : "Most knockouts wins";
        UpdateCombat(me, state);

        List<ScoreEntry> ranked = Ranked();
        scores.text = Table(ranked.Take(4), me.OwnerClientId);
        toastGroup.alpha = Mathf.Clamp01((toastUntil - Time.unscaledTime) * 3f);

        bool ended = state == MatchState.Ended;
        if (results.activeSelf != ended) results.SetActive(ended);
        if (!ended) return;
        bool won = ranked.Count > 0 && ranked[0].Id == me.OwnerClientId;
        bool tie = ranked.Count > 1 && ranked[0].Score == ranked[1].Score;
        resultsTitle.text = tie ? "Too close to call" : won ? "You rule the roost" : $"{ranked[0].Name} wins";
        resultsList.text = Table(ranked, me.OwnerClientId);
        again.gameObject.SetActive(host);
        resultsWait.gameObject.SetActive(!host);
    }

    List<ScoreEntry> Ranked()
    {
        var list = new List<ScoreEntry>();
        foreach (ScoreEntry e in match.Scores) list.Add(e);
        return list.OrderByDescending(e => e.Score).ToList();
    }

    static string Table(IEnumerable<ScoreEntry> entries, ulong mine)
    {
        var sb = new StringBuilder();
        string gold = ColorUtility.ToHtmlStringRGB(Palette.Amber);
        foreach (ScoreEntry e in entries)
        {
            string line = $"{e.Name}<pos=78%>{e.Score}";
            sb.AppendLine(e.Id == mine ? $"<color=#{gold}>{line}</color>" : line);
        }
        return sb.ToString();
    }

    void Toast(string text)
    {
        toast.text = text;
        toastUntil = Time.unscaledTime + 3f;
    }

    // ------------------------------------------------------------ construction

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // room for the full layout on squarer tablets
        gameObject.AddComponent<GraphicRaycaster>();

        var root = (RectTransform)transform;
        RectTransform pad = Stretch("LookPad", root);
        pad.gameObject.AddComponent<Image>().color = Color.clear;
        pad.gameObject.AddComponent<LookPad>();
        BuildScope(root);
        safe = Stretch("Safe", root);
        safe.gameObject.AddComponent<SafeArea>();

        BuildHud();
        BuildTitle();
        BuildBusy();
        BuildResults(root);
        BuildMenu(root);

        fade = Stretch("Fade", root).gameObject.AddComponent<Image>();
        fade.raycastTarget = false;
    }

    void BuildBusy()
    {
        RectTransform t = Stretch("Busy", safe);
        busy = t.gameObject;
        RectTransform panel = Panel(t, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800, 170), Palette.Ink.Alpha(0.85f));
        busyText = Label(panel, "", 46, Palette.Text, Vector2.zero, new Vector2(760, 150));
    }

    void BuildHud()
    {
        RectTransform t = Stretch("Hud", safe);
        hud = t.gameObject;
        BuildReplay(t);
        RectTransform live = Stretch("Live", t); // hidden while a replay is on
        playing = live.gameObject;

        RectTransform top = Panel(live, new Vector2(0.5f, 1f), new Vector2(0, -104), new Vector2(640, 168), Palette.Ink.Alpha(0.6f));
        timer = Label(top, "", 60, Palette.Text, new Vector2(0, 42), new Vector2(600, 70), FontStyles.Bold);
        goal = Label(top, "", 30, Palette.Text, new Vector2(0, -14), new Vector2(620, 44));
        disguise = Label(top, "", 28, Palette.Text, new Vector2(0, -54), new Vector2(620, 40));

        RectTransform board = Panel(live, new Vector2(0f, 1f), new Vector2(214, -134), new Vector2(380, 228), Palette.Ink.Alpha(0.6f));
        scores = Label(board, "", 32, Palette.Text, new Vector2(0, -4), new Vector2(330, 196));
        scores.alignment = TextAlignmentOptions.TopLeft;

        BuildCombat(t, live);

        RectTransform banner = Panel(t, new Vector2(0.5f, 1f), new Vector2(0, -246), new Vector2(900, 74), Palette.Ink.Alpha(0.75f));
        toastGroup = banner.gameObject.AddComponent<CanvasGroup>();
        toastGroup.alpha = 0f;
        toastGroup.blocksRaycasts = false;
        toast = Label(banner, "", 38, Palette.Text, Vector2.zero, new Vector2(860, 60), FontStyles.Bold);

        HoldButton pause = Round(t, Icon.Menu, null, glass, new Vector2(-80, -76), 112);
        ((RectTransform)pause.transform).anchorMin = ((RectTransform)pause.transform).anchorMax = Vector2.one;
        pause.Down = () => ToggleMenu(true);

        RectTransform code = Panel(t, new Vector2(1f, 1f), new Vector2(-210, -200), new Vector2(360, 136), Palette.Ink.Alpha(0.75f));
        codeBox = code.gameObject;
        Label(code, "Match code", 26, Palette.Text, new Vector2(0, 38), new Vector2(340, 36));
        codeText = Label(code, "", 56, Palette.Amber, new Vector2(0, -18), new Vector2(340, 70), FontStyles.Bold);
        startButton = MakeButton(t, "Start match", Color.white, new Vector2(0, 220), new Vector2(420, 110), StartMatch, 46, new Vector2(0.5f, 0f)).gameObject;
        startButton.GetComponent<Image>().sprite = triggerPlate;

        BuildTouch(t);
    }

    void BuildTouch(RectTransform parent)
    {
        RectTransform t = Stretch("Touch", parent);
        touch = t.gameObject;
        Image pad = Picture(t, "StickBase", stickBase, Color.white);
        Place(pad.rectTransform, Vector2.zero, new Vector2(250, 250), new Vector2(350, 350));
        Image knob = Picture(pad.transform, "Stick", stickKnob, Color.white.Alpha(0.92f), true);
        Place(knob.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 150));
        // The stick reads its control path when it is enabled.
        knob.gameObject.SetActive(false);
        var stick = knob.gameObject.AddComponent<OnScreenStick>();
        stick.controlPath = "<Gamepad>/leftStick";
        stick.movementRange = 105;
        knob.gameObject.SetActive(true);

        // Flap and Fire sit side by side under the right thumb, and dragging either of them aims.
        HoldButton flap = Round(t, Icon.Flap, "Flap", glass, new Vector2(-150, 200), 220);
        // Wing energy runs around the button.
        wingRing = Picture(flap.transform, "Energy", rim, Palette.Amber);
        Place(wingRing.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(226, 226));
        wingRing.type = Image.Type.Filled;
        wingRing.fillMethod = Image.FillMethod.Radial360;
        wingRing.fillOrigin = (int)Image.Origin360.Top;
        flap.Aims = true;
        flap.Down = () => PlayerControls.Instance.FlapHeld = true;
        flap.Up = () => { if (PlayerControls.Instance != null) PlayerControls.Instance.FlapHeld = false; };
        BuildGunButtons(t);
        touch.SetActive(TouchControls);
    }

    void BuildMenu(RectTransform root)
    {
        RectTransform t = Stretch("Menu", root);
        menu = t.gameObject;
        t.gameObject.AddComponent<Image>().color = Palette.Ink.Alpha(0.6f);
        RectTransform p = Panel(t, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 800), Palette.Ink.Alpha(0.92f));
        menuTitle = Label(p, "Menu", 68, Palette.Amber, new Vector2(0, 320), new Vector2(700, 90), FontStyles.Bold);
        MakeSlider(p, "Music", 200, GameAudio.MusicVolume, 0f, 1f, v => GameAudio.MusicVolume = v);
        MakeSlider(p, "Sounds", 90, GameAudio.SfxVolume, 0f, 1f, v => GameAudio.SfxVolume = v);
        MakeSlider(p, "Look speed", -20, PlayerPrefs.GetFloat("look", 1f), 0.4f, 2f, v =>
        {
            PlayerPrefs.SetFloat("look", v);
            if (PlayerControls.Instance != null) PlayerControls.Instance.LookSensitivity = v;
        });
        resumeButton = Plain(p, "Resume", triggerPlate, new Vector2(0, -160), new Vector2(560, 108), () => ToggleMenu(false));
        leaveButton = Plain(p, "Leave match", plate, new Vector2(0, -290), new Vector2(560, 108), Leave);
        forgetButton = Plain(p, "Delete my data", plate, new Vector2(0, -290), new Vector2(560, 92), ForgetMe, 32);
        menu.SetActive(false);
    }

    void BuildResults(RectTransform root)
    {
        RectTransform t = Stretch("Results", root);
        results = t.gameObject;
        t.gameObject.AddComponent<Image>().color = Palette.Ink.Alpha(0.55f);
        RectTransform p = Panel(t, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 880), Palette.Ink.Alpha(0.92f));
        resultsTitle = Label(p, "", 68, Palette.Amber, new Vector2(0, 350), new Vector2(800, 100), FontStyles.Bold);
        resultsList = Label(p, "", 42, Palette.Text, new Vector2(0, 60), new Vector2(620, 440));
        resultsList.alignment = TextAlignmentOptions.TopLeft;
        again = Plain(p, "Play again", triggerPlate, new Vector2(0, -240), new Vector2(560, 108), StartMatch);
        resultsWait = Label(p, "Waiting for the host", 36, Palette.Text, new Vector2(0, -240), new Vector2(600, 60));
        Plain(p, "Leave", plate, new Vector2(0, -362), new Vector2(560, 96), Leave);
        results.SetActive(false);
    }

    // ------------------------------------------------------------ widgets

    static RectTransform Stretch(string label, Transform parent)
    {
        var rt = (RectTransform)new GameObject(label, typeof(RectTransform)).transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    static void Place(RectTransform rt, Vector2 anchor, Vector2 at, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.anchoredPosition = at;
        rt.sizeDelta = size;
    }

    static Image Picture(Transform parent, string label, Sprite sprite, Color color, bool touchable = false)
    {
        var img = new GameObject(label, typeof(RectTransform)).AddComponent<Image>();
        img.transform.SetParent(parent, false);
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = touchable;
        return img;
    }

    RectTransform Panel(Transform parent, Vector2 anchor, Vector2 at, Vector2 size, Color color)
    {
        Image img = Picture(parent, "Panel", rounded, color);
        img.type = Image.Type.Sliced;
        Place(img.rectTransform, anchor, at, size);
        return img.rectTransform;
    }

    static TMP_Text Label(Transform parent, string text, float size, Color color, Vector2 at, Vector2 box, FontStyles style = FontStyles.Normal)
    {
        var l = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        l.transform.SetParent(parent, false);
        l.text = text;
        l.fontSize = l.fontSizeMax = size;
        l.fontSizeMin = 18;
        l.enableAutoSizing = true;
        l.fontStyle = style;
        l.color = color;
        l.alignment = TextAlignmentOptions.Center;
        l.raycastTarget = false;
        Place(l.rectTransform, new Vector2(0.5f, 0.5f), at, box);
        return l;
    }

    Button MakeButton(Transform parent, string text, Color color, Vector2 at, Vector2 size, Action click, float font = 40, Vector2? anchor = null)
    {
        Image img = Picture(parent, text, rounded, color, true);
        img.type = Image.Type.Sliced;
        Place(img.rectTransform, anchor ?? new Vector2(0.5f, 0.5f), at, size);
        Label(img.transform, text, font, Palette.Text, Vector2.zero, size - new Vector2(30, 16), FontStyles.Bold);
        Button b = img.gameObject.AddComponent<Button>();
        b.onClick.AddListener(() => click());
        return b;
    }

    TMP_InputField Field(Transform parent, string hint, Vector2 at, Vector2 size, int limit)
    {
        Image img = Picture(parent, hint, rounded, Palette.Text, true);
        img.type = Image.Type.Sliced;
        Place(img.rectTransform, new Vector2(0.5f, 0.5f), at, size);
        img.gameObject.SetActive(false);
        RectTransform area = Stretch("Area", img.transform);
        area.offsetMin = new Vector2(24, 6);
        area.offsetMax = new Vector2(-24, -6);
        area.gameObject.AddComponent<RectMask2D>();
        TMP_Text Line(string text, Color c)
        {
            TMP_Text l = Label(area, text, 38, c, Vector2.zero, Vector2.zero);
            l.enableAutoSizing = false;
            l.alignment = TextAlignmentOptions.MidlineLeft;
            l.rectTransform.anchorMin = Vector2.zero;
            l.rectTransform.anchorMax = Vector2.one;
            return l;
        }
        TMP_Text placeholder = Line(hint, Palette.Slate.Alpha(0.75f));
        TMP_Text text = Line("", Palette.Ink);
        var f = img.gameObject.AddComponent<TMP_InputField>();
        f.textViewport = area;
        f.textComponent = text;
        f.placeholder = placeholder;
        f.characterLimit = limit;
        f.customCaretColor = true;
        f.caretColor = Palette.Ink;
        img.gameObject.SetActive(true);
        return f;
    }

    void MakeSlider(Transform parent, string text, float y, float value, float min, float max, Action<float> changed)
    {
        TMP_Text l = Label(parent, text, 38, Palette.Text, new Vector2(-210, y), new Vector2(260, 60));
        l.alignment = TextAlignmentOptions.MidlineLeft;
        Image track = Picture(parent, text, rounded, Palette.Slate, true);
        track.type = Image.Type.Sliced;
        track.pixelsPerUnitMultiplier = 2f;
        Place(track.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(130, y), new Vector2(390, 30));
        RectTransform area = Stretch("Area", track.transform);
        area.offsetMin = new Vector2(30, 0);
        area.offsetMax = new Vector2(-30, 0);
        Image knob = Picture(area, "Knob", circle, Palette.Amber, true);
        knob.rectTransform.sizeDelta = new Vector2(72, 42);
        var s = track.gameObject.AddComponent<Slider>();
        s.handleRect = knob.rectTransform;
        s.targetGraphic = knob;
        s.minValue = min;
        s.maxValue = max;
        s.value = value;
        s.onValueChanged.AddListener(v => changed(v));
        changed(value);
    }

    static Sprite Texture2DSprite() => Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));

    static Sprite Shape(int size, float radius)
    {
        return Draw(size, (x, y) =>
        {
            float half = size / 2f;
            var q = new Vector2(Mathf.Max(0f, Mathf.Abs(x - half) - half + radius), Mathf.Max(0f, Mathf.Abs(y - half) - half + radius));
            return radius - q.magnitude;
        }, Vector4.one * Mathf.Min(radius, size / 2f - 1f));
    }

    static Sprite Draw(int size, Func<float, float, float> inside, Vector4 border)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(inside(x + 0.5f, y + 0.5f)) * 255f));
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }
}
