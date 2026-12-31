using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CardboardXR.Demos
{
    public sealed class AnatomyPart : MonoBehaviour, IPointerClickHandler
    {
        internal string Label;
        public Action Select;
        public void OnPointerClick(PointerEventData eventData) => Select?.Invoke();
    }
}
