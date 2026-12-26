using System;
using UnityEngine;

/// <summary>A line birds can sit on: a wire, a railing or the arm of a pole.</summary>
[Serializable]
public class Perch
{
    public Vector3[] points;

    [NonSerialized] float[] at; // distance along the line at each point
    [NonSerialized] Bounds bounds;

    public float Length { get { Prepare(); return at[^1]; } }

    void Prepare()
    {
        if (at != null && at.Length == points.Length) return;
        at = new float[points.Length];
        bounds = new Bounds(points[0], Vector3.zero);
        for (int i = 1; i < points.Length; i++)
        {
            at[i] = at[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            bounds.Encapsulate(points[i]);
        }
    }

    public bool Near(Vector3 p, float reach)
    {
        Prepare();
        return bounds.SqrDistance(p) < reach * reach;
    }

    /// <summary>How far along the line its closest point is, judged from above.</summary>
    public float Closest(Vector3 p)
    {
        Prepare();
        float best = float.MaxValue, along = 0f;
        for (int i = 1; i < points.Length; i++)
        {
            Vector2 a = new(points[i - 1].x, points[i - 1].z), ab = new Vector2(points[i].x, points[i].z) - a;
            float t = Mathf.Clamp01(Vector2.Dot(new Vector2(p.x, p.z) - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            float d = (a + ab * t - new Vector2(p.x, p.z)).sqrMagnitude;
            if (d < best) { best = d; along = Mathf.Lerp(at[i - 1], at[i], t); }
        }
        return along;
    }

    public Vector3 At(float along)
    {
        int i = Segment(along);
        return Vector3.Lerp(points[i - 1], points[i], Mathf.InverseLerp(at[i - 1], at[i], along));
    }

    public Vector3 Direction(float along)
    {
        int i = Segment(along);
        return (points[i] - points[i - 1]).normalized;
    }

    int Segment(float along)
    {
        Prepare();
        int i = 1;
        while (i < points.Length - 1 && at[i] < along) i++;
        return i;
    }
}

/// <summary>What the game needs to know about a map. Exactly one per map scene.</summary>
public class MapRoot : MonoBehaviour
{
    public static MapRoot Current { get; private set; }

    [Tooltip("Birds are eased back into this box. It must fit inside the range that Motion can pack.")]
    public Bounds air = new(new Vector3(8f, 7f, -15f), new Vector3(80f, 40f, 70f));
    [Tooltip("Below this height warm air between the buildings lifts birds back up, so nobody gets stuck in the street.")]
    public float updraft = -12f;
    [Tooltip("Clear places to stand, found by the project builder.")]
    public Vector3[] spots;
    public Perch[] perches;
    [Tooltip("Where rocket launchers and snipers can be picked up. At most eight.")]
    public PadSpot[] pads = Array.Empty<PadSpot>();
    [Tooltip("What the title screen camera circles around.")]
    public Transform titleFocus;

    void OnEnable() => Current = this;
    void OnDisable() { if (Current == this) Current = null; }

    public Vector3 RandomSpot() => spots[UnityEngine.Random.Range(0, spots.Length)];

    /// <summary>The perch under or beside a bird, or null.</summary>
    public Perch FindPerch(Vector3 feet, float reach, float below, float above, out float along)
    {
        Perch best = null;
        float bestDistance = reach;
        along = 0f;
        foreach (Perch p in perches)
        {
            if (!p.Near(feet, reach + below)) continue;
            float a = p.Closest(feet);
            Vector3 off = p.At(a) - feet;
            if (off.y > above || off.y < -below) continue;
            off.y = 0f;
            if (off.magnitude >= bestDistance) continue;
            bestDistance = off.magnitude;
            along = a;
            best = p;
        }
        return best;
    }
}
