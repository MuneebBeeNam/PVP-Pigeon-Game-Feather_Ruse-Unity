using Unity.Netcode;
using UnityEngine;

/// <summary>A present lying in the market. The server despawns it when an agent steals it.</summary>
public class Present : NetworkBehaviour
{
    public readonly NetworkVariable<byte> Kind = new();
    [SerializeField] GameObject[] looks;

    public Transform Spot { get; set; } // server only

    public override void OnNetworkSpawn()
    {
        for (int i = 0; i < looks.Length; i++) looks[i].SetActive(i == Kind.Value % looks.Length);
    }

    void Update()
    {
        // A small hop every couple of seconds draws the eye without glowing.
        float t = Mathf.Repeat(Time.time + transform.position.x, 2.4f);
        float hop = t < 0.35f ? Mathf.Sin(t / 0.35f * Mathf.PI) * 0.12f : 0f;
        foreach (GameObject look in looks) look.transform.localPosition = new Vector3(0f, hop, 0f);
    }
}
