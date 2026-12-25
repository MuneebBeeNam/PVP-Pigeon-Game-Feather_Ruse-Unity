using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Turns input into requests for the local agent and steers the camera target. On-screen buttons call the same
/// public methods that the key and gamepad actions do.
/// </summary>
public class PlayerControls : MonoBehaviour
{
    [SerializeField] InputActionAsset actions;
    [SerializeField] Transform cameraTarget;
    [SerializeField] Camera view;

    public static PlayerControls Instance { get; private set; }

    public float LookSensitivity { get; set; } = 1f;
    public bool SprintHeld { get; set; }
    public Vector2 MoveInput { get; set; }

    InputAction move, look, peck, shoot, sprint;
    float yaw, pitch = 14f;
    bool sprintKey;
    Bird following;

    void Awake()
    {
        Instance = this;
        InputActionMap map = actions.FindActionMap("Player", true);
        move = map.FindAction("Move", true);
        look = map.FindAction("Look", true);
        peck = map.FindAction("Interact", true);
        shoot = map.FindAction("Attack", true);
        sprint = map.FindAction("Sprint", true);
    }

    void OnEnable()
    {
        move.performed += OnMove; move.canceled += OnMove;
        peck.performed += OnPeck;
        shoot.performed += OnShoot;
        sprint.performed += OnSprint; sprint.canceled += OnSprint;
        actions.FindActionMap("Player").Enable();
    }

    void OnDisable()
    {
        move.performed -= OnMove; move.canceled -= OnMove;
        peck.performed -= OnPeck;
        shoot.performed -= OnShoot;
        sprint.performed -= OnSprint; sprint.canceled -= OnSprint;
    }

    void OnMove(InputAction.CallbackContext c) => MoveInput = c.ReadValue<Vector2>();
    void OnSprint(InputAction.CallbackContext c) => sprintKey = c.ReadValueAsButton();
    void OnPeck(InputAction.CallbackContext _) => Peck();
    void OnShoot(InputAction.CallbackContext _) => Shoot();

    static bool Playable => PlayerAgent.Local != null && !GameUI.MenuOpen;

    public void Peck()
    {
        if (Playable) PlayerAgent.Local.Peck();
    }

    public void Shoot()
    {
        if (!Playable) return;
        Bird mine = PlayerAgent.Local.Bird;
        if (mine == null) return;
        Vector3 from = mine.transform.position + Vector3.up * 0.75f;
        PlayerAgent.Local.Shoot(AimPoint(mine) - from + Vector3.up * Drop(AimPoint(mine), from));
    }

    /// <summary>Drag in screen pixels, from the look pad.</summary>
    public void Look(Vector2 pixels)
    {
        float scale = 1080f / Mathf.Max(1, Screen.height) * 0.16f * LookSensitivity;
        yaw += pixels.x * scale;
        pitch = Mathf.Clamp(pitch - pixels.y * scale, -12f, 48f);
    }

    /// <summary>What the reticle is over, ignoring the player's own bird.</summary>
    Vector3 AimPoint(Bird mine)
    {
        Ray ray = view.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        float nearest = 32f;
        foreach (RaycastHit h in Physics.SphereCastAll(ray, 0.12f, 32f, ~0, QueryTriggerInteraction.Collide))
        {
            // Skip anything between the camera and the player's own bird.
            if (h.distance < nearest && h.collider.GetComponentInParent<Bird>() != mine
                && Vector3.Dot(h.point - mine.transform.position, ray.direction) > 0.4f) nearest = h.distance;
        }
        return ray.GetPoint(nearest);
    }

    /// <summary>Aim a little high so the snowball falls onto the reticle.</summary>
    static float Drop(Vector3 to, Vector3 from)
    {
        float time = Vector3.Distance(to, from) / 17f;
        return 0.5f * 7f * time * time;
    }

    void LateUpdate()
    {
        Bird mine = PlayerAgent.Local != null ? PlayerAgent.Local.Bird : null;
        if (mine == null) { following = null; return; }
        Look(look.ReadValue<Vector2>() * (900f * Time.unscaledDeltaTime));

        Vector3 at = mine.transform.position + Vector3.up * 0.95f;
        if (mine != following)
        {
            following = mine;
            yaw = mine.transform.eulerAngles.y;
            cameraTarget.position = at;
        }
        cameraTarget.SetPositionAndRotation(
            Vector3.Lerp(cameraTarget.position, at, 1f - Mathf.Exp(-14f * Time.deltaTime)),
            Quaternion.Euler(pitch, yaw, 0f));

        Vector2 input = GameUI.MenuOpen ? Vector2.zero : Vector2.ClampMagnitude(MoveInput, 1f);
        PlayerAgent.Local.Steer(Quaternion.Euler(0f, yaw, 0f) * new Vector3(input.x, 0f, input.y), SprintHeld || sprintKey);
    }
}
