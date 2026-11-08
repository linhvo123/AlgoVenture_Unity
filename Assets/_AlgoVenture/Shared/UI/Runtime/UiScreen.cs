using UnityEngine;

namespace AlgoVenture.UI
{
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class UiScreen : MonoBehaviour
    {
        [SerializeField] private string screenId;
        public string Id => screenId;
        public void SetVisible(bool visible)
        {
            var group = GetComponent<CanvasGroup>();
            group.alpha = visible ? 1 : 0;
            group.interactable = visible;
            group.blocksRaycasts = visible;
            gameObject.SetActive(visible);
        }
    }
}
