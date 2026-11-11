using UnityEngine;
using UnityEngine.EventSystems;

namespace AlgoVenture.Features.Learning
{
    internal sealed class MatrixTileInput : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerEnterHandler, IPointerExitHandler
    {
        internal MatrixLesson Lesson;
        internal int Card;
        internal int Cell = -1;
        public void OnPointerEnter(PointerEventData input) { if (Cell >= 0) Lesson.HoverCell(Cell, true); }
        public void OnPointerExit(PointerEventData input) { if (Cell >= 0) Lesson.HoverCell(Cell, false); }
        public void OnBeginDrag(PointerEventData input)
        {
            if (Cell < 0 && input.button == PointerEventData.InputButton.Left && Lesson.BeginDrag(Card, input))
                input.eligibleForClick = false;
        }
        public void OnDrag(PointerEventData input) { if (Cell < 0) Lesson.Drag(input); }
        public void OnEndDrag(PointerEventData input) { if (Cell < 0) Lesson.Drop(input); }
    }
}
