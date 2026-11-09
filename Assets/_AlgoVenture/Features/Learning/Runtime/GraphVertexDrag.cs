using UnityEngine;
using UnityEngine.EventSystems;

namespace AlgoVenture.Features.Learning
{
    internal sealed class GraphVertexDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal GraphLesson Lesson;
        internal char Id;
        public void OnBeginDrag(PointerEventData input)
        {
            if (input.button == PointerEventData.InputButton.Left && Lesson.BeginWire(Id, input))
                input.eligibleForClick = false;
        }
        public void OnDrag(PointerEventData input) => Lesson.DragWire(input);
        public void OnEndDrag(PointerEventData input) => Lesson.DropWire(input);
    }
}
