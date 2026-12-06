using System;
using System.Collections.Generic;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.Editor
{
    /// <summary>Explicit authoring of saved exploration guidance.</summary>
    public static class PlatformerWayfarerGuideAuthoring
    {
        private const string WorldMapScene = "Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity";
        private const string ArrowSpritePath = "Assets/_Aevareth_Monster_Realm/Art/Tutorial/tutorial-wayfarer-arrow.png";
        private const string QuestIconPath = "Assets/_Aevareth_Monster_Realm/Art/UI/Adventure/quest-exclamation.png";
        private const string GuideName = "Wayfarer Quest Compass", DirectionName = "Quest Direction", MarkerName = "Quest Marker";
        private const string DistanceName = "Objective Distance";
        private const float ArrowSize = 130f, CompassWidth = 190f, CompassHeight = 248f, GapBelowPanel = 14f;

        internal readonly struct Course
        {
            public readonly string World, Prefab, Scene;
            public Course(string world, string prefab, string scene) { World = world; Prefab = prefab; Scene = scene; }
        }

        // Keep existing menu/automation entry points pointed at the complete repair.
        public static void InstallSavedCourseHud() => RestoreAllCourseGuidance();

        public static void RestyleQuestArrow() => RestoreAllCourseGuidance();

        [MenuItem("Tools/Aevareth/Platformer/Apply Wayfarer Quest Marker")]
        public static void RestoreAllCourseGuidance()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Run in a closed batch Unity Editor with an isolated AEVARETH_TEST_SESSION.");
            var arrow = AssetDatabase.LoadAssetAtPath<Sprite>(ArrowSpritePath);
            var icon = AssetDatabase.LoadAllAssetsAtPath(QuestIconPath).OfType<Sprite>().SingleOrDefault();
            if (arrow == null || icon == null)
                throw new InvalidOperationException("Import the existing Wayfarer artwork before applying guidance.");
            var courses = ReadRegisteredCourses();

            // Inspect every saved source before changing the first one. A scene-specific null override is repaired below.
            foreach (var entry in courses)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.Prefab);
                InspectCourse(prefab.GetComponent<PlatformerAdventureView>());
                var preview = EditorSceneManager.OpenPreviewScene(entry.Scene);
                try
                {
                    var view = FindCourse(preview);
                    InspectCourse(view);
                    if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(view) != entry.Prefab)
                        throw new InvalidOperationException("Preserve the registered course instance in " + entry.Scene);
                }
                finally { EditorSceneManager.ClosePreviewScene(preview); }
            }

            int prefabs = 0, scenes = 0;
            foreach (var entry in courses)
            {
                var root = PrefabUtility.LoadPrefabContents(entry.Prefab);
                try
                {
                    if (!ConfigureCourse(root.GetComponent<PlatformerAdventureView>(), arrow, icon)) continue;
                    if (PrefabUtility.SaveAsPrefabAsset(root, entry.Prefab) == null)
                        throw new InvalidOperationException("Could not save objective guidance in " + entry.Prefab);
                    prefabs++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            foreach (var entry in courses)
            {
                var scene = EditorSceneManager.OpenScene(entry.Scene, OpenSceneMode.Additive);
                try
                {
                    // Rebind inherited references if a scene overrides them, and respect that scene's full objective-card size.
                    if (!ConfigureCourse(FindCourse(scene), arrow, icon)) continue;
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException("Could not save objective guidance in " + entry.Scene);
                    scenes++;
                }
                finally { EditorSceneManager.CloseScene(scene, true); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("WAYFARER_GUIDANCE_AUTHORED worlds=" + courses.Length + " prefabs_changed=" + prefabs + " scenes_changed=" + scenes);
        }

        internal static Course[] ReadRegisteredCourses()
        {
            var worlds = RealmAdventureCatalog.Load()?.Worlds;
            if (worlds == null || worlds.Length == 0 || worlds.Any(world => world == null))
                throw new InvalidOperationException("The saved world catalog is required.");
            var scene = EditorSceneManager.OpenPreviewScene(WorldMapScene);
            try
            {
                var owner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var entries = new SerializedObject(owner).FindProperty("_courseScenes");
                var result = new List<Course>();
                foreach (var world in worlds)
                {
                    var entry = Enumerable.Range(0, entries.arraySize).Select(entries.GetArrayElementAtIndex).Single(item =>
                        (item.FindPropertyRelative("Map").objectReferenceValue as MapDefinition)?.Id == world.Id);
                    var template = PlatformerWorldSceneAuthoring.CourseTemplate(entry);
                    string path = template != null ? AssetDatabase.GetAssetPath(template) : null;
                    string courseScene = entry.FindPropertyRelative("ScenePath").stringValue;
                    if (string.IsNullOrEmpty(path) || !EditorUtility.IsPersistent(template) || EditorUtility.IsDirty(template) ||
                        AssetDatabase.LoadAssetAtPath<SceneAsset>(courseScene) == null ||
                        !EditorBuildSettings.scenes.Any(item => item.enabled && item.path == courseScene))
                        throw new InvalidOperationException("Preserve the registered saved course for " + world.Id);
                    result.Add(new Course(world.Id, path, courseScene));
                }
                if (result.Select(course => course.Prefab).Distinct().Count() != result.Count ||
                    result.Select(course => course.Scene).Distinct().Count() != result.Count)
                    throw new InvalidOperationException("Each world must own an independent course prefab and scene.");
                return result.ToArray();
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static PlatformerAdventureView FindCourse(UnityEngine.SceneManagement.Scene scene) =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();

        private static (RectTransform Panel, RectTransform Parent, Rigidbody2D Player, Text Title) InspectCourse(PlatformerAdventureView view)
        {
            if (view == null) throw new InvalidOperationException("A registered course has no presenter.");
            var fields = new SerializedObject(view);
            var panel = fields.FindProperty("_objectivePanel").objectReferenceValue as PlatformerObjectivePanel;
            var controls = fields.FindProperty("_controls").objectReferenceValue as PlatformerTouchControls;
            var panelRect = panel != null ? panel.transform as RectTransform : null;
            var parent = panelRect != null ? panelRect.parent as RectTransform : null;
            var title = panel != null ? new SerializedObject(panel).FindProperty("_worldName").objectReferenceValue as Text : null;
            var motor = controls != null ? new SerializedObject(controls).FindProperty("_motor").objectReferenceValue as PlatformerMotor : null;
            var player = motor != null ? motor.GetComponent<Rigidbody2D>() : null;
            if (panelRect == null || parent == null || controls == null || parent != controls.transform || player == null || title == null ||
                new SerializedObject(panel).FindProperty("_objective").objectReferenceValue == null ||
                panelRect.anchorMin != new Vector2(.5f, 1f) || panelRect.anchorMax != panelRect.anchorMin)
                throw new InvalidOperationException("Preserve the top-centre objective card, safe controls and player in " + view.name);
            if (view.GetComponentsInChildren<PlatformerQuestGuide>(true).Length > 1 ||
                view.GetComponentsInChildren<PlatformerQuestMarker>(true).Length > 1)
                throw new InvalidOperationException("Review duplicate objective guidance before restoring " + view.name);
            return (panelRect, parent, player, title);
        }

        // Also exercised against a loaded prefab by the focused idempotence test; it never creates gameplay state or assets.
        private static bool ConfigureCourse(PlatformerAdventureView view, Sprite arrowSprite, Sprite questIcon)
        {
            var (panel, parent, player, title) = InspectCourse(view);
            bool changed = false;
            var guide = view.GetComponentInChildren<PlatformerQuestGuide>(true);
            if (guide == null)
            {
                var go = new GameObject(GuideName, typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(PlatformerQuestGuide));
                go.transform.SetParent(parent, false);
                guide = go.GetComponent<PlatformerQuestGuide>();
                changed = true;
            }
            if (guide.transform.parent != parent) { guide.transform.SetParent(parent, false); changed = true; }
            var compass = guide.transform as RectTransform;
            if (compass == null) throw new InvalidOperationException("The objective guide requires an authored UI RectTransform.");
            var fade = guide.GetComponent<CanvasGroup>();
            if (fade == null) { fade = guide.gameObject.AddComponent<CanvasGroup>(); changed = true; }
            var medallion = guide.GetComponent<Image>();
            if (medallion == null) { medallion = guide.gameObject.AddComponent<Image>(); changed = true; }
            var guideFields = new SerializedObject(guide);
            var arrow = guideFields.FindProperty("_arrow").objectReferenceValue as Image;
            if (arrow == null)
            {
                var direction = guide.transform.Find(DirectionName);
                if (direction == null)
                {
                    direction = new GameObject(DirectionName, typeof(RectTransform), typeof(Image)).transform;
                    direction.SetParent(guide.transform, false);
                    changed = true;
                }
                arrow = direction.GetComponent<Image>();
                if (arrow == null) { arrow = direction.gameObject.AddComponent<Image>(); changed = true; }
            }
            if (!arrow.transform.IsChildOf(guide.transform))
                throw new InvalidOperationException("Preserve the independently authored arrow in " + view.name);

            var distance = guide.transform.Find(DistanceName)?.GetComponent<Text>();
            if (distance == null)
            {
                var go = new GameObject(DistanceName, typeof(RectTransform), typeof(Text), typeof(Outline));
                go.transform.SetParent(guide.transform, false);
                distance = go.GetComponent<Text>();
                var outline = go.GetComponent<Outline>();
                outline.effectColor = new Color(.18f, .11f, .06f, 1f);
                outline.effectDistance = new Vector2(2f, -2f);
                changed = true;
            }

            changed |= Edit(guide.gameObject, () => { guide.gameObject.layer = parent.gameObject.layer; guide.gameObject.SetActive(true); });
            changed |= Edit(compass, () =>
            {
                compass.localScale = Vector3.one;
                compass.localRotation = Quaternion.identity;
                compass.anchorMin = compass.anchorMax = new Vector2(.5f, 1f);
                compass.pivot = new Vector2(.5f, 1f);
                compass.sizeDelta = new Vector2(CompassWidth, CompassHeight);
                // The card shares this top-centre anchor, so their offsets compare directly. World corners are not used:
                // a saved HUD canvas has zero scale and size until it renders, which collapsed the old measurement.
                compass.anchoredPosition = new Vector2(panel.anchoredPosition.x + panel.rect.center.x, panel.anchoredPosition.y + panel.rect.yMin - GapBelowPanel);
            });
            changed |= Edit(fade, () => { fade.alpha = 0f; fade.interactable = false; fade.blocksRaycasts = false; });
            changed |= Edit(medallion, () => { medallion.enabled = false; medallion.raycastTarget = false; });
            changed |= Edit(arrow.gameObject, () => { arrow.gameObject.layer = parent.gameObject.layer; arrow.gameObject.SetActive(true); });
            changed |= Edit(arrow, () =>
            {
                arrow.sprite = arrowSprite; arrow.preserveAspect = true; arrow.raycastTarget = false; arrow.enabled = false;
                arrow.color = new Color(.96f, .90f, .74f, 1f);
            });
            changed |= Edit(arrow.rectTransform, () =>
            {
                var rect = arrow.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = new Vector2(0f, -12f); rect.sizeDelta = new Vector2(ArrowSize, ArrowSize);
                rect.localScale = Vector3.one; rect.localRotation = Quaternion.Euler(0f, 0f, 90f);
            });
            changed |= Edit(distance.gameObject, () => distance.gameObject.layer = parent.gameObject.layer);
            changed |= Edit(distance.rectTransform, () =>
            {
                var rect = distance.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
                rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = new Vector2(0f, -20f);
                rect.sizeDelta = new Vector2(CompassWidth, 40f);
            });
            changed |= Edit(distance, () =>
            {
                distance.font = title.font;
                distance.fontSize = 36;
                distance.alignment = TextAnchor.MiddleCenter;
                distance.verticalOverflow = VerticalWrapMode.Overflow;
                distance.color = new Color(.98f, .94f, .84f, 1f);
                distance.raycastTarget = false;
                distance.enabled = false;
            });

            var marker = view.GetComponentInChildren<PlatformerQuestMarker>(true);
            if (marker == null)
            {
                var go = new GameObject(MarkerName, typeof(PlatformerQuestMarker));
                go.transform.SetParent(view.transform, false);
                marker = go.GetComponent<PlatformerQuestMarker>();
                changed = true;
            }
            var markerFields = new SerializedObject(marker);
            var icon = markerFields.FindProperty("_icon").objectReferenceValue as SpriteRenderer;
            var backing = markerFields.FindProperty("_backing").objectReferenceValue as SpriteRenderer;
            if (icon == null) icon = backing;
            if (icon == null)
            {
                var go = new GameObject("Quest Exclamation", typeof(SpriteRenderer));
                go.transform.SetParent(marker.transform, false);
                icon = go.GetComponent<SpriteRenderer>();
                changed = true;
            }
            if (!icon.transform.IsChildOf(marker.transform) || backing != null && !backing.transform.IsChildOf(marker.transform))
                throw new InvalidOperationException("Keep the saved marker artwork in " + view.name);
            changed |= Edit(marker.gameObject, () =>
            {
                marker.gameObject.name = MarkerName;
                marker.gameObject.layer = player.gameObject.layer;
                marker.gameObject.SetActive(true);
            });
            // The course HUD and dialogue use canvases. Keep titles and the previous glyph hidden.
            var captions = view.GetComponentsInChildren<TextMesh>(true)
                .Select(text => text.GetComponent<MeshRenderer>()).Where(item => item != null).ToArray();
            var captionRenderer = captions
                .OrderByDescending(item => SortingLayer.GetLayerValueFromID(item.sortingLayerID))
                .ThenByDescending(item => item.sortingOrder).FirstOrDefault();
            int markerLayer = captionRenderer != null ? captionRenderer.sortingLayerID : 0;
            int markerOrder = Mathf.Clamp(captionRenderer != null ? captionRenderer.sortingOrder + 1 : 12, 12, short.MaxValue);
            foreach (var caption in captions)
                if (caption.enabled) changed |= Edit(caption, () => caption.enabled = false);
            if (backing != null && backing != icon && backing.enabled) changed |= Edit(backing, () => backing.enabled = false);
            changed |= Edit(icon.gameObject, () =>
            {
                icon.gameObject.name = "Quest Exclamation";
                icon.gameObject.layer = player.gameObject.layer;
                icon.gameObject.SetActive(true);
            });
            changed |= Edit(icon.transform, () =>
            {
                icon.transform.localScale = Vector3.one * (.83f / questIcon.bounds.size.y);
            });
            changed |= Edit(icon, () =>
            {
                icon.sprite = questIcon;
                icon.color = Color.white;
                icon.sortingLayerID = markerLayer;
                icon.sortingOrder = markerOrder;
                icon.enabled = false;
            });
            changed |= Edit(marker, () =>
            {
                marker.enabled = true;
                markerFields.FindProperty("_icon").objectReferenceValue = icon;
                markerFields.FindProperty("_label").objectReferenceValue = null;
                markerFields.FindProperty("_backing").objectReferenceValue = null;
                markerFields.ApplyModifiedPropertiesWithoutUndo();
            });
            changed |= Edit(guide, () =>
            {
                guide.enabled = true;
                guideFields.FindProperty("_direction").objectReferenceValue = arrow.rectTransform;
                guideFields.FindProperty("_fade").objectReferenceValue = fade;
                guideFields.FindProperty("_medallion").objectReferenceValue = medallion;
                guideFields.FindProperty("_arrow").objectReferenceValue = arrow;
                guideFields.FindProperty("_distance").objectReferenceValue = distance;
                guideFields.FindProperty("_player").objectReferenceValue = player;
                guideFields.FindProperty("_marker").objectReferenceValue = marker;
                guideFields.FindProperty("_spriteForwardDegrees").floatValue = -90f;
                guideFields.FindProperty("_opacity").floatValue = .95f;
                guideFields.FindProperty("_pulseAmount").floatValue = .25f;
                guideFields.FindProperty("_blinkSpeed").floatValue = 1.5f;
                guideFields.ApplyModifiedPropertiesWithoutUndo();
            });
            changed |= Edit(view, () =>
            {
                var fields = new SerializedObject(view);
                fields.FindProperty("_questGuide").objectReferenceValue = guide;
                fields.ApplyModifiedPropertiesWithoutUndo();
            });
            return changed;
        }

        private static bool Edit(UnityEngine.Object target, Action apply)
        {
            string before = EditorJsonUtility.ToJson(target);
            apply();
            if (EditorJsonUtility.ToJson(target) == before) return false;
            EditorUtility.SetDirty(target);
            if (PrefabUtility.IsPartOfPrefabInstance(target)) PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            return true;
        }
    }
}
