using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The shooting half of the HUD: crosshair, scope, guns, health, hits, knockouts and the replay.</summary>
public partial class GameUI
{
    class Slot { public Image back, icon; public TMP_Text count; public Button button; }
    class FeedRow { public GameObject row; public TMP_Text winner, loser; public Image gun; public float until; }

    static readonly Color energyColor = Color.Lerp(Palette.Steel, Palette.Text, 0.45f);
    readonly Slot[] slots = new Slot[4];
    readonly Image[] cross = new Image[4], marks = new Image[4], hurtArcs = new Image[4];
    readonly Vector3[] hurtFrom = new Vector3[4];
    readonly float[] hurtUntil = new float[4];
    readonly List<FeedRow> feed = new();
    GameObject scope, crosshair, down;
    Image health, energy, reloadRing, redEdge, wingRing;
    HoldButton zoomButton;
    TMP_Text healthText, disguise, downTitle, downCount;
    GameObject peckButton, reloadButton, zoomObject;
    int nextArc;
    float markUntil, backAt, redness;
    bool wasDown;
    string downBy, downByName;

    // ------------------------------------------------------------ what happens in a fight

    void ListenToCombat(bool on)
    {
        if (on)
        {
            PlayerAgent.Hurt += OnHurt;
            PlayerAgent.Confirmed += OnConfirmed;
            PlayerAgent.PickedUp += OnPickedUp;
            MatchManager.KnockedOut += OnKnockedOut;
            return;
        }
        PlayerAgent.Hurt -= OnHurt;
        PlayerAgent.Confirmed -= OnConfirmed;
        PlayerAgent.PickedUp -= OnPickedUp;
        MatchManager.KnockedOut -= OnKnockedOut;
    }

    void OnHurt(Vector3 from)
    {
        hurtFrom[nextArc] = from;
        hurtUntil[nextArc] = Time.time + 1.2f;
        nextArc = (nextArc + 1) % hurtArcs.Length;
        redness = 1f;
        GameAudio.Play(Sfx.Hurt);
    }

    void OnConfirmed(HitKind kind)
    {
        markUntil = Time.time + (kind == HitKind.Hit ? 0.22f : 0.45f);
        Color c = kind == HitKind.Hit ? Palette.Text : kind == HitKind.Knockout ? Palette.Amber : Palette.Rust;
        foreach (Image m in marks) m.color = c;
        GameAudio.Play(Sfx.HitMarker);
        if (kind == HitKind.Ordinary && lastState == MatchState.Playing) Toast("That was an ordinary pigeon  -1");
    }

    void OnPickedUp(Weapon w)
    {
        Toast(Weapons.Of(w).Name + " ready");
        GameAudio.Play(Sfx.Pickup);
    }

    string NameOf(int place) => match != null && place < match.Scores.Count ? match.Scores[place].Name.ToString() : null;

    void OnKnockedOut(int winner, int loser, Weapon w)
    {
        string by = NameOf(winner), who = NameOf(loser);
        ulong me = PlayerAgent.Local != null ? PlayerAgent.Local.OwnerClientId : ulong.MaxValue;
        bool Me(int place) => match != null && place < match.Scores.Count && match.Scores[place].Id == me;
        if (Me(loser)) downBy = by == null ? "Caught by your own blast" : "Knocked out by " + by;
        if (Me(loser)) downByName = by;
        if (Me(winner) && who != null) Toast("You got " + who);

        // Newest at the top; the oldest row is reused.
        FeedRow row = feed[^1];
        feed.RemoveAt(feed.Count - 1);
        feed.Insert(0, row);
        row.until = Time.time + 5f;
        row.winner.text = by ?? who;
        row.winner.color = Me(winner) || by == null && Me(loser) ? Palette.Amber : Palette.Text;
        row.loser.text = by == null ? "own blast" : who ?? "a pigeon";
        row.loser.color = Me(loser) && by != null ? Palette.Amber : who == null ? Palette.Text.Alpha(0.6f) : Palette.Text;
        row.gun.sprite = gunIcons[(int)w - 1];
        for (int i = 0; i < feed.Count; i++) ((RectTransform)feed[i].row.transform).anchoredPosition = new Vector2(-250, -160 - i * 58);
    }

    void ResetCombat()
    {
        foreach (FeedRow r in feed) r.until = 0f;
        for (int i = 0; i < hurtUntil.Length; i++) hurtUntil[i] = 0f;
        redness = markUntil = 0f;
        wasDown = false;
        downBy = downByName = null;
        Replay.Stop();
        scope.SetActive(false);
        redEdge.enabled = false;
    }

