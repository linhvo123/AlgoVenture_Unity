using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace AlgoVenture.Features.Learning
{
    internal sealed class BubbleTileInput : MonoBehaviour, IPointerDownHandler,
        IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IMoveHandler, ISubmitHandler
    {
        internal BubbleLesson Lesson;
        internal int Id;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (eventData is not ExtendedPointerEventData extended || extended.pointerType != UIPointerType.Touch)
                Lesson.SetHover(Id, true);
        }

        public void OnPointerExit(PointerEventData eventData) => Lesson.SetHover(Id, false);

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && Lesson.CanMove)
            {
                EventSystem.current.SetSelectedGameObject(gameObject, eventData);
                Lesson.Pick(Id);
            }
        }
        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Lesson.BeginDrag(Id, eventData);
        }
        public void OnDrag(PointerEventData eventData) => Lesson.Drag(Id, eventData);
        public void OnEndDrag(PointerEventData eventData) => Lesson.Drop(Id, eventData);
        public void OnMove(AxisEventData eventData)
        {
            if (eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right)
            {
                Lesson.MoveAdjacent(Id, eventData.moveDir == MoveDirection.Left ? -1 : 1);
                eventData.Use();
            }
        }
        public void OnSubmit(BaseEventData eventData) => Lesson.Pick(Id);
    }
}
