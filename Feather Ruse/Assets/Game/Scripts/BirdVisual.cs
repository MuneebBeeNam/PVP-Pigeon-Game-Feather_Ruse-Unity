using UnityEngine;

/// <summary>Animates the Blender bird parts in code from how the bird moves. Runs the same for every bird.</summary>
public class BirdVisual : MonoBehaviour
{
    [SerializeField] Bird bird;
    [SerializeField] Transform root, body, head, tail, wingL, wingR, legL, legR;
    [SerializeField] Renderer scarf;
    [SerializeField] GameObject launcher, exposedMark, snowPile;
    [SerializeField] Material[] scarfMaterials;

    Vector3 lastPosition, headHome, bodyHome;
    float speed, stride, peck = 1f, seed, launcherScale;

    void Awake()
    {
        headHome = head.localPosition;
        bodyHome = body.localPosition;
        seed = Random.value * 10f;
    }

    void OnEnable()
    {
        lastPosition = transform.position;
        bird.Pecked += OnPeck;
        bird.Scarf.OnValueChanged += OnScarf;
    }

    void OnDisable()
    {
        bird.Pecked -= OnPeck;
        bird.Scarf.OnValueChanged -= OnScarf;
    }

    void Start() => OnScarf(0, bird.Scarf.Value);

    void OnScarf(byte _, byte now) => scarf.sharedMaterial = scarfMaterials[now % scarfMaterials.Length];

    void OnPeck()
    {
        peck = 0f;
        GameAudio.Play(Sfx.Peck, transform.position);
    }

    void Update()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 delta = transform.position - lastPosition;
        lastPosition = transform.position;
        delta.y = 0f;
        float raw = delta.magnitude > 2f ? 0f : delta.magnitude / dt;
        speed = Mathf.Lerp(speed, raw, 1f - Mathf.Exp(-10f * dt));
        float gait = Mathf.Clamp01(speed / Bird.WalkSpeed);
        stride += speed * dt * 5.2f;
        peck = Mathf.Min(1f, peck + dt / 0.42f);

        float step = Mathf.Sin(stride);
        float breathe = Mathf.Sin(Time.time * 2.4f + seed) * 0.008f * (1f - gait);
        float dip = Mathf.Sin(peck * Mathf.PI);
        float tap = peck < 1f ? Mathf.Abs(Mathf.Sin(peck * Mathf.PI * 2f)) * 0.3f : 0f;

        legL.localRotation = Quaternion.Euler(step * 38f * gait, 0f, 0f);
        legR.localRotation = Quaternion.Euler(-step * 38f * gait, 0f, 0f);
        root.localPosition = new Vector3(0f, Mathf.Abs(step) * 0.035f * gait, 0f);
        root.localRotation = Quaternion.Euler(dip * 34f + gait * 4f, 0f, step * 3f * gait);
        body.localPosition = bodyHome + Vector3.up * breathe;

        // The pigeon head-bob: snaps forward, then holds still while the body catches up.
        float bob = Mathf.Repeat(stride / Mathf.PI, 1f);
        float thrust = (bob < 0.3f ? Mathf.SmoothStep(-1f, 1f, bob / 0.3f) : Mathf.Lerp(1f, -1f, (bob - 0.3f) / 0.7f)) * 0.05f * gait;
        float glance = Mathf.Round(Mathf.PerlinNoise(seed, Time.time * 0.5f) * 4f - 2f) * 16f * (1f - gait) * (1f - dip);
        head.localPosition = headHome + new Vector3(0f, breathe - tap * 0.12f, thrust);
        head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(dip * 38f, glance, 0f), 1f - Mathf.Exp(-16f * dt));

        float flap = speed > Bird.WalkSpeed * 1.3f ? Mathf.Abs(Mathf.Sin(Time.time * 26f)) * 34f : 0f;
        wingL.localRotation = Quaternion.Euler(0f, 0f, flap);
        wingR.localRotation = Quaternion.Euler(0f, 0f, -flap);
        tail.localRotation = Quaternion.Euler(Mathf.Sin(stride * 2f) * 5f * gait - dip * 14f, 0f, 0f);

        launcherScale = Mathf.MoveTowards(launcherScale, bird.LauncherOut.Value ? 1f : 0f, dt * 7f);
        launcher.SetActive(launcherScale > 0f);
        launcher.transform.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, launcherScale);
        exposedMark.SetActive(bird.Exposed.Value);
        if (bird.Exposed.Value) exposedMark.transform.localRotation = Quaternion.Euler(0f, Time.time * 180f, 0f);
        snowPile.SetActive(bird.Snowed.Value);
    }
}
