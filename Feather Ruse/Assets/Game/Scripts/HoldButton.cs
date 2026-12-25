using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>A HUD button that reacts on touch-down rather than on release.</summary>
public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public Action Down, Up;

    public void OnPointerDown(PointerEventData e) { transform.localScale = Vector3.one * 0.92f; Down?.Invoke(); }
    public void OnPointerUp(PointerEventData e) => Release();
    void OnDisable() => Release();
    void Release() { transform.localScale = Vector3.one; Up?.Invoke(); }
}
