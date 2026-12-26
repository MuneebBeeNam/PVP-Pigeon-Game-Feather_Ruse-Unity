using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>A HUD button that reacts on touch-down rather than on release, and that the same thumb can drag to aim.</summary>
public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IDragHandler
{
    public Action Down, Up;
    /// <summary>Dragging this button turns the view.</summary>
    public bool Aims;
    public Image Look;
    /// <summary>Shown while held or switched on. Without one the button just brightens.</summary>
    public Sprite Lit;
    /// <summary>Stays lit, for buttons that switch something on.</summary>
    public bool On { get; set; }

    static readonly Color resting = new(0.86f, 0.86f, 0.86f, 0.92f);
    Sprite plain;
    int finger = int.MinValue;
    float press;

    void Update()
    {
        bool held = finger != int.MinValue;
        press = Mathf.MoveTowards(press, held ? 1f : 0f, Time.unscaledDeltaTime / (held ? 0.05f : 0.16f));
        transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.9f, press);
        if (Look == null) return;
        if (plain == null) plain = Look.sprite;
        Look.color = Color.Lerp(resting, Color.white, press);
        Sprite want = Lit != null && (held || On) ? Lit : plain;
        if (Look.sprite != want) Look.sprite = want;
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (finger != int.MinValue) return;
        finger = e.pointerId;
        Down?.Invoke();
    }

    public void OnPointerUp(PointerEventData e) { if (e.pointerId == finger) Release(); }
    public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false; // small corrections count
    public void OnDrag(PointerEventData e) { if (Aims && e.pointerId == finger) PlayerControls.Instance.Look(e.delta); }
    void OnDisable() => Release();

    void Release()
    {
        finger = int.MinValue;
        Up?.Invoke();
    }
}
