using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>A HUD button that reacts on touch-down rather than on release, and that the same thumb can drag to aim.</summary>
public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IDragHandler
{
    public Action Down, Up;
    /// <summary>Dragging this button turns the view.</summary>
    public bool Aims;

    int finger = int.MinValue;

    public void OnPointerDown(PointerEventData e)
    {
        if (finger != int.MinValue) return;
        finger = e.pointerId;
        transform.localScale = Vector3.one * 0.92f;
        Down?.Invoke();
    }

    public void OnPointerUp(PointerEventData e) { if (e.pointerId == finger) Release(); }
    public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false; // small corrections count
    public void OnDrag(PointerEventData e) { if (Aims && e.pointerId == finger) PlayerControls.Instance.Look(e.delta); }
    void OnDisable() => Release();

    void Release()
    {
        finger = int.MinValue;
        transform.localScale = Vector3.one;
        Up?.Invoke();
    }
}
