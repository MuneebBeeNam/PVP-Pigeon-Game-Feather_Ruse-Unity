using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Turns input into flying for the player's own bird and steers the camera target. On-screen buttons call the same
/// public methods that the key and gamepad actions do.
/// </summary>
[DefaultExecutionOrder(-10)]
public class PlayerControls : MonoBehaviour
{
    [SerializeField] InputActionAsset actions;
    [SerializeField] Transform cameraTarget;

    public static PlayerControls Instance { get; private set; }

    public float LookSensitivity { get; set; } = 1f;
    /// <summary>Held by the on-screen flap button.</summary>
    public bool FlapHeld { get; set; }

    InputAction move, look, peck, flap, slow;
    float yaw, pitch = 10f;
    Bird following;

    void Awake()
    {
        Instance = this;
        InputActionMap map = actions.FindActionMap("Player", true);
        move = map.FindAction("Move", true);
        look = map.FindAction("Look", true);
        peck = map.FindAction("Interact", true);
        flap = map.FindAction("Jump", true);
        slow = map.FindAction("Sprint", true);
    }

    void OnEnable()
    {
        peck.performed += OnPeck;
        actions.FindActionMap("Player").Enable();
    }

    void OnDisable() => peck.performed -= OnPeck;

    void OnPeck(InputAction.CallbackContext _) => Peck();

    static Bird Mine => PlayerAgent.Local != null ? PlayerAgent.Local.Bird : null;

    public void Peck()
    {
        Bird mine = Mine;
        if (mine != null && !GameUI.MenuOpen) mine.Peck();
    }

    /// <summary>Drag in screen pixels, from the look pad.</summary>
    public void Look(Vector2 pixels)
    {
        float scale = 1080f / Mathf.Max(1, Screen.height) * 0.16f * LookSensitivity;
        yaw += pixels.x * scale;
        pitch = Mathf.Clamp(pitch - pixels.y * scale, -55f, 65f);
    }

    /// <summary>Runs before the birds move, so steering is never a frame late.</summary>
    void Update()
    {
        Bird mine = Mine;
        if (mine == null) return;
        if (mine != following)
        {
            following = mine;
            yaw = mine.transform.eulerAngles.y;
            cameraTarget.position = Focus(mine);
        }
        Look(look.ReadValue<Vector2>() * (900f * Time.unscaledDeltaTime));
        Vector2 stick = GameUI.MenuOpen ? Vector2.zero : Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f);
        if (slow.IsPressed()) stick *= BirdFlight.WalkPush;
        mine.Input = new BirdInput
        {
            Move = Quaternion.Euler(0f, yaw, 0f) * new Vector3(stick.x, 0f, stick.y),
            Flap = !GameUI.MenuOpen && (FlapHeld || flap.IsPressed()),
        };
    }

    static Vector3 Focus(Bird bird) => bird.transform.position + Vector3.up * 0.95f;

    void LateUpdate()
    {
        if (following == null) return;
        // Quick sideways so aiming stays true, softer up and down so landings don't jolt.
        Vector3 at = Focus(following), now = cameraTarget.position;
        Vector3 next = Vector3.Lerp(now, at, 1f - Mathf.Exp(-22f * Time.deltaTime));
        next.y = Mathf.Lerp(now.y, at.y, 1f - Mathf.Exp(-13f * Time.deltaTime));
        cameraTarget.SetPositionAndRotation(next, Quaternion.Euler(pitch, yaw, 0f));
    }
}
