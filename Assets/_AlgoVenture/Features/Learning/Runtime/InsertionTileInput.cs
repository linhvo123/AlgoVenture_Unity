using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace AlgoVenture.Features.Learning
{
    internal sealed class InsertionTileInput : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal InsertionLesson Lesson;
        internal int Id;

        public void OnPointerEnter(PointerEventData input)
        {
            if (input is not ExtendedPointerEventData extended || extended.pointerType != UIPointerType.Touch)
                Lesson.SetHover(Id, true);
        }
        public void OnPointerExit(PointerEventData input) => Lesson.SetHover(Id, false);
        public void OnBeginDrag(PointerEventData input) => Lesson.BeginDrag(Id, input);
        public void OnDrag(PointerEventData input) => Lesson.Drag(Id, input);
        public void OnEndDrag(PointerEventData input) => Lesson.Drop(Id, input);
    }
}