    void UpdateCombat(PlayerAgent me, MatchState state)
    {
        PlayerControls controls = PlayerControls.Instance;
        Arsenal gear = me.Gear;
        bool alive = me.Bird != null, armed = alive && gear.Held != Weapon.None, scoped = alive && controls.Scoped;
        ShowReplay(me);
        // During a replay the crosshair and scope belong to the attacker.
        bool watching = Replay.Playing, sights = watching ? Replay.Killer.Motion.Aiming && !Replay.Scoped : armed && !scoped, lens = watching ? Replay.Scoped : scoped;
        WeaponSpec spec = Weapons.Of(gear.Held);

        float hp = alive ? me.Health / Weapons.MaxHealth : 0f;
        health.fillAmount = hp;
        health.color = hp < 0.35f ? Palette.Rust : Palette.Text;
        healthText.text = alive ? Mathf.CeilToInt(me.Health).ToString() : "";
        energy.fillAmount = wingRing.fillAmount = alive ? me.Bird.Energy : 0f;
        wingRing.color = energy.fillAmount < 0.25f ? Palette.Rust : Palette.Amber;
        disguise.text = !alive ? "" : armed ? "Gun out: others can spot you" : "Hidden: you look like any pigeon";
        disguise.color = armed ? Palette.Amber : Palette.Text;

        for (int i = 0; i < slots.Length; i++)
        {
            var w = (Weapon)i;
            bool has = gear.Has(w), chosen = alive && gear.Held == w;
            slots[i].back.sprite = chosen ? plateOn : plate;
            slots[i].back.color = Color.white.Alpha(has ? 1f : 0.55f);
            slots[i].icon.color = chosen ? Palette.Ink : Palette.Text.Alpha(has ? 1f : 0.3f);
            slots[i].count.color = chosen ? Palette.Ink : Palette.Text.Alpha(has ? 1f : 0.3f);
            slots[i].button.interactable = has;
            if (w == Weapon.Pistol) slots[i].count.text = gear.Loaded(w).ToString();
            else if (w != Weapon.None) slots[i].count.text = gear.Total(w).ToString();
        }

        // Crosshair: opens up with the gun's spread and with each shot.
        if (crosshair.activeSelf != sights) crosshair.SetActive(sights);
        if (scope.activeSelf != lens) scope.SetActive(lens);
        float gap = 14f + (controls.Zoomed ? spec.ZoomSpread : spec.Spread) * 14f + controls.Kick * 9f;
        for (int i = 0; i < 4; i++) cross[i].rectTransform.anchoredPosition = Quaternion.Euler(0f, 0f, i * 90f) * Vector3.up * gap;
        reloadRing.enabled = armed && gear.Reloading;
        reloadRing.fillAmount = gear.ReloadProgress;
        float mark = Mathf.Clamp01((markUntil - Time.time) / 0.15f);
        for (int i = 0; i < 4; i++)
        {
            marks[i].enabled = mark > 0f;
            marks[i].canvasRenderer.SetAlpha(mark);
        }

        // Where the hurt comes from, turned to match the view.
        redness = Mathf.MoveTowards(redness, 0f, Time.deltaTime * 1.4f);
        float edge = alive ? Mathf.Max(redness * 0.6f, Mathf.InverseLerp(0.4f, 0f, hp) * 0.55f) : 0f;
        redEdge.enabled = edge > 0.01f;
        redEdge.color = Palette.Rust.Alpha(edge);
        for (int i = 0; i < hurtArcs.Length; i++)
        {
            float left = hurtUntil[i] - Time.time;
            hurtArcs[i].enabled = left > 0f && alive;
            if (!hurtArcs[i].enabled) continue;
            Vector3 way = hurtFrom[i] - me.Bird.transform.position;
            float angle = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg - controls.Yaw;
            hurtArcs[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, -angle);
            hurtArcs[i].color = Palette.Rust.Alpha(Mathf.Clamp01(left * 1.6f));
        }

        foreach (FeedRow r in feed)
        {
            bool show = Time.time < r.until;
            if (r.row.activeSelf != show) r.row.SetActive(show);
        }

        bool isDown = !alive && state != MatchState.Ended && !watching;
        if (!alive && !wasDown) backAt = Time.time + match.outSeconds;
        wasDown = !alive;
        if (down.activeSelf != isDown) down.SetActive(isDown);
        if (isDown)
        {
            downTitle.text = downBy ?? "Knocked out";
            downCount.text = Replay.Coming ? "Here is how they saw it" : $"You'll be a different pigeon in {Mathf.Max(1, Mathf.CeilToInt(backAt - Time.time))}";
        }

        if (!TouchControls) return;
        if (peckButton.activeSelf == armed) peckButton.SetActive(!armed);
        if (reloadButton.activeSelf != armed) reloadButton.SetActive(armed);
        if (zoomObject.activeSelf != armed) zoomObject.SetActive(armed);
        zoomButton.On = controls.Zoomed;
    }

