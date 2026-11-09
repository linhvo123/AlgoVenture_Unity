using UnityEngine;
using UnityEngine.EventSystems;

namespace AlgoVenture.Features.Learning
{
    internal sealed class SelectionTileInput : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        internal SelectionLesson Lesson;
        internal int Id;

        public void OnBeginDrag(PointerEventData eventData) => Lesson.BeginDrag(Id, eventData);
        public void OnDrag(PointerEventData eventData) => Lesson.Drag(Id, eventData);
        public void OnEndDrag(PointerEventData eventData) => Lesson.Drop(Id, eventData);
        public void OnPointerEnter(PointerEventData eventData) => Lesson.SetHover(Id, true);
        public void OnPointerExit(PointerEventData eventData) => Lesson.SetHover(Id, false);
    }
}
