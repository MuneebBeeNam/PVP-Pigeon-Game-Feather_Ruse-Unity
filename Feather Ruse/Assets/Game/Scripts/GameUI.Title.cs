using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The home screen and its pages, the agreement on first launch, and the documents.</summary>
public partial class GameUI
{
    static readonly string[] levelNotes =
    {
        "Slow to notice you, and they miss a lot.",
        "They dodge, hide and shoot back.",
        "Quick, accurate and sneaky. Good luck.",
    };

    [SerializeField] TextAsset privacyPolicy, terms;

    readonly List<Image> mapButtons = new(), levelButtons = new();
    readonly List<GameObject> pages = new();
    GameObject home, friends, practice, agreement, reader, credits, onlineNote;
    Button quickButton, friendsButton, agreeButton;
    Image tick;
    TMP_InputField nameField, codeField, yearField;
    TMP_Text levelNote, notice, readerTitle, readerText;
    ScrollRect readerScroll;
    bool ticked;

    // ------------------------------------------------------------ home

    void BuildTitle()
    {
        RectTransform t = Stretch("Title", safe);
        title = t.gameObject;

        // A soft shadow under the words instead of a box, so the rooftop stays in view.
        Image shade = Picture(t, "Shade", Paint(64, (x, _) => Palette.Ink.Alpha(0.88f * Mathf.SmoothStep(1f, 0f, x * 0.5f + 0.5f)), Vector4.zero), Color.white);
        RectTransform s = shade.rectTransform;
        s.anchorMin = Vector2.zero;
        s.anchorMax = new Vector2(0f, 1f);
        s.pivot = new Vector2(0f, 0.5f);
        s.offsetMin = new Vector2(-300, -60);
        s.offsetMax = new Vector2(1150, 60);

        home = Page(t, "Home");
        TMP_Text Logo(string word, float size, float y, Color c)
        {
            TMP_Text l = Left(Label(home.transform, word, size, c, new Vector2(0, y), new Vector2(620, size * 1.2f), FontStyles.Bold));
            l.characterSpacing = 4f;
            return l;
        }
        Logo("FEATHER", 104, 400, Palette.Text);
        Logo("RUSE", 168, 282, Palette.Amber);
        Left(Label(home.transform, "Armed pigeons. One rooftop.", 32, Palette.Text, new Vector2(0, 186), new Vector2(620, 46)));
        quickButton = Big(home.transform, Icon.Flap, "Quick match", "Online, up to 8 players", triggerPlate, 78, 132, PlayQuick);
        friendsButton = Big(home.transform, Icon.Hide, "Play with friends", "Host or join with a code", plate, -62, 112, () => ShowPage(friends));
        Big(home.transform, Icon.Zoom, "Practice", "Offline, against computer rivals", plate, -192, 112, () => ShowPage(practice));
        notice = Left(Label(home.transform, "", 28, Palette.Amber, new Vector2(0, -304), new Vector2(620, 84)));
        onlineNote = Left(Label(home.transform, "Practice is ready to play. Online matches aren't available.", 28, Palette.Text, new Vector2(0, -304), new Vector2(620, 84))).gameObject;

        BuildFriends(t);
        BuildPractice(t);

        // Small print along the bottom.
        float x = 206;
        foreach ((string text, float width, Action open) in new (string, float, Action)[]
            { ("Credits", 130, () => credits.SetActive(true)), ("Privacy policy", 210, () => Read(privacyPolicy)), ("Terms", 110, () => Read(terms)) })
        {
            Link(t, text, new Vector2(x - 84 + width / 2f, 56), width, open);
            x += width + 34;
        }

        // Who you are, top right.
        RectTransform who = Panel(t, Vector2.one, new Vector2(-424, -76), new Vector2(480, 96), Color.white);
        who.GetComponent<Image>().sprite = plate;
        Label(who, "Name", 28, Palette.Text.Alpha(0.75f), new Vector2(-180, 0), new Vector2(100, 40));
        nameField = Field(who, "Your name", new Vector2(50, 0), new Vector2(340, 68), 12);
        nameField.text = PlayerProfile.Name;
        nameField.onEndEdit.AddListener(v => { PlayerProfile.Name = v; nameField.text = PlayerProfile.Name; });
        HoldButton settings = Round(t, Icon.Settings, null, glass, new Vector2(-110, -76), 112);
        ((RectTransform)settings.transform).anchorMin = ((RectTransform)settings.transform).anchorMax = Vector2.one;
        settings.Down = () => { GameAudio.Play(Sfx.Click); ToggleMenu(true); };

        // Where you play, bottom right.
        MapCatalog.Map[] maps = GameBoot.Instance.Catalog.maps;
        for (int i = 0; i < maps.Length; i++)
        {
            int index = i;
            Button b = MakeButton(t, maps[i].displayName, Color.white, new Vector2(-180 - (maps.Length - 1 - i) * 256, 84), new Vector2(240, 88), () => PickMap(index), 34, new Vector2(1f, 0f));
            mapButtons.Add((Image)b.targetGraphic);
        }
        TMP_Text where = Label(t, "Rooftop", 28, Palette.Text, Vector2.zero, new Vector2(240, 40), FontStyles.Bold);
        Place(where.rectTransform, new Vector2(1f, 0f), new Vector2(-180 - (maps.Length - 1) * 128, 156), new Vector2(400, 40));
        where.gameObject.AddComponent<Shadow>().effectColor = Palette.Ink;
        PickMap(GameBoot.Instance.ChosenMap);

        BuildCredits();
        BuildReader(t);
        BuildAgreement(t);
        reader.transform.SetAsLastSibling();
        ShowPage(home);
    }

