using UnityEngine;
using UnityEngine.EventSystems;

namespace AlgoVenture.Features.Learning
{
    internal sealed class TreeDragSource : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal TreeLesson Lesson;
        internal int Item;
        internal bool Supply;

        public void OnBeginDrag(PointerEventData input)
        {
            if (input.button == PointerEventData.InputButton.Left && Lesson.BeginDrag(Item, Supply, input))
                input.eligibleForClick = false;
        }

        public void OnDrag(PointerEventData input) => Lesson.Drag(input);
        public void OnEndDrag(PointerEventData input) => Lesson.Drop(input);
    }
}
