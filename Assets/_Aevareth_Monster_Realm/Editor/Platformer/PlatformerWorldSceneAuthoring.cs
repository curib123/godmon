using System;
using System.Linq;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aevareth.Editor
{
    /// <summary>Explicit, narrow authoring of the existing World Map and course assets.</summary>
    public static partial class PlatformerWorldSceneAuthoring
    {
        private const string ScenePath = "Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity";
        private const string CoursePath = "Assets/_Aevareth_Monster_Realm/Prefabs/VerdantCourse.prefab";
        private const string PlatformerScenes = "Assets/_Aevareth_Monster_Realm/Scenes/Platformer";
        private const string VerdantScene = PlatformerScenes + "/Verdant Reach.unity";
        private const string TideglassScene = PlatformerScenes + "/Tideglass Coast.unity";
        private const string PlaceholderPath = "Assets/_Aevareth_Monster_Realm/Prefabs/TideglassPlaceholder.prefab";

        public static string CourseTemplatePath(SerializedProperty entry) =>
            AssetDatabase.GUIDToAssetPath(entry.FindPropertyRelative("TemplateGuid").stringValue);

        public static PlatformerAdventureView CourseTemplate(SerializedProperty entry) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(CourseTemplatePath(entry))?.GetComponent<PlatformerAdventureView>();

        public static void SetCourseTemplate(SerializedProperty entry, PlatformerAdventureView template)
        {
            var map = (Aevareth.Adventure.MapDefinition)entry.FindPropertyRelative("Map").objectReferenceValue;
            string prefabPath = AssetDatabase.GetAssetPath(template);
            if (map == null || template == null || template.CourseCamera == null || string.IsNullOrEmpty(prefabPath))
                throw new InvalidOperationException("A saved course with a camera and map is required for the Atlas.");
            entry.FindPropertyRelative("TemplateGuid").stringValue = AssetDatabase.AssetPathToGUID(prefabPath);
            var ids = map.Nodes.Where(node => node != null && template.CanRestoreLocation(map.Id, node.Id))
                .Select(node => node.Id).Distinct(StringComparer.Ordinal).ToArray();
            var locations = entry.FindPropertyRelative("TemplateLocations");
            locations.arraySize = ids.Length;
            for (int i = 0; i < ids.Length; i++) locations.GetArrayElementAtIndex(i).stringValue = ids[i];
        }

        [MenuItem("Tools/Aevareth/Project/Refresh Atlas Course Checkpoints")]
        public static void RefreshAtlasCourseCheckpoints()
        {
            RequireIdleCleanScenes();
            CommerceShellBuilder.Guard(allowScopedSession: true);
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var owner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var fields = new SerializedObject(owner);
                var entries = fields.FindProperty("_courseScenes");
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var entry = entries.GetArrayElementAtIndex(i);
                    SetCourseTemplate(entry, CourseTemplate(entry));
                }
                if (fields.ApplyModifiedPropertiesWithoutUndo() && !EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Could not save the Atlas checkpoint registry.");
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [MenuItem("Tools/Aevareth/Project/Author Independent Platformer Scenes")]
        public static void AuthorIndependentScenes()
        {
            RequireIdleCleanScenes();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(VerdantScene) != null)
                throw new InvalidOperationException("The Verdant scene already exists; edit it in the Inspector.");
            var verdant = AssetDatabase.LoadAssetAtPath<GameObject>(CoursePath);
            var first = AssetDatabase.LoadAssetAtPath<Aevareth.Adventure.MapDefinition>("Assets/_Aevareth_Monster_Realm/Data/Adventure/Maps/verdant-reach.asset");
            var second = AssetDatabase.LoadAssetAtPath<Aevareth.Adventure.MapDefinition>("Assets/_Aevareth_Monster_Realm/Data/Adventure/Maps/tideglass-coast.asset");
            if (verdant == null || first == null || second == null) throw new InvalidOperationException("Course or world data is missing.");
            if (!AssetDatabase.IsValidFolder(PlatformerScenes)) AssetDatabase.CreateFolder("Assets/_Aevareth_Monster_Realm/Scenes", "Platformer");
            var placeholder = AssetDatabase.LoadAssetAtPath<GameObject>(PlaceholderPath);
            if (placeholder == null) placeholder = CreatePlaceholder();
            var placeholderView = placeholder.GetComponent<PlatformerAdventureView>();
            if (placeholderView == null || placeholderView.CourseCamera == null ||
                !placeholderView.SupportsLocation("tideglass-coast", "arrival") ||
                placeholderView.GetComponentsInChildren<PlatformerStoryPoint>(true).Length != 0)
                throw new InvalidOperationException("The existing placeholder does not match the expected empty Tideglass entry.");
            var initial = SceneManager.GetActiveScene();
            if (Application.isBatchMode && SceneManager.sceneCount == 1 && string.IsNullOrEmpty(initial.path) &&
                !initial.isDirty && initial.rootCount == 0)
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TideglassScene) == null) SaveCourseScene(TideglassScene, placeholder);

            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            Scene courseScene = default;
            try
            {
                if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                var roots = scene.GetRootGameObjects();
                var owner = roots.SelectMany(r => r.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var old = roots.SelectMany(r => r.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                var fields = new SerializedObject(owner);
                if (fields.FindProperty("_verdantCourse").objectReferenceValue != old || old.transform.parent != null ||
                    PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(old.gameObject) != CoursePath)
                    throw new InvalidOperationException("The existing course binding is not the expected Verdant prefab.");
                courseScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                var viewFields = new SerializedObject(old);
                viewFields.FindProperty("_owner").objectReferenceValue = null;
                viewFields.ApplyModifiedPropertiesWithoutUndo();
                var presentation = old.GetComponent<PlatformerStoryPresentation>();
                if (presentation == null) throw new InvalidOperationException("The authored Verdant story presentation is missing.");
                var presentationFields = new SerializedObject(presentation);
                presentationFields.FindProperty("_owner").objectReferenceValue = null;
                presentationFields.ApplyModifiedPropertiesWithoutUndo();
                fields.FindProperty("_verdantCourse").objectReferenceValue = null;
                var courses = fields.FindProperty("_courseScenes");
                courses.arraySize = 2;
                var maps = new[] { first, second };
                var templates = new[] { AssetDatabase.LoadAssetAtPath<GameObject>(CoursePath).GetComponent<PlatformerAdventureView>(),
                    AssetDatabase.LoadAssetAtPath<GameObject>(PlaceholderPath).GetComponent<PlatformerAdventureView>() };
                var paths = new[] { VerdantScene, TideglassScene };
                for (int i = 0; i < maps.Length; i++)
                {
                    var entry = courses.GetArrayElementAtIndex(i);
                    entry.FindPropertyRelative("Map").objectReferenceValue = maps[i];
                    SetCourseTemplate(entry, templates[i]);
                    entry.FindPropertyRelative("ScenePath").stringValue = paths[i];
                }
                fields.ApplyModifiedPropertiesWithoutUndo();
                SceneManager.MoveGameObjectToScene(old.gameObject, courseScene);
                EditorSceneManager.MarkSceneDirty(courseScene);
                if (!EditorSceneManager.SaveScene(courseScene, VerdantScene)) throw new InvalidOperationException("The Verdant scene could not be saved.");
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("The World Map scene could not be saved.");
            }
            finally
            {
                if (courseScene.IsValid() && courseScene.isLoaded) EditorSceneManager.CloseScene(courseScene, true);
                if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
            var buildScenes = EditorBuildSettings.scenes.ToList();
            foreach (string path in new[] { VerdantScene, TideglassScene })
                if (!buildScenes.Any(item => item.path == path)) buildScenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = buildScenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        private static void SaveCourseScene(string path, GameObject prefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                instance.SetActive(false);
                if (!EditorSceneManager.SaveScene(scene, path)) throw new InvalidOperationException("Could not save " + path);
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        private static GameObject CreatePlaceholder()
        {
            var root = new GameObject("Tideglass Placeholder", typeof(PlatformerAdventureView));
            root.SetActive(false);
            try
            {
                var cameraObject = new GameObject("Placeholder Camera", typeof(Camera), typeof(PlatformerCamera));
                cameraObject.transform.SetParent(root.transform, false);
                cameraObject.transform.localPosition = new Vector3(0f, 0f, -10f);
                var camera = cameraObject.GetComponent<Camera>();
                camera.orthographic = true;
                camera.backgroundColor = new Color(.06f, .15f, .19f);
                var canvasObject = new GameObject("Placeholder HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvasObject.transform.SetParent(root.transform, false);
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                canvasObject.GetComponent<Canvas>().sortingOrder = 100;
                var scaler = canvasObject.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                var safe = new GameObject("Safe Area", typeof(RectTransform), typeof(AevarethSafeArea));
                safe.transform.SetParent(canvasObject.transform, false);
                var safeRect = (RectTransform)safe.transform;
                safeRect.anchorMin = Vector2.zero; safeRect.anchorMax = Vector2.one;
                safeRect.offsetMin = safeRect.offsetMax = Vector2.zero;
                var title = PlaceholderText("Title", safe.transform, "TIDEGLASS COAST", 64, new Vector2(0f, 270f), new Vector2(900f, 120f));
                var notice = PlaceholderText("Notice", safe.transform, "The shores of Tideglass are still being prepared.\nReturn to the World Map to continue your journey.", 38, new Vector2(0f, 80f), new Vector2(850f, 230f));
                title.color = new Color(.93f, .83f, .55f); notice.color = new Color(.88f, .92f, .88f);
                var buttonObject = new GameObject("World Map Button", typeof(RectTransform), typeof(Image), typeof(Button));
                buttonObject.transform.SetParent(safe.transform, false);
                var rect = (RectTransform)buttonObject.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = new Vector2(0f, -180f); rect.sizeDelta = new Vector2(560f, 140f);
                buttonObject.GetComponent<Image>().color = new Color(.25f, .34f, .29f);
                var label = PlaceholderText("Label", buttonObject.transform, "WORLD MAP", 42, Vector2.zero, new Vector2(500f, 100f));
                label.color = new Color(.96f, .88f, .64f); label.raycastTarget = false;
                var fields = new SerializedObject(root.GetComponent<PlatformerAdventureView>());
                fields.FindProperty("_camera").objectReferenceValue = cameraObject.GetComponent<PlatformerCamera>();
                fields.FindProperty("_worldsButton").objectReferenceValue = buttonObject.GetComponent<Button>();
                fields.FindProperty("_placeholderWorldId").stringValue = "tideglass-coast";
                fields.FindProperty("_placeholderEntryId").stringValue = "arrival";
                fields.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, PlaceholderPath) ?? throw new InvalidOperationException("Could not save the placeholder.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static Text PlaceholderText(string name, Transform parent, string value, int size, Vector2 position, Vector2 dimensions)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = dimensions;
            var text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value; text.fontSize = size; text.alignment = TextAnchor.MiddleCenter;
            return text;
        }
        private static readonly string[] TopDownRoots =
        {
            "Full Screen Exploration", "Map Header Sky Environment", "Map Route Viewport",
            "Map Header Readability", "Map Footer Readability", "Aevareth Map Brand", "Region Header",
            "Journey Profile HUD", "Map Bottom Navigation", "Map Journey Caption", "Map Templates"
        };
        private static readonly string[] TopDownAssets =
        {
            "Assets/_Aevareth_Monster_Realm/Prefabs/UI/Components/AevarethExplorationNode.prefab",
            "Assets/_Aevareth_Monster_Realm/Resources/Aevareth/UI/ExplorationNodeStyle.asset"
        };

        internal static void RequireIdleCleanScenes()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Wait for an idle Edit Mode Editor before authoring the World Map.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Preserve unsaved scenes before authoring the World Map.");
        }

        [MenuItem("Tools/Aevareth/Project/Remove Top Down Adventure Presentation")]
        public static void RemoveTopDownAdventure()
        {
            RequireIdleCleanScenes();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(VerdantScene) != null)
                throw new InvalidOperationException("The platformer already has an independent scene; the old migration must not run again.");
            RequireNoOtherAssetDependencies(true);
            StoryDialogueBuilder.AuthorPlatformerTutorialInstructions();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            try
            {
                if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                var roots = scene.GetRootGameObjects();
                var owner = roots.SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var course = roots.SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                if (new SerializedObject(owner).FindProperty("_verdantCourse").objectReferenceValue != course ||
                    PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(course.gameObject) != CoursePath)
                    throw new InvalidOperationException("Preserve the existing Verdant course binding before removing the old presentation.");
                var content = owner.transform.Find("Portrait Content");
                if (content == null) throw new InvalidOperationException("The authored World Map Portrait Content is missing.");

                foreach (var child in content.Cast<Transform>().Where(child => TopDownRoots.Contains(child.name)).ToArray())
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                // This component lived on retained Portrait Content, outside the removed screen trees.
                foreach (var component in content.GetComponents<MonoBehaviour>().Where(component => component != null && component.GetType().Name == "MapAdventureHud").ToArray())
                    UnityEngine.Object.DestroyImmediate(component);

                AuthorCourseHomeButton();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("The World Map scene could not be saved.");
                RequireNoOtherAssetDependencies(false);
                foreach (var path in TopDownAssets)
                    if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets)) && !AssetDatabase.DeleteAsset(path))
                        throw new InvalidOperationException("The unused top down presentation asset could not be removed: " + path);
                Debug.Log("Removed the top down adventure presentation; retained Atlas, shared overlays and the existing Verdant course.");
            }
            finally
            {
                if (opened && scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void RequireNoOtherAssetDependencies(bool allowOldScene)
        {
            var consumers = AssetDatabase.GetAllAssetPaths()
                .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && !AssetDatabase.IsValidFolder(path) &&
                    !TopDownAssets.Contains(path) && (!allowOldScene || path != ScenePath))
                .Where(path => AssetDatabase.GetDependencies(path, false).Any(dependency => TopDownAssets.Contains(dependency)))
                .ToArray();
            if (consumers.Length != 0)
                throw new InvalidOperationException("Keep the old presentation assets while other saved assets reference them: " + string.Join(", ", consumers));
        }

        [MenuItem("Tools/Aevareth/Rename Verdant Locations Button To Home")]
        public static void RenameCourseHomeButton()
        {
            RequireIdleCleanScenes();
            AuthorCourseHomeButton();
        }

        private static void AuthorCourseHomeButton()
        {
            var course = PrefabUtility.LoadPrefabContents(CoursePath);
            try
            {
                var view = course.GetComponent<PlatformerAdventureView>();
                if (view == null) throw new InvalidOperationException("The Verdant course presenter is missing.");
                var fields = new SerializedObject(view);
                var home = fields.FindProperty("_homeButton");
                var button = home?.objectReferenceValue as Button;
                var controls = course.transform.Find("Platformer HUD/Safe Controls");
                if (button == null || button.transform.parent != controls)
                    throw new InvalidOperationException("The authored course Home button binding is missing.");
                var label = button.GetComponentInChildren<Text>(true);
                if (label == null) throw new InvalidOperationException("The authored course Home label is missing.");
                button.name = "PlatformerHomeButton";
                label.text = "Home";
                home.objectReferenceValue = button;
                fields.ApplyModifiedPropertiesWithoutUndo();
                if (PrefabUtility.SaveAsPrefabAsset(course, CoursePath) == null)
                    throw new InvalidOperationException("The course Home navigation could not be saved.");
            }
            finally { PrefabUtility.UnloadPrefabContents(course); }
        }

        [MenuItem("Tools/Aevareth/Connect Verdant Platformer")]
        public static void ConnectCourse()
        {
            RequireIdleCleanScenes();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(VerdantScene) != null)
                throw new InvalidOperationException("The course is already bound through the independent-scene registry.");
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            try
            {
                if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                var roots = scene.GetRootGameObjects();
                var owner = roots.SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var course = roots.SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                BindCourse(owner, course);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("The World Map scene could not be saved.");
            }
            finally
            {
                if (opened && scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void BindCourse(WorldMapScreen owner, PlatformerAdventureView course)
        {
            var ownerFields = new SerializedObject(owner);
            var courseFields = new SerializedObject(course);
            ownerFields.FindProperty("_verdantCourse").objectReferenceValue = course;
            courseFields.FindProperty("_owner").objectReferenceValue = owner;
            ownerFields.ApplyModifiedPropertiesWithoutUndo();
            courseFields.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(course);
        }

        [MenuItem("Tools/Aevareth/Project/Remove Legacy Encounter Overlay")]
        public static void RemoveLegacyEncounterOverlay()
        {
            RequireIdleCleanScenes();
            const string settingsPath = "Assets/_Aevareth_Monster_Realm/Prefabs/UI/CommerceShell.prefab";
            var settings = PrefabUtility.LoadPrefabContents(settingsPath);
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            try
            {
                var help = settings.GetComponentsInChildren<Text>(true).Single(t => t.name == "Actual Journey Help");
                string oldWild = "Wild encounters enter battle automatically.";
                string newWild = "Acknowledge a wild encounter to start battle.";
                string oldSkills = "Use four equipped skills, with finite uses.";
                string newSkills = "Use up to four equipped skills, with finite uses.";
                if (!(help.text.Contains(oldWild) || help.text.Contains(newWild)) ||
                    !(help.text.Contains(oldSkills) || help.text.Contains(newSkills)))
                    throw new InvalidOperationException("The authored help text differs from the expected version.");
                if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                var roots = scene.GetRootGameObjects();
                var owner = roots.SelectMany(r => r.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var shared = new SerializedObject(owner).FindProperty("_storyDialogue").objectReferenceValue as StoryDialogueView;
                var overlays = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Where(t => t.name == "Encounter Overlay").ToArray();
                if (shared == null || overlays.Length != 1 || shared.transform.IsChildOf(overlays[0]) ||
                    overlays[0].Find("Map Modal Portrait") == null || overlays[0].Find("DialogueBackButton") == null ||
                    !overlays[0].GetComponentsInChildren<Button>(true).Any(b => b.name == "MapBattleButton"))
                    throw new InvalidOperationException("The existing encounter overlay or shared dialogue does not match the expected scene.");
                var overlay = overlays[0];
                foreach (var component in roots.SelectMany(r => r.GetComponentsInChildren<Component>(true)))
                {
                    if (component == null || component.transform.IsChildOf(overlay)) continue;
                    var property = new SerializedObject(component).GetIterator();
                    while (property.Next(true))
                    {
                        if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                        var target = property.objectReferenceValue;
                        var targetTransform = target is GameObject targetObject ? targetObject.transform : (target as Component)?.transform;
                        if (component is Transform && component.transform == overlay.parent && targetTransform == overlay &&
                            property.propertyPath.StartsWith("m_Children.Array.data[", StringComparison.Ordinal)) continue;
                        if (targetTransform != null && targetTransform.IsChildOf(overlay))
                            throw new InvalidOperationException(component.name + " still references the legacy encounter overlay via " + property.propertyPath);
                    }
                }
                Undo.DestroyObjectImmediate(overlay.gameObject);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("The World Map scene could not be saved.");
                string updated = help.text.Replace(oldWild, newWild).Replace(oldSkills, newSkills);
                if (updated != help.text)
                {
                    help.text = updated;
                    if (PrefabUtility.SaveAsPrefabAsset(settings, settingsPath) == null)
                        throw new InvalidOperationException("The existing settings prefab could not be saved.");
                }
                Debug.Log("Removed the legacy encounter overlay and refreshed existing help text.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(settings);
                if (opened && scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        [MenuItem("Tools/Aevareth/Place Inactive Verdant Course")]
        public static void PlaceCourse()
        {
            RequireIdleCleanScenes();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(VerdantScene) != null)
                throw new InvalidOperationException("The course already lives in its independent scene.");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoursePath);
            if (prefab == null) throw new InvalidOperationException("The Verdant course prefab is missing.");
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            try
            {
                if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                var roots = scene.GetRootGameObjects();
                var owner = roots.SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var existing = roots.SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).ToArray();
                if (existing.Length != 0)
                {
                    if (existing.Length == 1 && !existing[0].gameObject.activeSelf &&
                        new SerializedObject(existing[0]).FindProperty("_owner").objectReferenceValue == owner) return;
                    throw new InvalidOperationException("The World Map scene already contains a different platformer course.");
                }
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(instance, "Place inactive Verdant course");
                instance.SetActive(false);
                var view = instance.GetComponent<PlatformerAdventureView>();
                if (view == null) throw new InvalidOperationException("The course has no adventure presenter.");
                BindCourse(owner, view);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("The World Map scene could not be saved.");
                Debug.Log("Placed inactive Verdant course in " + ScenePath);
            }
            finally
            {
                if (opened && scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