    GameObject Page(Transform parent, string label)
    {
        RectTransform p = Stretch(label, parent);
        p.anchorMin = p.anchorMax = new Vector2(0f, 0.5f);
        p.pivot = new Vector2(0f, 0.5f);
        p.sizeDelta = new Vector2(620, 960);
        p.anchoredPosition = new Vector2(120, 0);
        pages.Add(p.gameObject);
        return p.gameObject;
    }

    void ShowPage(GameObject page)
    {
        foreach (GameObject p in pages) p.SetActive(p == page);
        bool online = Agreement.Online || !Agreement.Accepted;
        quickButton.interactable = friendsButton.interactable = online;
        foreach (Button b in new[] { quickButton, friendsButton }) b.GetComponent<CanvasGroup>().alpha = online ? 1f : 0.4f;
        onlineNote.SetActive(!online && notice.text.Length == 0);
    }

    static TMP_Text Left(TMP_Text l)
    {
        l.alignment = TextAlignmentOptions.MidlineLeft;
        return l;
    }

    /// <summary>One of the main choices: an icon, what it is, and a few words about it.</summary>
    Button Big(Transform parent, Icon icon, string text, string more, Sprite look, float y, float height, Action click)
    {
        Image img = Picture(parent, text, look, Color.white, true);
        img.type = Image.Type.Sliced;
        Place(img.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(620, height));
        img.gameObject.AddComponent<CanvasGroup>();
        Image sign = Picture(img.transform, "Icon", icons[(int)icon], Palette.Text);
        Place(sign.rectTransform, new Vector2(0f, 0.5f), new Vector2(78, 0), Vector2.one * (height * 0.62f));
        Left(Label(img.transform, text, height * 0.36f, Palette.Text, new Vector2(66, height * 0.14f), new Vector2(440, height * 0.48f), FontStyles.Bold));
        Left(Label(img.transform, more, 26, Palette.Text.Alpha(0.85f), new Vector2(66, -height * 0.24f), new Vector2(440, 34)));
        Button b = img.gameObject.AddComponent<Button>();
        b.onClick.AddListener(() => { if (click != PlayQuick) GameAudio.Play(Sfx.Click); click(); });
        return b;
    }

    void Link(Transform parent, string text, Vector2 at, float width, Action open)
    {
        TMP_Text l = Label(parent, "<u>" + text + "</u>", 28, Palette.Text, Vector2.zero, Vector2.zero);
        Place(l.rectTransform, Vector2.zero, at, new Vector2(width, 60));
        l.raycastTarget = true;
        l.gameObject.AddComponent<Button>().onClick.AddListener(() => { GameAudio.Play(Sfx.Click); open(); });
    }

    void Heading(GameObject page, string text, string more)
    {
        Left(Label(page.transform, text, 92, Palette.Amber, new Vector2(0, 340), new Vector2(620, 116), FontStyles.Bold));
        Left(Label(page.transform, more, 34, Palette.Text, new Vector2(0, 256), new Vector2(620, 50)));
    }

    Button Plain(Transform parent, string text, Sprite look, Vector2 at, Vector2 size, Action click, float font = 40)
    {
        Button b = MakeButton(parent, text, Color.white, at, size, click, font);
        ((Image)b.targetGraphic).sprite = look;
        return b;
    }

    void BuildFriends(Transform t)
    {
        friends = Page(t, "Friends");
        Heading(friends, "Friends", "One of you hosts, the rest type the code.");
        Plain(friends.transform, "Host a match", triggerPlate, new Vector2(0, 130), new Vector2(620, 120), PlayHost, 46);
        Left(Label(friends.transform, "Or join one", 34, Palette.Text, new Vector2(0, 14), new Vector2(620, 50)));
        codeField = Field(friends.transform, "Match code", new Vector2(-110, -74), new Vector2(400, 104), 8);
        codeField.characterValidation = TMP_InputField.CharacterValidation.Alphanumeric;
        Plain(friends.transform, "Join", plate, new Vector2(212, -74), new Vector2(196, 104), () => PlayJoin(codeField.text));
        Plain(friends.transform, "Back", plate, new Vector2(-200, -250), new Vector2(220, 88), Home, 34);
    }

