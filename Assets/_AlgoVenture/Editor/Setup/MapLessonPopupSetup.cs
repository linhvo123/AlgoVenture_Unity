using System;
using System.IO;
using System.Linq;
using AlgoVenture.Features.WorldMap;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Editor
{
    public static class MapLessonPopupSetup
    {
        private const string Root="Assets/_AlgoVenture/";
        [MenuItem("AlgoVenture/Design/Apply lesson action popup")]
        public static void Apply()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play first.");
            for(int i=0;i<UnityEngine.SceneManagement.SceneManager.sceneCount;i++)
                if(UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Save the open scene first.");
            string path=Root+"Features/WorldMap/Prefabs/PF_WorldMapScreen.prefab";
            Directory.CreateDirectory("_Artifacts/LessonPopup");
            if(!File.Exists("_Artifacts/LessonPopup/Before.prefab"))File.Copy(path,"_Artifacts/LessonPopup/Before.prefab");
            var prefab=PrefabUtility.LoadPrefabContents(path);
            try{Configure(prefab);PrefabUtility.SaveAsPrefabAsset(prefab,path);}finally{PrefabUtility.UnloadPrefabContents(prefab);}
            string learningPath=Root+"Features/Learning/Prefabs/PF_LearningScreen.prefab";
            var learning=PrefabUtility.LoadPrefabContents(learningPath);
            try
            {
                var entry=learning.GetComponent<AlgoVenture.Features.Learning.LearningSceneEntry>();var serialized=new SerializedObject(entry);
                serialized.FindProperty("lessonTitle").objectReferenceValue=learning.GetComponentsInChildren<TMP_Text>(true).First(t=>t.name=="Title");
                serialized.FindProperty("lessonMessage").objectReferenceValue=learning.GetComponentsInChildren<TMP_Text>(true).First(t=>t.name=="Message");
                serialized.ApplyModifiedPropertiesWithoutUndo();PrefabUtility.SaveAsPrefabAsset(learning,learningPath);
            }
            finally{PrefabUtility.UnloadPrefabContents(learning);}
            AssetDatabase.SaveAssets();EditorSceneManager.OpenScene(StarterProjectSetup.MapScene);
            EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(StarterProjectSetup.BootstrapScene);
        }
        public static void Configure(GameObject root)
        {
            Transform panel=root.transform.Find("MapPanel");Transform card=panel.Find("TopicPopup");
            var image=card.GetComponent<Image>();image.sprite=WebVisualLayout.Sprite("Map_Popup_Panel");image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=2;image.preserveAspect=false;image.raycastTarget=true;
            var popup=Get<MapLessonPopup>(card.gameObject);popup.safeBounds=(RectTransform)root.transform;
            popup.title=Text(Rect(card,"LessonTitle"),"Linear Search",18,true);
            var status=card.Find("TopicDetails");popup.status=Text(status,"",11,false);popup.status.color=new Color32(112,88,128,255);
            popup.actions=(RectTransform)Rect(card,"Actions");
            popup.demo=ActionButton(popup.actions,"Demo","Demo","Map_Popup_Button_Demo");
            popup.challenge=ActionButton(popup.actions,"Challenge","Challenge","Map_Popup_Button_Challenge");
            popup.demoGroup=Get<CanvasGroup>(popup.demo.gameObject);popup.challengeGroup=Get<CanvasGroup>(popup.challenge.gameObject);
            Icon(popup.demo.transform,"Icon","Map_Icon_Popup_Demo",0,20);
            ConfigureDemoContent(popup.demo);
            Icon(popup.challenge.transform,"Icon","Map_Icon_Popup_Challenge",-49,21);
            Icon(popup.challenge.transform,"Next","Map_Icon_Popup_Next",51,14);
            popup.infoClose=card.Find("Close").GetComponent<Button>();popup.infoClose.gameObject.SetActive(false);
            // Giữ prefab ở trạng thái có thể xem trước khi bài học cung cấp điểm neo lúc chạy.
            MapBranchView.Box((RectTransform)card,12,320,300,113);
            MapBranchView.Box(popup.title.rectTransform,14,14,272,25);
            popup.status.gameObject.SetActive(false);
            MapBranchView.Box(popup.actions,14,51,272,48);
            MapBranchView.Box((RectTransform)popup.demo.transform,0,0,131,48);
            MapBranchView.Box((RectTransform)popup.challenge.transform,141,0,131,48);
            var flow=root.GetComponent<WorldMapFlow>();var fields=new SerializedObject(flow);fields.FindProperty("lessonPopup").objectReferenceValue=popup;fields.ApplyModifiedPropertiesWithoutUndo();
            var stage=panel.GetComponent<AlgoVenture.UI.ReferenceStage>();stage.placements=stage.placements.Where(p=>p.target!=card&&!p.target.IsChildOf(card)).ToArray();
            card.gameObject.SetActive(false);
        }

        internal static void ConfigureDemoContent(Button demo)
        {
            var icon = (RectTransform)demo.transform.Find("Icon");
            icon.SetAsFirstSibling();
            var size = Get<UnityEngine.UI.LayoutElement>(icon.gameObject);
            size.minWidth = size.preferredWidth = icon.rect.width;
            size.minHeight = size.preferredHeight = icon.rect.height;

            var layout = Get<UnityEngine.UI.HorizontalLayoutGroup>(demo.gameObject);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.padding = new RectOffset(8, 8, 3, 7);
            layout.spacing = 5;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        }

        private static Button ActionButton(Transform parent,string name,string label,string sprite)
        {
            var t=Rect(parent,name);var image=Get<Image>(t.gameObject);image.sprite=WebVisualLayout.Sprite(sprite);image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=2;image.raycastTarget=true;
            var button=Get<Button>(t.gameObject);button.targetGraphic=image;var colors=button.colors;colors.disabledColor=Color.white;button.colors=colors;
            var text=Text(Rect(t,"Label"),label,13,true);text.alignment=TextAlignmentOptions.Center;text.textWrappingMode=TextWrappingModes.NoWrap;Stretch(text.transform,3,3,3,7);
            Get<AlgoVenture.UI.ButtonFeedback>(t.gameObject);return button;
        }
        private static TMP_Text Text(Transform t,string value,float size,bool heading)
        {
            var text=Get<TextMeshProUGUI>(t.gameObject);text.font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Root+"Shared/Fonts/TMP/Font_Nunito_"+(heading?"Heading":"Body")+".asset");text.text=value;text.fontSize=size;text.enableAutoSizing=false;text.textWrappingMode=TextWrappingModes.Normal;text.overflowMode=TextOverflowModes.Overflow;text.alignment=TextAlignmentOptions.TopLeft;text.color=new Color32(36,26,53,255);text.raycastTarget=false;return text;
        }
        private static void Icon(Transform parent,string name,string sprite,float x,float size)
        {
            var t=Rect(parent,name);var image=Get<Image>(t.gameObject);image.sprite=WebVisualLayout.Sprite(sprite);image.preserveAspect=true;image.raycastTarget=false;
            var r=(RectTransform)t;r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=new Vector2(x,2);r.sizeDelta=Vector2.one*size;
        }
        private static T Get<T>(GameObject o)where T:Component
        {var existing=o.GetComponent<T>();return existing?existing:o.AddComponent<T>();}
        private static Transform Rect(Transform parent,string name){var t=parent.Find(name);if(t)return t;var o=new GameObject(name,typeof(RectTransform));o.transform.SetParent(parent,false);return o.transform;}
        private static void Stretch(Transform t,float left,float right,float top,float bottom){var r=(RectTransform)t;r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=new Vector2(left,bottom);r.offsetMax=new Vector2(-right,-top);}
    }
}
