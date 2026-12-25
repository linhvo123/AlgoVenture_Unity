using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AlgoVenture.App;
using AlgoVenture.Core;
using AlgoVenture.Features.Entry;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Audio;
using AlgoVenture.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Editor
{
    [InitializeOnLoad]
    public static class StarterProjectSetup
    {
        public const string Root = "Assets/_AlgoVenture";
        public const string BootstrapScene = Root + "/App/Scenes/00_Bootstrap.unity";
        public const string EntryScene = Root + "/Features/Entry/Scenes/01_Entry.unity";
        public const string MapScene = Root + "/Features/WorldMap/Scenes/02_WorldMap.unity";
        public const string LearningScene = Root + "/Features/Learning/Scenes/03_Learning.unity";
        private static UiTheme _theme;

        static StarterProjectSetup()
        {
            EditorApplication.playModeStateChanged += EnsurePlayModeStartScene;
        }

        private static void EnsurePlayModeStartScene(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode || EditorSceneManager.playModeStartScene) return;
            // Trình chạy PlayMode theo lô dùng scene khởi động riêng.
            if (Application.isBatchMode) return;

            var bootstrap = AssetDatabase.LoadAssetAtPath<SceneAsset>(BootstrapScene);
            if (bootstrap) EditorSceneManager.playModeStartScene = bootstrap;
        }

        [MenuItem("AlgoVenture/Setup/Create missing starter assets")]
        public static void CreateMissingAssets()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode before setup.");
            EnsureDirectory(Root + "/Shared/UI/Themes");
            EnsureDirectory(Root + "/Shared/Fonts/TMP");
            EnsureDirectory(Root + "/App/Config");
            if (!EnsureTmpResources()) return;
            _theme = AssetDatabase.LoadAssetAtPath<UiTheme>(Root + "/Shared/UI/Themes/Theme_Default.asset");
            if (!_theme)
            {
                _theme = ScriptableObject.CreateInstance<UiTheme>();
                _theme.bodyFont = CreateFont("Nunito-700", "Font_Nunito_Body");
                _theme.headingFont = CreateFont("Nunito-1000", "Font_Nunito_Heading");
                _theme.primaryButton = Sprite("Entry_Button_Primary_9Slice");
                _theme.secondaryButton = Sprite("Entry_Button_Secondary_9Slice");
                AssetDatabase.CreateAsset(_theme, Root + "/Shared/UI/Themes/Theme_Default.asset");
            }
            AppConfig config = AssetDatabase.LoadAssetAtPath<AppConfig>(Root + "/App/Config/AppConfig_Default.asset");
            if (!config)
            {
                config = ScriptableObject.CreateInstance<AppConfig>();
                AssetDatabase.CreateAsset(config, Root + "/App/Config/AppConfig_Default.asset");
            }
            CurriculumCatalog curriculum = CreateCurriculum();
            GameObject appRoot = Prefab(Root + "/App/Prefabs/PF_AppRoot.prefab", () => MakeAppRoot(config));
            GameObject entry = Prefab(Root + "/Features/Entry/Prefabs/PF_EntryScreen.prefab", MakeEntry);
            GameObject map = Prefab(Root + "/Features/WorldMap/Prefabs/PF_WorldMapScreen.prefab", () => MakeMap(curriculum));
            GameObject learning = Prefab(Root + "/Features/Learning/Prefabs/PF_LearningScreen.prefab", MakeLearning);
            Prefab(Root + "/Shared/UI/Prefabs/PF_PrimaryButton.prefab", () => Button(null, "PrimaryButton", "Tiếp tục").gameObject);
            Prefab(Root + "/Shared/UI/Prefabs/PF_TextInput.prefab", () => Input(null, "TextInput", "Nhập nội dung").transform.parent.gameObject);
            CreateScene(BootstrapScene, appRoot, false);
            CreateScene(EntryScene, entry, true);
            CreateScene(MapScene, map, true);
            CreateScene(LearningScene, learning, true);
            var paths = new[] { BootstrapScene, EntryScene, MapScene, LearningScene };
            var existing = EditorBuildSettings.scenes.Where(s => !paths.Contains(s.path));
            EditorBuildSettings.scenes = paths.Select(p => new EditorBuildSettingsScene(p, true)).Concat(existing).ToArray();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(BootstrapScene);
            EditorSettings.serializationMode = SerializationMode.ForceText;
            AssetDatabase.SaveAssets();
            ProjectValidation.ValidateAndWriteReport();
            Debug.Log("AlgoVenture starter is ready. Press Play; Bootstrap is the configured Play-mode start scene.");
        }

        private static bool EnsureTmpResources()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset")) return true;
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TMP_Text).Assembly);
            if (package == null) throw new InvalidOperationException("Cannot locate the installed TextMeshPro package.");
            string essentials = Path.Combine(package.resolvedPath, "Package Resources/TMP Essential Resources.unitypackage");
            // Unity 6.6 nhập tài nguyên bất đồng bộ. Cần đợi cấu hình TMP và shader sẵn sàng trước khi tạo phông chữ.
            AssetDatabase.importPackageCompleted -= OnTmpImported;
            AssetDatabase.importPackageCompleted += OnTmpImported;
            UnityEditor.AssetPackage.Package.Import(essentials, false);
            return false;
        }

        private static void OnTmpImported(string packageName)
        {
            AssetDatabase.importPackageCompleted -= OnTmpImported;
            EditorApplication.delayCall += CreateMissingAssets;
        }

        private static TMP_FontAsset CreateFont(string source, string name)
        {
            string path = Root + "/Shared/Fonts/TMP/" + name + ".asset";
            TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing) return existing;
            var font = AssetDatabase.LoadAssetAtPath<Font>(Root + "/Shared/Fonts/Source/" + source + ".ttf");
            if (!font) throw new InvalidOperationException("Missing font " + source);
            TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(font, 64, 7, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            if (!asset) throw new InvalidOperationException("Cannot create TMP font " + source);
            asset.name = name;
            // Chỉ nạp trước glyph cho nội dung giao diện đi kèm. Gameplay có thể bổ sung glyph lúc chạy.
            string corpus = File.ReadAllText("Documentation/AssetSources/Entry/UI_Text.csv") + "AlgoVenture Âm thanh Bật Tắt Sắp ra mắt Chọn một chủ đề Khu học tập";
            asset.TryAddCharacters(new string(corpus.Distinct().Where(c => !char.IsControl(c)).ToArray()), out string missing);
            AssetDatabase.CreateAsset(asset, path);
            if (asset.material) AssetDatabase.AddObjectToAsset(asset.material, asset);
            foreach (Texture2D texture in asset.atlasTextures) if (texture) AssetDatabase.AddObjectToAsset(texture, asset);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        [Serializable] private sealed class Seed { public SeedTopic[] topics; }
        [Serializable] private sealed class SeedTopic { public string id; public string title; public SeedLesson[] lessons; }
        [Serializable] private sealed class SeedLesson { public string id; public string title; public string mapLabel; public string branch; public string[] prerequisites; }

        private static CurriculumCatalog CreateCurriculum()
        {
            string path = Root + "/Features/WorldMap/Data/Curriculum_Main.asset";
            var existing = AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(path);
            if (existing) return existing;
            EnsureDirectory(Path.GetDirectoryName(path));
            var seed = JsonUtility.FromJson<Seed>(File.ReadAllText(Root + "/Features/WorldMap/Data/CurriculumSeed.json"));
            var result = ScriptableObject.CreateInstance<CurriculumCatalog>();
            result.topics = seed.topics.Select(t => new TopicDefinition { id = t.id, title = t.title,
                lessons = t.lessons.Select(l => new LessonDefinition { id = l.id, title = l.title, mapLabel = l.mapLabel, branch = l.branch, prerequisites = l.prerequisites,
                    hasPlayableContent = l.id is "linked-list" or LinkedTraversal.LessonId or LinkedTraversal.SearchLessonId or LinkedInsertion.LessonId
                        or LinkedInsertion.DeletionLessonId or LinkedReversal.LessonId
                        or "linear" or "binary" or "bubble" or "selection" or "insertion" or "merge" or "quick" or "matrix"
                        or "stack-push" or "stack-pop" or "stack-peek"
                        or "queue-enqueue" or "queue-dequeue" or "queue-peek"
                        || CollectionMixedExercise.Supports(l.id) || TreeLessonRound.TryGetLesson(l.id, out _)
                        || GraphLessonData.TryGetLesson(l.id, out _) || MatrixExercise.TryGetAlgorithm(l.id, out _) }).ToArray() }).ToArray();
            AssetDatabase.CreateAsset(result, path);
            return result;
        }

        private static GameObject MakeAppRoot(AppConfig config)
        {
            var root = new GameObject("AppRoot");
            var audioSource = root.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0;
            audioSource.volume = 1;
            var listener = new GameObject("Game Audio Listener");
            listener.transform.SetParent(root.transform, false);
            listener.AddComponent<AudioListener>();
            var sound = root.AddComponent<UiAudioService>();
            Assign(sound, "uiSource", audioSource);
            string[] fields = { "tap", "islandSelect", "locked", "uiOpen", "uiClose", "soundOn", "achievement" };
            string[] cues = { "tap", "island_select", "locked", "ui_open", "ui_close", "sound_on", "achievement" };
            for (int i = 0; i < fields.Length; i++)
                Assign(sound, fields[i], AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Shared/Audio/Clips/Map_SFX_" + cues[i] + ".wav"));
            var bootstrap = root.AddComponent<AppBootstrap>();
            Assign(bootstrap, "config", config);
            Assign(bootstrap, "audioService", sound);
            Assign(bootstrap, "achievementTheme", _theme);
            return root;
        }

        private static GameObject MakeEntry()
        {
            GameObject root = Rect("EntryScreen", null);
            var router = root.AddComponent<ScreenRouter>();
            var flow = root.AddComponent<EntryFlow>();
            UiScreen home = Screen(root.transform, "home"), guest = Screen(root.transform, "guest"), login = Screen(root.transform, "login"), register = Screen(root.transform, "register");
            AssignArray(router, "screens", new Object[] { home, guest, login, register });
            Assign(flow, "router", router);
            Transform homePanel = Panel(home.transform, "HomeContent", false).transform;
            Image logo = Picture(homePanel, "Logo", Sprite("Entry_Logo_Mobile_Home"), 300);
            logo.preserveAspect = true;
            Picture(homePanel, "Fox", Sprite("Entry_Fox_Mascot"), 590).preserveAspect = true;
            Assign(flow, "play", Button(homePanel, "Play", "Chơi ngay", 140));
            Assign(flow, "loginButton", Button(homePanel, "Login", "Đăng nhập", 112, false));
            Assign(flow, "registerButton", Button(homePanel, "Register", "Đăng ký", 112, false));
            Transform guestPanel = Panel(guest.transform, "GuestPanel").transform;
            Label(guestPanel, "Title", "Hồ sơ của bạn", 64, 100, true);
            Assign(flow, "guestBack", Button(guestPanel, "Back", "Quay lại", 80, false));
            Picture(guestPanel, "Fox", Sprite("Entry_Fox_Happy"), 400).preserveAspect = true;
            TMP_InputField guestInput = Field(guestPanel, "GuestName", "Tên hiển thị", "Bạn muốn được gọi là gì?");
            guestInput.characterLimit = 24;
            Assign(flow, "guestName", guestInput);
            Assign(flow, "guestMessage", Label(guestPanel, "Message", "", 32, 92));
            Assign(flow, "guestContinue", Button(guestPanel, "Continue", "Vào game", 128));
            Assign(flow, "login", MakeAuthForm(login.transform, false));
            Assign(flow, "register", MakeAuthForm(register.transform, true));
            home.SetVisible(true); guest.SetVisible(false); login.SetVisible(false); register.SetVisible(false);
            return root;
        }

        private static AuthFormView MakeAuthForm(Transform parent, bool register)
        {
            GameObject panel = Panel(parent, register ? "RegisterPanel" : "LoginPanel");
            var view = panel.AddComponent<AuthFormView>();
            Label(panel.transform, "Title", register ? "Tạo tài khoản" : "Chào mừng trở lại!", 60, 105, true);
            Assign(view, "back", Button(panel.transform, "Back", "Về trang chủ", 76, false));
            if (register)
            {
                TMP_InputField name = Field(panel.transform, "FullName", "Họ và tên", "Nhập tên của bạn");
                name.characterLimit = 100; Assign(view, "fullName", name);
            }
            TMP_InputField email = Field(panel.transform, "Email", "Email", "ban@example.com");
            email.contentType = TMP_InputField.ContentType.EmailAddress; email.characterLimit = 254;
            Assign(view, "email", email);
            TMP_InputField password = Field(panel.transform, "Password", "Mật khẩu", "Nhập mật khẩu");
            password.contentType = TMP_InputField.ContentType.Password; password.characterLimit = register ? 72 : 100;
            Assign(view, "password", password);
            if (register)
            {
                TMP_InputField confirm = Field(panel.transform, "Confirm", "Xác nhận mật khẩu", "Nhập lại mật khẩu");
                confirm.contentType = TMP_InputField.ContentType.Password; confirm.characterLimit = 72; Assign(view, "confirmation", confirm);
            }
            Assign(view, "message", Label(panel.transform, "Message", "", 32, 112));
            Button submit = Button(panel.transform, "Submit", register ? "Tạo tài khoản" : "Đăng nhập", 128);
            Assign(view, "submit", submit); Assign(view, "submitLabel", submit.GetComponentInChildren<TMP_Text>());
            Assign(view, "switchMode", Button(panel.transform, "SwitchMode", register ? "Đã có tài khoản? Đăng nhập" : "Chưa có tài khoản? Đăng ký", 85, false));
            return view;
        }

        private static GameObject MakeMap(CurriculumCatalog curriculum)
        {
            GameObject root = Rect("WorldMapScreen", null);
            var flow = root.AddComponent<WorldMapFlow>();
            Transform panel = Panel(root.transform, "MapPanel").transform;
            Label(panel, "Title", "Bản đồ học tập", 64, 100, true);
            Assign(flow, "profile", Label(panel, "Profile", "", 34, 68));
            var buttons = new List<Object>();
            foreach (TopicDefinition topic in curriculum.topics)
                buttons.Add(Button(panel, "Topic_" + topic.id, topic.title, 96, false));
            AssignArray(flow, "topicButtons", buttons.ToArray());
            TMP_Text details = Label(panel, "TopicDetails", "", 32, 440);
            details.alignment = TextAlignmentOptions.TopLeft;
            Assign(flow, "details", details);
            Assign(flow, "home", Button(panel, "Home", "Về trang chủ", 112));
            Assign(flow, "catalog", curriculum);
            return root;
        }

        private static GameObject MakeLearning()
        {
            GameObject root = Rect("LearningScreen", null);
            var flow = root.AddComponent<LearningSceneEntry>();
            Transform panel = Panel(root.transform, "LearningPanel").transform;
            Label(panel, "Title", "Khu học tập", 64, 120, true);
            Label(panel, "Message", "Nội dung bài học đang được chuẩn bị.", 42, 200);
            Assign(flow, "backToMap", Button(panel, "Back", "Về bản đồ", 128));
            ConfigureBubbleArtwork(flow);
            return root;
        }

        public static void ConfigureBubbleArtwork(LearningSceneEntry flow)
        {
            Assign(flow, "bubbleHeading", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Root + "/Shared/Fonts/TMP/Font_Nunito_Heading.asset"));
            Assign(flow, "bubbleBody", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Root + "/Shared/Fonts/TMP/Font_Nunito_Body.asset"));
            Assign(flow, "bubbleFoxHappy", AssetDatabase.LoadAssetAtPath<Sprite>(Root + "/Features/Entry/Art/Sprites/Entry_Fox_Happy.png"));
            Assign(flow, "bubbleFoxEncouraging", AssetDatabase.LoadAssetAtPath<Sprite>(Root + "/Features/Learning/Resources/Bubble/fox-encouraging.png"));
        }

        private static GameObject Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent) go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return go;
        }

        private static UiScreen Screen(Transform parent, string id)
        {
            var go = Rect("Screen_" + id, parent);
            var screen = go.AddComponent<UiScreen>();
            var serialized = new SerializedObject(screen); serialized.FindProperty("screenId").stringValue = id; serialized.ApplyModifiedPropertiesWithoutUndo();
            return screen;
        }

        private static GameObject Panel(Transform parent, string name, bool background = true)
        {
            GameObject go = Rect(name, parent);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(900, 0);
            go.AddComponent<ResponsivePanelWidth>();
            if (background)
            {
                var image = go.AddComponent<Image>(); image.sprite = _theme.secondaryButton;
                image.type = Image.Type.Sliced; image.pixelsPerUnitMultiplier = 2;
            }
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(48, 48, 44, 44); layout.spacing = 14;
            layout.childAlignment = TextAnchor.UpperCenter; layout.childControlWidth = true; layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            go.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return go;
        }

        private static void Size(GameObject go, float height)
        {
            var layout = go.AddComponent<LayoutElement>(); layout.minHeight = height; layout.preferredHeight = height;
        }

        private static TMP_Text Label(Transform parent, string name, string text, float size, float height, bool heading = false)
        {
            GameObject go = Rect(name, parent);
            Size(go, height);
            var label = go.AddComponent<TextMeshProUGUI>();
            label.font = heading ? _theme.headingFont : _theme.bodyFont;
            label.text = text; label.fontSize = size; label.color = _theme.ink;
            label.enableAutoSizing = true; label.fontSizeMin = size * 0.7f; label.fontSizeMax = size;
            label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        private static Image Picture(Transform parent, string name, Sprite sprite, float height)
        {
            GameObject go = Rect(name, parent); Size(go, height);
            var image = go.AddComponent<Image>(); image.sprite = sprite; image.raycastTarget = false;
            return image;
        }

        private static Button Button(Transform parent, string name, string text, float height = 120, bool primary = true)
        {
            GameObject go = Rect(name, parent); Size(go, height);
            var rect = (RectTransform)go.transform;
            if (!parent) rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(800, height);
            var image = go.AddComponent<Image>(); image.sprite = primary ? _theme.primaryButton : _theme.secondaryButton;
            image.type = Image.Type.Sliced; image.pixelsPerUnitMultiplier = 2;
            var button = go.AddComponent<Button>(); button.targetGraphic = image;
            var colors = button.colors; colors.normalColor = Color.white; colors.highlightedColor = new Color(1.05f, 1.05f, 1.05f); colors.pressedColor = new Color(.96f, .96f, .96f); colors.disabledColor = new Color(1, 1, 1, .65f); colors.fadeDuration = .08f; button.colors = colors;
            go.AddComponent<ButtonFeedback>();
            TMP_Text label = Label(go.transform, "Label", text, 44, height, true);
            Object.DestroyImmediate(label.GetComponent<LayoutElement>());
            var labelRect = (RectTransform)label.transform; labelRect.offsetMin = new Vector2(24, 12); labelRect.offsetMax = new Vector2(-24, -12);
            return button;
        }

        private static TMP_InputField Field(Transform parent, string id, string label, string placeholder)
        {
            GameObject row = Rect(id + "Field", parent); Size(row, 150);
            TMP_Text title = Label(row.transform, "Label", label, 32, 42, true);
            Object.DestroyImmediate(title.GetComponent<LayoutElement>());
            var titleRect = (RectTransform)title.transform; titleRect.anchorMin = new Vector2(0, 1); titleRect.anchorMax = Vector2.one; titleRect.pivot = new Vector2(.5f, 1); titleRect.anchoredPosition = Vector2.zero; titleRect.sizeDelta = new Vector2(0, 42);
            title.alignment = TextAlignmentOptions.Left;
            TMP_InputField input = Input(row.transform, id, placeholder);
            var inputRect = (RectTransform)input.transform; inputRect.anchorMin = Vector2.zero; inputRect.anchorMax = new Vector2(1, 0); inputRect.pivot = new Vector2(.5f, 0); inputRect.anchoredPosition = Vector2.zero; inputRect.sizeDelta = new Vector2(0, 100);
            return input;
        }

        private static TMP_InputField Input(Transform parent, string id, string placeholder)
        {
            // Prefab ô nhập liệu độc lập cần đối tượng cha để giữ cấu trúc nhãn và viewport có thể chỉnh sửa trong Editor.
            if (!parent) { GameObject wrapper = Rect(id + "Field", null); var wrapperRect = wrapper.GetComponent<RectTransform>(); wrapperRect.anchorMin = wrapperRect.anchorMax = new Vector2(.5f, .5f); wrapperRect.sizeDelta = new Vector2(800, 150); parent = wrapper.transform; }
            GameObject go = Rect(id, parent);
            var image = go.AddComponent<Image>(); image.sprite = _theme.secondaryButton; image.type = Image.Type.Sliced; image.pixelsPerUnitMultiplier = 2; image.color = new Color(1.08f, 1.06f, 1.02f);
            var input = go.AddComponent<TMP_InputField>(); input.targetGraphic = image;
            GameObject viewport = Rect("TextArea", go.transform); viewport.GetComponent<RectTransform>().offsetMin = new Vector2(28, 12); viewport.GetComponent<RectTransform>().offsetMax = new Vector2(-28, -12); viewport.AddComponent<RectMask2D>();
            TMP_Text text = Label(viewport.transform, "Text", "", 44, 0); Object.DestroyImmediate(text.GetComponent<LayoutElement>()); text.alignment = TextAlignmentOptions.MidlineLeft;
            TMP_Text hint = Label(viewport.transform, "Placeholder", placeholder, 36, 0); Object.DestroyImmediate(hint.GetComponent<LayoutElement>()); hint.alignment = TextAlignmentOptions.MidlineLeft; hint.color = new Color32(112, 96, 128, 255);
            input.textViewport = (RectTransform)viewport.transform; input.textComponent = (TextMeshProUGUI)text; input.placeholder = hint; input.lineType = TMP_InputField.LineType.SingleLine; input.richText = false; input.characterLimit = 100;
            return input;
        }

        private static void CreateScene(string path, GameObject prefab, bool ui)
        {
            if (File.Exists(path)) return;
            EnsureDirectory(Path.GetDirectoryName(path));
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                if (ui)
                {
                    var camera = new GameObject("UICamera").AddComponent<Camera>();
                    camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = _theme.background; camera.orthographic = true; camera.cullingMask = 0;
                    var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                    canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                    var scaler = canvasGo.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1080, 1920); scaler.matchWidthOrHeight = 1;
                    GameObject background = Rect("Background", canvasGo.transform); var fill = background.AddComponent<Image>(); fill.color = _theme.background; fill.raycastTarget = false;
                    GameObject safe = Rect("SafeArea", canvasGo.transform); safe.AddComponent<AlgoVenture.UI.SafeArea>();
                    GameObject content = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene); content.transform.SetParent(safe.transform, false);
                    new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                }
                else PrefabUtility.InstantiatePrefab(prefab, scene);
                if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException("Cannot save scene " + path);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static GameObject Prefab(string path, Func<GameObject> factory)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing) return existing;
            EnsureDirectory(Path.GetDirectoryName(path));
            Scene previous = SceneManager.GetActiveScene();
            Scene preview = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(preview);
            GameObject root = null;
            try { root = factory(); return PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally
            {
                if (root) Object.DestroyImmediate(root);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(preview, true);
            }
        }

        private static Sprite Sprite(string id) => AssetDatabase.LoadAssetAtPath<Sprite>(Root + "/Features/Entry/Art/Sprites/" + id + ".png");
        private static void EnsureDirectory(string path) { Directory.CreateDirectory(path); AssetDatabase.Refresh(); }
        private static void Assign(Object target, string property, Object value)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty field = serialized.FindProperty(property);
            if (field == null) throw new InvalidOperationException(target.GetType().Name + "." + property + " is missing.");
            field.objectReferenceValue = value; serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void AssignArray(Object target, string property, Object[] values)
        {
            var serialized = new SerializedObject(target); SerializedProperty field = serialized.FindProperty(property); field.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) field.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
