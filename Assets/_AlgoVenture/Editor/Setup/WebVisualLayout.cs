using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AlgoVenture.Features.Entry;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Editor
{
    /// <summary>Đổi kiểu hiển thị cho các đối tượng prefab hiện có và giữ nguyên tham chiếu đã lưu của luồng điều khiển.</summary>
    public static class WebVisualLayout
    {
        private const string Root = "Assets/_AlgoVenture/";
        private static readonly Color Ink = new Color32(36, 26, 53, 255);
        [Serializable] private sealed class Manifest { public Record[] assets; }
        [Serializable] private sealed class Record { public string id; public float[] contentRect; }
        private static HashSet<string> _padded;
        private static bool Padded(string name)
        {
            if (name.Contains("_Trunk") || name.Contains("_Fork")) return false;
            if (_padded == null)
            {
                _padded = new HashSet<string>();
                foreach (string feature in new[] { "Entry", "WorldMap" })
                    foreach (Record record in JsonUtility.FromJson<Manifest>(File.ReadAllText("Documentation/AssetSources/"+feature+"/AssetManifest.json")).assets)
                        if (record.contentRect != null && record.contentRect.Length == 4) _padded.Add(record.id);
            }
            return _padded.Contains(name);
        }
        private static TMP_FontAsset Body => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Root + "Shared/Fonts/TMP/Font_Nunito_Body.asset");
        private static TMP_FontAsset Heading => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Root + "Shared/Fonts/TMP/Font_Nunito_Heading.asset");

        [MenuItem("AlgoVenture/Design/Apply web layout to Entry and Map")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play before editing assets.");
            var dirty = Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
                .Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt).Any(s => s.isDirty);
            if (dirty) throw new InvalidOperationException("Save the open scene changes before applying the web layout.");
            UpdatePrefab("Features/Entry/Prefabs/PF_EntryScreen.prefab", Entry);
            UpdatePrefab("Features/WorldMap/Prefabs/PF_WorldMapScreen.prefab", Map);
            ConfigureScene(StarterProjectSetup.EntryScene);
            ConfigureScene(StarterProjectSetup.MapScene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(StarterProjectSetup.BootstrapScene);
            EditorSceneManager.OpenScene(StarterProjectSetup.EntryScene);
            Selection.activeGameObject = Object.FindAnyObjectByType<Canvas>().gameObject;
            if (SceneView.lastActiveSceneView)
            {
                var canvasRect = (RectTransform)Selection.activeGameObject.transform;
                var view = SceneView.lastActiveSceneView;
                view.in2DMode = true;
                view.LookAt(canvasRect.position, Quaternion.identity, canvasRect.rect.height * canvasRect.lossyScale.y * .6f, true, true);
            }
            Debug.Log("Applied web artwork/layout to existing Entry and WorldMap prefabs. Home is visible in the Entry Scene view.");
        }

        private static void UpdatePrefab(string path, Action<GameObject> edit)
        {
            path = Root + path;
            string backup = "_Artifacts/WebParity/Before/" + Path.GetFileName(path);
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            if (!File.Exists(backup)) File.Copy(path, backup);
            GameObject prefab = PrefabUtility.LoadPrefabContents(path);
            try { edit(prefab); PrefabUtility.SaveAsPrefabAsset(prefab, path); }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
        }

        private static void ConfigureScene(string path)
        {
            string backup = "_Artifacts/WebParity/Before/" + Path.GetFileName(path);
            if (!File.Exists(backup)) File.Copy(path, backup);
            var scene = EditorSceneManager.OpenScene(path);
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (CanvasScaler scaler in root.GetComponentsInChildren<CanvasScaler>(true))
                {
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1536, 864);
                    scaler.matchWidthOrHeight = .5f;
                }
            }
            EditorSceneManager.SaveScene(scene);
        }

        private static void Entry(GameObject root)
        {
            Image world = Art(root.transform, "WorldOverlay", "Entry_World_Overlay");
            Stretch(world.transform, 0, 0, 0, 0);
            world.preserveAspect = false;
            var aspect = Get<AspectRatioFitter>(world.gameObject);
            aspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            aspect.aspectRatio = 1180f / 720;
            world.transform.SetAsFirstSibling();
            Transform home = root.transform.Find("Screen_home/HomeContent");
            CleanPanel(home);
            ReferenceStage stage = Get<ReferenceStage>(home.gameObject);
            Transform logo = home.Find("Logo");
            SetArt(logo, "Entry_Logo_Desktop");
            logo.localEulerAngles = new Vector3(0, 0, 3);
            Transform character = Rect(home, "CharacterScene");
            Transform fox = home.Find("Fox");
            if (!fox) fox = character.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "Fox");
            Character(character, fox, false);
            Transform actions = Rect(home, "WelcomeActions");
            Move(home, actions, "Play"); Move(home, actions, "Login"); Move(home, actions, "Register");
            Transform play = actions.Find("Play"), login = actions.Find("Login"), register = actions.Find("Register");
            StyleButton(play, "Play now", "Entry_Button_Play_Normal", 29);
            StyleButton(login, "Log in", "Entry_Button_Secondary_Normal", 15);
            StyleButton(register, "Sign up", "Entry_Button_Secondary_Normal", 15);
            AnchorBox(play, new Vector2(0, 1), new Vector2(1, 1), 0, 0, 0, 77);
            AnchorBox(login, new Vector2(0, 1), new Vector2(.5f, 1), 0, 92, -6, 50);
            AnchorBox(register, new Vector2(.5f, 1), new Vector2(1, 1), 6, 92, -6, 50);
            ButtonIcon(play, "Entry_Icon_Play_30", 30, -79);
            ButtonIcon(login, "Entry_Icon_UserRound_20", 20, -53);
            ButtonIcon(register, "Entry_Icon_ShieldCheck_20", 20, -56);
            stage.placements = new[] {
                Place(logo, new Rect(100,108,430,165), new Rect(30,77,330,126)),
                Place(character, new Rect(595,140,520,390), new Rect(44,208,302,227)),
                Place(actions, new Rect(105,365,420,142), new Rect(25,470,340,142)) };
            foreach (string id in new[] { "login", "register", "guest" }) Form(root.transform.Find("Screen_" + id), id);
            foreach (UiScreen screen in root.GetComponentsInChildren<UiScreen>(true)) screen.SetVisible(screen.Id == "home");
            stage.Refresh();
        }

        private static void Form(Transform screen, string id)
        {
            if (id == "guest")
            {
                GuestForm(screen);
                return;
            }

            bool register = id == "register";
            string panelName = register ? "RegisterPanel" : "LoginPanel";
            Transform panel = screen.GetComponentsInChildren<RectTransform>(true).First(t => t.name == panelName);
            CleanPanel(panel);
            SetArt(panel, register ? "Entry_Panel_Register" : "Entry_Panel_Login", false);
            var panelImage = panel.GetComponent<Image>();
            panelImage.type = Image.Type.Sliced;
            panelImage.pixelsPerUnitMultiplier = 2;
            Transform stageRoot = Rect(screen, "FormStage");
            panel.SetParent(stageRoot, false);
            ReferenceStage stage = Get<ReferenceStage>(stageRoot.gameObject);
            Image logo = Art(stageRoot, "BrandLogo", "Entry_Logo_Desktop_Form");
            logo.transform.localEulerAngles = new Vector3(0, 0, 3);
            Transform character = Rect(stageRoot, "CharacterScene");
            Character(character, null, true);
            Image portraitLogo = Art(stageRoot, "PortraitBrandLogo", "Entry_Logo_Desktop_Form");
            portraitLogo.transform.localEulerAngles = logo.transform.localEulerAngles;
            portraitLogo.preserveAspect = true;
            float height = register ? 575 : 367;
            var panelPlacement = Place(panel, new Rect(640, register ? 94 : 40, 450, height),
                new Rect(20, register ? 150 : 136, 350, height));
            panelPlacement.fitPreferredHeight = true;
            panelPlacement.centerVertically = !register;
            stage.placements = new[] {
                Place(logo.transform, new Rect(70,115,440,165), new Rect(), true),
                Place(portraitLogo.transform, new Rect(), new Rect(51, 18, 288, 101)),
                Place(character, new Rect(77,320,416,312), new Rect(), true),
                panelPlacement };
            Transform title = panel.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "Title");
            Text(title, register ? "Create account" : "Welcome back!", 25, true);
            Transform heading = Art(panel, "HeadingPlate", "Entry_Panel_Heading").transform;
            Horizontal(heading, 18, 18, -25, 68);
            heading.localEulerAngles = new Vector3(0, 0, 1);
            title.SetParent(heading, false); Stretch(title, 12, 12, 10, 15);
            Transform back = panel.Find("Back");
            TransparentButton(back, ""); Box(back, 27, 46, 58, 36);
            Box(Art(back, "Arrow", "Entry_Icon_ArrowLeft_17").transform, 7, 8, 17, 17);
            Box(Art(back, "Home", "Entry_Icon_House_22").transform, 29, 5, 22, 22);
            {
                if (register)
                {
                    Transform notice = Art(panel, "Notice", "Entry_Message_Notice").transform;
                    Horizontal(notice, 27, 27, 91, 46);
                    TMP_Text noticeText = Label(notice, "NoticeText", "Log in or create an account to open more features. Progress is still saved on this machine.", 11);
                    Stretch(noticeText.transform, 10, 10, 6, 6); noticeText.alignment = TextAlignmentOptions.MidlineLeft;
                }
                else if (panel.Find("Notice") is { } loginNotice)
                {
                    Object.DestroyImmediate(loginNotice.gameObject);
                }
                float top = register ? 149 : 91;
                if (register) { Field(panel.Find("FullNameField"), "Full name", "Your name", "Entry_Icon_UserRound_19", top); top += 76; }
                Field(panel.Find("EmailField"), "Email", "you@example.com", "Entry_Icon_Mail_19", top);
                Field(panel.Find("PasswordField"), "Password", "Enter password", "Entry_Icon_LockKeyhole_19", top + 78);
                float lastField = top + (register ? 156 : 78);
                if (register)
                    Field(panel.Find("ConfirmField"), "Confirm password", "Repeat password", "Entry_Icon_ShieldCheck_19", lastField);
                float fieldsBottom = lastField + 68;
                float submitTop = fieldsBottom + (register ? 12 : 16);
                Transform submit = panel.Find("Submit");
                Horizontal(submit, 27, 27, submitTop, 50);
                StyleButton(submit, register ? "Sign up" : "Log in", "Entry_Button_Submit", 17);
                ButtonIcon(submit, "Entry_Icon_ArrowRight_21", 21, 51, false);
                Transform spinner = Art(submit, "Spinner", "Entry_Loading_Spinner").transform;
                Center(spinner, 0, 2, 18, 18);
                spinner.gameObject.SetActive(false);
                Image errorImage = Art(panel, "ErrorBox", "Entry_Message_Error");
                errorImage.type = Image.Type.Sliced;
                errorImage.pixelsPerUnitMultiplier = 2;
                Transform errorBox = errorImage.transform;
                Horizontal(errorBox, 27, 27, fieldsBottom + 9, 30);
                Transform message = panel.Find("Message") ?? errorBox.Find("Message");
                message.SetParent(errorBox, false);
                Stretch(message, 10, 10, 6, 6);
                Text(message, "", 11);
                TMP_Text errorText = message.GetComponent<TMP_Text>();
                errorText.color = new Color32(160, 45, 70, 255);
                errorText.alignment = TextAlignmentOptions.MidlineLeft;
                errorBox.gameObject.SetActive(false);
                Transform change = panel.Find("SwitchMode");
                TransparentButton(change, register ? "Already a member?  <b>Log in</b>" : "New here?  <b>Sign up</b>");
                Horizontal(change, 27, 27, submitTop + 62, 32); Text(change.Find("Label"), null, 12);
                var layout = Get<LayoutElement>(panel.gameObject);
                layout.preferredHeight = height;
                var view = panel.GetComponent<AuthFormView>();
                Assign(view, "formStage", stage);
                Assign(view, "errorBox", errorBox);
                Assign(view, "submitArrow", submit.Find("Icon"));
                Assign(view, "spinner", spinner);
            }
            stage.Refresh();
        }

        private static void GuestForm(Transform screen)
        {
            Transform stageRoot = Rect(screen, "FormStage");
            Transform panel = stageRoot.Find("GuestPanel") ??
                screen.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "GuestPanel");
            CleanPanel(panel);
            panel.SetParent(stageRoot, false);
            SetArt(panel, "Entry_Panel_Login", false);
            var panelImage = panel.GetComponent<Image>();
            panelImage.type = Image.Type.Sliced;
            panelImage.pixelsPerUnitMultiplier = 2;

            var stage = Get<ReferenceStage>(stageRoot.gameObject);
            stage.portraitSize = new Vector2(390, 452);
            stage.compactPortraitHeight = 290;
            Image logo = Art(stageRoot, "BrandLogo", "Entry_Logo_Desktop_Form");
            logo.transform.localEulerAngles = new Vector3(0, 0, 3);
            Transform character = Rect(stageRoot, "CharacterScene");
            Character(character, null, true);
            Image portraitLogo = Art(stageRoot, "PortraitBrandLogo", "Entry_Logo_Desktop_Form");
            portraitLogo.preserveAspect = true;
            portraitLogo.transform.localEulerAngles = Vector3.zero;

            Transform title = panel.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "Title");
            Transform heading = Art(panel, "HeadingPlate", "Entry_Panel_Heading").transform;
            Horizontal(heading, 16, 16, -20, 60);
            heading.localEulerAngles = Vector3.zero;
            Text(title, "Your profile", 25, true);
            title.SetParent(heading, false);
            Stretch(title, 16, 16, 8, 12);

            Transform back = panel.Find("Back");
            TransparentButton(back, "Trở về");
            Box(back, 18, 40, 120, 44);
            Transform backLabel = back.Find("Label");
            Text(backLabel, "Trở về", 15, true);
            Stretch(backLabel, 32, 0, 0, 0);
            backLabel.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.MidlineLeft;
            Box(Art(back, "Arrow", "Entry_Icon_ArrowLeft_17").transform, 8, 14, 17, 17);
            if (back.Find("Home") is { } home) Object.DestroyImmediate(home.gameObject);

            Transform field = panel.Find("GuestNameField");
            Field(field, "Display name", "What should we call you?", "Entry_Icon_UserRound_19", 85);
            Transform nameLabel = field.Find("Label");
            Text(nameLabel, "Display name", 15, true);
            Horizontal(nameLabel, 0, 0, 0, 23);
            nameLabel.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.MidlineLeft;
            var input = field.GetComponentInChildren<TMP_InputField>(true);
            Horizontal(input.transform, 0, 0, 24, 48);
            input.textComponent.fontSize = 18;
            ((TMP_Text)input.placeholder).fontSize = 15;
            input.shouldHideMobileInput = true;

            Transform message = panel.Find("Message");
            Horizontal(message, 27, 27, 160, 42);
            Text(message, "", 15);
            TMP_Text error = message.GetComponent<TMP_Text>();
            error.color = new Color32(126, 33, 62, 255);
            error.alignment = TextAlignmentOptions.TopLeft;

            Transform submit = panel.Find("Continue");
            Horizontal(submit, 27, 27, 202, 50);
            StyleButton(submit, "Enter game", "Entry_Button_Submit", 18);

            Transform guestFox = stageRoot.Find("Fox") ?? panel.Find("Fox");
            if (guestFox) Object.DestroyImmediate(guestFox.gameObject);
            var panelPlacement = Place(panel, new Rect(646, 222, 432, 273), new Rect(16, 171, 358, 273));
            panelPlacement.compactPortrait = new Rect(16, 15, 358, 273);
            var portraitLogoPlacement = Place(portraitLogo.transform, new Rect(), new Rect(60, 36, 270, 102));
            portraitLogoPlacement.hideInLandscape = true;
            stage.placements = new[] {
                Place(logo.transform, new Rect(70, 115, 440, 165), new Rect(), true),
                Place(character, new Rect(77, 320, 416, 312), new Rect(), true),
                portraitLogoPlacement, panelPlacement
            };
            Get<GuestEntryKeyboard>(stageRoot.gameObject);
            stage.Refresh(force: true);
        }

        private static void Field(Transform row, string title, string placeholder, string icon, float y)
        {
            Horizontal(row, 27, 27, y, 68);
            Transform label = row.Find("Label"); Text(label, title, 12, true); Horizontal(label, 0, 0, 0, 17);
            label.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Left;
            TMP_InputField input = row.GetComponentInChildren<TMP_InputField>(true);
            Horizontal(input.transform, 0, 0, 21, 46);
            Image image = input.GetComponent<Image>(); image.sprite = Sprite("Entry_Input_Normal"); image.type = Image.Type.Sliced; image.color = Color.white; image.pixelsPerUnitMultiplier = 2;
            input.text = ""; input.textComponent.font = Body; input.textComponent.fontSize = 16; input.textComponent.enableAutoSizing = false;
            TMP_Text hint = (TMP_Text)input.placeholder; hint.text = placeholder; hint.font = Body; hint.fontSize = 12; hint.enableAutoSizing = false;
            Stretch(input.textViewport, 40, icon.Contains("Lock") || icon.Contains("Shield") ? 44 : 12, 5, 5);
            Stretch(input.textComponent.transform, 0, 0, 0, 0); Stretch(hint.transform, 0, 0, 0, 0);
            Box(Art(input.transform, "FieldIcon", icon).transform, 13, 13, 19, 19);
            if (input.contentType == TMP_InputField.ContentType.Password)
            {
                Transform eye = Rect(input.transform, "ShowPassword"); AnchorBox(eye, Vector2.one, Vector2.one, -44, 2, 44, 42);
                TransparentButton(eye, "");
                Image eyeIcon = Art(eye, "Eye", "Entry_Icon_Eye_19"); Box(eyeIcon.transform, 12, 11, 19, 19);
                PasswordVisibility visibility = Get<PasswordVisibility>(eye.gameObject);
                visibility.input = input; visibility.icon = eyeIcon; visibility.showIcon = Sprite("Entry_Icon_Eye_19"); visibility.hideIcon = Sprite("Entry_Icon_EyeOff_19");
            }
        }

        private static void Character(Transform wrapper, Transform existingFox, bool form)
        {
            Transform art = Rect(wrapper, "Art");
            ReferenceStage fit = Get<ReferenceStage>(art.gameObject); fit.landscapeSize = fit.portraitSize = new Vector2(520,390);
            Image ring = Art(art, "OrbitRing", "Entry_Orbit_Desktop");
            Box(ring.transform, 35, 20, 450, 290);
            ring.transform.localEulerAngles = new Vector3(0,0,12);
            Box(Art(art, "Island", "Entry_Island").transform, 5, 263, 510, 165);
            Box(Art(art, "PlanetBehind", form ? "Entry_Planet_Graph" : "Entry_Planet_Bubble").transform, 135, -48, 138, 138);
            string foxSprite = form ? "Entry_Fox_Happy" : "Entry_Fox_Mascot";
            Transform fox = existingFox ? existingFox : Art(art,"Fox",foxSprite).transform;
            fox.SetParent(art, false); SetArt(fox, foxSprite); Box(fox,115,12,285,310);
            Box(Art(art, "PlanetLeft", form ? "Entry_Planet_Tree" : "Entry_Planet_Graph").transform, -10,225,138,138);
            Box(Art(art, "PlanetRight", form ? "Entry_Planet_Bubble" : "Entry_Planet_Tree").transform, 370,160,138,138);
            Box(Art(art, "SparkLarge", "Entry_Spark_Large").transform, 10,0,42,44);
            Box(Art(art, "SparkSmall", "Entry_Spark_Small").transform, 485,295,30,31);
            var orbit = Get<EntryOrbit>(art.gameObject);
            Assign(orbit, "stage", wrapper.parent);
            Assign(orbit, "fox", fox);
            Assign(orbit, "ring", ring);
            Assign(orbit, "portraitRing", Sprite("Entry_Orbit_Mobile"));
            Assign(orbit, "bubble", art.Find(form ? "PlanetRight" : "PlanetBehind"));
            Assign(orbit, "tree", art.Find(form ? "PlanetLeft" : "PlanetRight"));
            Assign(orbit, "graph", art.Find(form ? "PlanetBehind" : "PlanetLeft"));
        }

        private static void Map(GameObject root)
        {
            Transform panel = root.transform.Find("MapPanel"); CleanPanel(panel);
            Image oldPanel = panel.GetComponent<Image>(); if (oldPanel) Object.DestroyImmediate(oldPanel);
            ReferenceStage stage = Get<ReferenceStage>(panel.gameObject); stage.landscapeSize = new Vector2(1536,720); stage.portraitSize = new Vector2(390,900); stage.fillHeight = true;
            Transform header = Rect(panel, "Header");
            Transform journey = panel.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t=>t.name=="Journey") ?? Rect(panel,"Journey");
            var layout = new List<ReferenceStage.Placement> { Place(header,new Rect(0,0,1536,100),new Rect(0,0,390,220)) };
            var journeyLayout = new List<ReferenceStage.Placement>();
            // Hành trình vẫn nằm giữa theo chiều dọc khi chiều cao viewport thay đổi.
            var journeyRect = (RectTransform)journey; journeyRect.anchorMin = journeyRect.anchorMax = journeyRect.pivot = new Vector2(.5f,.5f); journeyRect.sizeDelta = new Vector2(1536,430); journeyRect.anchoredPosition = Vector2.zero;
            Transform title = panel.Find("Title") ?? header.Find("Title"); title.SetParent(header,false); Text(title,"Learning Map",27,true); Box(title,82,26,300,42); title.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Left;
            layout.Add(Place(title,new Rect(82,26,300,42),new Rect(64,18,200,32)));
            Transform home = panel.Find("Home") ?? header.Find("Home"); home.SetParent(header,false); StyleButton(home,"","Map_Header_Home_Logo_Frame",15); Box(home,18,18,48,52);
            layout.Add(Place(home,new Rect(18,18,48,52),new Rect(14,14,38,42)));
            Art(home,"FoxLogo","Map_Header_Logo_Original");
            string[] names={"Extra practice","Sandbox","Leaderboard","Classroom"}; string[] icons={"Book","Sandbox","Leaderboard","Book"};
            float[] xs={558,740,876,1050}; float[] widths={164,118,158,142};
            var nav = new List<Button>();
            for(int i=0;i<names.Length;i++)
            {
                Transform button=Rect(header,"Nav"+i); StyleButton(button,names[i],"Map_Header_Button_Yellow",15); Box(button,xs[i],18,widths[i],54);
                ButtonIcon(button,"Map_Icon_Header_"+icons[i],23,-widths[i]/2+25);
                nav.Add(button.GetComponent<Button>());
                var placement = Place(button,new Rect(xs[i],18,widths[i],54),new Rect(i%2==0?14:200,i<2?72:130,176,48));
                placement.preserveVisibility = true;
                layout.Add(placement);
            }
            Transform profile=panel.Find("Profile") ?? header.Find("Profile"); profile.SetParent(header,false); Text(profile,"0 / 34 lessons",15); Box(profile,1280,21,160,28);
            layout.Add(Place(profile,new Rect(1280,21,160,28),new Rect(14,188,146,24)));
            Image track=Art(header,"ProgressTrack","Map_Header_Progress_Track"); Box(track.transform,1280,54,164,10); track.preserveAspect=false;
            layout.Add(Place(track.transform,new Rect(1280,54,164,10),new Rect(168,195,208,9)));
            Image fill = Art(track.transform, "ProgressFill", "Map_Header_Progress_Track");
            Stretch(fill.transform, 0, 0, 0, 0);
            fill.material = AssetDatabase.LoadAssetAtPath<Material>(Root + "Features/WorldMap/Art/MapHeaderProgressFill.mat");
            fill.color = new Color32(60, 207, 133, 255);
            fill.type = Image.Type.Filled;
            fill.preserveAspect = false;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillAmount = 0;
            Transform avatar=Art(header,"AvatarFrame","Map_Header_Avatar_Frame").transform; Box(avatar,1208,14,62,62);
            layout.Add(Place(avatar,new Rect(1208,14,62,62),new Rect(276,14,44,44)));
            Art(avatar,"AvatarInner","Map_Header_Avatar_Inner");
            Art(avatar,"FoxAvatar","Entry_Fox_Happy");
            FitMapHeaderArtwork(header);
            Transform settings=Rect(header,"Settings"); StyleButton(settings,"","Map_Header_Settings_Button",15); Box(settings,1465,18,54,54); Box(Art(settings,"Gear","Map_Icon_Settings_Gear").transform,14,12,26,26);
            layout.Add(Place(settings,new Rect(1465,18,54,54),new Rect(332,14,44,44)));
            Image spine=Art(journey,"MainSpine","Map_Journey_Spine_Horizontal"); Box(spine.transform,133,214,1326,12); spine.preserveAspect=false; spine.transform.SetAsFirstSibling();
            var spinePlacement=Place(spine.transform,new Rect(133,214,1326,12),new Rect(200,60,490,10)); spinePlacement.portraitRotation=-90; journeyLayout.Add(spinePlacement);
            Box(Art(journey,"StartTent","Map_Journey_Start").transform,96,51,72,59);
            journeyLayout.Add(Place(journey.Find("StartTent"),new Rect(96,51,72,59),new Rect(27,36,58,48)));
            Transform start=Art(journey,"StartLabel","Map_Journey_Caption_Default").transform; Box(start,103,115,58,28); TMP_Text startText=Label(start,"Text","Start",12,true); Stretch(startText.transform,2,2,0,4);
            journeyLayout.Add(Place(start,new Rect(103,115,58,28),new Rect(29,88,58,26)));
            Box(Art(journey,"StartConnector","Map_Journey_Start_Dotted_Connector").transform,132,146,4,24);
            journeyLayout.Add(Place(journey.Find("StartConnector"),new Rect(132,146,4,24),new Rect(),true));
            string[] topicIds={"array","linked","stack","queue","tree","graph"};
            int[] totals={12,6,3,3,6,4};
            var counts=new List<TMP_Text>(); var branches=new List<GameObject>(); var toggles=new List<Image>();
            for(int i=0;i<6;i++)
            {
                Transform topic=panel.Find("Topic_"+topicIds[i]); if(!topic) topic=journey.Find("Topic_"+topicIds[i]);
                topic.SetParent(journey,false); StyleButton(topic,i==1?"Linked List":char.ToUpper(topicIds[i][0])+topicIds[i].Substring(1),"Map_Topic_Plate_Normal",22);
                Box(topic,42+230*i,174,184,72);
                journeyLayout.Add(Place(topic,new Rect(42+230*i,174,184,72),new Rect(102,36+78*i,184,60)));
                Transform badge=Art(topic,"CountBadge","Map_Topic_Count_Badge").transform; Box(badge,139,-7,37,24);
                TMP_Text count=Label(badge,"Count","0/"+totals[i],12); Stretch(count.transform,2,2,0,4); counts.Add(count);
                Image toggle=Art(topic,"Toggle","Map_Topic_Toggle_Collapsed"); Box(toggle.transform,77,49,30,30); toggles.Add(toggle);
                if(i<5) { Transform arrow=Art(journey,"Arrow"+i,"Map_Journey_Arrow_Right").transform; Box(arrow,234+230*i,199,26,26); var p=Place(arrow,new Rect(234+230*i,199,26,26),new Rect(208,102+78*i,22,22),true);p.portraitRotation=-90;journeyLayout.Add(p); }
                Transform branch=Rect(journey,"Branch_"+topicIds[i]); Box(branch,15+230*i,0,230,430); branches.Add(branch.gameObject); branch.gameObject.SetActive(false);
            }
            Box(Art(journey,"FinishFlag","Map_Journey_Finish").transform,1443,132,72,59);
            journeyLayout.Add(Place(journey.Find("FinishFlag"),new Rect(1443,132,72,59),new Rect(256,492,62,50)));
            Box(Art(journey,"FinishNode","Map_Journey_Finish_Node").transform,1446,202,30,33);
            journeyLayout.Add(Place(journey.Find("FinishNode"),new Rect(1446,202,30,33),new Rect(183,530,30,33)));
            Transform caption=Art(journey,"FinishCaption","Map_Journey_Caption_Default").transform; Box(caption,1412,240,98,30); TMP_Text captionText=Label(caption,"Text","Keep going!",12,true); Stretch(captionText.transform,4,4,1,4);
            journeyLayout.Add(Place(caption,new Rect(1412,240,98,30),new Rect(148,567,100,28)));
            Transform popup=Art(panel,"TopicPopup","Map_Popup_Panel").transform; Box(popup,500,500,536,180); popup.gameObject.SetActive(false);
            var popupPlacement=Place(popup,new Rect(500,500,536,180),new Rect(20,360,350,300));popupPlacement.preserveVisibility=true;layout.Add(popupPlacement);
            Transform details=panel.Find("TopicDetails"); if(!details) details=popup.Find("TopicDetails"); details.SetParent(popup,false); Stretch(details,20,20,18,36); Text(details,"",14); details.GetComponent<TMP_Text>().alignment=TextAlignmentOptions.TopLeft;
            Transform closePopup=Rect(popup,"Close"); TransparentButton(closePopup,"Close"); Box(closePopup,443,140,70,28);
            var closeRect=(RectTransform)closePopup;closeRect.anchorMin=closeRect.anchorMax=closeRect.pivot=new Vector2(1,0);closeRect.anchoredPosition=new Vector2(-18,8);closeRect.sizeDelta=new Vector2(70,28);
            var flow=root.GetComponent<WorldMapFlow>();
            Assign(flow,"topicCounts",counts.ToArray()); Assign(flow,"topicToggles",toggles.ToArray()); Assign(flow,"topicBranches",branches.ToArray());
            Assign(flow,"collapsedToggle",Sprite("Map_Topic_Toggle_Collapsed")); Assign(flow,"expandedToggle",Sprite("Map_Topic_Toggle_Expanded"));
            Assign(flow,"progressFill",fill); Assign(flow,"settingsButton",settings.GetComponent<Button>());
            Assign(flow,"topicPopup",popup.gameObject); Assign(flow,"popupClose",closePopup.GetComponent<Button>()); Assign(flow,"headerActions",nav.ToArray());
            MapBranchRepair.Configure(root);
            Assign(flow,"lessonButtons",branches.SelectMany(b=>b.GetComponentsInChildren<Button>(true)).ToArray());
            Assign(flow,"startMarker",journey.Find("StartTent").gameObject);
            Assign(flow,"startLabel",journey.Find("StartLabel").gameObject);
            Assign(flow,"startConnector",journey.Find("StartConnector").gameObject);
            stage.placements=layout.Where(p=>p.target!=popup).ToArray();
            var journeyStage=Get<ReferenceStage>(journey.gameObject);journeyStage.enabled=false;
            stage.Refresh();
        }

        private static ReferenceStage.Placement Place(Transform t,Rect landscape,Rect portrait,bool hide=false) => new ReferenceStage.Placement { target=(RectTransform)t,landscape=landscape,portrait=portrait,hideInPortrait=hide,landscapeRotation=t.localEulerAngles.z,portraitRotation=t.localEulerAngles.z };
        private static T Get<T>(GameObject go) where T:Component => go.GetComponent<T>() ?? go.AddComponent<T>();
        private static Transform Rect(Transform parent,string name) { Transform child=parent.Find(name); if(child) return child; var go=new GameObject(name,typeof(RectTransform)); go.transform.SetParent(parent,false); return go.transform; }
        internal static Sprite Sprite(string name)
        {
            string feature=name.StartsWith("Map_")?"WorldMap":"Entry";
            string sourcePath=Root+"Features/"+feature+"/Art/Sprites/"+name+".png";
            var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(sourcePath);
            if(!sprite) throw new InvalidOperationException("Missing artwork: "+name);
            if (Padded(name))
            {
                // Khung xuất từ CSS có lề trong suốt. Dùng vùng cắt Sprite trên
                // texture gốc để giữ mọi điểm ảnh bóng đổ nhìn thấy và giữ nguyên tệp PNG nguồn.
                string folder=Root+"Shared/UI/Sprites/Web";
                Directory.CreateDirectory(folder);
                string path=folder+"/"+name+".asset";
                var prepared=AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if(prepared) return prepared;
                var readable=new Texture2D(2,2);
                readable.LoadImage(File.ReadAllBytes(sourcePath));
                var pixels=readable.GetPixels32();int width=readable.width,height=readable.height;
                int left=width,right=0,bottom=height,top=0;
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)if(pixels[y*width+x].a>0){left=Math.Min(left,x);right=Math.Max(right,x);bottom=Math.Min(bottom,y);top=Math.Max(top,y);}
                Object.DestroyImmediate(readable);
                Vector4 b=sprite.border;
                b=new Vector4(Mathf.Max(0,b.x-left),Mathf.Max(0,b.y-bottom),Mathf.Max(0,b.z-(width-right-1)),Mathf.Max(0,b.w-(height-top-1)));
                prepared=UnityEngine.Sprite.Create(sprite.texture,new Rect(left,bottom,right-left+1,top-bottom+1),new Vector2(.5f,.5f),sprite.pixelsPerUnit,0,SpriteMeshType.FullRect,b);
                prepared.name=name;
                AssetDatabase.CreateAsset(prepared,path);
                return prepared;
            }
            return sprite;
        }
        private static Image Art(Transform parent,string name,string sprite) { Transform t=Rect(parent,name); SetArt(t,sprite); return t.GetComponent<Image>(); }
        internal static void FitMapHeaderArtwork(Transform header)
        {
            AnchorArtwork(header.Find("Home/FoxLogo"), 48, 52, new Rect(8, 5, 32, 38));
            AnchorArtwork(header.Find("AvatarFrame/AvatarInner"), 62, 62, new Rect(5, 5, 52, 52));
            AnchorArtwork(header.Find("AvatarFrame/FoxAvatar"), 62, 62, new Rect(16, 8, 30, 44));
        }

        private static void AnchorArtwork(Transform child, float width, float height, Rect bounds)
        {
            var rect = (RectTransform)child;
            rect.anchorMin = new Vector2(bounds.xMin / width, 1 - bounds.yMax / height);
            rect.anchorMax = new Vector2(bounds.xMax / width, 1 - bounds.yMin / height);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void SetArt(Transform t,string sprite,bool preserve=true)
        {
            Image image=Get<Image>(t.gameObject); image.sprite=Sprite(sprite); image.color=Color.white; image.type=Image.Type.Simple; image.preserveAspect=preserve && !Padded(sprite); image.raycastTarget=false;
        }
        private static void CleanPanel(Transform t)
        {
            foreach(Component c in t.GetComponents<Component>()) if(c is LayoutGroup || c is ContentSizeFitter || c is ResponsivePanelWidth) Object.DestroyImmediate(c);
        }
        private static void Move(Transform oldParent,Transform newParent,string name) { Transform t=oldParent.Find(name); if(t) t.SetParent(newParent,false); }
        private static void Box(Transform t,float x,float y,float w,float h)
        {
            var r=(RectTransform)t; r.anchorMin=r.anchorMax=new Vector2(0,1); r.pivot=new Vector2(0,1); r.anchoredPosition=new Vector2(x,-y); r.sizeDelta=new Vector2(w,h); r.localScale=Vector3.one;
        }
        private static void Center(Transform t,float x,float y,float w,float h)
        {
            var r=(RectTransform)t; r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f); r.anchoredPosition=new Vector2(x,y); r.sizeDelta=new Vector2(w,h); r.localScale=Vector3.one;
        }
        private static void Stretch(Transform t,float left,float right,float top,float bottom)
        {
            var r=(RectTransform)t; r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.pivot=new Vector2(.5f,.5f);r.offsetMin=new Vector2(left,bottom);r.offsetMax=new Vector2(-right,-top);r.localScale=Vector3.one;
        }
        private static void Horizontal(Transform t,float left,float right,float top,float height) => AnchorBox(t,new Vector2(0,1),Vector2.one,left,top,-left-right,height);
        private static void AnchorBox(Transform t,Vector2 min,Vector2 max,float x,float y,float w,float h)
        {
            var r=(RectTransform)t;r.anchorMin=min;r.anchorMax=max;r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(w,h);r.localScale=Vector3.one;
        }
        private static TMP_Text Label(Transform parent,string name,string text,float size,bool heading=false) { Transform t=Rect(parent,name);Get<TextMeshProUGUI>(t.gameObject);Text(t,text,size,heading);return t.GetComponent<TMP_Text>(); }
        private static void Text(Transform t,string text,float size,bool heading=false)
        {
            TMP_Text label=t.GetComponent<TMP_Text>(); if(!label) return;
            if(text!=null)label.text=text;label.font=heading?Heading:Body;label.fontSize=size;label.fontSizeMin=size*.8f;label.fontSizeMax=size;label.enableAutoSizing=false;
            label.color=Ink;label.raycastTarget=false;label.alignment=TextAlignmentOptions.Center;label.overflowMode=TextOverflowModes.Overflow;label.textWrappingMode=TextWrappingModes.Normal;
        }
        private static void StyleButton(Transform t,string text,string sprite,float font)
        {
            Image image=Get<Image>(t.gameObject);image.sprite=Sprite(sprite);image.type=Image.Type.Simple;image.color=Color.white;image.preserveAspect=false;image.raycastTarget=true;
            Button button=Get<Button>(t.gameObject);button.targetGraphic=image;Get<ButtonFeedback>(t.gameObject);
            TMP_Text label=Label(t,"Label",text,font,true);Stretch(label.transform,8,8,0,5);
        }
        private static void TransparentButton(Transform t,string text)
        {
            Image image=Get<Image>(t.gameObject);image.sprite=null;image.color=Color.clear;image.raycastTarget=true;
            Get<Button>(t.gameObject).targetGraphic=image;
            TMP_Text label=Label(t,"Label",text,13);Stretch(label.transform,0,0,0,0);
        }
        private static void ButtonIcon(Transform t,string sprite,float size,float x,bool shiftLabel=true)
        {
            Image icon=Art(t,"Icon",sprite);Center(icon.transform,x,2,size,size);
            if(shiftLabel){var r=(RectTransform)t.Find("Label");r.offsetMin=new Vector2(25,0);r.offsetMax=new Vector2(-3,-1);}
        }
        private static void Assign(Object target,string name,Object value) { var s=new SerializedObject(target);s.FindProperty(name).objectReferenceValue=value;s.ApplyModifiedPropertiesWithoutUndo(); }
        private static void Assign(Object target,string name,Object[] values) { var s=new SerializedObject(target);var p=s.FindProperty(name);p.arraySize=values.Length;for(int i=0;i<values.Length;i++)p.GetArrayElementAtIndex(i).objectReferenceValue=values[i];s.ApplyModifiedPropertiesWithoutUndo(); }
    }
}
