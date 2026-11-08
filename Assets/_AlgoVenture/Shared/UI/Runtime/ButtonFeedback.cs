using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlgoVenture.UI
{
    [RequireComponent(typeof(Button))]
    public sealed class ButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField, Range(0.8f, 1)] private float pressedScale = 0.96f;
        private Vector3 _rest;
        private float _target = 1;
        private void Awake() => _rest = transform.localScale;
        private void OnEnable() { _target = 1; }
        private void OnDisable() { transform.localScale = _rest; _target = 1; }
        private void Update()
        {
            Vector3 target = _rest * _target;
            if ((transform.localScale - target).sqrMagnitude > 0.000001f)
                transform.localScale = Vector3.Lerp(transform.localScale, target, Mathf.Min(1, Time.unscaledDeltaTime * 24));
        }
        public void OnPointerDown(PointerEventData eventData) { if (GetComponent<Button>().IsInteractable()) _target = pressedScale; }
        public void OnPointerUp(PointerEventData eventData) => _target = 1;
        public void OnPointerExit(PointerEventData eventData) => _target = 1;
    }
}
