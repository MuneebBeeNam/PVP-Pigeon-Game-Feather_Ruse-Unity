using System.Collections.Generic;
using UnityEngine;

/// <summary>Draws snowballs and splats on every machine. Hits are decided by the server, never here.</summary>
public class SnowballView : MonoBehaviour
{
    [SerializeField] GameObject snowballPrefab;
    [SerializeField] ParticleSystem splat;

    class Ball { public Transform View; public Vector3 Velocity; public float Age; }

    readonly List<Ball> live = new();
    readonly Stack<Ball> pool = new();
    MatchManager match;

    void OnEnable()
    {
        MatchManager.Ready += Bind;
        if (MatchManager.Instance != null) Bind(MatchManager.Instance);
    }

    void OnDisable() => MatchManager.Ready -= Bind;

    void Bind(MatchManager m)
    {
        match = m;
        m.SnowballFired += OnFired;
        m.SnowballLanded += OnLanded;
    }

    void OnFired(Vector3 from, Vector3 velocity)
    {
        Ball b = pool.Count > 0 ? pool.Pop() : new Ball { View = Instantiate(snowballPrefab, transform).transform };
        b.View.position = from;
        b.View.gameObject.SetActive(true);
        b.Velocity = velocity;
        b.Age = 0f;
        live.Add(b);
        GameAudio.Play(Sfx.Throw, from);
    }

    void OnLanded(Vector3 at)
    {
        int nearest = -1;
        float best = float.MaxValue;
        for (int i = 0; i < live.Count; i++)
        {
            float d = (live[i].View.position - at).sqrMagnitude;
            if (d < best) { best = d; nearest = i; }
        }
        if (nearest >= 0) Retire(nearest);
        splat.transform.position = at;
        splat.Emit(22);
        GameAudio.Play(Sfx.Splat, at);
    }

    void Update()
    {
        if (match == null && live.Count > 0) while (live.Count > 0) Retire(0);
        for (int i = live.Count - 1; i >= 0; i--)
        {
            Ball b = live[i];
            b.Velocity += Vector3.down * (7f * Time.deltaTime);
            b.View.position += b.Velocity * Time.deltaTime;
            b.View.Rotate(420f * Time.deltaTime, 90f * Time.deltaTime, 0f);
            b.Age += Time.deltaTime;
            if (b.Age > 2.6f || b.View.position.y < -0.5f) Retire(i);
        }
    }

    void Retire(int i)
    {
        Ball b = live[i];
        live.RemoveAt(i);
        b.View.gameObject.SetActive(false);
        pool.Push(b);
    }
}
