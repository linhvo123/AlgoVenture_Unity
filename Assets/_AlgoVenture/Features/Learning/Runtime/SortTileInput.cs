using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace AlgoVenture.Features.Learning
{
    internal sealed class SortTileInput : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private int _id;
        private Action<int, bool> _hover;
        private Action<int, PointerEventData> _beginDrag;
        private Action<int, PointerEventData> _drag;
        private Action<int, PointerEventData> _drop;
        private bool _allowTouchHover;

        internal static void Attach(GameObject tile, int id, Action<int, bool> hover,
            Action<int, PointerEventData> beginDrag, Action<int, PointerEventData> drag,
            Action<int, PointerEventData> drop, bool allowTouchHover = false)
        {
            var input = tile.AddComponent<SortTileInput>();
            input._id = id;
            input._hover = hover;
            input._beginDrag = beginDrag;
            input._drag = drag;
            input._drop = drop;
            input._allowTouchHover = allowTouchHover;
        }

        public void OnPointerEnter(PointerEventData input)
        {
            if (_allowTouchHover || input is not ExtendedPointerEventData { pointerType: UIPointerType.Touch })
                _hover(_id, true);
        }

        public void OnPointerExit(PointerEventData input) => _hover(_id, false);
        public void OnBeginDrag(PointerEventData input) => _beginDrag(_id, input);
        public void OnDrag(PointerEventData input) => _drag(_id, input);
        public void OnEndDrag(PointerEventData input) => _drop(_id, input);
    }
}
