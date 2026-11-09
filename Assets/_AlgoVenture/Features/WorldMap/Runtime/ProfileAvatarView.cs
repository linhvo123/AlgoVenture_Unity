using System;
using System.Globalization;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.WorldMap.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class ProfileAvatarView : MonoBehaviour
    {
        private RawImage _photo;
        private TextMeshProUGUI _initials;
        private Texture2D _texture;
        private string _imageData;

        internal static ProfileAvatarView Create(Transform parent, TMP_FontAsset font, float fontSize)
        {
            var circle = Surface(parent, "Player avatar", new Color32(201, 177, 239, 255), circle: true);
            var mask = circle.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;
            var view = circle.gameObject.AddComponent<ProfileAvatarView>();
            view._photo = Art(circle.transform, "Photo", null);
            view._photo.gameObject.SetActive(false);
            Fill(view._photo.rectTransform);
            view._initials = Text(circle.transform, font, "?", fontSize);
            view._initials.fontSizeMin = fontSize * .65f;
            view._initials.fontSizeMax = fontSize;
            view._initials.enableAutoSizing = true;
            Fill(view._initials.rectTransform, 4);
            return view;
        }

        internal void Show(PlayerProfile profile)
        {
            var parts = profile.Name.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string initials = parts.Length > 1 ? StringInfo.GetNextTextElement(parts[parts.Length - 2]) : "";
            if (parts.Length > 0) initials += StringInfo.GetNextTextElement(parts[parts.Length - 1]);
            _initials.text = initials.Length == 0 ? "?" : initials.ToUpper(CultureInfo.GetCultureInfo("vi-VN"));
            if (_imageData == profile.AvatarImage) return;
            _imageData = profile.AvatarImage;
            if (_texture) Destroy(_texture);
            _texture = Decode(_imageData);
            _photo.texture = _texture;
            _photo.gameObject.SetActive(_texture);
            _initials.gameObject.SetActive(!_texture);
        }

        private static Texture2D Decode(string data)
        {
            if (string.IsNullOrEmpty(data)) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (texture.LoadImage(Convert.FromBase64String(data.Substring(data.IndexOf(',') + 1)), true))
                    return texture;
            }
            catch (FormatException) { }
            Destroy(texture);
            return null;
        }

        private void OnDestroy()
        {
            if (_texture) Destroy(_texture);
        }
    }
}
