using System;
using System.IO;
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
        public static readonly string[] ConvergenceWorldIds = { "psionic-crystal-nexus", "eclipse-eternum", "aevareth-origin-realm" };
        private static readonly string[] ConvergenceNames = { "Psionic Crystal Nexus", "Eclipse Eternum", "Aevareth Origin Realm" };
        private const string ConvergenceMarker = "Authored Convergence Course";
        private static string ConvergencePrefab(int i) => CampaignRoot + "Prefabs/" + ConvergenceNames[i].Replace(" ", "") + "Course.prefab";
        private static string ConvergenceScene(int i) => PlatformerScenes + "/" + ConvergenceNames[i] + ".unity";

        [MenuItem("Tools/Aevareth/Platformer/Author Convergence Far Landscape Coverage")]
        public static void AuthorConvergenceFarLandscapeCoverage()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession || PrefabStageUtility.GetCurrentPrefabStage() != null ||
                Enumerable.Range(0, ConvergenceWorldIds.Length).Any(i => SceneManager.GetSceneByPath(ConvergenceScene(i)).isLoaded))
                throw new InvalidOperationException("Use a closed, clean batch Editor with AEVARETH_TEST_SESSION and no convergence scene or Prefab Mode open.");

            for (int i = 0; i < ConvergenceWorldIds.Length; i++)
            {
                var scene = EditorSceneManager.OpenScene(ConvergenceScene(i), OpenSceneMode.Additive);
                try
                {
                    var course = scene.GetRootGameObjects().SelectMany(root =>
                        root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                    var far = course.transform.Find(ElementalPresentationRoot + "/Far Parallax");
                    Vector2 padding = PadConvergenceFarLandscape(course, far);
                    if (padding == Vector2.zero) continue;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(far);
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException("Could not save the far landscape in " + scene.path);
                    Debug.Log($"CONVERGENCE_FAR_LANDSCAPE world={ConvergenceWorldIds[i]} lowerPadding={padding.x:F3} upperPadding={padding.y:F3}");
                }
                finally { EditorSceneManager.CloseScene(scene, true); }
            }
        }

        private static Vector2 PadConvergenceFarLandscape(PlatformerAdventureView course, Transform far)
        {
            var camera = course.CourseCamera;
            var follow = camera != null ? camera.GetComponent<PlatformerCamera>() : null;
            var parallax = course.GetComponent<PlatformerParallax>();
            if (far == null || follow == null || parallax == null || !camera.orthographic ||
                Quaternion.Angle(far.rotation, Quaternion.identity) > .01f)
                throw new InvalidOperationException("Preserve the convergence course's authored camera and far landscape.");

            var tiles = far.Cast<Transform>().Select(tile => tile.GetComponent<SpriteRenderer>()).ToArray();
            var layers = new SerializedObject(parallax).FindProperty("_layers");
            var farBindings = Enumerable.Range(0, layers.arraySize).Select(layers.GetArrayElementAtIndex)
                .Where(layer => layer.FindPropertyRelative("Transform").objectReferenceValue is Transform tile && tile.parent == far).ToArray();
            if (tiles.Length != 3 || tiles.Any(tile => tile == null || tile.sprite == null || tile.bounds.size.y <= .001f) ||
                farBindings.Length != tiles.Length || tiles.Any(tile => farBindings.Count(layer =>
                    layer.FindPropertyRelative("Transform").objectReferenceValue == tile.transform) != 1) ||
                farBindings.Any(layer => !(layer.FindPropertyRelative("Factor").vector2Value.y is >= 0f and <= 1f)))
                throw new InvalidOperationException("Preserve the convergence course's three authored repeat tiles and vertical parallax.");

            Bounds measured = tiles[0].bounds;
            if (tiles.Any(tile => Mathf.Abs(tile.bounds.min.y - measured.min.y) > .005f ||
                Mathf.Abs(tile.bounds.max.y - measured.max.y) > .005f))
                throw new InvalidOperationException("Keep the authored far landscape tiles level at their seams.");

            var settings = new SerializedObject(follow);
            Rect level = settings.FindProperty("_bounds").rectValue;
            const float narrowPortraitAspect = 540f / 1440f;
            float halfHeight = Mathf.Max(camera.orthographicSize,
                settings.FindProperty("_minimumHorizontalHalfSpan").floatValue / narrowPortraitAspect);
            float lowestCenter = Mathf.Min(level.yMin + halfHeight, level.center.y);
            float highestCenter = Mathf.Max(level.yMax - halfHeight, level.center.y);
            float factor = farBindings.Max(layer => layer.FindPropertyRelative("Factor").vector2Value.y);
            float cameraStart = camera.transform.position.y;
            const float margin = .2f;
            float lowerEdge = lowestCenter - halfHeight - margin - Mathf.Max(0f, lowestCenter - cameraStart) * factor;
            float upperEdge = highestCenter + halfHeight + margin + Mathf.Max(0f, cameraStart - highestCenter) * factor;
            float lowerPadding = Mathf.Max(0f, measured.min.y - lowerEdge);
            float upperPadding = Mathf.Max(0f, upperEdge - measured.max.y);
            if (lowerPadding + upperPadding <= .001f) return Vector2.zero;
            Vector3 scale = far.localScale;
            far.localScale = new Vector3(scale.x, scale.y * (measured.size.y + lowerPadding + upperPadding) / measured.size.y, scale.z);
            far.position += Vector3.up * (measured.max.y + upperPadding - tiles[0].bounds.max.y);
            return new Vector2(lowerPadding, upperPadding);
        }

        [MenuItem("Tools/Aevareth/Platformer/Author Convergence Worlds")]
        public static void AuthorConvergenceWorlds()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Use a closed, clean batch Editor with AEVARETH_TEST_SESSION and no Prefab Mode.");
            var maps = ConvergenceWorldIds.Select(id => AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(id))).ToArray();
            if (maps.Any(map => map == null) || !RealmAdventureCatalog.Load().Worlds.Skip(22).SequenceEqual(maps))
                throw new InvalidOperationException("Preserve the canonical final three maps and their campaign order.");
            int existing = Enumerable.Range(0, 3).Sum(i => (File.Exists(ConvergencePrefab(i)) ? 1 : 0) + (File.Exists(ConvergenceScene(i)) ? 1 : 0));
            if (existing == 6)
            {
                ValidateConvergenceWorlds();
                Debug.Log("CONVERGENCE_WORLDS_UNCHANGED: saved courses verified; no writes.");
                return;
            }
            if (existing != 0 || maps.Any(EditorUtility.IsDirty))
                throw new InvalidOperationException("Preserve partial convergence outputs or dirty maps; repair the interrupted operation before retrying.");
            for (int i = 0; i < maps.Length; i++)
                if (!maps[i].Nodes.Select(node => node.Id).SequenceEqual(i == 2 ? new[] { "arrival" } :
                    new[] { "arrival", "campaign-completion", "passage-back", "world-passage" }))
                    throw new InvalidOperationException("Preserve unexpected foundation locations: " + maps[i].Id);
            var backdrop = AssetDatabase.LoadAssetAtPath<WorldSceneCatalog>(WorldSceneBackdropAuthoring.CatalogPath);
            if (backdrop == null || EditorUtility.IsDirty(backdrop) || backdrop.Entries.Any(entry => ConvergenceWorldIds.Contains(entry.WorldId)))
                throw new InvalidOperationException("Preserve the unexpected convergence backdrop catalog.");
            var atlas = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var owner = atlas.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var entries = new SerializedObject(owner).FindProperty("_courseScenes");
                if (entries.arraySize != 22) throw new InvalidOperationException("Expected the 22 existing authored courses.");
            }
            finally { EditorSceneManager.ClosePreviewScene(atlas); }
            foreach (string id in new[] { "twinfold-confluence", "sapphire-spires", "astral-reverie", "dawnspire-sanctuary", "umbral-hollow", "cedarheart-grove", "prismtide-lagoon" })
                if (ConstituentCourse(id)?.GetComponent<PlatformerAdventureView>()?.CourseCamera == null)
                    throw new InvalidOperationException("Missing authored constituent course: " + id);

            for (int i = 0; i < maps.Length; i++) ConfigureConvergenceMap(maps[i], i);
            AssetDatabase.SaveAssets();
            for (int i = 0; i < maps.Length; i++) BuildConvergenceCourse(maps[i], i);
            for (int i = 0; i < maps.Length; i++)
                SaveAdditionalCourseScene(ConvergenceScene(i), AssetDatabase.LoadAssetAtPath<GameObject>(ConvergencePrefab(i)));
            // Single-scene authoring unloads the initial map instances.
            maps = ConvergenceWorldIds.Select(id => AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(id))).ToArray();
            for (int i = 0; i < maps.Length; i++) RegisterCampaignCourse(maps[i], ConvergencePrefab(i), ConvergenceScene(i));
            WorldSceneBackdropAuthoring.AppendAdditionalWorlds(maps);
            AssetDatabase.SaveAssets();
            ValidateConvergenceWorlds();
            Debug.Log("CONVERGENCE_WORLDS_AUTHORED: three independent courses, 25 Atlas courses, campaign milestones and endless return gate.");
        }

        private static void ConfigureConvergenceMap(MapDefinition map, int index)
        {
            var nodes = map.Nodes.ToList();
            nodes.Add(new MapNodeDefinition { Id = "passage-next-landing", Title = "Passage landing", Position = new Vector2(.96f, .5f) });
            if (map.IsEndless)
            {
                nodes.Add(new MapNodeDefinition { Id = "passage-back", Title = "Eclipse Eternum", Trigger = NodeTrigger.Portal,
                    TargetWorldId = "eclipse-eternum", TargetNodeId = "passage-next-landing", Position = new Vector2(.01f, .5f) });
                nodes.Add(new MapNodeDefinition { Id = "convergence-gate", Title = "Next convergence", Trigger = NodeTrigger.Portal,
                    TargetWorldId = map.Id, TargetNodeId = "arrival", Position = new Vector2(.98f, .5f) });
            }
            else
            {
                nodes.Single(node => node.Id == "campaign-completion").Title = index == 0 ? "Nexus Heart" : "Eclipse Seal";
                if (index == 1) nodes.Single(node => node.Id == "passage-back").TargetNodeId = "passage-next-landing";
            }
            foreach (var node in nodes)
            {
                node.FieldPosition = node.Position;
                node.NeighborNodeIds = nodes.Where(other => other != node).Select(other => other.Id).ToArray();
            }
            map.Nodes = nodes.ToArray();
            var source = AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(index == 0 ? "sapphire-spires" : index == 1 ? "dawnspire-sanctuary" : "twinfold-confluence"));
            map.ExplorationArt = LoadElementalSprites(source)["Far"];
            map.BattleArt = source.BattleArt;
            EditorUtility.SetDirty(map);
        }

        private static GameObject ConstituentCourse(string id)
        {
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(id));
            return AssetDatabase.LoadAssetAtPath<GameObject>(CampaignRoot + "Prefabs/" + map.DisplayName.Replace(" ", "") + "Course.prefab");
        }

        private static void BuildConvergenceCourse(MapDefinition map, int index)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            GameObject course = null;
            try
            {
                course = (GameObject)PrefabUtility.InstantiatePrefab(ConstituentCourse(index == 0 ? "sapphire-spires" : "twinfold-confluence"), scene);
                course.SetActive(false);
                PrefabUtility.UnpackPrefabInstance(course, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                course.name = map.DisplayName + " Course";
                course.transform.Find(AdditionalMarker).name = ConvergenceMarker;
                var view = course.GetComponent<PlatformerAdventureView>();
                foreach (var point in course.GetComponentsInChildren<PlatformerStoryPoint>(true))
                {
                    var fields = new SerializedObject(point);
                    fields.FindProperty("_worldId").stringValue = map.Id;
                    if (map.IsEndless && fields.FindProperty("_locationId").stringValue == "world-passage")
                    {
                        fields.FindProperty("_locationId").stringValue = "convergence-gate";
                        point.name = "Story - convergence-gate";
                        ((Transform)fields.FindProperty("_checkpoint").objectReferenceValue).name = "Checkpoint - convergence-gate";
                    }
                    fields.ApplyModifiedPropertiesWithoutUndo();
                }
                var presentation = new SerializedObject(course.GetComponent<PlatformerStoryPresentation>());
                var actors = presentation.FindProperty("_actors");
                for (int i = 0; i < actors.arraySize; i++)
                {
                    var actor = actors.GetArrayElementAtIndex(i);
                    actor.FindPropertyRelative("WorldId").stringValue = map.Id;
                    if (map.IsEndless && actor.FindPropertyRelative("LocationId").stringValue == "world-passage")
                        actor.FindPropertyRelative("LocationId").stringValue = "convergence-gate";
                }
                presentation.ApplyModifiedPropertiesWithoutUndo();
                if (!map.IsEndless)
                {
                    var milestone = map.Nodes.Single(node => node.Id == map.CampaignCompletionNodeId);
                    var point = AppendCourseLocations(course, map, new[] { milestone }, 344f, 8f, 0f).Single();
                    var fields = new SerializedObject(point);
                    fields.FindProperty("_onlyWhenAvailable").boolValue = false;
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    var source = AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(index == 0 ? "sapphire-spires" : "dawnspire-sanctuary"));
                    AddAdditionalPassageVisual(course, map, point, LoadElementalSprites(source)["Landmark"]);
                    // This cleared-course landmark stays scenery after its one-time milestone completes.
                    presentation = new SerializedObject(course.GetComponent<PlatformerStoryPresentation>());
                    presentation.FindProperty("_actors").DeleteArrayElementAtIndex(presentation.FindProperty("_actors").arraySize - 1);
                    presentation.ApplyModifiedPropertiesWithoutUndo();
                }
                string[] depths = index == 0 ? new[] { "astral-reverie", "sapphire-spires", "sapphire-spires" } :
                    index == 1 ? new[] { "umbral-hollow", "dawnspire-sanctuary", "umbral-hollow" } :
                    new[] { "astral-reverie", "cedarheart-grove", "prismtide-lagoon" };
                ComposeConvergenceDepths(course, depths);
                string[] terrain = index == 0 ? new[] { "sapphire-spires" } : index == 1 ? new[] { "dawnspire-sanctuary", "umbral-hollow" } :
                    new[] { "terra-crown-badlands", "cedarheart-grove", "emberfrost-rift", "steelcrest-citadel", "sapphire-spires", "stormroot-wilds", "clearpane-terraces", "neonvault-sanctum", "dragonspire-aerie", "mythveil-gardens", "prismtide-lagoon", "twinfold-confluence" };
                ComposeConvergenceTerrain(course, terrain);
                BindCoursePassages(view, map, map.Nodes.Where(node => node.Trigger == NodeTrigger.Portal).ToArray());
                foreach (var point in course.GetComponentsInChildren<PlatformerStoryPoint>(true))
                {
                    var fields = new SerializedObject(point);
                    var node = map.Nodes.Single(item => point.Matches(map.Id, item.Id));
                    foreach (string label in new[] { "_passageLabel", "_passageLabelShadow" })
                        if (fields.FindProperty(label).objectReferenceValue is TextMesh text) text.text = node.Title;
                }
                var objective = course.GetComponentInChildren<PlatformerObjectivePanel>(true);
                var title = new SerializedObject(objective).FindProperty("_worldName").objectReferenceValue as Text;
                title.text = map.DisplayName;
                var atmosphere = view.CourseCamera.transform.Find("Elemental Atmosphere");
                if (atmosphere != null)
                {
                    var particles = atmosphere.GetComponentsInChildren<ParticleSystem>(true);
                    for (int i = 0; i < particles.Length; i++) ApplyAtmosphereLook(particles[i], map.Accent, i);
                }
                VerifyConvergenceCourse(course, map);
                if (PrefabUtility.SaveAsPrefabAsset(course, ConvergencePrefab(index)) == null)
                    throw new InvalidOperationException("Could not save " + map.Id);
            }
            finally { if (course != null) Object.DestroyImmediate(course); EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static void ComposeConvergenceDepths(GameObject course, string[] worlds)
        {
            var parallax = new SerializedObject(course.GetComponent<PlatformerParallax>());
            var layers = parallax.FindProperty("_layers");
            var camera = course.GetComponent<PlatformerAdventureView>().CourseCamera;
            string[] names = { "Far Parallax", "Middle Parallax", "Foreground Parallax" };
            for (int depth = 0; depth < names.Length; depth++)
            {
                var source = ConstituentCourse(worlds[depth]);
                var original = source.transform.Find(ElementalPresentationRoot + "/" + names[depth]);
                var parent = course.transform.Find(ElementalPresentationRoot);
                Object.DestroyImmediate(parent.Find(names[depth]).gameObject);
                var group = Object.Instantiate(original.gameObject, parent).transform;
                group.name = names[depth];
                Vector3 offset = camera.transform.localPosition - source.GetComponent<PlatformerAdventureView>().CourseCamera.transform.localPosition;
                foreach (Transform tile in group) tile.localPosition += new Vector3(offset.x, offset.y, 0f);
                for (int tile = 0; tile < group.childCount; tile++)
                    layers.GetArrayElementAtIndex(depth * 3 + tile).FindPropertyRelative("Transform").objectReferenceValue = group.GetChild(tile);
            }
            parallax.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ComposeConvergenceTerrain(GameObject course, string[] worlds)
        {
            var sources = worlds.Select(ConstituentCourse).ToArray();
            foreach (var artwork in course.GetComponentsInChildren<SpriteRenderer>(true).Where(item => item.sprite != null && (item.sprite.name == "Terrain" || item.sprite.name == "Platform")))
            {
                var support = artwork.GetComponentInParent<BoxCollider2D>();
                if (support == null || support.isTrigger) continue;
                int district = Mathf.Clamp(Mathf.FloorToInt(artwork.transform.position.x / 376f * sources.Length), 0, sources.Length - 1);
                var source = sources[district].GetComponentsInChildren<SpriteRenderer>(true).First(item => item.sprite?.name == artwork.sprite.name && item.GetComponentInParent<BoxCollider2D>() != null);
                var sourceSupport = source.GetComponentInParent<BoxCollider2D>();
                float contact = (PresentationTop(sourceSupport) - source.bounds.min.y) / source.bounds.size.y;
                float scale = artwork.bounds.size.x / source.sprite.bounds.size.x;
                artwork.sprite = source.sprite;
                Vector3 parentScale = artwork.transform.parent.lossyScale;
                artwork.transform.localScale = new Vector3(scale / parentScale.x, scale / parentScale.y, 1f);
                artwork.transform.position += Vector3.up * (PresentationTop(support) - artwork.bounds.min.y - contact * artwork.bounds.size.y);
            }
        }

        private static void VerifyConvergenceCourse(GameObject course, MapDefinition map,
            string[] sceneOwned = null, bool publishedScene = false)
        {
            var view = course.GetComponent<PlatformerAdventureView>();
            if (course.transform.Find(ConvergenceMarker) == null || view?.CourseCamera == null || CampaignPlayerBody(course) == null ||
                course.GetComponent<PlatformerRespawn>() == null || course.transform.Find("Floating Platform Trails") == null)
                throw new InvalidOperationException("Incomplete authored convergence course: " + map.Id);
            var points = course.GetComponentsInChildren<PlatformerStoryPoint>(true);
            var expected = map.Nodes.Where(node => sceneOwned == null || !sceneOwned.Contains(node.Id)).ToArray();
            if (points.Length != expected.Length || expected.Any(node => points.Count(point => point.Matches(map.Id, node.Id)) != 1 ||
                !view.SupportsLocation(map.Id, node.Id)))
                throw new InvalidOperationException("Missing or duplicate convergence checkpoint: " + map.Id);
            if (!publishedScene)
                foreach (var type in ExplorationContentReset.ContentComponents)
                    if (course.GetComponentsInChildren(type, true).Length != 0)
                        throw new InvalidOperationException("Preserve the cleared foundation prefab: " + type.Name);
        }

        public static void ValidateConvergenceWorlds()
        {
            var registered = new string[ConvergenceWorldIds.Length][];
            var atlas = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var owner = atlas.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var entries = new SerializedObject(owner).FindProperty("_courseScenes");
                if (!Enumerable.Range(0, entries.arraySize).Select(i =>
                    (entries.GetArrayElementAtIndex(i).FindPropertyRelative("Map").objectReferenceValue as MapDefinition)?.Id)
                    .SequenceEqual(RealmAdventureCatalog.Load().Worlds.Select(map => map.Id)))
                    throw new InvalidOperationException("Expected all 25 authored courses in campaign order.");
                for (int i = 0; i < ConvergenceWorldIds.Length; i++)
                {
                    var entry = entries.GetArrayElementAtIndex(22 + i);
                    if (entry.FindPropertyRelative("ScenePath").stringValue != ConvergenceScene(i) ||
                        CourseTemplatePath(entry) != ConvergencePrefab(i))
                        throw new InvalidOperationException("Incomplete convergence registry: " + ConvergenceWorldIds[i]);
                    registered[i] = ReadPopulationRegistryLocations(entry.FindPropertyRelative("SceneOnlyLocations"));
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(atlas); }
            var backdrop = AssetDatabase.LoadAssetAtPath<WorldSceneCatalog>(WorldSceneBackdropAuthoring.CatalogPath);
            for (int i = 0; i < ConvergenceWorldIds.Length; i++)
            {
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(ConvergenceWorldIds[i]));
                if (backdrop.Entries.Count(entry => entry.WorldId == map.Id && entry.Background == map.ExplorationArt) != 1)
                    throw new InvalidOperationException("Missing convergence backdrop: " + map.Id);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ConvergencePrefab(i));
                VerifyConvergenceCourse(prefab, map, registered[i]);
                if (!EditorBuildSettings.scenes.Any(scene => scene.enabled && scene.path == ConvergenceScene(i)))
                    throw new InvalidOperationException("Missing enabled convergence scene: " + map.Id);
                var preview = EditorSceneManager.OpenPreviewScene(ConvergenceScene(i));
                try
                {
                    var saved = preview.GetRootGameObjects().Single();
                    VerifyConvergenceCourse(saved, map, publishedScene: true);
                    var course = new PopulationCourse { Map = map, ScenePath = preview.path,
                        Template = prefab.GetComponent<PlatformerAdventureView>(), Plan = Array.Empty<(MapNodeDefinition, Vector2)>() };
                    if (!SamePopulationLocations(registered[i], ReadPopulationLocations(preview, course)))
                        throw new InvalidOperationException("The Atlas must register every scene-owned checkpoint: " + map.Id);
                }
                finally { EditorSceneManager.ClosePreviewScene(preview); }
            }
        }
    }
}
