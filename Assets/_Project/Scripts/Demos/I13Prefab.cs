using UnityEngine;

namespace CardboardXR.Demos
{
    public sealed class I13Prefab : ScriptableObject
    {
        [SerializeField] GameObject prefab;

        [SerializeField] TextAsset data;

        public static TextAsset Data(string key)
        {
            var slot = Resources.Load<I13Prefab>("I13/" + key);
            return slot ? slot.data : null;
        }

        public static GameObject Get(string key)
        {
            var slot = Resources.Load<I13Prefab>("I13/" + key);
            return slot ? slot.prefab : null;
        }
    }
}
