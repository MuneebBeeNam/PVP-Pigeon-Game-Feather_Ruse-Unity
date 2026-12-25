using UnityEngine;

/// <summary>Keeps its RectTransform clear of notches and rounded corners.</summary>
[RequireComponent(typeof(RectTransform))]
public class SafeArea : MonoBehaviour
{
    Rect applied;

    void Update() { if (Screen.safeArea != applied) Apply(Screen.safeArea); }

    public void Apply(Rect area)
    {
        applied = area;
        var rt = (RectTransform)transform;
        rt.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
        rt.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
