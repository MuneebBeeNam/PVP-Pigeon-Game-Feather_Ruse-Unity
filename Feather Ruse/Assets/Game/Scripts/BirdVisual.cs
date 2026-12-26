using UnityEngine;

/// <summary>
/// Moves the pigeon's skeleton in code, from nothing but how the bird moves, so it looks the same on every machine.
/// </summary>
public class BirdVisual : MonoBehaviour
{
    [SerializeField] Bird bird;
    [Tooltip("The imported model, facing +Z.")]
    [SerializeField] Transform model;
    [SerializeField] SkinnedMeshRenderer body, wings, harness;
    [Tooltip("In the order of the Weapon list, without None.")]
    [SerializeField] GameObject[] guns;

    /// <summary>A bone that is turned about the model's own axes, whatever way the bone itself points.</summary>
    class Joint
    {
        readonly Transform bone;
        readonly Quaternion rest, frame, back;

        public Joint(Transform model, Transform bone)
        {
            this.bone = bone;
            rest = bone.localRotation;
            frame = Quaternion.Inverse(model.rotation) * bone.parent.rotation;
            back = Quaternion.Inverse(frame);
        }

        public void Turn(float x, float y = 0f, float z = 0f) => bone.localRotation = back * Quaternion.Euler(x, y, z) * frame * rest;
    }

    /// <summary>Set for a bird that isn't in a match, such as the one on the home screen.</summary>
    public BirdLook? Posed { get; set; }
    BirdLook Now => Posed ?? (Replay.Playing ? Replay.Of(bird) : bird.Look);

    Joint trunk, neck, head, tail;
    readonly Joint[] legs = new Joint[2], feet = new Joint[2], wing1 = new Joint[2], wing2 = new Joint[2], wing3 = new Joint[2];
    Transform mount;
    Transform[] muzzles;
    float seed, kick, stride, beat, air, spread, effort, nod = 1f, pitch, roll, turn, lastYaw, glance, armed;
    Vector3 velocity, lastPosition;
    Quaternion upright;
    BirdLook look;
    bool replaying;
    int pecks = -1;