    void Home()
    {
        GameAudio.Play(Sfx.Click);
        ShowPage(home);
    }

    void BuildPractice(Transform t)
    {
        practice = Page(t, "Practice");
        Heading(practice, "Practice", "How good should your rivals be?");
        for (int i = 0; i < levelNotes.Length; i++)
        {
            var level = (BotLevel)i;
            Button b = Plain(practice.transform, level.ToString(), plate, new Vector2(-210 + i * 210, 146), new Vector2(200, 112), () => PickLevel(level), 40);
            levelButtons.Add((Image)b.targetGraphic);
        }
        levelNote = Left(Label(practice.transform, "", 30, Palette.Text, new Vector2(0, 48), new Vector2(620, 50)));
        Plain(practice.transform, "Start", triggerPlate, new Vector2(0, -76), new Vector2(620, 124), PlayPractice, 50);
        Plain(practice.transform, "Back", plate, new Vector2(-200, -250), new Vector2(220, 88), Home, 34);
        PickLevel(OnlineSession.PracticeLevel);
    }

    void PickLevel(BotLevel level)
    {
        OnlineSession.PracticeLevel = level;
        levelNote.text = levelNotes[(int)level];
        Mark(levelButtons, (int)level);
    }

    void PickMap(int index)
    {
        GameBoot.Instance.ChosenMap = index;
        Mark(mapButtons, index);
    }

