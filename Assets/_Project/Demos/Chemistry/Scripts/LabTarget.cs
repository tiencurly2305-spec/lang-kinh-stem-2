using System;
using UnityEngine;
using UnityEngine.EventSystems;
namespace CardboardXR.Demos.Chemistry
{
    public sealed class LabTarget : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public Action Click;
        public Transform Marker;
        public void OnPointerClick(PointerEventData e) => Click?.Invoke();
        public void OnPointerEnter(PointerEventData e) { if (Marker) Marker.gameObject.SetActive(true); }
        public void OnPointerExit(PointerEventData e) { if (Marker) Marker.gameObject.SetActive(false); }
        void OnDisable() { if (Marker) Marker.gameObject.SetActive(false); }
    }
}
