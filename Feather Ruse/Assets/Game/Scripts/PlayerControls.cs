using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Turns input into flying, aiming and shooting for the player's own bird, and steers the camera. On-screen buttons
/// call the same public methods that the key and gamepad actions do.
/// </summary>
[DefaultExecutionOrder(-10)]
public class PlayerControls : MonoBehaviour
{
    const float View = 60f;

    [SerializeField] InputActionAsset actions;
    [SerializeField] Transform cameraTarget;
    [SerializeField] CinemachineCamera playCamera;

    public static PlayerControls Instance { get; private set; }

    public float LookSensitivity { get; set; } = 1f;
    /// <summary>Held by the on-screen buttons.</summary>
    public bool FlapHeld { get; set; }
    public bool FireHeld { get; set; }
    public bool Zoomed { get; private set; }
    /// <summary>Looking through the sniper's scope.</summary>
    public bool Scoped { get; private set; }
    public float Yaw => yaw;
    /// <summary>How far the last shots have thrown the gun up, in degrees.</summary>
    public float Kick => kick;

    InputAction move, look, peck, flap, slow, attack, zoom, reload, hide, pistol, rocket, sniper;
    CinemachineThirdPersonFollow follow;
    Vector3 shoulder, damping;
    float distance, arm;
    float yaw, pitch = 10f, kick, shake, friction = 1f, assistCheck;
    bool triggerWas, zoomKeyWas;
    Bird following;
    Weapon heldWas;
    bool wasReplay;
    float eyeYaw, eyePitch;

    void Awake()
    {
        Instance = this;
        InputActionMap map = actions.FindActionMap("Player", true);
        move = map.FindAction("Move", true);
        look = map.FindAction("Look", true);
        peck = map.FindAction("Interact", true);
        flap = map.FindAction("Jump", true);
        slow = map.FindAction("Sprint", true);
        attack = map.FindAction("Attack", true);
        zoom = map.FindAction("Zoom", true);
        reload = map.FindAction("Reload", true);
        hide = map.FindAction("Hide", true);
        pistol = map.FindAction("Pistol", true);
        rocket = map.FindAction("Rocket", true);
        sniper = map.FindAction("Sniper", true);
        follow = playCamera.GetComponent<CinemachineThirdPersonFollow>();
        shoulder = follow.ShoulderOffset;
        damping = follow.Damping;
        distance = follow.CameraDistance;
        arm = follow.VerticalArmLength;
    }

    void OnEnable() => actions.FindActionMap("Player").Enable();

    void OnDisable() => Cursor.lockState = CursorLockMode.None;

    static Bird Mine => PlayerAgent.Local != null ? PlayerAgent.Local.Bird : null;
    static Arsenal Gear => PlayerAgent.Local.Gear;

    // ------------------------------------------------------------ what the buttons do

    public void Peck()
    {
        Bird mine = Mine;
        if (mine != null && !GameUI.MenuOpen && Gear.Held == Weapon.None) mine.Peck();
    }

    public void Choose(Weapon w)
    {
        if (Mine != null && !GameUI.MenuOpen && Gear.Select(w)) GameAudio.Play(Sfx.Draw);
    }

    public void Reload()
    {
        if (Mine != null && !GameUI.MenuOpen && Gear.Reload()) GameAudio.Reload(Gear.Held);
    }

    public void ToggleZoom()
    {
        if (Mine != null && Gear.Held != Weapon.None) Zoomed = !Zoomed;
    }

    /// <summary>Drag in screen pixels, from the look pad or a button being dragged.</summary>
    public void Look(Vector2 pixels)
    {
        float scale = 1080f / Mathf.Max(1, Screen.height) * 0.16f * LookSensitivity * friction * playCamera.Lens.FieldOfView / View;
        yaw += pixels.x * scale;
        pitch = Mathf.Clamp(pitch - pixels.y * scale, -60f, 65f);
    }

    /// <summary>A blast or a recoil rattles the view, less the farther away it is.</summary>
    public void Shake(Vector3 at, float power, float reach)
    {
        float near = 1f - Vector3.Distance(at, cameraTarget.position) / reach;
        if (near > 0f) shake = Mathf.Max(shake, power * near);
    }

    // ------------------------------------------------------------ every frame

