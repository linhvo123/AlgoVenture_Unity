using AlgoVenture.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AlgoVenture.Features.Learning
{
    internal sealed class SearchBoundaryInput : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private SearchLesson _lesson;
        private SearchBound _bound;
        private int? _pointer;

        public void Initialize(SearchLesson lesson, SearchBound bound)
        {
            _lesson = lesson;
            _bound = bound;
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (!_pointer.HasValue && data.button == PointerEventData.InputButton.Left &&
                _lesson.BeginBoundaryDrag(_bound, data)) _pointer = data.pointerId;
        }

        public void OnDrag(PointerEventData data)
        {
            if (_pointer == data.pointerId) _lesson.DragBoundary(data);
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (_pointer != data.pointerId) return;
            _pointer = null;
            _lesson.EndBoundaryDrag(data);
        }

        private void OnDisable() => _pointer = null;
    }
}
