using System;
using System.Collections.Generic;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Aevareth.Editor
{
    public static partial class PlatformerWorldSceneAuthoring
    {
        private const string CampaignRoot = "Assets/_Aevareth_Monster_Realm/";
        private const string CampaignMarker = "Authored Campaign Course";
        private static readonly string[] CampaignWorlds = { "tideglass-coast", "emberfall-peaks", "zephyr-heights",
            "stormforge-reach", "frostveil-expanse", "dawnspire-sanctuary", "umbral-hollow", "venomfen-marsh", "astral-reverie" };

        [MenuItem("Tools/Aevareth/Project/Author Selected Campaign Course")]
        public static void AuthorCampaignWorld()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            var initial = SceneManager.GetActiveScene();
            if (SceneManager.sceneCount == 1 && string.IsNullOrEmpty(initial.path) && !initial.isDirty && initial.rootCount == 0)
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            string id = Environment.GetEnvironmentVariable("AEVARETH_AUTHOR_WORLD");
            if (!CampaignWorlds.Contains(id)) throw new InvalidOperationException("AEVARETH_AUTHOR_WORLD must select one successor world; Verdant is extended separately.");
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(CampaignRoot + "Data/Adventure/Maps/" + id + ".asset");
            var catalog = RealmAdventureCatalog.Load();
            if (map == null || map.Id != id || map.Nodes == null || map.Nodes.Length == 0 ||
                map.Nodes.Any(node => node == null || string.IsNullOrWhiteSpace(node.Id)) ||
                map.Nodes.Select(node => node.Id).Distinct(StringComparer.Ordinal).Count() != map.Nodes.Length ||
                catalog == null || !catalog.IsWorldStoryValid(id))
                throw new InvalidOperationException("The selected world has incomplete or conflicting authored content.");
            string path = id == "tideglass-coast" ? PlaceholderPath : CampaignRoot + "Prefabs/" + map.DisplayName.Replace(" ", "") + "Course.prefab";
            string scenePath = PlatformerScenes + "/" + map.DisplayName + ".unity";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null && existing.transform.Find(CampaignMarker) != null)
            {
                VerifyCampaignCourse(existing, map);
                EnsureCampaignScene(scenePath, path);
                RegisterCampaignCourse(map, path, scenePath);
                return;
            }
            if (existing != null && (id != "tideglass-coast" || existing.GetComponent<PlatformerAdventureView>() == null ||
                new SerializedObject(existing.GetComponent<PlatformerAdventureView>()).FindProperty("_placeholderWorldId").stringValue != id))
                throw new InvalidOperationException("Preserve the existing non-generated course instead of rebuilding it: " + path);
            var preview = EditorSceneManager.NewPreviewScene();
            GameObject clone = null, target = null;
            long previousViewId = 0;
            try
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(CoursePath);
                if (source == null) throw new InvalidOperationException("The canonical authored player/HUD course template is missing.");
                clone = (GameObject)PrefabUtility.InstantiatePrefab(source, preview);
                clone.SetActive(false);
                PrefabUtility.UnpackPrefabInstance(clone, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                BuildCampaignCourse(clone, map);
                VerifyCampaignCourse(clone, map);
                if (existing != null)
                {
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(existing.GetComponent<PlatformerAdventureView>(), out string _, out previousViewId);
                    target = PrefabUtility.LoadPrefabContents(path);
                    TransferCampaignCourse(clone, target);
                    VerifyCampaignCourse(target, map);
                }
                var saved = PrefabUtility.SaveAsPrefabAsset(target != null ? target : clone, path);
                if (saved == null) throw new InvalidOperationException("Could not save " + path);
                if (previousViewId != 0)
                {
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(saved.GetComponent<PlatformerAdventureView>(), out string _, out long currentId);
                    if (currentId != previousViewId) throw new InvalidOperationException("The upgraded Tideglass presenter must retain its saved file identity.");
                }
            }
            finally
            {
                if (target != null) PrefabUtility.UnloadPrefabContents(target);
                if (clone != null) Object.DestroyImmediate(clone);
                EditorSceneManager.ClosePreviewScene(preview);
            }
            EnsureCampaignScene(scenePath, path);
            RegisterCampaignCourse(map, path, scenePath);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/Aevareth/Project/Stabilize Campaign Backdrops")]
        public static void StabilizeCampaignBackdrops()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            foreach (string id in CampaignWorlds)
            {
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(CampaignRoot + "Data/Adventure/Maps/" + id + ".asset");
                string path = id == "tideglass-coast" ? PlaceholderPath : CampaignRoot + "Prefabs/" + map.DisplayName.Replace(" ", "") + "Course.prefab";
                var course = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (course.transform.Find(CampaignMarker) == null) throw new InvalidOperationException("Only campaign-authored courses can be updated: " + id);
                    var camera = course.GetComponent<PlatformerAdventureView>().CourseCamera;
                    var background = course.GetComponentsInChildren<SpriteRenderer>(true).Single(item => item.name == "World Distant Scenery").transform;
                    background.SetParent(camera.transform, false);
                    background.localPosition = new Vector3(0f, 0f, 11f);
                    var fields = new SerializedObject(course.GetComponent<PlatformerParallax>());
                    var layers = fields.FindProperty("_layers");
                    int index = Enumerable.Range(0, layers.arraySize).Single(i => layers.GetArrayElementAtIndex(i).FindPropertyRelative("Transform").objectReferenceValue == background);
                    layers.GetArrayElementAtIndex(index).FindPropertyRelative("Factor").vector2Value = Vector2.zero;
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    NormalizeCampaignActorIdentities(course.GetComponent<PlatformerAdventureView>(), map);
                    VerifyCampaignCourse(course, map);
                    if (PrefabUtility.SaveAsPrefabAsset(course, path) == null) throw new InvalidOperationException("Could not save the course backdrop: " + id);
                }
                finally { PrefabUtility.UnloadPrefabContents(course); }
            }
            AssetDatabase.SaveAssets();
        }

        // Opening a world at its first location places the character at the course's west edge, in front of the boundary wall.
        // The arrival checkpoint stays where it was, so a fall after reaching it still returns there.
        [MenuItem("Tools/Aevareth/Project/Align Campaign First Respawn")]
        public static void AlignCampaignFirstRespawn()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            foreach (string id in CampaignWorlds.Prepend("verdant-reach"))
            {
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(CampaignRoot + "Data/Adventure/Maps/" + id + ".asset");
                string path = id == "tideglass-coast" ? PlaceholderPath : CampaignRoot + "Prefabs/" + (id == "verdant-reach" ? "Verdant" : map.DisplayName.Replace(" ", "")) + "Course.prefab";
                var course = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    PlaceFirstRespawn(course, id);
                    if (PrefabUtility.SaveAsPrefabAsset(course, path) == null) throw new InvalidOperationException("Could not save the first respawn: " + id);
                }
                finally { PrefabUtility.UnloadPrefabContents(course); }
            }
            // Verdant Reach's saved scene shortens its course, so its west edge is read from the scene instance.
            var scene = EditorSceneManager.OpenScene(CampaignRoot + "Scenes/Platformer/Verdant Reach.unity", OpenSceneMode.Additive);
            try
            {
                PlaceFirstRespawn(scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single().gameObject, "verdant-reach");
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the Verdant Reach first respawn.");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
            AssetDatabase.SaveAssets();
        }

        private static void PlaceFirstRespawn(GameObject course, string id)
        {
            var arrival = course.GetComponentsInChildren<PlatformerStoryPoint>(true).Single(point => point.Matches(id, "arrival"));
            var fields = new SerializedObject(arrival);
            var player = ((Rigidbody2D)fields.FindProperty("_player").objectReferenceValue).GetComponent<CapsuleCollider2D>();
            var wall = course.transform.Find("Course Boundaries/West Boundary").GetComponent<BoxCollider2D>();
            var entry = course.transform.Find("Entry Spawn");
            if (entry == null) throw new InvalidOperationException("The course needs its Entry Spawn: " + id);
            float halfWidth = player.size.x * Mathf.Abs(player.transform.lossyScale.x) * .5f;
            float inner = wall.transform.TransformPoint(wall.offset).x + Mathf.Abs(wall.size.x * wall.transform.lossyScale.x) * .5f;
            var ground = course.GetComponentsInChildren<BoxCollider2D>(true).Where(item => item.enabled && !item.isTrigger && item != wall).ToArray();
            var triggers = course.GetComponentsInChildren<PlatformerStoryPoint>(true).Select(point => point.GetComponent<BoxCollider2D>()).ToArray();
            float y = entry.position.y, x = float.NaN;
            for (int sample = 0; sample <= 120 && float.IsNaN(x); sample++)
            {
                float candidate = inner + halfWidth + .6f + sample * .1f;
                bool supported = ground.Any(item =>
                {
                    float half = Mathf.Abs(item.size.x * item.transform.lossyScale.x) * .5f, center = item.transform.TransformPoint(item.offset).x;
                    float top = item.transform.TransformPoint(item.offset + Vector2.up * item.size.y * .5f).y;
                    return candidate >= center - half + halfWidth && candidate <= center + half - halfWidth && Mathf.Abs(y - top) < .1f;
                });
                bool clear = triggers.All(trigger => Mathf.Abs(candidate - trigger.transform.position.x) > Mathf.Abs(trigger.size.x * trigger.transform.lossyScale.x) * .5f + halfWidth);
                if (supported && clear) x = candidate;
            }
            if (float.IsNaN(x)) throw new InvalidOperationException("The west edge needs stable, clear ground: " + id);
            var first = course.transform.Find("First Respawn");
            if (first == null) { first = new GameObject("First Respawn").transform; first.SetParent(course.transform, false); }
            first.position = new Vector3(x, y, entry.position.z);
            fields.FindProperty("_entry").objectReferenceValue = first;
            var arrivalCheckpoint = course.transform.Find("Checkpoint - arrival");
            if (arrivalCheckpoint != null) fields.FindProperty("_checkpoint").objectReferenceValue = arrivalCheckpoint;
            fields.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("First respawn " + id + " x=" + x + " wall=" + inner);
        }

        // The foreground band sits on the ground in front of the character. A vertical factor above zero lifts it off the ground
        // whenever the camera rises with a jump, so it stays fixed vertically and only the distant depths follow the camera.
        [MenuItem("Tools/Aevareth/Project/Lock Campaign Foreground To Ground")]
        public static void LockCampaignForegroundToGround()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            foreach (string id in CampaignWorlds)
            {
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(CampaignRoot + "Data/Adventure/Maps/" + id + ".asset");
                string path = id == "tideglass-coast" ? PlaceholderPath : CampaignRoot + "Prefabs/" + map.DisplayName.Replace(" ", "") + "Course.prefab";
                var course = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var fields = new SerializedObject(course.GetComponent<PlatformerParallax>());
                    var layers = fields.FindProperty("_layers");
                    int locked = 0;
                    for (int i = 0; i < layers.arraySize; i++)
                    {
                        var layer = layers.GetArrayElementAtIndex(i);
                        if (!((Transform)layer.FindPropertyRelative("Transform").objectReferenceValue).name.StartsWith("Foreground Tile", StringComparison.Ordinal)) continue;
                        var factor = layer.FindPropertyRelative("Factor");
                        factor.vector2Value = new Vector2(factor.vector2Value.x, 0f);
                        locked++;
                    }
                    if (locked != 3) throw new InvalidOperationException("Expected three foreground tiles: " + id);
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    if (PrefabUtility.SaveAsPrefabAsset(course, path) == null) throw new InvalidOperationException("Could not save the foreground depth: " + id);
                }
                finally { PrefabUtility.UnloadPrefabContents(course); }
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/Aevareth/Project/Brighten Campaign Atmosphere")]
        public static void BrightenCampaignAtmosphere()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            foreach (string id in CampaignWorlds)
            {
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(CampaignRoot + "Data/Adventure/Maps/" + id + ".asset");
                string path = id == "tideglass-coast" ? PlaceholderPath : CampaignRoot + "Prefabs/" + map.DisplayName.Replace(" ", "") + "Course.prefab";
                var course = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var atmosphere = course.GetComponent<PlatformerAdventureView>().CourseCamera.transform.Find("Elemental Atmosphere");
                    var systems = atmosphere != null ? atmosphere.GetComponentsInChildren<ParticleSystem>(true) : null;
                    if (systems == null || systems.Length != 3) throw new InvalidOperationException("Expected three atmosphere systems: " + id);
                    for (int i = 0; i < 3; i++) ApplyAtmosphereLook(systems[i], map.Accent, i);
                    var gradient = new Gradient();
                    gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .25f), new GradientAlphaKey(0f, 1f) });
                    foreach (var system in systems) { var fade = system.colorOverLifetime; fade.color = gradient; }
                    if (PrefabUtility.SaveAsPrefabAsset(course, path) == null) throw new InvalidOperationException("Could not save the atmosphere: " + id);
                }
                finally { PrefabUtility.UnloadPrefabContents(course); }
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/Aevareth/Project/Polish Campaign Labels")]
        public static void PolishCampaignLabels()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            foreach (string id in CampaignWorlds)
            {
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(CampaignRoot + "Data/Adventure/Maps/" + id + ".asset");
                string path = id == "tideglass-coast" ? PlaceholderPath : CampaignRoot + "Prefabs/" + map.DisplayName.Replace(" ", "") + "Course.prefab";
                var course = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (course.transform.Find(CampaignMarker) == null) throw new InvalidOperationException("Only campaign-authored labels can be updated: " + id);
                    PolishCampaignActorLabels(course.GetComponent<PlatformerAdventureView>(), map);
                    VerifyCampaignCourse(course, map);
                    if (PrefabUtility.SaveAsPrefabAsset(course, path) == null) throw new InvalidOperationException("Could not save the course labels: " + id);
                }
                finally { PrefabUtility.UnloadPrefabContents(course); }
            }
            AssetDatabase.SaveAssets();
        }

        private static void BuildCampaignCourse(GameObject course, MapDefinition map)
        {
            var motor = course.GetComponentInChildren<PlatformerMotor>(true);
            var follow = course.GetComponentInChildren<PlatformerCamera>(true);
            var hud = course.transform.Find("Platformer HUD");
            var spawn = course.transform.Find("Entry Spawn");
            if (motor == null || follow == null || hud == null || spawn == null || course.GetComponent<PlatformerRespawn>() == null)
                throw new InvalidOperationException("The canonical movement, camera, HUD and respawn bindings are required.");
            Transform TopChild(Transform child) { while (child.parent != course.transform) child = child.parent; return child; }
            var keep = new[] { TopChild(motor.transform), TopChild(follow.transform), hud, spawn };
            foreach (var child in course.transform.Cast<Transform>().Where(child => !keep.Contains(child)).ToArray()) Object.DestroyImmediate(child.gameObject);
            course.name = map.DisplayName + " Course";
            var view = course.GetComponent<PlatformerAdventureView>();
            var fields = new SerializedObject(view);
            fields.FindProperty("_owner").objectReferenceValue = null;
            fields.FindProperty("_storyPoints").arraySize = 0;
            fields.FindProperty("_placeholderWorldId").stringValue = string.Empty;
            fields.FindProperty("_placeholderEntryId").stringValue = string.Empty;
            fields.ApplyModifiedPropertiesWithoutUndo();
            var parallax = course.GetComponent<PlatformerParallax>();
            if (parallax == null) parallax = course.AddComponent<PlatformerParallax>();
            var layerFields = new SerializedObject(parallax);
            layerFields.FindProperty("_camera").objectReferenceValue = follow.transform;
            layerFields.FindProperty("_layers").arraySize = 0;
            layerFields.ApplyModifiedPropertiesWithoutUndo();
            new GameObject(CampaignMarker).transform.SetParent(course.transform, false);
            const float ground = 0f, step = 8f;
            var main = CampaignMainRoute(map);
            var optional = map.Nodes.Where(node => !main.Contains(node)).ToArray();
            AppendCourseLocations(course, map, main.ToArray(), 0f, step, ground);
            AppendCourseLocations(course, map, optional, -step, -step, ground);
            float min = -step * optional.Length - 16f, max = step * (main.Count - 1) + 8f;
            var platform = AssetDatabase.LoadAssetAtPath<GameObject>(CampaignRoot + "Prefabs/" + (map.Element == MapElement.Poison ? "VerdantPlatform.prefab" : "TideglassPlatform.prefab"));
            if (platform == null) throw new InvalidOperationException("The authored shared ground prefab is missing.");
            var route = new GameObject("Campaign Ground").transform;route.SetParent(course.transform, false);
            AddGroundRoute(course, route, platform, min, max, ground, CampaignGroundTint(map.Element));
            AdjustCourseCheckpoints(course, map);
            AddCampaignElevations(course, platform, min + 3f, ground, CampaignGroundTint(map.Element));
            var boundaries = new GameObject("Course Boundaries").transform;boundaries.SetParent(course.transform, false);
            foreach (float x in new[] { min - .4f, max + .4f })
            {
                var wall = new GameObject(x < 0f ? "West Boundary" : "East Boundary", typeof(BoxCollider2D));wall.transform.SetParent(boundaries, false);
                wall.transform.localPosition = new Vector3(x, ground + 4f, 0);wall.GetComponent<BoxCollider2D>().size = new Vector2(.4f, 12f);
            }
            spawn.localPosition = new Vector3(-2.5f, ground + .03f, 0f);
            var body = CampaignPlayerBody(course);body.transform.localPosition = spawn.localPosition;body.linearVelocity = Vector2.zero;
            CampaignReference(course.GetComponent<PlatformerRespawn>(), "_spawn", spawn);
            CampaignReference(course.GetComponent<PlatformerRespawn>(), "_player", body);
            follow.transform.localPosition = new Vector3(spawn.localPosition.x, ground + 4f, -10f);
            var cameraFields = new SerializedObject(follow);
            cameraFields.FindProperty("_bounds").rectValue = new Rect(min, ground - 5f, max - min, 18f);
            cameraFields.FindProperty("_offset").vector2Value = new Vector2(0f, 4f);
            cameraFields.ApplyModifiedPropertiesWithoutUndo();
            AddCampaignScenery(course, map, follow, parallax);
            AppendActorBindings(view, map);
            var objective = course.GetComponentInChildren<PlatformerObjectivePanel>(true);
            if (objective != null)
            {
                var objectiveFields = new SerializedObject(objective);
                ((Text)objectiveFields.FindProperty("_worldName").objectReferenceValue).text = map.DisplayName;
                ((Text)objectiveFields.FindProperty("_objective").objectReferenceValue).text = "Follow the story markers. Optional paths extend west.";
            }
        }

        internal static PlatformerStoryPoint[] AppendCourseLocations(GameObject course, MapDefinition map, MapNodeDefinition[] nodes, float startX, float step, float ground)
        {
            if (course == null || map == null || nodes == null || Mathf.Abs(step) < 4f) throw new ArgumentException("Course locations need a map and separated authored stops.");
            var view = course.GetComponent<PlatformerAdventureView>();var body = CampaignPlayerBody(course);
            var respawn = course.GetComponent<PlatformerRespawn>();
            if (view == null || body == null || respawn == null) throw new InvalidOperationException("Preserve the existing course movement and respawn owners.");
            var required = new HashSet<MapNodeDefinition>(CampaignMainRoute(map));
            var created = new List<PlatformerStoryPoint>();
            for (int i = 0; i < nodes.Length; i++)
            {
                var node = nodes[i];
                if (node == null || !map.Nodes.Contains(node)) throw new InvalidOperationException("A course stop must belong to its canonical map.");
                if (view.SupportsLocation(map.Id, node.Id)) continue;
                float x = startX + i * step;
                var checkpoint = new GameObject("Checkpoint - " + node.Id).transform;checkpoint.SetParent(course.transform, false);
                checkpoint.localPosition = new Vector3(x - Mathf.Sign(step) * 1.4f, ground + .03f, 0f);
                var go = new GameObject("Story - " + node.Id, typeof(BoxCollider2D), typeof(PlatformerStoryPoint));go.transform.SetParent(course.transform, false);
                go.transform.localPosition = new Vector3(x, ground + 1f, 0f);
                var trigger = go.GetComponent<BoxCollider2D>();trigger.isTrigger = true;trigger.size = new Vector2(1.4f, 2.2f);
                var point = go.GetComponent<PlatformerStoryPoint>();var fields = new SerializedObject(point);
                fields.FindProperty("_owner").objectReferenceValue = null;fields.FindProperty("_player").objectReferenceValue = body;
                fields.FindProperty("_respawn").objectReferenceValue = respawn;fields.FindProperty("_checkpoint").objectReferenceValue = checkpoint;
                fields.FindProperty("_worldId").stringValue = map.Id;fields.FindProperty("_locationId").stringValue = node.Id;
                fields.FindProperty("_onlyWhenAvailable").boolValue = !required.Contains(node);fields.ApplyModifiedPropertiesWithoutUndo();created.Add(point);
            }
            var data = new SerializedObject(view);var list = data.FindProperty("_storyPoints");
            foreach (var point in created) { int index = list.arraySize;list.InsertArrayElementAtIndex(index);list.GetArrayElementAtIndex(index).objectReferenceValue = point; }
            data.ApplyModifiedPropertiesWithoutUndo();return created.ToArray();
        }

        internal static void AdjustCourseCheckpoints(GameObject course, MapDefinition map)
        {
            var player = CampaignPlayerBody(course).GetComponent<CapsuleCollider2D>();
            float halfWidth = player.size.x * Mathf.Abs(player.transform.lossyScale.x) * .5f;
            var ground = course.GetComponentsInChildren<BoxCollider2D>(true).Where(item => item.enabled && !item.isTrigger).ToArray();
            var points = course.GetComponentsInChildren<PlatformerStoryPoint>(true);
            foreach (var point in points)
            {
                var fields = new SerializedObject(point);
                var checkpoint = fields.FindProperty("_checkpoint").objectReferenceValue as Transform;
                if (fields.FindProperty("_worldId").stringValue != map.Id || checkpoint == null || !checkpoint.name.StartsWith("Checkpoint - ", StringComparison.Ordinal)) continue;
                Vector3 original = checkpoint.position;
                float direction = Mathf.Sign(original.x - point.transform.position.x);
                bool placed = false;
                for (int sample = 0; sample <= 15; sample++)
                {
                    Vector3 candidate = original + Vector3.right * direction * sample * .1f;
                    bool supported = ground.Any(item =>
                    {
                        Vector3 center = item.transform.TransformPoint(item.offset);
                        float half = Mathf.Abs(item.size.x * item.transform.lossyScale.x) * .5f;
                        float top = item.transform.TransformPoint(item.offset + Vector2.up * item.size.y * .5f).y;
                        return candidate.x >= center.x - half + halfWidth && candidate.x <= center.x + half - halfWidth && Mathf.Abs(candidate.y - top) < .1f;
                    });
                    bool clear = points.All(other =>
                    {
                        var trigger = other.GetComponent<BoxCollider2D>();
                        return Mathf.Abs(candidate.x - other.transform.position.x) > Mathf.Abs(trigger.size.x * trigger.transform.lossyScale.x) * .5f + halfWidth;
                    });
                    if (!supported || !clear) continue;
                    checkpoint.position = candidate;placed = true;break;
                }
                if (!placed) throw new InvalidOperationException("A new checkpoint needs stable, clear terrain: " + point.name);
            }
        }

        internal static void AddGroundRoute(GameObject course, Transform parent, GameObject platformPrefab, float minX, float maxX, float ground, Color tint)
        {
            var source = platformPrefab != null ? platformPrefab.GetComponent<BoxCollider2D>() : null;
            if (course == null || parent == null || source == null || source.isTrigger || maxX <= minX) throw new ArgumentException("Ground requires an authored solid platform and a positive span.");
            float width = Mathf.Abs(source.size.x * platformPrefab.transform.localScale.x);
            if (width < .1f) throw new InvalidOperationException("The shared platform has no standable width.");
            int count = Mathf.CeilToInt((maxX - minX) / width);
            for (int i = 0; i < count; i++)
            {
                var platform = (GameObject)PrefabUtility.InstantiatePrefab(platformPrefab, parent);platform.name = "Ground " + (i + 1);
                platform.transform.position = course.transform.TransformPoint(new Vector3(minX + width * (i + .5f), ground, 0f));
                var collider = platform.GetComponent<BoxCollider2D>();
                float top = collider.transform.TransformPoint(collider.offset + Vector2.up * collider.size.y * .5f).y;
                platform.transform.position += Vector3.up * (course.transform.TransformPoint(new Vector3(0, ground, 0)).y - top);
                platform.GetComponent<SpriteRenderer>().color = tint;
            }
        }

        internal static string PublishGuardianChallenge(MapDefinition map, MapNodeDefinition node)
        {
            int index = Array.IndexOf(PlatformerCourseAudit.WorldIds, map.Id);
            if (index < 0) throw new InvalidOperationException("The Guardian needs a saved platformer course: " + map.Id);
            string path = CampaignRoot + "Prefabs/" + PlatformerCourseAudit.CoursePrefabs[index];
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view = root.GetComponent<PlatformerAdventureView>();
                var points = root.GetComponentsInChildren<PlatformerStoryPoint>(true);
                var point = points.SingleOrDefault(value => value.Matches(map.Id, node.Id));
                if (point == null)
                {
                    var site = GuardianChallengeSite(root.transform, map, points);
                    point = AppendCourseLocations(root, map, new[] { node }, site.x, 8f, site.y).Single();
                }
                var presenter = root.GetComponent<PlatformerStoryPresentation>();
                var current = presenter != null ? new SerializedObject(presenter).FindProperty("_actors") : null;
                if (current == null || !Enumerable.Range(0, current.arraySize).Any(i =>
                    current.GetArrayElementAtIndex(i).FindPropertyRelative("LocationId").stringValue == node.Id))
                    AppendActorBindings(view, map, node.Id);
                var renderer = PlatformerWorldEncounterAuthoring.SetMonsterVisual(root.GetComponent<PlatformerStoryPresentation>(),
                    map.Id, node.Id, node.TrainerMonster, node.Level);
                PolishCampaignActorLabels(view, map, node.Id);
                var interaction = new SerializedObject(point);
                interaction.FindProperty("_tapToInteract").boolValue = node.RequiresTap;
                interaction.FindProperty("_tapArtwork").objectReferenceValue = renderer;
                interaction.FindProperty("_onlyWhenAvailable").boolValue = true;
                interaction.ApplyModifiedPropertiesWithoutUndo();
                var controls = (PlatformerTouchControls)new SerializedObject(view).FindProperty("_controls").objectReferenceValue;
                AppendGuardianReference(controls, "_tapTargets", point);
                if (PrefabUtility.SaveAsPrefabAsset(root, path) == null) throw new InvalidOperationException("Cannot save Guardian course: " + path);
                return path;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        internal static string BindGuardianChallengeScene(MapDefinition map)
        {
            string path = PlatformerScenes + "/" + map.DisplayName + ".unity";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
                var point = points.Single(value => value.Matches(map.Id, map.GuardianChallengeNodeId));
                var controls = (PlatformerTouchControls)new SerializedObject(view).FindProperty("_controls").objectReferenceValue;
                bool changed = AppendGuardianReference(view, "_storyPoints", point);
                changed |= AppendGuardianReference(controls, "_tapTargets", point);

                // Verdant's saved scene has its own ground and passage positions.
                if (map.Id == "verdant-reach")
                {
                    var site = GuardianChallengeSite(view.transform, map, points.Where(value => value != point).ToArray());
                    var checkpoint = (Transform)new SerializedObject(point).FindProperty("_checkpoint").objectReferenceValue;
                    var visual = view.transform.Find("Course Visual - " + map.GuardianChallengeNodeId);
                    changed |= Place(point.transform, new Vector2(site.x, site.y + 1f));
                    changed |= Place(checkpoint, new Vector2(site.x - 1.4f, site.y + .03f));
                    changed |= Place(visual, new Vector2(site.x + .5f, site.y));

                    var presenters = view.GetComponents<PlatformerStoryPresentation>();
                    var presenter = presenters.Single(value => PrefabUtility.GetCorrespondingObjectFromSource(value) == null);
                    var inherited = presenters.SingleOrDefault(value => value != presenter);
                    if (inherited != null)
                    {
                        var source = new SerializedObject(inherited).FindProperty("_actors");
                        var guardian = Enumerable.Range(0, source.arraySize).Select(index => source.GetArrayElementAtIndex(index))
                            .Single(value => value.FindPropertyRelative("LocationId").stringValue == map.GuardianChallengeNodeId);
                        var sceneData = new SerializedObject(presenter);
                        var actors = sceneData.FindProperty("_actors");
                        int index = actors.arraySize++;
                        actors.GetArrayElementAtIndex(index).boxedValue = guardian.boxedValue;
                        sceneData.ApplyModifiedPropertiesWithoutUndo();
                        Object.DestroyImmediate(inherited);
                        changed = true;
                    }
                }

                if (!changed) return null;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save Guardian scene bindings: " + path);
                return path;
            }
            finally { EditorSceneManager.CloseScene(scene, true); }

            bool Place(Transform target, Vector2 position)
            {
                if ((Vector2)target.localPosition == position) return false;
                target.localPosition = new Vector3(position.x, position.y, target.localPosition.z);
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
                return true;
            }
        }

        private static bool AppendGuardianReference(Component owner, string field, PlatformerStoryPoint point)
        {
            var data = new SerializedObject(owner);
            var targets = data.FindProperty(field);
            if (Enumerable.Range(0, targets.arraySize).Any(i => targets.GetArrayElementAtIndex(i).objectReferenceValue == point)) return false;
            int first = targets.arraySize;
            targets.arraySize++;
            targets.GetArrayElementAtIndex(first).objectReferenceValue = point;
            data.ApplyModifiedPropertiesWithoutUndo();
            if (PrefabUtility.IsPartOfPrefabInstance(owner)) PrefabUtility.RecordPrefabInstancePropertyModifications(owner);
            return true;
        }

        private static Vector2 GuardianChallengeSite(Transform course, MapDefinition map, PlatformerStoryPoint[] points)
        {
            var arrival = points.Single(value => value.Matches(map.Id, "arrival"));
            var exit = points.Single(value => value.Matches(map.Id, map.CampaignCompletionNodeId));
            float desiredX = Mathf.Lerp(arrival.transform.localPosition.x, exit.transform.localPosition.x, .65f);
            float entryHeight = course.InverseTransformPoint(arrival.GuidePosition).y;
            var terrain = course.Find("Campaign Ground") ?? course;
            var slots = terrain.GetComponentsInChildren<BoxCollider2D>(true).Where(floor => floor.enabled && !floor.isTrigger)
                .Select(floor =>
                {
                    var start = course.InverseTransformPoint(floor.transform.TransformPoint(floor.offset + new Vector2(-floor.size.x * .5f, floor.size.y * .5f)));
                    var end = course.InverseTransformPoint(floor.transform.TransformPoint(floor.offset + new Vector2(floor.size.x * .5f, floor.size.y * .5f)));
                    return new Vector3(Mathf.Min(start.x, end.x), Mathf.Max(start.x, end.x), start.y);
                }).Where(slot => slot.y - slot.x >= 4f && Mathf.Abs(slot.z - entryHeight) < 1f)
                .Select(slot => new Vector2(Mathf.Clamp(desiredX, slot.x + 2f, slot.y - 2f), slot.z))
                .Where(slot => points.All(value => Mathf.Abs(value.transform.localPosition.x - slot.x) >= 5f))
                .OrderBy(slot => Mathf.Abs(slot.x - desiredX)).ToArray();
            if (slots.Length == 0) throw new InvalidOperationException("No clear grounded Guardian location: " + map.Id);
            return slots[0];
        }

        internal static void AppendActorBindings(PlatformerAdventureView course, MapDefinition map, string onlyLocation = null)
        {
            if (course == null || map == null) throw new ArgumentNullException();
            var body = CampaignPlayerBody(course.gameObject);
            var presenter = course.GetComponent<PlatformerStoryPresentation>();
            if (presenter == null) presenter = course.gameObject.AddComponent<PlatformerStoryPresentation>();
            var fields = new SerializedObject(presenter);fields.FindProperty("_player").objectReferenceValue = body.transform;
            var actors = fields.FindProperty("_actors");var catalog = RealmAdventureCatalog.Load();
            foreach (var point in course.GetComponentsInChildren<PlatformerStoryPoint>(true))
            {
                var pointFields = new SerializedObject(point);string location = pointFields.FindProperty("_locationId").stringValue;
                string world = pointFields.FindProperty("_worldId").stringValue;
                if (world != map.Id || (onlyLocation != null && location != onlyLocation) || Enumerable.Range(0, actors.arraySize).Any(index =>
                    actors.GetArrayElementAtIndex(index).FindPropertyRelative("WorldId").stringValue == world &&
                    actors.GetArrayElementAtIndex(index).FindPropertyRelative("LocationId").stringValue == location)) continue;
                var node = map.Nodes.SingleOrDefault(node => node.Id == location);if (node == null) throw new InvalidOperationException("A story point references an unknown location: " + location);
                var activity = !string.IsNullOrEmpty(node.AdventureId) ? catalog?.FindActivity(node.AdventureId) : catalog?.FindAt(map.Id, node.Id);
                string speaker = activity?.Speaker ?? node.Speaker ?? string.Empty;
                var visual = CreateCampaignActor(course.gameObject, point, node, map, speaker);
                int i = actors.arraySize;actors.InsertArrayElementAtIndex(i);var actor = actors.GetArrayElementAtIndex(i);
                actor.FindPropertyRelative("Visual").objectReferenceValue = visual;
                actor.FindPropertyRelative("Trigger").objectReferenceValue = point.GetComponent<Collider2D>();
                actor.FindPropertyRelative("WorldId").stringValue = map.Id;actor.FindPropertyRelative("LocationId").stringValue = location;
                actor.FindPropertyRelative("PracticeSign").objectReferenceValue = null;
                actor.FindPropertyRelative("StaysAfterStepId").stringValue = string.Empty;
                actor.FindPropertyRelative("AlternativeLocationId").stringValue = pointFields.FindProperty("_alternativeLocationId").stringValue;
                actor.FindPropertyRelative("Identity").stringValue = node.Trigger == NodeTrigger.Wild || node.Trigger == NodeTrigger.Trainer || node.Trigger == NodeTrigger.Boss ? string.Empty : CampaignActorIdentity(speaker);
            }
            fields.ApplyModifiedPropertiesWithoutUndo();
            if (onlyLocation == null)
            {
                NormalizeCampaignActorIdentities(course, map);
                PolishCampaignActorLabels(course, map);
            }
        }

        private static string CampaignActorIdentity(string speaker)
        {
            switch (speaker)
            {
                case "Lira": case "Lira, Grove Keeper": return "lira";
                case "A Lantern Road Tender": return "shelter-tender";
                case "The Practical Keeper": return "practical-keeper";
                case "The Neighbor's Witness": return "neighbor-witness";
                case "The Shrine Sentinel": return "sentinel";
                default: return speaker;
            }
        }

        private static void NormalizeCampaignActorIdentities(PlatformerAdventureView course, MapDefinition map)
        {
            var presenter = course.GetComponent<PlatformerStoryPresentation>();
            var fields = new SerializedObject(presenter);
            var actors = fields.FindProperty("_actors");
            for (int i = 0; i < actors.arraySize; i++)
            {
                var actor = actors.GetArrayElementAtIndex(i);
                var visual = actor.FindPropertyRelative("Visual").objectReferenceValue as GameObject;
                if (actor.FindPropertyRelative("WorldId").stringValue != map.Id || visual == null || !visual.name.StartsWith("Course Visual - ", StringComparison.Ordinal)) continue;
                string identity = actor.FindPropertyRelative("Identity").stringValue;
                actor.FindPropertyRelative("Identity").stringValue = CampaignActorIdentity(identity);
            }
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject CreateCampaignActor(GameObject course, PlatformerStoryPoint point, MapNodeDefinition node, MapDefinition map, string speaker)
        {
            string name = "Course Visual - " + node.Id;
            if (course.transform.Find(name) != null) throw new InvalidOperationException("Preserve the unbound existing visual: " + name);
            var visual = new GameObject(name);visual.transform.SetParent(course.transform, false);
            var checkpoint = (Transform)new SerializedObject(point).FindProperty("_checkpoint").objectReferenceValue;
            visual.transform.localPosition = new Vector3(point.transform.localPosition.x + .5f, checkpoint.localPosition.y - .03f, 0f);
            MonsterDefinition monster = node.Trigger == NodeTrigger.Wild ? node.FixedMonster ??
                (node.WildPool ?? Array.Empty<MonsterDefinition>()).FirstOrDefault(item => item != null) ??
                (map.EncounterPool ?? Array.Empty<MonsterDefinition>()).FirstOrDefault(item => item != null) :
                node.Trigger == NodeTrigger.Boss ? node.TrainerMonster ?? node.TrainerTeam?.FirstOrDefault()?.Monster : null;
            bool treasure = node.Trigger == NodeTrigger.Treasure;
            bool portal = node.Trigger == NodeTrigger.Portal;
            bool marker = monster == null && !treasure && !portal && string.IsNullOrWhiteSpace(speaker) && node.Trigger == NodeTrigger.None;
            Sprite sprite = node.Trigger == NodeTrigger.Trainer ? TrainerCharacterSprite(map, node, speaker) : monster != null ? (node.GuaranteedWildEvolutionStage > 0
                ? monster.GetFrontForStage(node.GuaranteedWildEvolutionStage) : monster.GetFrontForLevel(node.Level)) : treasure ?
                AssetDatabase.LoadAllAssetsAtPath(CampaignRoot + "Art/UI/Adventure/V2/verdant-platformer-chest.png").OfType<Sprite>().FirstOrDefault() :
                portal || marker ? AssetDatabase.LoadAssetAtPath<Sprite>(CampaignRoot + "Art/Worlds/Platformer/Verdant Reach/" + (portal ? "verdant-passage.png" : "fernbrook-waymarker.png")) : CampaignNpcSprite(speaker);
            if (sprite == null) throw new InvalidOperationException("A course marker needs existing authored artwork: " + node.Id);
            var artRoot = new GameObject("Artwork");artRoot.transform.SetParent(visual.transform, false);
            var art = new GameObject("Sprite", typeof(SpriteRenderer));art.transform.SetParent(artRoot.transform, false);
            var renderer = art.GetComponent<SpriteRenderer>();renderer.sprite = sprite;renderer.sortingOrder = 4;
            var theme = CommerceUiTheme.Load();Rect visible = theme != null ? theme.VisibleBounds(sprite) : new Rect(0, 0, 1, 1);
            var sizing = monster != null ? MonsterStageSizing.Load() : null;
            if (sizing != null) visible = sizing.VisibleBounds(sprite, visible);
            Vector2 contact = sizing != null ? sizing.GroundContact(sprite, visible) : new Vector2(visible.center.x, visible.yMin);
            Bounds bounds = sprite.bounds;float height = monster != null ? 2.1f : node.Trigger == NodeTrigger.Trainer ? 1.9f : portal ? 2.4f : treasure ? 1.2f : marker ? 1f : 1.8f;
            float scale = height / Mathf.Max(.01f, bounds.size.y * visible.height);artRoot.transform.localScale = Vector3.one * scale;
            artRoot.transform.localPosition = new Vector3(-(bounds.min.x + bounds.size.x * contact.x) * scale,
                -(bounds.min.y + bounds.size.y * contact.y) * scale, 0f);
            if (sizing != null)
            {
                MonsterStageSizingAuthoring.FitWorld(renderer, sizing);
                height = renderer.bounds.size.y * sizing.VisibleBounds(sprite, visible).height;
            }
            if (monster == null && !portal && !marker)
            {
                var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(CampaignRoot + (treasure ?
                    "Animations/PlatformerTreasure/Chest.controller" : "Animations/PlatformerNpcs/Character.controller"));
                if (controller != null)
                {
                    var animator = art.AddComponent<Animator>();animator.runtimeAnimatorController = controller;
                    if (treasure)
                    {
                        var chest = art.AddComponent<PlatformerTreasureChest>();CampaignReference(chest, "_animator", animator);
                        CampaignReference(point, "_chest", chest);
                    }
                }
            }
            var labelObject = new GameObject("Location Label", typeof(TextMesh));labelObject.transform.SetParent(visual.transform, false);
            labelObject.transform.localPosition = new Vector3(-.45f, height + .15f, 0);
            labelObject.GetComponent<TextMesh>().font = theme != null ? theme.Body : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labelObject.GetComponent<MeshRenderer>().enabled = false;
            return visual;
        }

        private static void PolishCampaignActorLabels(PlatformerAdventureView course, MapDefinition map, string onlyLocation = null)
        {
            var actors = new SerializedObject(course.GetComponent<PlatformerStoryPresentation>()).FindProperty("_actors");
            for (int i = 0; i < actors.arraySize; i++)
            {
                var actor = actors.GetArrayElementAtIndex(i);
                var visual = actor.FindPropertyRelative("Visual").objectReferenceValue as GameObject;
                if (actor.FindPropertyRelative("WorldId").stringValue != map.Id || visual == null || !visual.name.StartsWith("Course Visual - ", StringComparison.Ordinal)) continue;
                string location = actor.FindPropertyRelative("LocationId").stringValue;
                if (onlyLocation != null && location != onlyLocation) continue;
                var node = map.Nodes.Single(item => item.Id == location);
                var label = visual.transform.Find("Location Label")?.GetComponent<TextMesh>();
                if (label == null || label.font == null) throw new InvalidOperationException("Preserve the generated label binding: " + location);
                label.text = CampaignWrappedCaption(string.IsNullOrWhiteSpace(node.Title) ? node.Id : node.Title);
                label.fontSize = 40;label.characterSize = .045f;label.fontStyle = FontStyle.Bold;
                label.anchor = TextAnchor.LowerCenter;label.alignment = TextAlignment.Center;label.color = new Color(.97f, .93f, .78f);
                var position = label.transform.localPosition;position.x = -.45f;position.y = Mathf.Max(2.2f, position.y);label.transform.localPosition = position;
                var renderer = label.GetComponent<MeshRenderer>();renderer.sharedMaterial = label.font.material;renderer.sortingOrder = 6;
                renderer.enabled = false;
                var shadow = visual.transform.Find("Location Label Shadow")?.GetComponent<TextMesh>();
                if (shadow == null)
                {
                    var go = new GameObject("Location Label Shadow", typeof(TextMesh));go.transform.SetParent(visual.transform, false);
                    shadow = go.GetComponent<TextMesh>();
                }
                shadow.transform.localPosition = position + new Vector3(.018f, -.018f, .01f);
                shadow.transform.localRotation = label.transform.localRotation;shadow.transform.localScale = label.transform.localScale;
                shadow.text = label.text;shadow.font = label.font;shadow.fontSize = label.fontSize;
                shadow.characterSize = label.characterSize;shadow.fontStyle = label.fontStyle;shadow.anchor = label.anchor;shadow.alignment = label.alignment;
                shadow.color = new Color(.025f, .06f, .07f, .9f);
                var shadowRenderer = shadow.GetComponent<MeshRenderer>();shadowRenderer.sharedMaterial = label.font.material;
                shadowRenderer.sortingLayerID = renderer.sortingLayerID;shadowRenderer.sortingOrder = 5;
                shadowRenderer.enabled = false;
            }
        }

        private static string CampaignWrappedCaption(string caption)
        {
            string remaining = string.Join(" ", caption.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
            var lines = new List<string>(2);
            for (int line = 0; line < 2 && remaining.Length > 0; line++)
            {
                if (remaining.Length <= 16) { lines.Add(remaining);break; }
                int limit = line == 0 ? 16 : 13;
                int split = remaining.LastIndexOf(' ', limit);
                if (split < 1) split = limit;
                lines.Add(remaining.Substring(0, split).TrimEnd() + (line == 1 ? "..." : string.Empty));
                remaining = remaining.Substring(split).TrimStart();
            }
            return string.Join("\n", lines);
        }

        private static Sprite CampaignNpcSprite(string speaker)
        {
            string path = CampaignRoot + "Art/UI/Adventure/V2/";
            if (speaker.IndexOf("Lira", StringComparison.OrdinalIgnoreCase) >= 0) return AssetDatabase.LoadAssetAtPath<Sprite>(path + "lira-platformer.png");
            if (speaker.IndexOf("tender", StringComparison.OrdinalIgnoreCase) >= 0 || speaker.IndexOf("camp", StringComparison.OrdinalIgnoreCase) >= 0)
                return AssetDatabase.LoadAssetAtPath<Sprite>(path + "verdant-lantern-tender.png");
            string slice = speaker.IndexOf("sentinel", StringComparison.OrdinalIgnoreCase) >= 0 ? "ShrineSentinel" :
                speaker.IndexOf("witness", StringComparison.OrdinalIgnoreCase) >= 0 ? "NeighborWitness" : "PracticalKeeper";
            return AssetDatabase.LoadAllAssetsAtPath(path + "verdant-platformer-npcs.png").OfType<Sprite>().SingleOrDefault(sprite => sprite.name == slice);
        }

        private static List<MapNodeDefinition> CampaignMainRoute(MapDefinition map)
        {
            var catalog = RealmAdventureCatalog.Load();var ordered = new List<MapNodeDefinition>();var visiting = new HashSet<string>(StringComparer.Ordinal);
            void Add(MapNodeDefinition node)
            {
                if (node == null || ordered.Contains(node) || !visiting.Add(node.Id)) return;
                foreach (string id in node.PrerequisiteNodeIds ?? Array.Empty<string>()) Add(map.Nodes.SingleOrDefault(candidate => candidate.Id == id));
                var activity = !string.IsNullOrEmpty(node.AdventureId) ? catalog?.FindActivity(node.AdventureId) : catalog?.FindAt(map.Id, node.Id);
                foreach (string flag in (node.AdventureRequiredFlags ?? Array.Empty<string>()).Concat(activity?.RequiredFlags ?? Array.Empty<string>()).Concat(new[] { node.RequiredStoryFlag }))
                {
                    if (string.IsNullOrWhiteSpace(flag)) continue;
                    var producer = map.Nodes.FirstOrDefault(candidate => candidate.GrantedStoryFlag == flag);
                    if (producer == null && flag.StartsWith("adventure-complete-", StringComparison.Ordinal))
                    {
                        var required = catalog?.FindActivity(flag.Substring("adventure-complete-".Length));
                        producer = required != null && required.MapId == map.Id ? map.Nodes.SingleOrDefault(candidate => candidate.Id == required.NodeId) : null;
                    }
                    Add(producer);
                }
                visiting.Remove(node.Id);ordered.Add(node);
            }
            Add(map.Nodes.First());
            foreach (var chapter in catalog?.Chapters ?? Array.Empty<RealmChapter>()) if (chapter.MapId == map.Id)
                foreach (string id in chapter.MainActivityIds ?? Array.Empty<string>())
                { var activity = catalog.FindActivity(id);Add(map.Nodes.SingleOrDefault(node => node.Id == activity?.NodeId)); }
            foreach (var node in map.Nodes.Where(node => node.Trigger == NodeTrigger.Boss || node.Id == "world-passage")) Add(node);
            return ordered;
        }

        private static Rigidbody2D CampaignPlayerBody(GameObject course)
        {
            var motor = course.GetComponentInChildren<PlatformerMotor>(true);
            return motor != null ? new SerializedObject(motor).FindProperty("_body").objectReferenceValue as Rigidbody2D ?? motor.GetComponent<Rigidbody2D>() : null;
        }

        private static void CampaignReference(Object owner, string field, Object value)
        { var data = new SerializedObject(owner);data.FindProperty(field).objectReferenceValue = value;data.ApplyModifiedPropertiesWithoutUndo(); }

        private static Color CampaignGroundTint(MapElement element)
        {
            switch (element)
            {
                case MapElement.Fire: return new Color(.48f, .36f, .31f);
                case MapElement.Air: return new Color(.91f, .95f, 1f);
                case MapElement.Electric: return new Color(.64f, .69f, .83f);
                case MapElement.Ice: return new Color(.83f, .96f, 1f);
                case MapElement.Light: return new Color(1f, .95f, .81f);
                case MapElement.Dark: return new Color(.51f, .43f, .64f);
                case MapElement.Poison: return new Color(.60f, .77f, .46f);
                case MapElement.Psychic: return new Color(.79f, .66f, .96f);
                default: return Color.white;
            }
        }

        private static void AddCampaignScenery(GameObject course, MapDefinition map, PlatformerCamera follow, PlatformerParallax parallax)
        {
            string[] backgrounds = { "01-land", "02-water", "03-fire", "04-air", "05-electric", "06-ice", "07-light", "08-dark", "09-poison", "10-psychic" };
            string path = map.Id == "tideglass-coast" ? CampaignRoot + "Art/Worlds/Platformer/Tideglass Coast/tideglass-coast-distant.png" :
                CampaignRoot + "Art/UI/Commerce/ElementBackgrounds/" + backgrounds[(int)map.Element] + ".png";
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);if (sprite == null) throw new InvalidOperationException("The selected world's existing frontal scenery is missing: " + path);
            var background = new GameObject("World Distant Scenery", typeof(SpriteRenderer));background.transform.SetParent(follow.transform, false);
            background.transform.localPosition = new Vector3(0f, 0f, 11f);
            background.transform.localScale = Vector3.one * (follow.GetComponent<Camera>().orthographicSize * 2.2f / sprite.bounds.size.y);
            var renderer = background.GetComponent<SpriteRenderer>();renderer.sprite = sprite;renderer.sortingOrder = -20;
            var fields = new SerializedObject(parallax);var layers = fields.FindProperty("_layers");layers.arraySize = 1;
            layers.GetArrayElementAtIndex(0).FindPropertyRelative("Transform").objectReferenceValue = background.transform;
            layers.GetArrayElementAtIndex(0).FindPropertyRelative("Factor").vector2Value = Vector2.zero;fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddCampaignElevations(GameObject course, GameObject platformPrefab, float start, float ground, Color tint)
        {
            var root = new GameObject("Optional Elevated Walks").transform;root.SetParent(course.transform, false);
            for (int i = 0; i < 3; i++)
            {
                var platform = (GameObject)PrefabUtility.InstantiatePrefab(platformPrefab, root);platform.name = "Optional Step " + (i + 1);
                platform.transform.localScale = new Vector3(platform.transform.localScale.x * .12f, platform.transform.localScale.y, platform.transform.localScale.z);
                platform.transform.position = course.transform.TransformPoint(new Vector3(start + i * 1.5f, ground, 0));
                var collider = platform.GetComponent<BoxCollider2D>();float top = collider.transform.TransformPoint(collider.offset + Vector2.up * collider.size.y * .5f).y;
                float height = i == 1 ? .7f : .35f;platform.transform.position += Vector3.up * (course.transform.TransformPoint(new Vector3(0, ground + height, 0)).y - top);
                platform.GetComponent<SpriteRenderer>().color = tint;collider.usedByEffector = true;
                var effector = platform.AddComponent<PlatformEffector2D>();effector.useOneWay = true;effector.surfaceArc = 30f;
            }
        }

        private static void TransferCampaignCourse(GameObject source, GameObject target)
        {
            var targetView = target.GetComponent<PlatformerAdventureView>();
            if (targetView == null) throw new InvalidOperationException("The existing Tideglass presenter must be preserved.");
            foreach (var child in target.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var remap = new Dictionary<Object, Object> { [source] = target, [source.transform] = target.transform, [source.GetComponent<PlatformerAdventureView>()] = targetView };
            foreach (var component in source.GetComponents<Component>().Where(component => !(component is Transform) && !(component is PlatformerAdventureView)))
            {
                var copy = target.GetComponent(component.GetType()) ?? target.AddComponent(component.GetType());
                EditorUtility.CopySerialized(component, copy);remap[component] = copy;
            }
            foreach (var child in source.transform.Cast<Transform>().ToArray()) child.SetParent(target.transform, false);
            EditorUtility.CopySerialized(source.GetComponent<PlatformerAdventureView>(), targetView);
            foreach (var component in target.GetComponentsInChildren<Component>(true).Where(component => component != null))
            {
                var fields = new SerializedObject(component);var property = fields.GetIterator();bool changed = false;
                while (property.Next(true)) if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue != null && remap.TryGetValue(property.objectReferenceValue, out var replacement))
                { property.objectReferenceValue = replacement;changed = true; }
                if (changed) fields.ApplyModifiedPropertiesWithoutUndo();
            }
            target.name = source.name;target.SetActive(false);
        }

        private static void VerifyCampaignCourse(GameObject course, MapDefinition map)
        {
            var view = course.GetComponent<PlatformerAdventureView>();var body = CampaignPlayerBody(course);
            if (view == null || view.CourseCamera == null || body == null || course.GetComponent<PlatformerRespawn>() == null ||
                course.GetComponent<PlatformerStoryPresentation>() == null || course.transform.Find("Platformer HUD") == null)
                throw new InvalidOperationException("The course must retain saved movement, camera, HUD, respawn and story presentation.");
            var points = course.GetComponentsInChildren<PlatformerStoryPoint>(true);var solids = course.GetComponentsInChildren<BoxCollider2D>(true).Where(collider => !collider.isTrigger).ToArray();
            var actors = new SerializedObject(course.GetComponent<PlatformerStoryPresentation>()).FindProperty("_actors");
            foreach (var node in map.Nodes)
            {
                if (!view.SupportsLocation(map.Id, node.Id) || points.Count(point => point.Matches(map.Id, node.Id)) != 1)
                    throw new InvalidOperationException("The saved course must support each map location exactly once: " + node.Id);
                var point = points.Single(point => point.Matches(map.Id, node.Id));var fields = new SerializedObject(point);
                var actor = Enumerable.Range(0, actors.arraySize).Select(index => actors.GetArrayElementAtIndex(index)).SingleOrDefault(item =>
                    item.FindPropertyRelative("WorldId").stringValue == map.Id && item.FindPropertyRelative("LocationId").stringValue == node.Id);
                var visual = actor?.FindPropertyRelative("Visual").objectReferenceValue as GameObject;
                if (actor == null || visual == null || actor.FindPropertyRelative("Trigger").objectReferenceValue != point.GetComponent<Collider2D>() ||
                    visual.GetComponentInChildren<TextMesh>(true) == null || visual.GetComponentInChildren<SpriteRenderer>(true) == null)
                    throw new InvalidOperationException("A course location needs its saved visual, label and matching trigger: " + node.Id);
                var checkpoint = fields.FindProperty("_checkpoint").objectReferenceValue as Transform;
                if (checkpoint == null || fields.FindProperty("_player").objectReferenceValue != body || fields.FindProperty("_respawn").objectReferenceValue != course.GetComponent<PlatformerRespawn>())
                    throw new InvalidOperationException("The story checkpoint bindings are incomplete: " + node.Id);
                float halfWidth = body.GetComponent<CapsuleCollider2D>().size.x * body.transform.lossyScale.x * .5f;
                if (!solids.Any(collider =>
                {
                    Vector3 center = collider.transform.TransformPoint(collider.offset);float half = Mathf.Abs(collider.size.x * collider.transform.lossyScale.x) * .5f;
                    float top = collider.transform.TransformPoint(collider.offset + Vector2.up * collider.size.y * .5f).y;
                    return checkpoint.position.x >= center.x - half + halfWidth && checkpoint.position.x <= center.x + half - halfWidth && Mathf.Abs(checkpoint.position.y - top) < .1f;
                })) throw new InvalidOperationException("A saved checkpoint has no standable ground: " + node.Id);
            }
        }

        private static void EnsureCampaignScene(string path, string prefabPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) { SaveCourseScene(path, prefab);return; }
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var courses = scene.GetRootGameObjects().Where(root => root.GetComponent<PlatformerAdventureView>() != null).ToArray();
                if (courses.Length != 1 || PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(courses[0]) != prefabPath || courses[0].transform.Find(CampaignMarker) == null)
                    throw new InvalidOperationException("Preserve the existing independent scene instead of replacing it: " + path);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static void RegisterCampaignCourse(MapDefinition map, string prefabPath, string scenePath)
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var owner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var fields = new SerializedObject(owner);var entries = fields.FindProperty("_courseScenes");var matches = new List<int>();
                for (int i = 0; i < entries.arraySize; i++)
                { var savedMap = entries.GetArrayElementAtIndex(i).FindPropertyRelative("Map").objectReferenceValue as MapDefinition;if (savedMap != null && savedMap.Id == map.Id) matches.Add(i); }
                if (matches.Count > 1) throw new InvalidOperationException("The Atlas has duplicate course entries for " + map.Id);
                int index = matches.Count == 1 ? matches[0] : entries.arraySize;
                if (index == entries.arraySize) entries.InsertArrayElementAtIndex(index);
                var entry = entries.GetArrayElementAtIndex(index);string oldPath = entry.FindPropertyRelative("ScenePath").stringValue;
                if (matches.Count == 1 && !string.IsNullOrEmpty(oldPath) && oldPath != scenePath) throw new InvalidOperationException("Preserve the existing Atlas scene binding for " + map.Id);
                entry.FindPropertyRelative("Map").objectReferenceValue = map;
                SetCourseTemplate(entry, AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath).GetComponent<PlatformerAdventureView>());
                entry.FindPropertyRelative("ScenePath").stringValue = scenePath;fields.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the existing Atlas course registry.");
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            var buildScenes = EditorBuildSettings.scenes.ToList();var existing = buildScenes.FindIndex(item => item.path == scenePath);
            if (existing < 0) buildScenes.Add(new EditorBuildSettingsScene(scenePath, true));else buildScenes[existing] = new EditorBuildSettingsScene(scenePath, true);
            EditorBuildSettings.scenes = buildScenes.ToArray();
        }
    }
}
