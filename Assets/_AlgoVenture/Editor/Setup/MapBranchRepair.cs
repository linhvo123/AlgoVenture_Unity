using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AlgoVenture.Features.WorldMap;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AlgoVenture.Editor
{
    public static class MapBranchRepair
    {
        private const string Root="Assets/_AlgoVenture/";
        [MenuItem("AlgoVenture/Design/Repair Map branches and audio")]
        public static void Apply()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play first.");
            for(int i=0;i<UnityEngine.SceneManagement.SceneManager.sceneCount;i++)
                if(UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Save scene changes first.");
            string path=Root+"Features/WorldMap/Prefabs/PF_WorldMapScreen.prefab";
            Directory.CreateDirectory("_Artifacts/MapRepair/Before");
            if(!File.Exists("_Artifacts/MapRepair/Before/PF_WorldMapScreen.prefab"))File.Copy(path,"_Artifacts/MapRepair/Before/PF_WorldMapScreen.prefab");
            var root=PrefabUtility.LoadPrefabContents(path);
            try{Configure(root);PrefabUtility.SaveAsPrefabAsset(root,path);}finally{PrefabUtility.UnloadPrefabContents(root);}
            ConfigureAudio();AssetDatabase.SaveAssets();
            EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(StarterProjectSetup.BootstrapScene);
            EditorSceneManager.OpenScene(StarterProjectSetup.MapScene);
            Debug.Log("Map branch geometry, mobile branches and six web audio cues configured.");
        }

        public static void Configure(GameObject root)
        {
            Transform panel=root.transform.Find("MapPanel");
            Transform journey=Find(panel,"Journey");
            var former=journey.GetComponent<AlgoVenture.UI.ReferenceStage>();if(former)former.enabled=false;
            Transform scrollRoot=Rect(panel,"JourneyScroll");Stretch(scrollRoot);scrollRoot.SetAsFirstSibling();
            var scroll=Get<ScrollRect>(scrollRoot.gameObject);scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=40;
            Transform viewport=Rect(scrollRoot,"Viewport");Stretch(viewport);
            var hit=Get<Image>(viewport.gameObject);hit.color=Color.white;hit.raycastTarget=true;
            Get<Mask>(viewport.gameObject).showMaskGraphic=false;
            journey.SetParent(viewport,false);scroll.viewport=(RectTransform)viewport;scroll.content=(RectTransform)journey;
            var layout=Get<MapJourneyLayout>(journey.gameObject);layout.stage=(RectTransform)panel;layout.viewport=(RectTransform)viewport;layout.content=(RectTransform)journey;layout.scroll=scroll;
            layout.topics=new[]{"array","linked","stack","queue","tree","graph"}.Select(id=>(RectTransform)Find(journey,"Topic_"+id)).ToArray();
            layout.branches=new[]{"array","linked","stack","queue","tree","graph"}.Select(id=>Find(journey,"Branch_"+id).gameObject).ToArray();
            var flow=root.GetComponent<WorldMapFlow>();var so=new SerializedObject(flow);
            var catalog=(CurriculumCatalog)so.FindProperty("catalog").objectReferenceValue;
            var groups=new List<MapBranchView>();
            foreach(var topic in catalog.topics)
            {
                Transform container=Find(journey,"Branch_"+topic.id);Stretch(container);
                if(topic.id=="array" && topic.lessons.Any(l=>l.id=="matrix")) EnsureMatrix(container);
                var mixed = topic.lessons.FirstOrDefault(l => AlgoVenture.Core.CollectionMixedExercise.Supports(l.id));
                if (mixed != null)
                {
                    CloneIfMissing(container, "Lesson_" + mixed.id, "Lesson_" + topic.id + "-peek");
                    CloneIfMissing(container, "Fork_" + mixed.id, "Fork_" + topic.id + "-peek");
                }
                foreach(var data in topic.lessons.GroupBy(l=>l.branch))
                {
                    Transform groupRoot=Rect(container,"Group_"+data.Key);
                    var group=Get<MapBranchView>(groupRoot.gameObject);groups.Add(group);
                    string upperBranch = topic.id == "array" ? "Search" : topic.lessons[0].branch;
                    group.upper = topic.id != "queue" && data.Key == upperBranch;
                    group.sideBranch=topic.id=="array"&&data.Key=="Matrix";
                    Transform title=Find(container,"BranchTitle_"+data.Key);
                    Transform titleContainer=Rect(groupRoot,"TitlePlate");title.SetParent(titleContainer,false);Stretch(title);
                    Transform titleBackground=Rect(titleContainer,"Background");var titleImage=Get<Image>(titleBackground.gameObject);titleImage.color=new Color32(145,145,255,255);titleImage.raycastTarget=false;
                    var backgroundRect=(RectTransform)titleBackground;backgroundRect.anchorMin=backgroundRect.anchorMax=backgroundRect.pivot=new Vector2(.5f,.5f);backgroundRect.anchoredPosition=Vector2.zero;backgroundRect.sizeDelta=new Vector2(title.GetComponent<TMP_Text>().GetPreferredValues().x+12,24);titleBackground.SetAsFirstSibling();
                    group.title=(RectTransform)titleContainer;
                    Transform trunk=Find(container,"Route_"+data.Key);trunk.SetParent(groupRoot,false);group.trunk=Curve(trunk);
                    Curve(Rect(groupRoot,"MobileEntry"));
                    var nodes=new List<MapLessonView>();
                    foreach(var lesson in data)
                    {
                        Transform node=Find(container,"Lesson_"+lesson.id);node.SetParent(groupRoot,false);
                        var view=Get<MapLessonView>(node.gameObject);nodes.Add(view);view.lessonId=lesson.id;
                        var background=node.GetComponent<Image>();background.sprite=null;background.color=Color.clear;background.raycastTarget=true;
                        Transform diamond=node.Find("Diamond");view.diamond=diamond.GetComponent<Image>();
                        Transform state=diamond.Find("StateIcon");view.stateIcon=state.GetComponent<Image>();
                        MapBranchView.Box((RectTransform)state,13,12,18,18);
                        Transform frame=Rect(node,"LabelFrame");view.labelFrame=Get<Image>(frame.gameObject);view.labelFrame.sprite=Sprite("Map_Lesson_Label_Normal");view.labelFrame.raycastTarget=true;
                        TMP_Text label=node.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t=>t.name!="Number");
                        if(!label)label=Get<TextMeshProUGUI>(Rect(frame,"Label").gameObject);
                        label.transform.SetParent(frame,false);Stretch(label.transform);label.fontSize=12;label.raycastTarget=false;view.label=label;
                        label.text = string.IsNullOrWhiteSpace(lesson.mapLabel) ? lesson.title : lesson.mapLabel;
                        var number=Get<TextMeshProUGUI>(Rect(diamond,"Number").gameObject);Stretch(number.transform);number.font=label.font;number.fontSize=15;number.color=new Color32(36,26,53,255);number.alignment=TextAlignmentOptions.Center;number.raycastTarget=false;view.number=number;
                        view.openDiamond=Sprite("Map_Lesson_Diamond_Open");view.lockedDiamond=Sprite("Map_Lesson_Diamond_Locked");view.completeDiamond=Sprite("Map_Lesson_Diamond_Complete");
                        view.lockIcon=Sprite("Map_Icon_Lesson_Lock");view.checkIcon=Sprite("Map_Icon_Lesson_Check");view.normalLabel=Sprite("Map_Lesson_Label_Normal");view.selectedLabel=Sprite("Map_Lesson_Label_Selected");
                        Transform fork=Find(container,"Fork_"+lesson.id);fork.SetParent(groupRoot,false);view.fork=Curve(fork);
                        view.SetState(false,false,nodes.Count,false);
                    }
                    group.lessons=nodes.ToArray();
                    foreach(var curve in groupRoot.GetComponentsInChildren<MapRouteGraphic>(true))curve.transform.SetAsFirstSibling();
                }
            }
            layout.groups=groups.ToArray();layout.spine=Find(journey,"MainSpine").GetComponent<Image>();layout.spine.transform.SetAsFirstSibling();
            layout.horizontalSpine=Sprite("Map_Journey_Spine_Horizontal");layout.verticalSpine=Sprite("Map_Journey_Spine_Vertical");
            layout.collapsedToggle=Sprite("Map_Topic_Toggle_Collapsed");layout.expandedToggle=Sprite("Map_Topic_Toggle_Expanded");
            layout.startTent=(RectTransform)Find(journey,"StartTent");layout.startLabel=(RectTransform)Find(journey,"StartLabel");layout.startConnector=(RectTransform)Find(journey,"StartConnector");
            layout.finishFlag=(RectTransform)Find(journey,"FinishFlag");layout.finishNode=(RectTransform)Find(journey,"FinishNode");layout.finishCaption=(RectTransform)Find(journey,"FinishCaption");
            layout.finishCaption.GetComponentInChildren<TMP_Text>().text="Finish";
            layout.arrows=Enumerable.Range(0,5).Select(i=>(RectTransform)Find(journey,"Arrow"+i)).ToArray();layout.expandedTopic=-1;
            so.FindProperty("journeyLayout").objectReferenceValue=layout;so.ApplyModifiedPropertiesWithoutUndo();
            var lessonButtons=layout.branches.SelectMany(b=>b.GetComponentsInChildren<Button>(true)).ToArray();
            var buttonsProperty=so.FindProperty("lessonButtons");buttonsProperty.arraySize=lessonButtons.Length;
            for(int i=0;i<lessonButtons.Length;i++)buttonsProperty.GetArrayElementAtIndex(i).objectReferenceValue=lessonButtons[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            // Stage bao quanh chỉ quản lý thanh đầu trang và hộp thông tin. Thành phần hành trình quản lý mọi điểm trên tuyến bản đồ.
            var stage=panel.GetComponent<AlgoVenture.UI.ReferenceStage>();
            stage.placements=stage.placements.Where(p=>p.target&& !p.target.IsChildOf(journey)).ToArray();
            layout.Refresh();
            MapLessonPopupSetup.Configure(root);
        }
        private static void EnsureMatrix(Transform container)
        {
            // Dùng lại hình ảnh và kiểu nhãn đã thiết kế cho bản đồ khi nâng cấp prefab hiện có.
            CloneIfMissing(container, "BranchTitle_Matrix", "BranchTitle_Sort");
            Find(container,"BranchTitle_Matrix").GetComponent<TMP_Text>().text="Matrix";
            CloneIfMissing(container, "Route_Matrix", "Route_Sort");
            foreach (string id in AlgoVenture.Core.MatrixExercise.LessonIds)
            {
                CloneIfMissing(container, "Lesson_" + id, "Lesson_bubble");
                CloneIfMissing(container, "Fork_" + id, "Fork_bubble");
            }
        }
        private static void CloneIfMissing(Transform container, string name, string source)
        {
            if (container.GetComponentsInChildren<Transform>(true).Any(t => t.name == name)) return;
            var copy = Object.Instantiate(Find(container, source).gameObject, container, false);
            copy.name = name;
        }
        private static MapRouteGraphic Curve(Transform t)
        {
            var image=t.GetComponent<Image>();Sprite reference=image?image.sprite:null;
            if(image)Object.DestroyImmediate(image);
            var graphic=Get<MapRouteGraphic>(t.gameObject);if(reference)graphic.sourceReference=reference;graphic.raycastTarget=false;graphic.outlineWidth=8;return graphic;
        }
        public static void ConfigureAudio()
        {
            string path=Root+"App/Prefabs/PF_AppRoot.prefab";
            if(!File.Exists("_Artifacts/MapRepair/Before/PF_AppRoot.prefab"))File.Copy(path,"_Artifacts/MapRepair/Before/PF_AppRoot.prefab");
            var app=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var audio=app.GetComponent<AlgoVenture.Infrastructure.Audio.UiAudioService>();var serialized=new SerializedObject(audio);
                string[] fields={"tap","islandSelect","locked","uiOpen","uiClose","soundOn"};
                string[] names={"tap","island_select","locked","ui_open","ui_close","sound_on"};
                for(int i=0;i<fields.Length;i++)
                {
                    string clipPath=Root+"Shared/Audio/Clips/Map_SFX_"+names[i]+".wav";
                    var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);if(!clip)throw new InvalidOperationException("Missing web cue: "+clipPath);
                    serialized.FindProperty(fields[i]).objectReferenceValue=clip;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var source=app.GetComponent<AudioSource>();source.volume=1;source.spatialBlend=0;source.mute=false;source.playOnAwake=false;
                PrefabUtility.SaveAsPrefabAsset(app,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(app);}
        }
        private static Sprite Sprite(string name)
        {
            return WebVisualLayout.Sprite(name);
        }
        private static Transform Find(Transform root,string name)=>root.GetComponentsInChildren<Transform>(true).First(t=>t.name==name);
        private static T Get<T>(GameObject o)where T:Component=>o.GetComponent<T>()??o.AddComponent<T>();
        private static Transform Rect(Transform parent,string name){var t=parent.Find(name);if(t)return t;var o=new GameObject(name,typeof(RectTransform));o.transform.SetParent(parent,false);return o.transform;}
        private static void Stretch(Transform t){var r=(RectTransform)t;r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;r.localScale=Vector3.one;r.localRotation=Quaternion.identity;}
    }
}
