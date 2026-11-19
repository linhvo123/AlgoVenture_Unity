using System;
using System.Globalization;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class ProfileAvatarView : MonoBehaviour
    {
        private RawImage _photo;
        private TextMeshProUGUI _initials;
        private Texture2D _texture;
        private string _imageData;
        private bool _fullBleed;
        private static readonly Color32 DefaultBackground = new(201, 177, 239, 255);
        internal Graphic Face => _photo;

        internal static ProfileAvatarView Create(Transform parent, TMP_FontAsset font, float fontSize,
            Color? background = null, float? cornerRadius = null, bool fullBleed = false)
        {
            var root = fullBleed ? Rect(parent, "Player avatar") :
                Surface(parent, "Player avatar", background ?? DefaultBackground,
                    circle: !cornerRadius.HasValue, radius: cornerRadius ?? 12).rectTransform;
            var view = root.gameObject.AddComponent<ProfileAvatarView>();
            view._fullBleed = fullBleed;
            if (fullBleed)
            {
                var border = Rect(root, "Avatar border").gameObject.AddComponent<RoundAvatarImage>();
                border.texture = Texture2D.whiteTexture;
                border.color = Color.black;
                border.raycastTarget = false;
                Fill(border.rectTransform);
                var outset = Vector2.one * .035f;
                border.rectTransform.anchorMin = -outset;
                border.rectTransform.anchorMax = Vector2.one + outset;

                view._photo = Rect(root, "Photo").gameObject.AddComponent<RoundAvatarImage>();
                view._photo.texture = Texture2D.whiteTexture;
                view._photo.color = DefaultBackground;
                view._photo.raycastTarget = false;
            }
            else
            {
                root.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                view._photo = Art(root, "Photo", null);
                view._photo.gameObject.SetActive(false);
            }
            Fill(view._photo.rectTransform);
            view._initials = Text(root, font, "?", fontSize, localize: false);
            view._initials.raycastTarget = false;
            view._initials.fontSizeMin = fontSize * .65f;
            view._initials.fontSizeMax = fontSize;
            view._initials.enableAutoSizing = true;
            Fill(view._initials.rectTransform, 4);
            return view;
        }

        internal void Show(PlayerProfile profile, Texture2D fallback = null)
        {
            var parts = profile.Name.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string initials = parts.Length > 1 ? StringInfo.GetNextTextElement(parts[parts.Length - 2]) : "";
            if (parts.Length > 0) initials += StringInfo.GetNextTextElement(parts[parts.Length - 1]);
            _initials.text = initials.Length == 0 ? "?" : initials.ToUpper(CultureInfo.GetCultureInfo("vi-VN"));
            if (_imageData != profile.AvatarImage)
            {
                _imageData = profile.AvatarImage;
                if (_texture) Destroy(_texture);
                _texture = Decode(_imageData, _fullBleed);
            }
            var image = _texture ? _texture : fallback;
            _photo.texture = _fullBleed && !image ? Texture2D.whiteTexture : image;
            _photo.gameObject.SetActive(_fullBleed || image);
            _initials.gameObject.SetActive(!image);
            if (_fullBleed) _photo.color = image ? Color.white : DefaultBackground;
            if ((_fullBleed && image) || (fallback && _texture))
            {
                float side = Mathf.Min(image.width, image.height);
                float width = side / image.width, height = side / image.height;
                _photo.uvRect = new Rect((1 - width) / 2, (1 - height) / 2, width, height);
            }
            else _photo.uvRect = new Rect(0, 0, 1, 1);
        }

        private static Texture2D Decode(string data, bool mipmaps)
        {
            if (string.IsNullOrEmpty(data)) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipmaps);
            try
            {
                if (texture.LoadImage(Convert.FromBase64String(data.Substring(data.IndexOf(',') + 1)), true))
                {
                    if (mipmaps)
                    {
                        texture.filterMode = FilterMode.Trilinear;
                        texture.wrapMode = TextureWrapMode.Clamp;
                    }
                    return texture;
                }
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

    internal sealed class RoundAvatarImage : RawImage
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            float side = Mathf.Min(rect.width, rect.height);
            if (side <= 0) return;

            rect = new Rect(rect.center - Vector2.one * (side / 2), Vector2.one * side);
            float feather = .65f * MobileUiMesh.PixelSize(rectTransform, canvas);
            MobileUiMesh.RoundedRect(mesh, rect, side / 2, color, feather);
            var vert = UIVertex.simpleVert;
            for (int i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vert, i);
                float x = Mathf.Clamp01((vert.position.x - rect.xMin) / side);
                float y = Mathf.Clamp01((vert.position.y - rect.yMin) / side);
                vert.uv0 = new Vector4(uvRect.x + x * uvRect.width, uvRect.y + y * uvRect.height, 0, 0);
                mesh.SetUIVertex(vert, i);
            }
        }
    }
}
