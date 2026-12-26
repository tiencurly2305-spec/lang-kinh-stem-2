using System;
using System.Collections.Generic;
using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace CardboardXR.Gemini
{
    /// <summary>
    /// Standalone binder for all MR-01 World-Space UI prefabs under Assets/External/Gemini/UI_MR01/Prefabs/.
    /// Allows Plus to wire runtime callbacks by element name without modifying internal UI hierarchies.
    /// </summary>
    public sealed class GeminiMr01UiAdapter : MonoBehaviour
    {
        public enum HandVisualState
        {
            None,
            Hover,
            Select,
            Grab,
            Lost,
            Disabled
        }

        readonly Dictionary<string, M3Button> m_Buttons = new Dictionary<string, M3Button>(StringComparer.Ordinal);
        readonly Dictionary<string, TMP_Text> m_Texts = new Dictionary<string, TMP_Text>(StringComparer.Ordinal);
        readonly Dictionary<string, RectTransform> m_Rects = new Dictionary<string, RectTransform>(StringComparer.Ordinal);
        bool m_Indexed;

        public IReadOnlyCollection<string> ButtonKeys { get { EnsureIndexed(); return m_Buttons.Keys; } }
        public IReadOnlyCollection<string> TextKeys { get { EnsureIndexed(); return m_Texts.Keys; } }

        public void EnsureIndexed()
        {
            if (m_Indexed) return;
            m_Buttons.Clear();
            m_Texts.Clear();
            m_Rects.Clear();

            foreach (var tr in GetComponentsInChildren<RectTransform>(true))
            {
                if (!m_Rects.ContainsKey(tr.name))
                    m_Rects[tr.name] = tr;
            }
            foreach (var btn in GetComponentsInChildren<M3Button>(true))
            {
                if (!m_Buttons.ContainsKey(btn.name))
                    m_Buttons[btn.name] = btn;
            }
            foreach (var txt in GetComponentsInChildren<TMP_Text>(true))
            {
                if (!m_Texts.ContainsKey(txt.name))
                    m_Texts[txt.name] = txt;
            }
            m_Indexed = true;
        }

        public bool BindButton(string buttonObjectName, UnityAction callback, bool clearExistingRuntimeListeners = true)
        {
            EnsureIndexed();
            if (!m_Buttons.TryGetValue(buttonObjectName, out var m3) || m3 == null || m3.Button == null)
                return false;
            if (clearExistingRuntimeListeners)
                m3.Button.onClick.RemoveAllListeners();
            if (callback != null)
                m3.Button.onClick.AddListener(callback);
            return true;
        }

        public bool SetButtonSelected(string buttonObjectName, bool selected)
        {
            EnsureIndexed();
            if (!m_Buttons.TryGetValue(buttonObjectName, out var m3) || m3 == null)
                return false;
            m3.Selected = selected;
            return true;
        }

        public bool SetButtonInteractable(string buttonObjectName, bool interactable)
        {
            EnsureIndexed();
            if (!m_Buttons.TryGetValue(buttonObjectName, out var m3) || m3 == null)
                return false;
            m3.Interactable = interactable;
            return true;
        }

        public bool SetText(string textObjectName, string content)
        {
            EnsureIndexed();
            if (!m_Texts.TryGetValue(textObjectName, out var label) || label == null)
                return false;
            label.text = content ?? string.Empty;
            return true;
        }

        public void SetHandVisualState(HandVisualState activeState)
        {
            EnsureIndexed();
            (string key, HandVisualState state)[] map =
            {
                ("State_Hover", HandVisualState.Hover),
                ("State_Select", HandVisualState.Select),
                ("State_Grab", HandVisualState.Grab),
                ("State_Lost", HandVisualState.Lost),
                ("State_Disabled", HandVisualState.Disabled),
            };
            foreach (var (key, st) in map)
            {
                if (m_Rects.TryGetValue(key, out var rt) && rt != null)
                {
                    bool active = activeState == HandVisualState.None || activeState == st;
                    rt.localScale = activeState == st ? Vector3.one * 1.06f : Vector3.one;
                    var cg = rt.GetComponent<CanvasGroup>();
                    if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();
                    cg.alpha = active ? 1f : 0.42f;
                }
            }
        }
    }
}
