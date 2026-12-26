using UnityEngine;

/// <summary>The pigeon on the home screen. It looks innocent for a while, then shows what it is carrying.</summary>
public class TitleBird : MonoBehaviour
{
    [SerializeField] BirdVisual visual;

    static readonly (Weapon gun, float seconds)[] acts =
    {
        (Weapon.None, 3.5f), (Weapon.Rocket, 6f), (Weapon.None, 2.5f), (Weapon.Pistol, 5f), (Weapon.None, 2.5f), (Weapon.Sniper, 6f),
    };

    int act, pecks;
    float next;

    void Update()
    {
        if (Time.time >= next)
        {
            next = Time.time + acts[act].seconds;
            visual.Posed = new BirdLook
            {
                Position = transform.position, Yaw = transform.eulerAngles.y, Gun = acts[act].gun,
                Motion = new BirdMotion { Mode = BirdMode.Ground, Aiming = acts[act].gun != Weapon.None, Pecks = pecks },
            };
            act = (act + 1) % acts.Length;
        }
    }
}
