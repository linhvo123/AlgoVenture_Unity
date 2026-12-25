using System;
using UnityEngine;

namespace AlgoVenture.UI
{
    /// <summary>Căn stage thiết kế web có thể chỉnh sửa vào vùng hiển thị. Chỉ áp dụng lại bố cục khi viewport thay đổi.</summary>
    [ExecuteAlways, RequireComponent(typeof(RectTransform))]
    public sealed class ReferenceStage : MonoBehaviour
    {
        [Serializable] public struct Placement
        {
            public RectTransform target;
            public Rect landscape;
            public Rect portrait;
            public Rect compactPortrait;
            public bool hideInPortrait;
            public bool hideInLandscape;
            public bool preserveVisibility;
            public bool fitPreferredHeight;
            public bool centerVertically;
            public float landscapeRotation;
            public float portraitRotation;
        }
        public Vector2 landscapeSize = new Vector2(1180, 720);
        public Vector2 portraitSize = new Vector2(390, 740);
        public float compactPortraitHeight;
        public bool fillHeight;
        public Vector2 portraitOffset;
        [Min(0)] public float maximumScale;
        public Placement[] placements = Array.Empty<Placement>();
        private Vector2 _previous = new Vector2(-1, -1);
        private float _bottomInset;

        public void SetBottomInset(float fraction)
        {
            fraction = Mathf.Clamp(fraction, 0, .95f);
            if (Mathf.Approximately(_bottomInset, fraction)) return;
            _bottomInset = fraction;
            Refresh(force: true);
        }
        private void OnEnable()
        {
            _previous = new Vector2(-1, -1); Refresh();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update += RefreshInEditor;
#endif
        }
        private void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= RefreshInEditor;
#endif
        }
#if UNITY_EDITOR
        private void RefreshInEditor()
        {
            if(!this){UnityEditor.EditorApplication.update-=RefreshInEditor;return;}
            if (!Application.isPlaying) Refresh();
        }
#endif
        private void OnValidate() => _previous = new Vector2(-1, -1);
        private void Update() => Refresh();
        private void OnRectTransformDimensionsChange() => Refresh();
        public void Refresh(bool force = false)
        {
            // Callback của RectTransform vẫn có thể chạy trên component đã tắt.
            if (!isActiveAndEnabled) return;
            if (!(transform.parent is RectTransform parent)) return;
            Vector2 available = parent.rect.size;
            if (available.x <= 0 || available.y <= 0 || (!force && available == _previous)) return;
            _previous = available;
            bool compact = _bottomInset > 0 && compactPortraitHeight > 0;
            bool portrait = compact || available.x / available.y < .8f;
            float inset = available.y * _bottomInset;
            available.y -= inset;
            Vector2 design = portrait ? portraitSize : landscapeSize;
            if (compact) design.y = compactPortraitHeight;
            foreach (Placement item in placements)
            {
                if (!item.fitPreferredHeight || !item.target || (portrait && item.hideInPortrait)) continue;
                Rect bounds = GetBounds(item, portrait);
                float height = item.centerVertically ? bounds.height + 2 * bounds.y : bounds.yMax + 40;
                design.y = Mathf.Max(design.y, height);
            }
            float scale = Mathf.Min(available.x / design.x, available.y / design.y);
            if (fillHeight && !portrait) { scale = available.x / design.x; design.y = available.y / scale; }
            if (maximumScale > 0) scale = Mathf.Min(scale, maximumScale);
            var stage = (RectTransform)transform;
            stage.anchorMin = stage.anchorMax = stage.pivot = new Vector2(.5f, .5f);
            stage.anchoredPosition = (portrait ? portraitOffset : Vector2.zero) + Vector2.up * (inset * .5f);
            stage.sizeDelta = design;
            stage.localScale = Vector3.one * scale;
            foreach (Placement item in placements)
            {
                if (!item.target) continue;
                bool visible = compact ? item.compactPortrait.height > 0 :
                    portrait ? !item.hideInPortrait : !item.hideInLandscape;
                if (!item.preserveVisibility) item.target.gameObject.SetActive(visible);
                Rect bounds = compact ? item.compactPortrait : GetBounds(item, portrait);
                if (item.centerVertically) bounds.y = (design.y - bounds.height) * .5f;
                item.target.anchorMin = item.target.anchorMax = new Vector2(0, 1);
                item.target.pivot = new Vector2(0, 1);
                item.target.anchoredPosition = new Vector2(bounds.x, -bounds.y);
                item.target.sizeDelta = bounds.size;
                item.target.localEulerAngles = new Vector3(0, 0, portrait ? item.portraitRotation : item.landscapeRotation);
            }
        }

        private static Rect GetBounds(Placement item, bool portrait)
        {
            Rect bounds = portrait ? item.portrait : item.landscape;
            if (item.fitPreferredHeight)
                bounds.height = Mathf.Max(bounds.height, UnityEngine.UI.LayoutUtility.GetPreferredHeight(item.target));
            return bounds;
        }
    }
}