    void Mark(List<Image> buttons, int chosen)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            buttons[i].sprite = i == chosen ? plateOn : plate;
            buttons[i].GetComponentInChildren<TMP_Text>().color = i == chosen ? Palette.Ink : Palette.Text;
        }
    }

    // ------------------------------------------------------------ agreement and documents

    void BuildAgreement(Transform t)
    {
        RectTransform p = Cover(t, "Agreement", new Vector2(1240, 900), out agreement);
        Label(p, "Before you play", 72, Palette.Amber, new Vector2(0, 356), new Vector2(1100, 100), FontStyles.Bold);
        Label(p, "Please read these two short documents.", 34, Palette.Text, new Vector2(0, 278), new Vector2(1100, 50));
        Plain(p, "Terms and Conditions", plate, new Vector2(-282, 180), new Vector2(540, 104), () => Read(terms), 38);
        Plain(p, "Privacy Policy", plate, new Vector2(282, 180), new Vector2(540, 104), () => Read(privacyPolicy), 38);

        Left(Label(p, "What year were you born?", 36, Palette.Text, new Vector2(-222, 42), new Vector2(660, 60)));
        yearField = Field(p, "Year", new Vector2(422, 42), new Vector2(260, 92), 4);
        yearField.characterValidation = TMP_InputField.CharacterValidation.Digit;
        yearField.keyboardType = TouchScreenKeyboardType.NumberPad;
        yearField.onValueChanged.AddListener(_ => CheckAgreement());

        Image box = Picture(p, "Tick", plate, Color.white);
        box.type = Image.Type.Sliced;
        Place(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-512, -102), new Vector2(80, 80));
        tick = Picture(box.transform, "Mark", icons[(int)Icon.Tick], Palette.Amber);
        Place(tick.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(56, 56));
        Left(Label(p, "I have read and agree to the Terms and Conditions and the Privacy Policy. If I am under 18, my parent or guardian agrees too.",
            32, Palette.Text, new Vector2(52, -102), new Vector2(1000, 110)));
        // The whole line can be tapped, not just the box.
        Image line = Picture(p, "TickLine", null, Color.clear, true);
        Place(line.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -102), new Vector2(1120, 130));
        line.gameObject.AddComponent<Button>().onClick.AddListener(() => { ticked = !ticked; GameAudio.Play(Sfx.Click); CheckAgreement(); });

        agreeButton = Plain(p, "Agree and play", triggerPlate, new Vector2(150, -310), new Vector2(720, 124), Agree, 48);
        agreeButton.gameObject.AddComponent<CanvasGroup>();
        Plain(p, "Quit", plate, new Vector2(-396, -310), new Vector2(312, 124), Application.Quit, 40);
        CheckAgreement();
        agreement.SetActive(!Agreement.Accepted);
    }

    void CheckAgreement()
    {
        tick.enabled = ticked;
        bool ready = ticked && int.TryParse(yearField.text, out int year) && Agreement.Plausible(year);
        agreeButton.interactable = ready;
        agreeButton.GetComponent<CanvasGroup>().alpha = ready ? 1f : 0.4f;
    }

    void Agree()
    {
        GameAudio.Play(Sfx.Click);
        Agreement.Accept(int.Parse(yearField.text));
        yearField.text = "";
        agreement.SetActive(false);
        ShowPage(home);
    }

    /// <summary>A panel over a darkened screen.</summary>
    RectTransform Cover(Transform parent, string label, Vector2 size, out GameObject all)
    {
        RectTransform t = Stretch(label, parent);
        t.offsetMin = Vector2.one * -400;
        t.offsetMax = Vector2.one * 400; // past the safe area, to the edges of the screen
        t.gameObject.AddComponent<Image>().color = Palette.Ink.Alpha(0.82f);
        all = t.gameObject;
        return Panel(t, new Vector2(0.5f, 0.5f), Vector2.zero, size, Color.Lerp(Palette.Ink, Palette.Slate, 0.25f));
    }

    void BuildReader(Transform t)
    {
        RectTransform p = Cover(t, "Reader", new Vector2(1500, 980), out reader);
        readerTitle = Label(p, "", 54, Palette.Amber, new Vector2(0, 420), new Vector2(1300, 80), FontStyles.Bold);
        RectTransform view = Stretch("View", p);
        view.offsetMin = new Vector2(70, 150);
        view.offsetMax = new Vector2(-70, -120);
        view.gameObject.AddComponent<Image>().color = Color.clear; // something to drag
        view.gameObject.AddComponent<RectMask2D>();
        readerText = Label(view, "", 32, Palette.Text, Vector2.zero, Vector2.zero);
        readerText.enableAutoSizing = false;
        readerText.alignment = TextAlignmentOptions.TopLeft;
        readerText.paragraphSpacing = 12f;
        RectTransform r = readerText.rectTransform;
        r.anchorMin = new Vector2(0f, 1f);
        r.anchorMax = r.pivot = Vector2.one;
        r.pivot = new Vector2(0.5f, 1f);
        readerText.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        readerScroll = view.gameObject.AddComponent<ScrollRect>();
        readerScroll.content = r;
        readerScroll.viewport = view;
        readerScroll.horizontal = false;
        readerScroll.scrollSensitivity = 40f;
        Plain(p, "Close", plate, new Vector2(0, -418), new Vector2(420, 96), () => { GameAudio.Play(Sfx.Click); reader.SetActive(false); });
        reader.SetActive(false);
    }

    /// <summary>The documents are plain text. Their first line is the title, and numbered lines in capitals are headings.</summary>
    void Read(TextAsset document)
    {
        GameAudio.Play(Sfx.Click);
        string text = Agreement.Fill(document.text).Replace("\r", "");
        int first = text.IndexOf('\n');
        readerTitle.text = text[..first].Replace("FEATHER RUSE - ", "");
        var sb = new StringBuilder();
        string gold = ColorUtility.ToHtmlStringRGB(Palette.Amber);
        foreach (string line in text[first..].Trim().Split('\n'))
            sb.AppendLine(Regex.IsMatch(line, @"^\d+\. [A-Z ,]+$") ? $"<b><color=#{gold}>{line}</color></b>" : line);
        readerText.text = sb.ToString();
        reader.SetActive(true);
        readerScroll.verticalNormalizedPosition = 1f;
        readerText.rectTransform.anchoredPosition = Vector2.zero;
    }

    void BuildCredits()
    {
        RectTransform p = Cover(title.transform, "Credits", new Vector2(1180, 900), out credits);
        Label(p, "Credits", 68, Palette.Amber, new Vector2(0, 380), new Vector2(1000, 90), FontStyles.Bold);
        Label(p, creditsText, 32, Palette.Text, new Vector2(0, 20), new Vector2(1060, 600)).alignment = TextAlignmentOptions.TopLeft;
        Plain(p, "Close", plate, new Vector2(0, -376), new Vector2(420, 96), () => { GameAudio.Play(Sfx.Click); credits.SetActive(false); });
        credits.SetActive(false);
    }

    // ------------------------------------------------------------ deleting data

    bool sure;

    async void ForgetMe()
    {
        GameAudio.Play(Sfx.Click);
        var word = forgetButton.GetComponentInChildren<TMP_Text>();
        if (!sure) { sure = true; word.text = "Tap again to delete everything"; return; }
        sure = false;
        word.text = "Deleting...";
        try
        {
            await Agreement.ForgetAsync();
            if (this == null) return;
            ToggleMenu(false);
            nameField.text = PlayerProfile.Name;
            ticked = false;
            CheckAgreement();
            PickLevel(OnlineSession.PracticeLevel);
            notice.text = "Your data has been deleted.";
            ShowPage(home);
            agreement.SetActive(true);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Deleting data: {e.Message}");
            if (this != null) word.text = "Couldn't delete it. Check your connection.";
        }
    }
}