    /// <summary>Runs before the birds move, so steering is never a frame late.</summary>
    void Update()
    {
        bool playing = MatchManager.Instance != null && MatchManager.Instance.State.Value != MatchState.Ended;
        bool mouse = LockMouse(playing);
        Look(look.ReadValue<Vector2>() * (900f * Time.unscaledDeltaTime));
        if (mouse) Look(Mouse.current.delta.ReadValue() * 0.6f);

        kick = Mathf.Lerp(kick, 0f, 1f - Mathf.Exp(-9f * Time.deltaTime));
        shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 1.6f);

        Bird mine = Mine;
        if (mine != following && following != null) following.Unseen = false;
        if (mine == null) { Zoomed = Scoped = triggerWas = false; following = null; return; }
        if (mine != following)
        {
            following = mine;
            heldWas = Weapon.None;
            yaw = mine.transform.eulerAngles.y;
            cameraTarget.position = Focus(mine.transform.position);
            playCamera.PreviousStateIsValid = false; // cut, don't glide
        }
        bool free = !GameUI.MenuOpen;
        if (free) Hands(mine, playing, mouse);

        Vector2 stick = free ? Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f) : Vector2.zero;
        if (slow.IsPressed()) stick *= BirdFlight.WalkPush;
        mine.Input = new BirdInput
        {
            Move = Quaternion.Euler(0f, yaw, 0f) * new Vector3(stick.x, 0f, stick.y),
            Flap = free && (FlapHeld || flap.IsPressed()),
            Aiming = Gear.Held != Weapon.None,
            Yaw = yaw,
            Pitch = -pitch,
        };
    }

    /// <summary>On a computer the mouse aims once the match is on. Escape opens the menu and lets go of it.</summary>
    static bool LockMouse(bool playing)
    {
        bool want = playing && !GameUI.TouchControls && !GameUI.MenuOpen && PlayerAgent.Local != null && PlayerAgent.Local.Joined
            && MatchManager.Instance.State.Value == MatchState.Playing && Application.isFocused;
        if (Cursor.lockState == CursorLockMode.Locked != want) Cursor.lockState = want ? CursorLockMode.Locked : CursorLockMode.None;
        return want && Mouse.current != null;
    }

    void Hands(Bird mine, bool playing, bool mouse)
    {
        if (peck.WasPressedThisFrame()) Peck();
        if (hide.WasPressedThisFrame()) Choose(Weapon.None);
        if (pistol.WasPressedThisFrame()) Choose(Weapon.Pistol);
        if (rocket.WasPressedThisFrame()) Choose(Weapon.Rocket);
        if (sniper.WasPressedThisFrame()) Choose(Weapon.Sniper);
        if (reload.WasPressedThisFrame()) Reload();

        if (Gear.Held != heldWas) { heldWas = Gear.Held; Zoomed = false; }
        bool zoomKey = zoom.IsPressed();
        if (zoomKey != zoomKeyWas) { zoomKeyWas = zoomKey; Zoomed = zoomKey && Gear.Held != Weapon.None; }
        Scoped = Zoomed && Weapons.Of(Gear.Held).Scope;
        Assist(mine);

        bool trigger = playing && (FireHeld || attack.IsPressed() || mouse && Mouse.current.leftButton.isPressed);
        bool pressed = trigger && !triggerWas;
        triggerWas = trigger;
        if (!trigger) return;
        if (Gear.Held == Weapon.None)
        {
            if (pressed) Choose(Gear.Last); // the first press only draws, so nobody fires by accident
            return;
        }
        // Holding keeps the pistol firing. The big guns want a press for every shot.
        if (pressed && !Gear.CanFire && !Gear.Reloading && Gear.Loaded(Gear.Held) == 0) GameAudio.Play(Sfx.DryFire);
        if ((pressed || Gear.Held == Weapon.Pistol) && Gear.TryFire()) Shoot(mine, Gear.Held);
    }

    void Shoot(Bird mine, Weapon w)
    {
        WeaponSpec spec = Weapons.Of(w);
        Transform eye = Camera.main.transform;
        Vector3 ahead = Combat.Scatter(eye.forward, Zoomed ? spec.ZoomSpread : spec.Spread);
        // Find what is under the crosshair, starting level with the bird, then shoot at that from the gun.
        float slack = GameUI.TouchControls ? 0.2f : 0.08f;
        Vector3 from = eye.position + ahead * Mathf.Max(0f, Vector3.Dot(mine.GunPoint - eye.position, ahead));
        Vector3 way = Combat.Trace(from, ahead, spec.Range, mine, slack).End - mine.GunPoint;
        Combat.Instance.Fire(mine, null, w, way.sqrMagnitude > 1f ? way.normalized : ahead, slack);
        kick += spec.Kick * (Zoomed ? 0.7f : 1f);
        pitch = Mathf.Max(-60f, pitch - spec.Kick * 0.22f);
        shake = Mathf.Max(shake, spec.Kick * 0.05f);
    }

    /// <summary>On a phone, turning slows a little while the crosshair is on somebody holding a gun. Hidden players are not given away.</summary>
    void Assist(Bird mine)
    {
        assistCheck -= Time.deltaTime;
        if (assistCheck > 0f) return;
        assistCheck = 0.06f;
        friction = 1f;
        if (!GameUI.TouchControls || Gear.Held == Weapon.None) return;
        Transform eye = Camera.main.transform;
        float cone = Mathf.Max(1.2f, 4.5f * playCamera.Lens.FieldOfView / View);
        foreach (Bird b in Bird.All)
        {
            if (b == mine || b.Out.Value || b.Gun == Weapon.None) continue;
            Vector3 way = b.Centre - eye.position;
            if (way.sqrMagnitude > 60f * 60f || Vector3.Angle(way, eye.forward) > cone || Physics.Linecast(eye.position, b.Centre, Layers.Solid)) continue;
            friction = 0.5f;
            return;
        }
    }

    static Vector3 Focus(Vector3 bird) => bird + Vector3.up * 0.95f;

    /// <summary>The view of whoever knocked the player out. Returns true while looking through their scope.</summary>
    bool WatchReplay(float dt)
    {
        BirdLook eye = Replay.Killer;
        bool aims = eye.Motion.Aiming, cut = !wasReplay;
        float ease = cut ? 1f : 1f - Mathf.Exp(-(aims ? 20f : 5f) * dt);
        eyeYaw = Mathf.LerpAngle(eyeYaw, eye.Yaw, ease);
        eyePitch = Mathf.Lerp(eyePitch, aims ? -eye.Motion.Pitch : 10f, ease);
        cameraTarget.position = cut || Replay.Scoped ? Focus(eye.Position) : Vector3.Lerp(cameraTarget.position, Focus(eye.Position), 1f - Mathf.Exp(-16f * dt));
        if (cut) playCamera.PreviousStateIsValid = false;
        return Replay.Scoped;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        bool scoped = Scoped && following != null, replay = Replay.Playing;
        if (replay) scoped = WatchReplay(dt);
        else if (following != null)
        {
            following.Unseen = scoped;
            // Quick sideways so aiming stays true, softer up and down so landings don't jolt.
            Vector3 at = Focus(following.transform.position), now = cameraTarget.position;
            Vector3 next = Vector3.Lerp(now, at, 1f - Mathf.Exp(-22f * dt));
            next.y = Mathf.Lerp(now.y, at.y, 1f - Mathf.Exp(-13f * dt));
            cameraTarget.position = scoped ? at : next;
        }
        float sway = scoped && !replay && following.Motion.Mode == BirdMode.Air ? 0.45f : scoped ? 0.12f : 0f;
        float t = Time.time;
        Vector2 wobble = new Vector2(Mathf.PerlinNoise(t * 24f, 3f) - 0.5f, Mathf.PerlinNoise(7f, t * 24f) - 0.5f) * (shake * 7f)
            + new Vector2(Mathf.Sin(t * 1.1f), Mathf.Sin(t * 1.7f + 1f)) * sway;
        cameraTarget.rotation = replay ? Quaternion.Euler(eyePitch + wobble.y, eyeYaw + wobble.x, 0f) : Quaternion.Euler(pitch - kick + wobble.y, yaw + wobble.x, 0f);
        wasReplay = replay;

        follow.CameraDistance = scoped ? 0f : Mathf.Lerp(follow.CameraDistance, Zoomed ? distance * 0.62f : distance, 1f - Mathf.Exp(-14f * dt));
        follow.ShoulderOffset = scoped ? Vector3.zero : shoulder;
        follow.VerticalArmLength = scoped ? 0f : arm;
        follow.Damping = scoped ? Vector3.zero : damping;
        float view = replay ? scoped ? Weapons.Of(Weapon.Sniper).ZoomView : View : Zoomed && following != null ? Weapons.Of(Gear.Held).ZoomView : View;
        playCamera.Lens.FieldOfView = Mathf.Lerp(playCamera.Lens.FieldOfView, view, 1f - Mathf.Exp((scoped ? -30f : -14f) * dt));
    }
}
