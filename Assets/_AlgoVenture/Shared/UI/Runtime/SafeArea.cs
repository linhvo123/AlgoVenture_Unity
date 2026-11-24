using UnityEngine;
using DeviceScreen = UnityEngine.Device.Screen;

namespace AlgoVenture.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeArea : MonoBehaviour
    {
        private Rect _previous;
        private Vector2Int _screen;
        private void OnEnable() => Apply(true);
        private void Update() => Apply(false);
        private void Apply(bool force)
        {
            var size = new Vector2Int(DeviceScreen.width, DeviceScreen.height);
            if (size.x <= 0 || size.y <= 0) return;
            Rect safe = DeviceScreen.safeArea;
            if (!force && safe == _previous && size == _screen) return;
            _previous = safe;
            _screen = size;
            var rect = (RectTransform)transform;
            rect.anchorMin = new Vector2(safe.xMin / size.x, safe.yMin / size.y);
            rect.anchorMax = new Vector2(safe.xMax / size.x, safe.yMax / size.y);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
