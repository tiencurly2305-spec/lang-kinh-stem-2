using System;
using UnityEngine;

namespace CardboardXR.Interaction
{
    public sealed class ScreenHoldTarget : MonoBehaviour
    {
        public Action BeginHold { get; set; }
    }
}
