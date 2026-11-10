using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace AlgoVenture.Features.Learning
{
    internal sealed class LinkedSearchPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Texture2D _texture;
        private bool _available, _overBoard, _shown;

        private void Awake() => _texture = Resources.Load<Texture2D>("LinkedSearch/magnifier-cursor");

        internal void SetAvailable(bool available)
        {
            _available = available;
            Refresh();
        }

        public void OnPointerEnter(PointerEventData data)
        {
            if (!IsMouseOrPen(data)) return;
            _overBoard = true;
            Refresh();
        }

        public void OnPointerExit(PointerEventData data)
        {
            if (!IsMouseOrPen(data)) return;
            _overBoard = false;
            Refresh();
        }

        private void OnDisable()
        {
            _overBoard = false;
            Refresh();
        }

        private void Refresh()
        {
            bool show = _available && _overBoard && _texture;
            if (show == _shown) return;
            _shown = show;
            Cursor.SetCursor(show ? _texture : null, show ? new Vector2(16, 16) : Vector2.zero, CursorMode.Auto);
        }

        private static bool IsMouseOrPen(PointerEventData data) => data is ExtendedPointerEventData extended
            ? extended.pointerType == UIPointerType.MouseOrPen : data.pointerId == -1;
    }
}
