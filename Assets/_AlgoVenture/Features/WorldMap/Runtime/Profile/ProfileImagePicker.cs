using System;
using System.IO;
using System.Threading.Tasks;
using AlgoVenture.UI;
using UnityEngine;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace AlgoVenture.Features.WorldMap
{
    internal static class ProfileImagePicker
    {
        internal static async Task<string> PickAsync()
        {
            string path = await PickFileAsync();
            if (string.IsNullOrEmpty(path)) return null;
            long length = new FileInfo(path).Length;
            if (length == 0) throw new InvalidDataException("Ảnh đang trống. Hãy chọn ảnh khác.");
            if (length > 5 * 1024 * 1024) throw new InvalidDataException("Ảnh tối đa 5 MB. Hãy chọn ảnh nhỏ hơn.");
            Texture2D source = null;
            try
            {
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
                source = NativeGallery.LoadImageAtPath(path, 1024, generateMipmaps: false);
#else
                source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!source.LoadImage(File.ReadAllBytes(path), true))
                    throw new InvalidDataException("Không đọc được ảnh. Hãy chọn ảnh JPG hoặc PNG.");
#endif
                if (!source) throw new InvalidDataException("Không đọc được ảnh. Hãy chọn ảnh khác.");
                return Encode(source);
            }
            finally { if (source) UnityEngine.Object.Destroy(source); }
        }

        internal static string Encode(Texture2D source)
        {
            const int size = 256;
            float side = Mathf.Min(source.width, source.height);
            var scale = new Vector2(side / source.width, side / source.height);
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
            var image = new Texture2D(size, size, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(source, target, scale, (Vector2.one - scale) / 2);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                var pixels = image.GetPixels32();
                Color32 background = new Color32(201, 177, 239, 255);
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = Color32.Lerp(background, pixels[i], pixels[i].a / 255f);
                image.SetPixels32(pixels);
                return "data:image/jpeg;base64," + Convert.ToBase64String(image.EncodeToJPG(85));
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(image);
            }
        }

        private static Task<string> PickFileAsync()
        {
#if UNITY_EDITOR
            return Task.FromResult(UnityEditor.EditorUtility.OpenFilePanelWithFilters(
                GameLanguage.Text("Chọn ảnh đại diện"), "", new[] { GameLanguage.Text("Ảnh"), "jpg,jpeg,png" }));
#elif UNITY_ANDROID || UNITY_IOS
            var result = new TaskCompletionSource<string>();
            NativeGallery.GetImageFromGallery(path => result.TrySetResult(path), GameLanguage.Text("Chọn ảnh đại diện"));
            return result.Task;
#elif UNITY_STANDALONE_WIN
            const int bufferLength = 4096;
            IntPtr buffer = Marshal.AllocHGlobal(bufferLength * sizeof(char));
            try
            {
                Marshal.WriteInt16(buffer, 0);
                var dialog = new FileDialog
                {
                    Size = Marshal.SizeOf<FileDialog>(),
                    Owner = GetActiveWindow(),
                    Filter = GameLanguage.Text("Ảnh JPG và PNG") + "\0*.jpg;*.jpeg;*.png\0\0",
                    File = buffer,
                    MaxFile = bufferLength,
                    Title = GameLanguage.Text("Chọn ảnh đại diện"),
                    Flags = 0x00081808
                };
                if (GetOpenFileName(ref dialog)) return Task.FromResult(Marshal.PtrToStringUni(buffer));
                if (CommDlgExtendedError() != 0) throw new IOException("Không mở được hộp thoại chọn ảnh.");
                return Task.FromResult<string>(null);
            }
            finally { Marshal.FreeHGlobal(buffer); }
#else
            throw new PlatformNotSupportedException("Thiết bị này chưa hỗ trợ chọn ảnh trong game.");
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FileDialog
        {
            public int Size;
            public IntPtr Owner, Instance;
            public string Filter;
            public IntPtr CustomFilter;
            public int MaxCustomFilter, FilterIndex;
            public IntPtr File;
            public int MaxFile;
            public IntPtr FileTitle;
            public int MaxFileTitle;
            public string InitialDirectory, Title;
            public int Flags;
            public short FileOffset, FileExtension;
            public string DefaultExtension;
            public IntPtr CustomData, Hook;
            public string TemplateName;
            public IntPtr Reserved;
            public int ReservedInt, FlagsEx;
        }

        [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode)]
        private static extern bool GetOpenFileName(ref FileDialog dialog);

        [DllImport("comdlg32.dll")]
        private static extern uint CommDlgExtendedError();

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();
#endif
    }
}
