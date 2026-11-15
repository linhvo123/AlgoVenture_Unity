using System;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.WorldMap.MapBranchView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class UsernameDialog : MonoBehaviour
    {
        private IAccountUsername _account;
        private TMP_InputField _input;
        private TMP_Text _feedback;
        private Button _save, _cancel;
        private bool _busy;

        internal static UsernameDialog Create(Transform parent, TMP_FontAsset heading, TMP_FontAsset body, IAccountUsername account)
        {
            var overlay = Rect(parent, "Username dialog");
            Fill(overlay);
            overlay.gameObject.SetActive(false);
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 20, 50, 180);
            var dialog = overlay.gameObject.AddComponent<UsernameDialog>();
            dialog._account = account;
            dialog.Build(overlay, heading, body);
            return dialog;
        }

        private void Build(RectTransform overlay, TMP_FontAsset heading, TMP_FontAsset body)
        {
            var bounds = Rect(overlay, "Dialog bounds");
            Fill(bounds, 12);
            var panel = Outline(bounds, "Username panel", Lilac, Ink, 3, radius: 20).rectTransform;
            var stage = panel.gameObject.AddComponent<ReferenceStage>();
            stage.landscapeSize = stage.portraitSize = new Vector2(416, 282);
            stage.maximumScale = 1.2f;
            Box(Text(panel, heading, "Tên đăng nhập", 25).rectTransform, 24, 16, 368, 38);
            Box(Text(panel, body, "Dùng 3–30 ký tự. Bắt đầu bằng chữ cái hoặc số.", 14).rectTransform, 24, 61, 368, 32);

            var field = Outline(panel, "Username", Color.white, Plum, 2, radius: 9);
            field.raycastTarget = true;
            Box(field.rectTransform, 24, 100, 368, 43);
            var viewport = Rect(field.transform, "Text viewport");
            Fill(viewport, 8);
            viewport.gameObject.AddComponent<RectMask2D>();
            _input = field.gameObject.AddComponent<TMP_InputField>();
            _input.targetGraphic = field;
            _input.textViewport = viewport;
            _input.textComponent = Text(viewport, body, "", 17, TextAlignmentOptions.MidlineLeft, localize: false);
            _input.textComponent.richText = false;
            Fill(_input.textComponent.rectTransform);
            _input.characterLimit = 30;
            _input.onSubmit.AddListener(_ => Save());

            _feedback = Text(panel, body, "", 14, localize: false);
            _feedback.richText = false;
            Box(_feedback.rectTransform, 24, 150, 368, 46);
            _cancel = Action(panel, "Close username dialog", Pale, () => gameObject.SetActive(false));
            _save = Action(panel, "Save username", Gold, Save);
            Box((RectTransform)_cancel.transform, 24, 210, 168, 43);
            Box((RectTransform)_save.transform, 209, 210, 183, 43);
            Fill(Text(_cancel.transform, heading, "Đóng", 15).rectTransform, 4);
            Fill(Text(_save.transform, heading, "Lưu tên đăng nhập", 15).rectTransform, 4);
        }

        internal async void Show()
        {
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            _input.SetTextWithoutNotify("");
            await Run(async () => {
                string current = await _account.GetUsernameAsync(destroyCancellationToken);
                if (this) _input.SetTextWithoutNotify(current ?? "");
            });
            if (this && isActiveAndEnabled) _input.Select();
        }

        private async void Save()
        {
            if (_busy) return;
            string error = AccountValidator.ValidateUsername(_input.text);
            if (error != null) { _feedback.text = GameLanguage.Text(error); return; }
            await Run(async () => {
                string saved = await _account.ChangeUsernameAsync(_input.text.Trim(), destroyCancellationToken);
                if (this)
                {
                    _input.SetTextWithoutNotify(saved);
                    _feedback.text = GameLanguage.Text("Đã lưu tên đăng nhập.");
                }
            });
        }

        private async Task Run(Func<Task> action)
        {
            _busy = true;
            _input.interactable = _save.interactable = _cancel.interactable = false;
            _feedback.text = "";
            try { await action(); }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) _feedback.text = GameLanguage.Text(error.Message); }
            catch (Exception) { if (this) _feedback.text = GameLanguage.Text("Chưa lưu được hồ sơ. Hãy thử lại."); }
            finally
            {
                if (this)
                {
                    _busy = false;
                    _input.interactable = _save.interactable = _cancel.interactable = true;
                }
            }
        }
    }
}
