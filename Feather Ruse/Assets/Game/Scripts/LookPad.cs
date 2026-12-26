using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>Invisible drag area behind the HUD buttons. Follows one finger, so the stick finger never turns the camera.</summary>
public class LookPad : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    int finger = int.MinValue;

    public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;
    public void OnBeginDrag(PointerEventData e) { if (finger == int.MinValue) finger = e.pointerId; }
    public void OnDrag(PointerEventData e) { if (e.pointerId == finger) PlayerControls.Instance.Look(e.delta); }
    public void OnEndDrag(PointerEventData e) { if (e.pointerId == finger) finger = int.MinValue; }
    void OnDisable() => finger = int.MinValue;
}
