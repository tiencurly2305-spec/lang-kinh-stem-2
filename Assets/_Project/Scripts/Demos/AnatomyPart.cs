using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CardboardXR.Demos
{
    public sealed class AnatomyPart : MonoBehaviour, IPointerClickHandler
    {
        public Action Select;
        public void OnPointerClick(PointerEventData eventData) => Select?.Invoke();
    }
}
