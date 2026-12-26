using System;
using UnityEngine;

/// <summary>A place on the map where a gun can be picked up.</summary>
[Serializable]
public struct PadSpot
{
    public Weapon weapon;
    public Vector3 position;
}

/// <summary>Shows a gun turning above its stand while it can be taken.</summary>
public class WeaponPad : MonoBehaviour
{
    [Tooltip("In the order Rocket, Sniper.")]
    [SerializeField] GameObject[] guns;
    [SerializeField] Transform turner;

    public bool Up { get; set; }

    float shown;

    public WeaponPad Holding(Weapon w)
    {
        for (int i = 0; i < guns.Length; i++) guns[i].SetActive(i == (int)w - (int)Weapon.Rocket);
        return this;
    }

    void Update()
    {
        shown = Mathf.MoveTowards(shown, Up ? 1f : 0f, Time.deltaTime * 4f);
        if (turner.gameObject.activeSelf != shown > 0f) turner.gameObject.SetActive(shown > 0f);
        turner.localScale = Vector3.one * (1.5f * Mathf.SmoothStep(0f, 1f, shown));
        turner.SetLocalPositionAndRotation(new Vector3(0f, 0.62f + Mathf.Sin(Time.time * 1.8f) * 0.06f, 0f), Quaternion.Euler(-12f, Time.time * 55f, 0f));
    }
}
