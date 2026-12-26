using UnityEngine;

/// <summary>
/// Keeps phones at a steady 60: starts a little under full resolution and lowers it a step whenever the graphics chip
/// can't keep up. The choice is remembered, so the next match starts smooth.
/// </summary>
public class Sharpness : MonoBehaviour
{
    // Picture height in lines. Text and buttons are drawn at the same size.
    static readonly int[] steps = { 1080, 900, 810, 720, 648 };
    const float Watch = 2.5f, Slowest = 56f;

    int width, height, step, slow;
    float since;
    int frames;

    void Start()
    {
        enabled = Application.isMobilePlatform && !Application.isEditor;
        if (!enabled) return;
        width = Mathf.Max(Screen.width, Screen.height);
        height = Mathf.Min(Screen.width, Screen.height);
        Use(PlayerPrefs.GetInt("sharpness", 1));
    }

    void Use(int wanted)
    {
        step = Mathf.Clamp(wanted, 0, steps.Length - 1);
        PlayerPrefs.SetInt("sharpness", step);
        int lines = Mathf.Min(height, steps[step]);
        Screen.SetResolution(Mathf.RoundToInt((float)width * lines / height), lines, true);
        Restart(-1.5f); // changing the size stutters for a moment
        slow = 0;
    }

    void Restart(float at) { since = at; frames = 0; }

    void Update()
    {
        bool playing = PlayerAgent.Local != null && PlayerAgent.Local.Joined && Application.isFocused && Time.timeScale > 0f;
        if (!playing) { Restart(-1.5f); return; }
        since += Time.unscaledDeltaTime;
        if (since < 0f) return;
        frames++;
        if (since < Watch) return;
        // Two slow stretches in a row, so one hiccup costs nothing.
        slow = frames / since < Slowest ? slow + 1 : 0;
        Restart(0f);
        if (slow >= 2 && step < steps.Length - 1) Use(step + 1);
    }
}
