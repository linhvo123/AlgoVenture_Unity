using UnityEngine;

namespace AlgoVenture.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class ResponsivePanelWidth : MonoBehaviour
    {
        [SerializeField, Min(1)] private float maximumWidth = 900;
        [SerializeField, Min(0)] private float sideMargin = 48;
        private float _lastWidth = -1;
        private void OnEnable() { _lastWidth = -1; Refresh(); }
        private void LateUpdate() => Refresh();
        private void Refresh()
        {
            if (!(transform.parent is RectTransform parent)) return;
            float width = Mathf.Max(1, Mathf.Min(maximumWidth, parent.rect.width - sideMargin * 2));
            if (Mathf.Approximately(width, _lastWidth)) return;
            _lastWidth = width;
            ((RectTransform)transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }
    }
}