    void Awake()
    {
        Transform Bone(string n)
        {
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
            throw new MissingReferenceException("The pigeon has no bone called " + n);
        }
        trunk = new Joint(model, Bone("Body"));
        neck = new Joint(model, Bone("Neck"));
        head = new Joint(model, Bone("Head"));
        tail = new Joint(model, Bone("Tail"));
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? ".L" : ".R";
            legs[i] = new Joint(model, Bone("Leg" + side));
            feet[i] = new Joint(model, Bone("Foot" + side));
            wing1[i] = new Joint(model, Bone("Wing1" + side));
            wing2[i] = new Joint(model, Bone("Wing2" + side));
            wing3[i] = new Joint(model, Bone("Wing3" + side));
        }
        upright = model.localRotation;
        mount = Bone("Mount");
        muzzles = System.Array.ConvertAll(guns, g => g.transform.Find("Muzzle"));
        seed = Random.value * 100f;
    }

    void OnEnable()
    {
        lastPosition = transform.position;
        lastYaw = transform.eulerAngles.y;
        if (bird != null) bird.Fired += OnFired;
    }

    void OnDisable()
    {
        if (bird != null) bird.Fired -= OnFired;
    }

    void OnFired(Weapon w, Vector3 end)
    {
        if (Replay.Muted) return;
        look = Now;
        kick = 1f;
        armed = 1f; // it may not have finished drawing on this machine
        AimGun((int)w - 1);
        Transform muzzle = muzzles[(int)w - 1];
        // Through your own scope the shot leaves from just under the view.
        Vector3 from = look.Unseen ? look.GunPoint - Vector3.up * 0.12f : muzzle.position;
        GameAudio.Shot(w, from);
        if (!look.Unseen) Effects.Muzzle(from, muzzle.forward, w);
        if (w != Weapon.Rocket) Effects.Tracer(from, end, w);
    }

    /// <summary>Guns ride on the harness but keep pointing where the bird aims, whatever the body does.</summary>
    void AimGun(int gun)
    {
        Quaternion aim = look.Rotation * Quaternion.Euler(-look.Motion.Pitch - kick * 9f, 0f, 0f);
        guns[gun].transform.SetPositionAndRotation(mount.position - aim * Vector3.forward * (kick * 0.09f), aim);
        guns[gun].transform.localScale = Vector3.one * Mathf.SmoothStep(0.3f, 1f, armed);
    }

    void OnPeck()
    {
        nod = 0f;
        GameAudio.Play(Sfx.Peck, look.Position);
    }

    static float Ease(float from, float to, float speed, float dt) => Mathf.Lerp(from, to, 1f - Mathf.Exp(-speed * dt));

    void LateUpdate()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        if (bird == null && Posed == null) return;
        look = Now;
        if (replaying != Replay.Playing) { replaying = Replay.Playing; pecks = -1; }
        Vector3 step = look.Position - lastPosition;
        lastPosition = look.Position;
        if (step.sqrMagnitude < 4f) velocity = Vector3.Lerp(velocity, step / dt, 1f - Mathf.Exp(-12f * dt));
        float yaw = look.Yaw;
        turn = Ease(turn, Mathf.DeltaAngle(lastYaw, yaw) / dt, 8f, dt);
        lastYaw = yaw;

        BirdMotion motion = look.Motion;
        if (pecks >= 0 && motion.Pecks != pecks) OnPeck();
        pecks = motion.Pecks;
        bool flying = motion.Mode == BirdMode.Air;
        air = Mathf.MoveTowards(air, flying ? 1f : 0f, dt / (flying ? 0.12f : 0.18f));
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        // With a gun out it can go sideways or backwards.
        float ahead = Vector3.Dot(velocity, look.Rotation * Vector3.forward), across = Vector3.Dot(velocity, look.Rotation * Vector3.right);
        float gait = (1f - air) * Mathf.Clamp01(speed / BirdFlight.WalkSpeed);
        nod = Mathf.Min(1f, nod + dt / 0.45f);
        float peck = Mathf.Sin(nod * Mathf.PI) * (1f - air), tap = nod < 1f ? Mathf.Sin(nod * Mathf.PI * 4f) * 7f * peck : 0f;

        // Legs: a longer stride when running, so the feet never blur.
        stride += (ahead < -0.3f ? -speed : speed) * dt * 8.5f / (1f + 0.22f * Mathf.Max(0f, speed - BirdFlight.WalkSpeed));
        float swing = Mathf.Sin(stride);
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? swing : -swing, lift = Mathf.Max(0f, Mathf.Cos(stride + (i == 0 ? Mathf.PI : 0f)));
            float leg = -s * 27f * gait + lift * 10f * gait + air * Mathf.Lerp(18f, 66f, spread);
            legs[i].Turn(leg - peck * 22f);
            feet[i].Turn(lift * 30f * gait + s * 10f * gait + air * Mathf.Lerp(-10f, 32f, spread));
        }

        // Body: level in the air, nose up to climb, brake and land; leaning into turns.
        float forward = Mathf.Clamp(ahead / BirdFlight.AirSpeed, -0.5f, 1f);
        float wantPitch = flying ? Mathf.LerpUnclamped(-6f, 27f, forward) - Mathf.Clamp(velocity.y * 2.6f, -14f, 16f) : gait * Mathf.Lerp(0f, 7f, speed / BirdFlight.RunSpeed) + peck * 22f;
        pitch = Ease(pitch, wantPitch, flying ? 7f : 14f, dt);
        roll = Ease(roll, flying ? Mathf.Clamp(-turn * (motion.Aiming ? 0.05f : 0.2f) - (motion.Aiming ? across * 3f : 0f), -42f, 42f) : swing * 2.5f * gait, 7f, dt);
        trunk.Turn(pitch, 0f, roll);
        float breathe = Mathf.Sin(Time.time * 2.2f + seed) * (1f - gait) * (1f - air);
        model.SetPositionAndRotation(look.Position + Vector3.up * (Mathf.Abs(Mathf.Cos(stride)) * 0.018f * gait), look.Rotation * upright);

        // Head: snaps forward and holds while walking, looks about when still, stays level in the air.
        float bob = Mathf.Repeat(stride / Mathf.PI, 1f);
        float thrust = (bob < 0.3f ? Mathf.SmoothStep(-1f, 1f, bob / 0.3f) : Mathf.Lerp(1f, -1f, (bob - 0.3f) / 0.7f)) * gait;
        float around = Mathf.Round(Mathf.PerlinNoise(seed, Time.time * 0.45f) * 5f - 2.5f) * 17f * (1f - gait) * (1f - air) * (1f - peck);
        glance = Ease(glance, around, 16f, dt);
        neck.Turn(thrust * 11f + peck * 58f + tap + breathe * 1.5f + air * 14f, glance * 0.35f, 0f);
        head.Turn(-thrust * 11f - pitch * 0.55f * air + peck * 12f - air * 16f, glance * 0.65f, -roll * 0.6f * air);
        tail.Turn(-peck * 16f + Mathf.Sin(stride * 2f) * 2f * gait + air * (6f - 20f * (1f - spread)) + breathe, 0f, roll * -0.3f);

        // Wings: strong beats to climb, quick braking beats when slow, still while gliding.
        bool working = flying && (motion.Flapping || ahead < 4f || velocity.y > 1.5f);
        effort = Ease(effort, working ? 1f : 0f, working ? 14f : 6f, dt);
        spread = Ease(spread, Mathf.InverseLerp(2f, 6f, ahead), 6f, dt);
        float before = beat;
        beat += dt * Mathf.PI * 2f * Mathf.Lerp(2f, motion.Flapping ? 6.2f : 7.2f, effort);
        bool gone = look.Out || look.Unseen;
        if (effort > 0.5f && !look.Out && Mathf.Floor(beat / (Mathf.PI * 4f)) != Mathf.Floor(before / (Mathf.PI * 4f))) GameAudio.Play(Sfx.Wings, look.Position);
        float glide = 9f + Mathf.Sin(Time.time * 1.7f + seed) * 2.5f, wave = Mathf.Sin(beat), late = Mathf.Sin(beat - 0.75f), later = Mathf.Sin(beat - 1.3f);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f; // the left wing is on -X
            float lean = Mathf.Clamp(turn * 0.05f, -10f, 10f);
            float sweep = side * (Mathf.Lerp(8f, 0f, effort) - (1f - air) * 55f);
            wing1[i].Turn(Mathf.Cos(beat) * 9f * effort, sweep, side * (Mathf.Lerp(glide, 12f + wave * 52f, effort)) - lean);
            wing2[i].Turn(0f, side * Mathf.Lerp(-6f, 8f + late * 8f, effort), side * Mathf.Lerp(-7f, late * 20f - 4f, effort));
            wing3[i].Turn(0f, side * Mathf.Lerp(10f, 6f + later * 8f, effort), side * Mathf.Lerp(-6f, later * 24f - 4f, effort));
        }
        bool open = air > 0.05f;
        if (wings.enabled != open) wings.enabled = open;
        float tucked = Mathf.Round(air * 20f) * 5f;
        if (!Mathf.Approximately(body.GetBlendShapeWeight(0), tucked))
        {
            body.SetBlendShapeWeight(0, tucked);
            harness.SetBlendShapeWeight(0, tucked);
        }

        int gun = (int)look.Gun - 1;
        armed = Mathf.MoveTowards(armed, gun >= 0 ? 1f : 0f, dt * 6f);
        kick = Mathf.MoveTowards(kick, 0f, dt * 6f);
        // The harness goes away with the gun, so a hidden player looks like every other pigeon.
        if (harness.enabled != gun >= 0) harness.enabled = gun >= 0;
        for (int i = 0; i < guns.Length; i++)
        {
            bool show = i == gun && !gone;
            if (guns[i].activeSelf != show) guns[i].SetActive(show);
            if (show) AimGun(i);
        }
        if (body.forceRenderingOff != gone) body.forceRenderingOff = wings.forceRenderingOff = harness.forceRenderingOff = gone;
    }
}
