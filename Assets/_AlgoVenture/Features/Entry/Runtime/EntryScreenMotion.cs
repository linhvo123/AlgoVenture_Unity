using AlgoVenture.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlgoVenture.Features.Entry
{
    internal sealed class EntryScreenMotion : MonoBehaviour
    {
        private readonly struct Layer
        {
            private readonly RectTransform _rect;
            private readonly AccountVerificationView _verification;
            private readonly Vector2 _rest;

            public Layer(Transform target)
            {
                _rect = target as RectTransform;
                _verification = target ? target.GetComponent<AccountVerificationView>() : null;
                _rest = _rect ? _rect.anchoredPosition : Vector2.zero;
            }

            public void Offset(Vector2 delta)
            {
                if (_verification) _verification.SetEntryOffset(delta);
                else if (_rect) _rect.anchoredPosition = _rest + delta;
            }
        }

        private readonly struct LogoPose
        {
            public readonly Vector2 Position, Size;
            public readonly float Angle;

            public LogoPose(RectTransform root, RectTransform logo)
            {
                Position = root.InverseTransformPoint(logo.TransformPoint(logo.rect.center));
                var scale = root.InverseTransformVector(logo.TransformVector(Vector3.one));
                Angle = Mathf.DeltaAngle(root.eulerAngles.z, logo.eulerAngles.z);
                var unrotatedScale = Quaternion.Euler(0, 0, -Angle) * scale;
                Size = Vector2.Scale(logo.rect.size, unrotatedScale);
            }
        }

        private UiScreen _outgoing, _incoming;
        private CanvasGroup _outgoingGroup, _incomingGroup;
        private Layer _outgoingPanel, _incomingPanel, _outgoingArt, _incomingArt;
        private Image _outgoingLogo, _incomingLogo, _logoFrom, _logoTo;
        private LogoPose _start, _end;
        private Vector2 _size, _direction;
        private float _elapsed, _duration;

        internal bool Running => _incoming;

        internal void Begin(UiScreen outgoing, UiScreen incoming)
        {
            _outgoing = outgoing;
            _incoming = incoming;
            _outgoingGroup = outgoing.GetComponent<CanvasGroup>();
            _incomingGroup = incoming.GetComponent<CanvasGroup>();
            _outgoingGroup.interactable = _incomingGroup.interactable = false;
            _outgoingGroup.blocksRaycasts = _incomingGroup.blocksRaycasts = false;
            EventSystem.current?.SetSelectedGameObject(null);

            var root = (RectTransform)transform;
            _size = root.rect.size;
            bool portrait = _size.y > 0 && _size.x / _size.y < .8f;
            bool returningHome = incoming.Id == "home";
            _direction = (portrait ? new Vector2(0, -22) : new Vector2(42, 0)) * (returningHome ? -1 : 1);
            _elapsed = 0;
            _duration = returningHome ? .36f : .45f;

            Transform outgoingStage = GetStage(outgoing);
            Transform incomingStage = GetStage(incoming);
            FitStages(outgoingStage);
            FitStages(incomingStage);
            _outgoingPanel = new Layer(GetPanel(outgoingStage));
            _incomingPanel = new Layer(GetPanel(incomingStage));
            _outgoingArt = new Layer(outgoingStage.Find("CharacterScene"));
            _incomingArt = new Layer(incomingStage.Find("CharacterScene"));
            var oldLogo = GetLogo(outgoingStage);
            var newLogo = GetLogo(incomingStage);
            if (oldLogo && newLogo)
            {
                _outgoingLogo = oldLogo;
                _incomingLogo = newLogo;
                _start = new LogoPose(root, oldLogo.rectTransform);
                _end = new LogoPose(root, newLogo.rectTransform);
                _logoFrom = PrepareLogo(_logoFrom, oldLogo);
                _logoTo = PrepareLogo(_logoTo, newLogo);
                oldLogo.enabled = newLogo.enabled = false;
            }

            Apply(0);
        }

        private void LateUpdate()
        {
            if (!Running) return;
            if (((RectTransform)transform).rect.size != _size)
            {
                var stage = GetStage(_incoming);
                Finish();
                FitStages(stage);
                return;
            }
            Advance(Time.unscaledDeltaTime);
        }

        internal void Advance(float delta)
        {
            if (!Running) return;
            _elapsed += delta;
            if (_elapsed >= _duration) Finish();
            else Apply(_elapsed / _duration);
        }

        private void Apply(float time)
        {
            float exit = Ease(time, 0, .62f);
            float enter = Ease(time, .22f, 1);
            _outgoingGroup.alpha = 1 - exit;
            _incomingGroup.alpha = enter;
            _outgoingPanel.Offset(-_direction * .52f * exit);
            _incomingPanel.Offset(_direction * (1 - enter));
            _outgoingArt.Offset(-_direction * .22f * Ease(time, .08f, .85f));
            _incomingArt.Offset(_direction * .34f * (1 - Ease(time, .14f, .94f)));

            if (!_outgoingLogo) return;
            float travel = Ease(time, .06f, .92f);
            float blend = Ease(time, .26f, .71f);
            Vector2 center = Vector2.Lerp(_start.Position, _end.Position, travel);
            float arc = 4 * travel * (1 - travel);
            center.y += Mathf.Min(18, Vector2.Distance(_start.Position, _end.Position) * .12f) * arc;
            Vector2 size = Vector2.Lerp(_start.Size, _end.Size, travel);
            float angle = Mathf.LerpAngle(_start.Angle, _end.Angle, travel);
            PlaceLogo(_logoFrom, center, size, angle, 1 - blend);
            PlaceLogo(_logoTo, center, size, angle, blend);
        }

        internal void Finish()
        {
            if (!Running) return;
            _outgoingPanel.Offset(Vector2.zero);
            _incomingPanel.Offset(Vector2.zero);
            _outgoingArt.Offset(Vector2.zero);
            _incomingArt.Offset(Vector2.zero);
            if (_outgoingLogo) _outgoingLogo.enabled = true;
            if (_incomingLogo) _incomingLogo.enabled = true;
            _outgoingLogo = _incomingLogo = null;
            if (_logoFrom) _logoFrom.gameObject.SetActive(false);
            if (_logoTo) _logoTo.gameObject.SetActive(false);
            if (_outgoing)
            {
                var verification = _outgoing.GetComponentInChildren<AccountVerificationView>(true);
                _outgoing.SetVisible(false);
                if (verification) verification.CompleteScreenExit();
            }
            _incoming.SetVisible(true);
            _incoming = _outgoing = null;
        }

        private void OnDisable() => Finish();

        private static float Ease(float time, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, time));

        private static Transform GetStage(UiScreen screen) =>
            screen.transform.Find(screen.Id == "home" ? "HomeContent" : "FormStage") ?? screen.transform;

        private static void FitStages(Transform root)
        {
            foreach (var stage in root.GetComponentsInChildren<ReferenceStage>())
                stage.Refresh(force: true);
            var verification = root.GetComponentInChildren<AccountVerificationView>();
            if (verification) verification.FitCard();
        }

        private static Transform GetPanel(Transform stage)
        {
            Transform verification = stage.Find("AccountVerification");
            if (verification && verification.gameObject.activeSelf) return verification;
            return stage.Find("WelcomeActions") ?? stage.Find("GuestPanel") ??
                stage.Find("LoginPanel") ?? stage.Find("RegisterPanel");
        }

        private static Image GetLogo(Transform stage)
        {
            if (stage.Find("PortraitBrandLogo") is RectTransform portrait &&
                portrait.gameObject.activeInHierarchy && portrait.rect.width > 0 && portrait.rect.height > 0)
                return portrait.GetComponent<Image>();
            var logo = stage.Find("BrandLogo") ?? stage.Find("Logo");
            return logo && logo.gameObject.activeInHierarchy ? logo.GetComponent<Image>() : null;
        }

        private Image PrepareLogo(Image image, Image original)
        {
            if (!image)
            {
                image = ProfileUi.Rect(transform, "Entry transition logo").gameObject.AddComponent<Image>();
                image.raycastTarget = false;
            }
            image.sprite = original.sprite;
            image.preserveAspect = original.preserveAspect;
            image.transform.SetAsLastSibling();
            image.gameObject.SetActive(true);
            return image;
        }

        private static void PlaceLogo(Image image, Vector2 center, Vector2 size, float angle, float alpha)
        {
            var rect = image.rectTransform;
            rect.localPosition = center;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.Euler(0, 0, angle);
            image.color = new Color(1, 1, 1, alpha);
        }
    }
}
