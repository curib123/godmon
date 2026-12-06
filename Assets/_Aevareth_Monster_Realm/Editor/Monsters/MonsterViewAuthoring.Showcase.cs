using System;
using System.Linq;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aevareth.Editor
{
    public static partial class MonsterViewAuthoring
    {
        [MenuItem("Tools/Aevareth/Monsters/Merge Evolution into Overview")]
        public static void MergeEvolutionIntoOverview()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            foreach (string path in new[] { Root + "Home/Home.unity", Root + "World Map/World Map.unity" })
            {
                var scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    var view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonsterCodexView>(true)).Single();
                    var data = new SerializedObject(view);
                    var buttons = data.FindProperty("_monsterTabButtons");
                    if (buttons.arraySize == 3) continue;
                    if (buttons.arraySize != 4 ||
                        !(buttons.GetArrayElementAtIndex(3).objectReferenceValue is Button evolution) ||
                        evolution.name != "Monster Evolution Tab")
                        throw new InvalidOperationException("The saved monster tabs are incomplete: " + path);
                    foreach (string field in new[] { "_monsterTabButtons", "_monsterTabLabels", "_monsterTabIndicators", "_monsterTabIcons" })
                        data.FindProperty(field).arraySize = 3;
                    PlaceShowcaseTabs(buttons);
                    data.ApplyModifiedPropertiesWithoutUndo();
                    UnityEngine.Object.DestroyImmediate(evolution.gameObject);
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + path);
                }
                finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            }
        }

        private static void PlaceShowcaseTabs(SerializedProperty buttons)
        {
            int count = buttons.arraySize;
            for (int i = 0; i < count; i++)
            {
                var button = (Button)buttons.GetArrayElementAtIndex(i).objectReferenceValue;
                CommerceUi.Region((RectTransform)button.transform, (float)i / count, 0f, (i + 1f) / count, 1f);
            }
        }

        public static bool AuthorCodexShowcase(SerializedObject data)
        {
            if (data.FindProperty("_detailActions").objectReferenceValue != null) return false;
            var theme = CommerceUiTheme.Load();
            var tabs = data.FindProperty("_monsterTabButtons");
            if (tabs.arraySize != 3 || theme == null) throw new InvalidOperationException("The saved three-tab monster showcase is required.");
            T Bound<T>(string field) where T : UnityEngine.Object => (T)data.FindProperty(field).objectReferenceValue;
            var scroll = Bound<ScrollRect>("_detailScroll");
            var toggle = Bound<Button>("_partyToggle");
            var release = Bound<Button>("_collectionRemoveButton");
            var art = Bound<Image>("_monsterArt");
            if (!art.TryGetComponent(out CanvasGroup fade)) fade = art.gameObject.AddComponent<CanvasGroup>();
            Set(data, "_detailArtFade", fade);
            var runes = Bound<ProgressionCelebrationGraphic>("_runes");
            runes.transform.SetParent(Bound<RectTransform>("_monsterHeroSlot"), false);
            CommerceUi.Region(runes.rectTransform, .12f, .12f, .88f, .76f);
            runes.raycastTarget = false;
            if (!runes.TryGetComponent(out CanvasGroup runeTint)) runeTint = runes.gameObject.AddComponent<CanvasGroup>();
            runeTint.alpha = .48f; runeTint.blocksRaycasts = false;

            var last = (Button)tabs.GetArrayElementAtIndex(2).objectReferenceValue;
            last.GetComponentInChildren<Text>(true).text = "Stats";
            PlaceShowcaseTabs(tabs);
            for (int i = 0; i < tabs.arraySize; i++)
            {
                var button = (Button)tabs.GetArrayElementAtIndex(i).objectReferenceValue;
                CommerceShellBuilder.Feedback(button, "sfx_ui_tab_switch");
            }
            data.FindProperty("_monsterTabHeight").floatValue = 104f;

            var actions = CommerceUi.Rect("Companion Actions", scroll.content);
            var row = CommerceUi.Rect("Actions", actions);
            row.anchorMin = new Vector2(0, 1); row.anchorMax = Vector2.one; row.pivot = new Vector2(.5f, 1);
            row.sizeDelta = new Vector2(0, 96); row.anchoredPosition = Vector2.zero;
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 12; layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            toggle.transform.SetParent(row, false);
            var toggleLabel = Bound<Text>("_partyToggleLabel"); toggleLabel.gameObject.SetActive(true);
            CommerceShellBuilder.Commit(toggle, theme, 31);
            CommerceUi.Region(toggleLabel.rectTransform, .24f, .06f, .99f, .94f);
            CommerceUi.Region(Bound<Image>("_partyToggleIcon").rectTransform, .035f, .22f, .235f, .78f);
            var awake = CommerceUi.Button("Wake Companion", row, "Wake", theme, 0, 0, 1, 1, null, false, 31);
            var lead = CommerceUi.Button("Make Lead Companion", row, "Make Lead", theme, 0, 0, 1, 1, null, false, 31);
            foreach (var button in new[] { awake, lead })
            {
                button.transform.Find("Gilded Frame")?.gameObject.SetActive(false);
                BattleHudArtworkAuthoring.ResultOutline(button.transform, CommerceUi.Gold);
                CommerceShellBuilder.Feedback(button);
            }
            release.transform.SetParent(row, false);
            release.image.sprite = null; release.image.color = Color.clear; release.image.raycastTarget = true;
            release.transform.Find("Monster Remove Icon")?.gameObject.SetActive(false);
            // Release is a quiet, legible text action; its warm colour marks it as the one that cannot be undone.
            var releaseLabel = CommerceUi.Text("Release Label", release.transform, "Release", theme, 0, .05f, 1, .95f, 28, true);
            releaseLabel.color = CommerceUi.Notice;
            Bound<Text>("_formLabel").color = CommerceUi.Title;
            CommerceShellBuilder.Feedback(release);
            foreach (var button in new[] {toggle, awake, lead, release})
            {
                var cell = button.gameObject.AddComponent<LayoutElement>();
                cell.preferredWidth = 1f; cell.flexibleWidth = 1f;
            }
            var notice = Bound<Text>("_partyNotice");
            notice.transform.SetParent(actions, false); CommerceUi.Region(notice.rectTransform, 0, 0, 1, .32f);
            notice.color = CommerceUi.Notice;
            Set(data, "_detailActions", actions); Set(data, "_wakeDetail", awake); Set(data, "_leadDetail", lead);

            var overlay = Bound<GameObject>("_removeConfirmRoot");
            var card = (RectTransform)overlay.transform.Find("Confirmation Card");
            CommerceUi.Region(card,.10f,.30f,.90f,.70f);
            card.Find("Gilded Frame")?.gameObject.SetActive(false);
            BattleHudArtworkAuthoring.ResultOutline(card, CommerceUi.Gold);
            CommerceShellBuilder.Entrance(card.gameObject);
            Set(data, "_releaseArtwork", CommerceUi.Art("Release Portrait", card, null, .12f, .47f, .88f, .95f));
            Set(data, "_releaseName", CommerceUi.Text("Release Name", card, "", theme, .06f, .365f, .94f, .465f, 40, true));
            // White metadata on the bright showcase backdrop needs the same dark edge the title carries.
            var subtitle = Bound<Text>("_detailElement");
            subtitle.fontStyle = FontStyle.Bold;
            var edge = subtitle.GetComponent<Shadow>() ?? subtitle.gameObject.AddComponent<Shadow>();
            edge.effectColor = new Color(.04f, .12f, .12f, .9f); edge.effectDistance = new Vector2(2.5f, -2.5f);
            var prompt = Bound<Text>("_removeConfirmText"); prompt.font = theme.Body; prompt.fontStyle = FontStyle.Normal;
            CommerceUi.Region(prompt.rectTransform, .06f, .23f, .94f, .36f);
            var confirm = Bound<Button>("_removeConfirmButton"); var cancel = Bound<Button>("_removeCancelButton");
            CommerceUi.Region((RectTransform)cancel.transform, .07f, .045f, .48f, .20f);
            CommerceUi.Region((RectTransform)confirm.transform, .52f, .045f, .93f, .20f);
            confirm.GetComponentInChildren<Text>(true).text = "Release"; CommerceShellBuilder.Commit(confirm, theme, 32);
            CommerceShellBuilder.Feedback(cancel, "ui_cancel");
            foreach (var field in new[] { "_monsterGrowthButtons", "_skillPanels", "_equippedPanels", "_forms" })
            {
                var controls = data.FindProperty(field);
                for (int i = 0; i < controls.arraySize; i++)
                {
                    var control = controls.GetArrayElementAtIndex(i).objectReferenceValue as Component;
                    var button = control != null ? control.GetComponent<Button>() : null;
                    if (button != null) CommerceShellBuilder.Feedback(button);
                }
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }
    }
}
