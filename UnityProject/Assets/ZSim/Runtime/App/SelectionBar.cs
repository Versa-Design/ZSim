#nullable enable
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Shows a red bar at the left of a row while the row is selected (keyboard, bike buttons or a click), the identity
    /// manual 2026's selection mark in place of a red fill.
    /// </summary>
    public sealed class SelectionBar : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        [SerializeField] private Image? bar;

        public void OnSelect(BaseEventData eventData)
        {
            Show(true);
        }

        public void OnDeselect(BaseEventData eventData)
        {
            Show(false);
        }

        private void OnDisable()
        {
            Show(false);
        }

        /// <summary>Adds the bar to a row built at run time.</summary>
        public static void Add(RectTransform row, float height)
        {
            var go = new GameObject("SelectBar", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(row, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(4f, height);
            Image image = go.GetComponent<Image>();
            image.color = UiRuntime.ZycleRed;
            image.raycastTarget = false;
            image.enabled = false;
            row.gameObject.AddComponent<SelectionBar>().bar = image;
        }

        private void Show(bool on)
        {
            if (bar != null)
            {
                bar.enabled = on;
            }
        }
    }
}