    // ------------------------------------------------------------ construction

    static float Between(float a, float b, float v) => Mathf.Clamp01((v - a) / (b - a));

    void BuildScope(RectTransform root)
    {
        redEdge = Stretch("RedEdge", root).gameObject.AddComponent<Image>();
        redEdge.sprite = Draw(128, (x, y) => Between(0.62f, 1.25f, new Vector2(x - 64f, y - 64f).magnitude / 64f), Vector4.zero);
        redEdge.raycastTarget = false;
        redEdge.enabled = false;

        RectTransform t = Stretch("Scope", root);
        scope = t.gameObject;
        const float half = 256f;
        Sprite hole = Draw(512, (x, y) => new Vector2(x - half, y - half).magnitude - half + 6f, Vector4.zero);
        Image lens = Picture(t, "Lens", hole, Color.black);
        Place(lens.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000, 1000));
        void Cover(Vector2 at, Vector2 size)
        {
            Image c = Picture(t, "Cover", null, Color.black);
            Place(c.rectTransform, new Vector2(0.5f, 0.5f), at, size);
        }
        Cover(new Vector2(-1999, 0), new Vector2(3000, 3000));
        Cover(new Vector2(1999, 0), new Vector2(3000, 3000));
        Cover(new Vector2(0, 1499), new Vector2(1010, 2000));
        Cover(new Vector2(0, -1499), new Vector2(1010, 2000));
        void Hair(Vector2 at, Vector2 size, Color c)
        {
            Image h = Picture(t, "Hair", null, c);
            Place(h.rectTransform, new Vector2(0.5f, 0.5f), at, size);
        }
        Color ink = Color.black.Alpha(0.9f);
        foreach (float s in new[] { -1f, 1f })
        {
            Hair(new Vector2(s * 330, 0), new Vector2(330, 7), ink);
            Hair(new Vector2(0, s * 330), new Vector2(7, 330), ink);
            Hair(new Vector2(s * 90, 0), new Vector2(156, 2), ink);
            Hair(new Vector2(0, s * 90), new Vector2(2, 156), ink);
            for (int i = 1; i <= 3; i++)
            {
                Hair(new Vector2(s * i * 44, 0), new Vector2(2, 14), ink);
                Hair(new Vector2(0, s * i * 44), new Vector2(14, 2), ink);
            }
        }
        Hair(Vector2.zero, new Vector2(6, 6), Palette.Rust);
        scope.SetActive(false);
    }

    void BuildCombat(RectTransform t, RectTransform live)
    {
        var middle = new Vector2(0.5f, 0.5f);
        var bottom = new Vector2(0.5f, 0f);
        RectTransform c = Stretch("Crosshair", t);
        crosshair = c.gameObject;
        for (int i = 0; i < 4; i++)
        {
            cross[i] = Picture(c, "Line", null, Palette.Text.Alpha(0.92f));
            Place(cross[i].rectTransform, middle, Vector2.zero, new Vector2(4, 18));
            cross[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
            cross[i].gameObject.AddComponent<Shadow>().effectColor = Palette.Ink.Alpha(0.7f);
        }
        Place(Picture(c, "Dot", circle, Palette.Text).rectTransform, middle, Vector2.zero, new Vector2(6, 6));

        Sprite ring = Draw(128, (x, y) => 4f - Mathf.Abs(new Vector2(x - 64f, y - 64f).magnitude - 58f), Vector4.zero);
        reloadRing = Picture(t, "Reloading", ring, Palette.Amber);
        Place(reloadRing.rectTransform, middle, Vector2.zero, new Vector2(110, 110));
        reloadRing.type = Image.Type.Filled;
        reloadRing.fillMethod = Image.FillMethod.Radial360;
        reloadRing.fillOrigin = (int)Image.Origin360.Top;

        for (int i = 0; i < 4; i++)
        {
            Quaternion turn = Quaternion.Euler(0f, 0f, 45f + i * 90f);
            marks[i] = Picture(t, "Hit", null, Palette.Text);
            Place(marks[i].rectTransform, middle, turn * Vector3.up * 27f, new Vector2(5, 24));
            marks[i].rectTransform.localRotation = turn;
            marks[i].enabled = false;
        }

        Sprite arc = Draw(256, (x, y) =>
        {
            var p = new Vector2(x - 128f, y - 128f);
            float side = Mathf.Abs(Mathf.Atan2(p.x, p.y)) * Mathf.Rad2Deg;
            return Mathf.Min(5f - Mathf.Abs(p.magnitude - 120f), (24f - side) * 0.7f);
        }, Vector4.zero);
        for (int i = 0; i < hurtArcs.Length; i++)
        {
            hurtArcs[i] = Picture(t, "HurtFrom", arc, Palette.Rust);
            Place(hurtArcs[i].rectTransform, middle, Vector2.zero, new Vector2(520, 520));
            hurtArcs[i].enabled = false;
        }

        // Health above wing energy.
        RectTransform bars = Panel(live, bottom, new Vector2(0, 32), new Vector2(560, 48), Palette.Ink.Alpha(0.6f));
        health = Bar(bars, new Vector2(30, 8), new Vector2(480, 16));
        healthText = Label(bars, "", 26, Palette.Text, new Vector2(-244, 0), new Vector2(60, 36), FontStyles.Bold);
        energy = Bar(bars, new Vector2(30, -11), new Vector2(480, 8));
        energy.color = energyColor;

        for (int i = 0; i < slots.Length; i++)
        {
            var w = (Weapon)i;
            Image back = Picture(live, "Slot " + w, plate, Color.white, true);
            back.type = Image.Type.Sliced;
            Place(back.rectTransform, bottom, new Vector2(-222 + i * 148, 108), new Vector2(140, 88));
            var s = new Slot { back = back, button = back.gameObject.AddComponent<Button>() };
            s.button.transition = Selectable.Transition.None;
            s.button.onClick.AddListener(() => PlayerControls.Instance.Choose(w));
            if (w == Weapon.None)
            {
                s.icon = Picture(back.transform, "Pigeon", icons[(int)Icon.Hide], Palette.Text);
                Place(s.icon.rectTransform, middle, new Vector2(0, 11), new Vector2(66, 66));
                s.count = Label(back.transform, "Hide", 24, Palette.Text, new Vector2(0, -29), new Vector2(120, 28), FontStyles.Bold);
            }
            else
            {
                s.icon = Picture(back.transform, "Gun", gunIcons[i - 1], Palette.Text);
                Place(s.icon.rectTransform, middle, new Vector2(0, 10), w == Weapon.Pistol ? new Vector2(80, 40) : new Vector2(112, 56));
                s.count = Label(back.transform, "", 24, Palette.Text, new Vector2(0, -29), new Vector2(120, 28), FontStyles.Bold);
            }
            slots[i] = s;
        }

        for (int i = 0; i < 4; i++)
        {
            RectTransform row = Panel(t, Vector2.one, new Vector2(-250, -160 - i * 58), new Vector2(460, 52), Palette.Ink.Alpha(0.6f));
            var f = new FeedRow { row = row.gameObject };
            f.winner = Label(row, "", 26, Palette.Text, new Vector2(-138, 0), new Vector2(170, 44), FontStyles.Bold);
            f.winner.alignment = TextAlignmentOptions.MidlineRight;
            f.gun = Picture(row, "Gun", null, Palette.Text);
            Place(f.gun.rectTransform, middle, Vector2.zero, new Vector2(80, 40));
            f.loser = Label(row, "", 26, Palette.Text, new Vector2(138, 0), new Vector2(170, 44), FontStyles.Bold);
            f.loser.alignment = TextAlignmentOptions.MidlineLeft;
            row.gameObject.SetActive(false);
            feed.Add(f);
        }

        RectTransform d = Panel(t, middle, new Vector2(0, 40), new Vector2(860, 190), Palette.Ink.Alpha(0.75f));
        down = d.gameObject;
        downTitle = Label(d, "", 54, Palette.Amber, new Vector2(0, 32), new Vector2(820, 80), FontStyles.Bold);
        downCount = Label(d, "", 34, Palette.Text, new Vector2(0, -42), new Vector2(820, 50));
        down.SetActive(false);
    }

    Image Bar(Transform parent, Vector2 at, Vector2 size)
    {
        Image back = Picture(parent, "Back", null, Palette.Ink.Alpha(0.7f));
        Place(back.rectTransform, new Vector2(0.5f, 0.5f), at, size);
        Image fill = Picture(parent, "Fill", Texture2DSprite(), Palette.Text);
        Place(fill.rectTransform, new Vector2(0.5f, 0.5f), at, size);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        return fill;
    }

    void BuildGunButtons(RectTransform t)
    {
        HoldButton Fire(Vector2 at, float size, Vector2 corner)
        {
            HoldButton b = Round(t, Icon.Fire, null, trigger, at, size);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = corner;
            b.Aims = true;
            b.Down = () => PlayerControls.Instance.FireHeld = true;
            b.Up = () => { if (PlayerControls.Instance != null) PlayerControls.Instance.FireHeld = false; };
            return b;
        }
        Fire(new Vector2(-400, 230), 240, new Vector2(1f, 0f));
        Fire(new Vector2(130, 530), 140, Vector2.zero); // for a finger of the left hand, so you can shoot while climbing

        HoldButton zoom = Round(t, Icon.Zoom, "Zoom", glass, new Vector2(-130, 412), 150);
        zoom.Aims = true;
        zoom.Down = () => PlayerControls.Instance.ToggleZoom();
        zoomButton = zoom;
        zoomObject = zoom.gameObject;
        HoldButton reload = Round(t, Icon.Reload, "Reload", glass, new Vector2(-306, 432), 150);
        reload.Down = () => PlayerControls.Instance.Reload();
        reloadButton = reload.gameObject;
        HoldButton peck = Round(t, Icon.Peck, "Peck", glass, new Vector2(-306, 432), 150);
        peck.Down = () => PlayerControls.Instance.Peck();
        peckButton = peck.gameObject;
    }

    // ------------------------------------------------------------ replay

    GameObject replayBox, playing;
    TMP_Text replayBy;
    Image replayLine, replayDot;
    RectTransform youTag;

    void BuildReplay(RectTransform t)
    {
        RectTransform r = Stretch("Replay", t);
        replayBox = r.gameObject;
        foreach (float edge in new[] { 0f, 1f })
        {
            Image bar = Picture(r, "Bar", null, Color.black);
            Place(bar.rectTransform, new Vector2(0.5f, edge), Vector2.zero, new Vector2(5000, 210));
        }
        var topLeft = new Vector2(0f, 1f);
        replayDot = Picture(r, "Dot", circle, Palette.Rust);
        Place(replayDot.rectTransform, topLeft, new Vector2(70, -54), new Vector2(26, 26));
        TMP_Text word = Label(r, "REPLAY", 40, Palette.Text, Vector2.zero, new Vector2(240, 60), FontStyles.Bold);
        Place(word.rectTransform, topLeft, new Vector2(214, -54), new Vector2(240, 60));
        word.alignment = TextAlignmentOptions.MidlineLeft;
        replayBy = Label(r, "", 44, Palette.Amber, Vector2.zero, new Vector2(900, 60), FontStyles.Bold);
        Place(replayBy.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -54), new Vector2(900, 60));
        Image back = Picture(r, "Line", null, Palette.Text.Alpha(0.2f));
        Place(back.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 52), new Vector2(900, 6));
        replayLine = Picture(r, "LineDone", Texture2DSprite(), Palette.Amber);
        Place(replayLine.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 52), new Vector2(900, 6));
        replayLine.type = Image.Type.Filled;
        replayLine.fillMethod = Image.FillMethod.Horizontal;

        TMP_Text you = Label(r, "YOU", 30, Palette.Amber, Vector2.zero, new Vector2(120, 40), FontStyles.Bold);
        you.gameObject.AddComponent<Shadow>().effectColor = Palette.Ink;
        youTag = you.rectTransform;

        HoldButton skip = Round(r, Icon.Skip, "Skip", glass, new Vector2(-130, 170), 160);
        skip.Down = () => PlayerAgent.Local.SkipReplay();
        replayBox.SetActive(false);
    }

    void ShowReplay(PlayerAgent me)
    {
        bool on = Replay.Playing;
        if (replayBox.activeSelf != on)
        {
            replayBox.SetActive(on);
            fadeLevel = 1f; // a short dip to dark hides the cut
            replayBy.text = downByName != null ? downByName + "'s view" : "Your attacker's view";
        }
        if (!on) return;
        if (UnityEngine.InputSystem.Keyboard.current?.spaceKey.wasPressedThisFrame == true) { me.SkipReplay(); return; }
        replayLine.fillAmount = Replay.Progress;
        replayDot.color = Palette.Rust.Alpha(Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f ? 1f : 0.25f);
        BirdLook you = Replay.Victim;
        Vector3 at = Camera.main.WorldToScreenPoint(you.Centre + Vector3.up * 0.75f);
        bool seen = !you.Out && at.z > 0f;
        if (youTag.gameObject.activeSelf != seen) youTag.gameObject.SetActive(seen);
        if (seen) youTag.position = new Vector3(at.x, at.y, 0f);
    }
}
