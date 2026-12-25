using UnityEngine;

/// <summary>What the match rules need to know about a map. Exactly one per map scene.</summary>
public class MapRoot : MonoBehaviour
{
    public static MapRoot Current { get; private set; }

    [Tooltip("Birds stay inside this circle around the map root.")]
    public float playRadius = 23f;
    [Tooltip("Where stolen presents are banked.")]
    public Transform[] sleds;
    [Tooltip("Where presents can appear.")]
    public Transform[] presentSpots;
    [Tooltip("What the title screen camera circles around.")]
    public Transform titleFocus;

    void OnEnable() => Current = this;
    void OnDisable() { if (Current == this) Current = null; }

    /// <summary>A clear point on the ground that a bird can stand on.</summary>
    public Vector3 RandomPoint()
    {
        for (int i = 0; i < 24; i++)
        {
            Vector2 c = UnityEngine.Random.insideUnitCircle * (playRadius - 1f);
            Vector3 p = transform.position + new Vector3(c.x, 0f, c.y);
            if (!Physics.CheckSphere(p + Vector3.up * 0.7f, 0.45f, ~0, QueryTriggerInteraction.Ignore)) return p;
        }
        return transform.position + Vector3.back * (playRadius * 0.5f);
    }

    public Transform NearestSled(Vector3 from)
    {
        Transform best = null;
        float bestSqr = float.MaxValue;
        foreach (Transform s in sleds)
        {
            float d = (s.position - from).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; best = s; }
        }
        return best;
    }
}
