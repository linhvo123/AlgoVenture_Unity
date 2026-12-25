#if UNITY_WEBGL && !UNITY_EDITOR
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AOT;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlgoVenture.Features.Entry
{
    // Nút gốc của trình duyệt nhận thao tác trực tiếp của người dùng ngay cả khi khung hình tiếp theo của Unity bị chậm.
    internal sealed class WebGoogleButton : MonoBehaviour
    {
        private delegate void Activate(float x, float y);
        [DllImport("__Internal")] private static extern void AV_GoogleShowButton(float left, float top,
            float width, float height, string label, Activate activate);
        [DllImport("__Internal")] private static extern void AV_GoogleHideButton();

        private static WebGoogleButton _visible;
        private readonly Vector3[] _corners = new Vector3[4];
        private readonly List<RaycastResult> _hits = new List<RaycastResult>();
        private Button _button;
        private TMP_Text _label;
        private Canvas _canvas;
        private Rect _lastBounds;
        private string _lastLabel;
        private PointerEventData _pointer;

        private void Awake()
        {
            _button = GetComponent<Button>();
            _label = GetComponentInChildren<TMP_Text>(true);
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
        }

        private bool IsClickable(Vector2 point)
        {
            if (!isActiveAndEnabled || !_button.IsInteractable() || !EventSystem.current) return false;
            _pointer ??= new PointerEventData(EventSystem.current);
            _pointer.position = point;
            EventSystem.current.RaycastAll(_pointer, _hits);
            return _hits.Count > 0 && _hits[0].gameObject.transform.IsChildOf(transform);
        }

        private void LateUpdate()
        {
            ((RectTransform)transform).GetWorldCorners(_corners);
            var camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            Vector2 lower = RectTransformUtility.WorldToScreenPoint(camera, _corners[0]);
            Vector2 upper = RectTransformUtility.WorldToScreenPoint(camera, _corners[2]);
            if (Screen.width == 0 || Screen.height == 0 || upper.x <= lower.x || upper.y <= lower.y ||
                !IsClickable((lower + upper) * .5f))
            {
                Hide();
                return;
            }
            var bounds = new Rect(lower.x / Screen.width, 1f - upper.y / Screen.height,
                (upper.x - lower.x) / Screen.width, (upper.y - lower.y) / Screen.height);
            string label = _label.text;
            if (_visible == this && _lastBounds == bounds && _lastLabel == label) return;
            _visible = this;
            _lastBounds = bounds;
            _lastLabel = label;
            AV_GoogleShowButton(bounds.x, bounds.y, bounds.width, bounds.height, label, ActivateFromBrowser);
        }

        [MonoPInvokeCallback(typeof(Activate))]
        private static void ActivateFromBrowser(float x, float y)
        {
            var target = _visible;
            if (target && target.IsClickable(new Vector2(x * Screen.width, y * Screen.height)))
                target._button.onClick.Invoke();
        }

        private void Hide()
        {
            if (_visible != this) return;
            _visible = null;
            AV_GoogleHideButton();
        }

        private void OnDisable() => Hide();
    }
}
#endif
