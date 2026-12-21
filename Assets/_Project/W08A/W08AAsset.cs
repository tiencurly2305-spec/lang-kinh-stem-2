using System;
using UnityEngine;
using UnityEngine.EventSystems;
using CardboardXR.Interaction;

namespace CardboardXR.W08A
{
    // This component is the asset's interface to the W08 selection and gesture adapters.
    [RequireComponent(typeof(ScreenHoldTarget))]
    public sealed class W08AAsset : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] string assetKey;
        [SerializeField] string[] partKeys;
        Vector3 initialPosition, initialScale;
        Quaternion initialRotation;
        ScreenHoldTarget hold;

        public string AssetKey => assetKey;
        public System.Collections.Generic.IReadOnlyList<string> PartKeys => partKeys;
        public event Action<W08AAsset> Selected;

        public void SetIdentity(string key, string[] parts) { assetKey = key; partKeys = parts; }

        void Awake()
        {
            SaveRestPose();
            hold = GetComponent<ScreenHoldTarget>();
            hold.BeginHold = () => Selected?.Invoke(this);
        }

        public void SaveRestPose()
        {
            initialPosition = transform.localPosition;
            initialRotation = transform.localRotation;
            initialScale = transform.localScale;
        }

        public void OnPointerClick(PointerEventData data) => Selected?.Invoke(this);
        public void Turn(float degrees) => transform.Rotate(Vector3.up, degrees, Space.Self);
        public void Resize(float ratio) => transform.localScale = initialScale * Mathf.Clamp(ratio, .5f, 2f);
        public void Restore()
        {
            transform.SetLocalPositionAndRotation(initialPosition, initialRotation);
            transform.localScale = initialScale;
        }
    }
}
