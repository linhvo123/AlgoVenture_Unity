using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using AlgoVenture.Core;
using AlgoVenture.UI;

namespace AlgoVenture.Features.WorldMap
{
    public sealed class MapLessonPopup : MonoBehaviour
    {
        public RectTransform safeBounds;
        public TMP_Text title, status;
        public RectTransform actions;
        public Button demo, challenge, infoClose;
        public CanvasGroup demoGroup, challengeGroup;
        public event Action<LearningMode> Requested;
        private RectTransform _anchor;
        private readonly Vector3[] _corners=new Vector3[4];
        private bool _information;
        private Action _informationAction;
        public bool IsOpen => gameObject.activeSelf;
        public bool IsShowingLesson => IsOpen && !_information;
        private void Awake()
        {
            demo.onClick.AddListener(()=>Requested?.Invoke(LearningMode.Demo));
            challenge.onClick.AddListener(()=>Requested?.Invoke(LearningMode.Challenge));
            infoClose.onClick.AddListener(() => _informationAction?.Invoke());
        }
        public void ShowLesson(string name,string message,bool canStart,RectTransform anchor)
        {
            _information = false;
            _anchor = anchor;
            SetLessonContent(name, message, canStart);
            Open();
        }

        public void RefreshLesson(string name, string message, bool canStart)
        {
            if (!IsShowingLesson) return;
            SetLessonContent(name, message, canStart);
            status.gameObject.SetActive(!string.IsNullOrEmpty(status.text));
            Place();
        }

        private void SetLessonContent(string name, string message, bool canStart)
        {
            title.richText = false;
            title.text = name;
            status.text = message ?? "";
            demo.interactable=challenge.interactable=canStart;
            demoGroup.alpha=challengeGroup.alpha=canStart?1:.55f;
        }
        public void ShowInformation(string name, string message, RectTransform anchor,
            string actionLabel = null, Action action = null)
        {
            _information = true;
            _informationAction = action;
            var label = infoClose.GetComponentInChildren<TMP_Text>(true);
            if (label) label.text = actionLabel ?? "Đóng";
            title.text = name;
            status.text = message;
            _anchor = anchor;
            Open();
        }
        private void Open()
        {
            gameObject.SetActive(true);transform.SetAsLastSibling();
            actions.gameObject.SetActive(!_information);infoClose.gameObject.SetActive(_information);
            status.gameObject.SetActive(!string.IsNullOrEmpty(status.text));Place();
        }
        public void Hide()=>gameObject.SetActive(false);
        private void OnDisable()=>_anchor=null;
        private void Update()
        {
            if(Keyboard.current?.escapeKey.wasPressedThisFrame==true){Hide();return;}
            bool pressed=false;Vector2 pointer=default;
            if(Mouse.current?.leftButton.wasPressedThisFrame==true){pressed=true;pointer=Mouse.current.position.ReadValue();}
            if(Touchscreen.current?.primaryTouch.press.wasPressedThisFrame==true){pressed=true;pointer=Touchscreen.current.primaryTouch.position.ReadValue();}
            if(pressed&&!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform,pointer,EventCamera))Hide();
        }
        private Camera EventCamera
        {
            get{var canvas=GetComponentInParent<Canvas>();return canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;}
        }
        private void LateUpdate()
        {
            if(!_anchor||!_anchor.gameObject.activeInHierarchy){Hide();return;}Place();
        }
        public void Place()
        {
            if(!_anchor||!safeBounds)return;
            var parent=(RectTransform)transform.parent;
            safeBounds.GetWorldCorners(_corners);
            Vector3 low=parent.InverseTransformPoint(_corners[0]),high=parent.InverseTransformPoint(_corners[2]);
            float width=Mathf.Min(300,high.x-low.x-24);if(width<=28)return;
            float inner=width-28;
            float titleHeight=Mathf.Ceil(title.GetPreferredValues(GameLanguage.Text(title.text),inner,float.PositiveInfinity).y);
            float statusHeight=status.gameObject.activeSelf?Mathf.Ceil(status.GetPreferredValues(GameLanguage.Text(status.text),inner,float.PositiveInfinity).y):0;
            float actionTop=14+titleHeight+(statusHeight>0?6+statusHeight:0)+12;
            float height=actionTop+(_information?28:48)+14;
            MapBranchView.Box(title.rectTransform,14,14,inner,titleHeight);
            MapBranchView.Box(status.rectTransform,14,14+titleHeight+6,inner,statusHeight);
            MapBranchView.Box(actions,14,actionTop,inner,48);
            MapBranchView.Box((RectTransform)demo.transform,0,0,(inner-10)/2,48);
            MapBranchView.Box((RectTransform)challenge.transform,(inner+10)/2,0,(inner-10)/2,48);
            float infoWidth = _informationAction == null ? 70 : 108;
            MapBranchView.Box((RectTransform)infoClose.transform,width-14-infoWidth,actionTop,infoWidth,28);
            _anchor.GetWorldCorners(_corners);
            Vector3 bottom=parent.InverseTransformPoint(_corners[0]),top=parent.InverseTransformPoint(_corners[2]);
            float left=Mathf.Clamp((bottom.x+top.x)/2-width/2,low.x+12,high.x-12-width);
            float y=bottom.y-10;if(y-height<low.y+12)y=top.y+10+height;
            y=Mathf.Clamp(y,low.y+12+height,high.y-12);
            MapBranchView.Box((RectTransform)transform,left-parent.rect.xMin,parent.rect.yMax-y,width,height);
        }
    }
}
