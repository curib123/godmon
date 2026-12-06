using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Aevareth.Editor
{
    public static partial class PlatformerWorldSceneAuthoring
    {
        private sealed class PopulationCourse
        {
            public MapDefinition Map;
            public int Chapter;
            public string MapPath, ScenePath;
            public PlatformerAdventureView Template;
            public (MapNodeDefinition Node, Vector2 Site)[] Plan;
            public string[] SceneOnlyLocations;
            public bool PopulationFitChanged;
            public int OptionalTrailTiles;
        }

        [MenuItem("Tools/Aevareth/Platformer/Author Campaign Gameplay Population")]
        public static void AuthorCampaignGameplayPopulation() => AuthorCampaignPopulation(false);

        [MenuItem("Tools/Aevareth/Platformer/Restore Campaign Population Targets")]
        public static void RestoreCampaignPopulationTargets() => AuthorCampaignPopulation(true);

        private static void AuthorCampaignPopulation(bool expandTrail)
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Use a clean batch Editor with an explicit AEVARETH_TEST_SESSION.");

            PlannedDivineIds.Clear();
            var courses = ReadPopulationCourses();
            if (expandTrail && (courses.Length == 0 || courses.Any(course => course.Chapter < 18 || course.Chapter > 23)))
                throw new InvalidOperationException("Select the registered late campaign courses that need optional trail space.");
            var initialMaps = courses.Select(course => (Map: course.Map, Nodes: course.Map.Nodes,
                Override: course.Map.OverrideGameplayPopulation, Population: course.Map.GameplayPopulationOverride,
                EncounterPool: course.Map.EncounterPool, GuardianId: course.Map.GuardianChallengeNodeId)).ToArray();
            var backups = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var newAssets = new List<string>();
            var initialSetup = EditorSceneManager.GetSceneManagerSetup();
            bool dryRun = Environment.GetEnvironmentVariable("AEVARETH_POPULATION_DRY_RUN") == "1";
            try
            {
                foreach (var course in courses)
                {
                    var preview = EditorSceneManager.OpenPreviewScene(course.ScenePath);
                    try
                    {
                        var view = FindPopulationCourseView(preview, course);
                        bool hadOverride = course.Map.OverrideGameplayPopulation;
                        Vector2? optionalTrail = null;
                        if (expandTrail && hadOverride)
                        {
                            var previous = GameBalance.Current.CampaignPopulationFor(course.Chapter, course.Map);
                            course.Map.OverrideGameplayPopulation = false;
                            var target = GameBalance.Current.CampaignPopulationFor(course.Chapter, course.Map);
                            int additions = target.WildCount - previous.WildCount + target.TrainerCount - previous.TrainerCount +
                                target.ChestCount - previous.ChestCount;
                            if (additions <= 0) throw new InvalidOperationException("This trail has no lower population target: " + course.Map.Id);
                            optionalTrail = AddOptionalTrail(view, course, additions);
                        }
                        else if (!course.Map.IsEndless && !expandTrail) FitCampaignGameplayPopulation(view, course.Map, course.Chapter);
                        course.PopulationFitChanged = hadOverride != course.Map.OverrideGameplayPopulation;
                        EnsurePopulationLoot(view, course, newAssets);
                        course.Plan = course.Map.IsEndless ? PlanOriginGameplayPopulation(view, course.Map, course.Chapter) :
                            PlanGameplayPopulation(view, course.Map, course.Chapter, optionalTrail);
                        if (optionalTrail.HasValue && (course.Plan.Length == 0 || course.Plan.Any(entry =>
                            entry.Node.Trigger == NodeTrigger.Npc || entry.Node.RequiresCapture || entry.Site.x < optionalTrail.Value.x ||
                            entry.Site.x > optionalTrail.Value.y)))
                            throw new InvalidOperationException("The optional trail must add ordinary encounters and treasure only: " + course.Map.Id);
                        Debug.Log($"GAMEPLAY_POPULATION_BATCH_PLAN chapter={course.Chapter} world={course.Map.Id} " +
                            $"new={course.Plan.Length} fit={course.PopulationFitChanged} scene={course.ScenePath}");
                        if (dryRun && !course.Map.IsEndless)
                            Debug.Log($"GAMEPLAY_POPULATION_BATCH_FREE world={course.Map.Id} free={PackPopulationSites(GroundedPopulationCandidates(view, course.Map, view.GetComponentsInChildren<PlatformerStoryPoint>(true), out _, out _)).Count}");
                    }
                    catch (InvalidOperationException error) when (dryRun)
                    {
                        // A dry run reports every world that cannot take its sites instead of stopping at the first.
                        course.Plan = Array.Empty<(MapNodeDefinition, Vector2)>();
                        Debug.LogWarning($"GAMEPLAY_POPULATION_BATCH_DRYRUN_FAILED world={course.Map.Id} error={error.Message}");
                    }
                    finally { EditorSceneManager.ClosePreviewScene(preview); }
                }

                if (dryRun)
                {
                    foreach (var course in courses)
                        Debug.Log($"GAMEPLAY_POPULATION_BATCH_DRYRUN world={course.Map.Id} new={course.Plan.Length} " +
                            $"bindings=[{string.Join(",", course.Plan.Select(item => item.Node.Id + "@" + item.Site.ToString("F1")))}]");
                    foreach (var state in initialMaps) { state.Map.Nodes = state.Nodes; state.Map.OverrideGameplayPopulation = state.Override; state.Map.GameplayPopulationOverride = state.Population; }
                    return;
                }

                foreach (var course in courses)
                {
                    if (course.Plan.Length > 0 || course.PopulationFitChanged) SavePopulationCourse(course, backups, newAssets);

                    var scene = EditorSceneManager.OpenPreviewScene(course.ScenePath);
                    try { course.SceneOnlyLocations = ReadPopulationLocations(scene, course); }
                    finally { EditorSceneManager.ClosePreviewScene(scene); }
                }
                SavePopulationRegistry(courses, backups);

                foreach (var course in courses)
                {
                    Debug.Log($"GAMEPLAY_POPULATION_BATCH_AUTHORED world={course.Map.Id} new={course.Plan.Length} " +
                        $"sceneOnly={course.SceneOnlyLocations.Length} scene={course.ScenePath} " +
                        $"bindings=[{string.Join(",", course.Plan.Select(item => item.Node.Id + "@" + item.Site.ToString("F1")))}]");
                }
            }
            catch
            {
                foreach (var state in initialMaps)
                {
                    if (state.Map == null) continue;
                    state.Map.Nodes = state.Nodes;
                    state.Map.OverrideGameplayPopulation = state.Override;
                    state.Map.GameplayPopulationOverride = state.Population;
                    state.Map.EncounterPool = state.EncounterPool;
                    state.Map.GuardianChallengeNodeId = state.GuardianId;
                }
                foreach (var backup in backups)
                {
                    var loaded = SceneManager.GetSceneByPath(backup.Key);
                    if (loaded.IsValid() && loaded.isLoaded) EditorSceneManager.CloseScene(loaded, true);
                }
                foreach (var backup in backups) File.WriteAllBytes(backup.Key, backup.Value);
                foreach (string path in backups.Keys) AssetDatabase.ImportAsset(path, PopulationReloadOptions);
                foreach (string path in newAssets.Where(path => File.Exists(path) || File.Exists(path + ".meta")))
                {
                    if (AssetDatabase.DeleteAsset(path)) continue;
                    File.Delete(path);
                    File.Delete(path + ".meta");
                }
                if (initialSetup.Any(scene => backups.ContainsKey(scene.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(initialSetup);
                throw;
            }
        }

        private const ImportAssetOptions PopulationReloadOptions = ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport;

        private static PopulationCourse[] ReadPopulationCourses(string[] selectedWorldIds = null)
        {
            string requested = Environment.GetEnvironmentVariable("AEVARETH_AUTHOR_WORLD") ?? string.Empty;
            var worldIds = selectedWorldIds ?? requested.Split(',').Select(id => id.Trim()).ToArray();
            var maps = RealmAdventureCatalog.Load()?.Worlds;
            if (maps == null || maps.Any(map => map == null || string.IsNullOrWhiteSpace(map.Id)) ||
                maps.Select(map => map.Id).Distinct(StringComparer.Ordinal).Count() != maps.Length)
                throw new InvalidOperationException("The saved campaign must have a unique world order.");
            if (worldIds.Any(id => !maps.Any(map => map.Id == id)) ||
                worldIds.Distinct(StringComparer.Ordinal).Count() != worldIds.Length)
                throw new InvalidOperationException("AEVARETH_AUTHOR_WORLD must list distinct registered campaign world IDs separated by commas.");

            var atlas = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var data = PopulationAtlasData(atlas);
                var courses = maps.Select((map, index) => (Map: map, Chapter: index + 1))
                    .Where(item => worldIds.Contains(item.Map.Id, StringComparer.Ordinal)).Select(item =>
                {
                    var entry = PopulationAtlasEntry(data, item.Map);
                    var template = CourseTemplate(entry);
                    string scenePath = entry.FindPropertyRelative("ScenePath").stringValue;
                    string mapPath = AssetDatabase.GetAssetPath(item.Map);
                    if (EditorUtility.IsDirty(item.Map) || string.IsNullOrEmpty(mapPath) || template == null ||
                        !EditorUtility.IsPersistent(template) || template.CourseCamera == null ||
                        scenePath == ScenePath || AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null ||
                        !EditorBuildSettings.scenes.Any(scene => scene.enabled && scene.path == scenePath))
                        throw new InvalidOperationException("Preserve the saved map, course and Atlas registration for " + item.Map.Id);
                    return new PopulationCourse { Map = item.Map, Chapter = item.Chapter, MapPath = mapPath,
                        ScenePath = scenePath, Template = template };
                }).ToArray();
                if (courses.Select(course => course.ScenePath).Distinct(StringComparer.Ordinal).Count() != courses.Length)
                    throw new InvalidOperationException("Selected worlds must have independent saved course scenes.");
                return courses;
            }
            finally { EditorSceneManager.ClosePreviewScene(atlas); }
        }

        private static void EnsurePopulationLoot(PlatformerAdventureView view, PopulationCourse course, List<string> newLoot)
        {
            var map = course.Map;
            int target = GameBalance.Current.CampaignPopulationFor(course.Chapter, map).ChestCount;
            int existing = map.Nodes?.Count(node => node != null && !node.IsRetired && node.Trigger == NodeTrigger.Treasure &&
                (node.StandaloneGameplay || node.StandaloneWildEncounter) && view.SupportsLocation(map.Id, node.Id)) ?? 0;
            if (existing >= target || TreasureRewardAuthoring.LoadWorldTable(map) != null) return;
            string path = TreasureRewardAuthoring.WorldTablePath(map.Id);
            if (!File.Exists(path) && !File.Exists(path + ".meta") && string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)))
                newLoot.Add(path);
            var table = TreasureRewardAuthoring.GetOrCreateWorldTable(map, course.Chapter - 1);
            if (AssetDatabase.GetAssetPath(table) != path)
                throw new InvalidOperationException("Could not save the world loot table: " + path);
        }

        private static void SavePopulationCourse(PopulationCourse course, Dictionary<string, byte[]> backups, List<string> newAssets = null)
        {
            backups.Add(course.MapPath, File.ReadAllBytes(course.MapPath));
            if (course.Plan.Length > 0)
            {
                backups.Add(course.ScenePath, File.ReadAllBytes(course.ScenePath));
                var scene = OpenPopulationScene(course.ScenePath, out bool opened);
                try
                {
                    var view = FindPopulationCourseView(scene, course);
                    if (course.OptionalTrailTiles > 0) AddOptionalTrail(view, course, 0, newAssets);
                    AuthorGameplayPopulation(view, course.Map, course.Plan);
                    course.PopulationFitChanged |= FitPopulationBudget(view, course.Map, course.Chapter);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(view);
                    var presenter = view.GetComponent<PlatformerStoryPresentation>();
                    if (PrefabUtility.IsPartOfPrefabInstance(presenter))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(presenter);
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException("Could not save gameplay locations for " + course.Map.Id);
                }
                finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            }
            var expectedPopulation = course.Map.GameplayPopulationOverride;
            bool expectedOverride = course.Map.OverrideGameplayPopulation;
            EditorUtility.SetDirty(course.Map);
            AssetDatabase.SaveAssetIfDirty(course.Map);
            AssetDatabase.ImportAsset(course.MapPath, PopulationReloadOptions);
            course.Map = AssetDatabase.LoadAssetAtPath<MapDefinition>(course.MapPath);
            if (course.PopulationFitChanged && (course.Map.OverrideGameplayPopulation != expectedOverride ||
                !course.Map.GameplayPopulationOverride.Equals(expectedPopulation)))
                throw new InvalidOperationException("Could not reopen the saved terrain population adjustment for " + course.Map.Id);
        }

        private static Vector2 AddOptionalTrail(PlatformerAdventureView view, PopulationCourse course, int requiredSites,
            List<string> newAssets = null)
        {
            var root = view.transform;
            var ground = root.Find("Campaign Ground");
            var wall = root.Find("Course Boundaries/East Boundary")?.GetComponent<BoxCollider2D>();
            var source = ground == null ? null : ground.GetComponentsInChildren<BoxCollider2D>(true)
                .Where(box => box.enabled && !box.isTrigger && !box.usedByEffector && box.GetComponent<SpriteRenderer>() != null)
                .OrderByDescending(box => BoundaryBoxBounds(box).max.x).FirstOrDefault();
            if (source == null || wall == null || ground.Find("Optional Trail") != null)
                throw new InvalidOperationException("The optional trail needs its original solid eastern ground and wall: " + course.Map.Id);

            var tread = BoundaryBoxBounds(source);
            float innerEdge = BoundaryBoxBounds(wall).min.x;
            if (tread.size.x < PopulationSlotClearance || tread.max.x < innerEdge - .05f)
                throw new InvalidOperationException("The familiar walking surface must meet the original wall: " + course.Map.Id);
            var trail = new GameObject("Optional Trail").transform;
            trail.SetParent(ground, false);
            // Keep painted geometry in one native prefab per course, with shared source textures and materials.
            var template = newAssets == null ? null : SaveOptionalTread(source, course, newAssets);
            var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
            var range = Vector2.zero;
            int tiles = course.OptionalTrailTiles;
            for (int index = 1; index <= (requiredSites > 0 ? requiredSites + 2 : tiles); index++)
            {
                var tile = template == null ? UnityEngine.Object.Instantiate(source.gameObject, trail) :
                    (GameObject)PrefabUtility.InstantiatePrefab(template, trail);
                tile.name = "Trail Tread " + index;
                tile.transform.position = source.transform.position + Vector3.right * (index * (tread.size.x - .002f));
                float edge = BoundaryBoxBounds(tile.GetComponent<BoxCollider2D>()).max.x;
                range = new Vector2(root.InverseTransformPoint(new Vector3(tread.max.x + 1f, 0f)).x,
                    root.InverseTransformPoint(new Vector3(edge - 2f, 0f)).x);
                if (requiredSites == 0 || range.y <= range.x) continue;
                var candidates = GroundedPopulationCandidates(view, course.Map, points, out _, out _, optionalTrail: range);
                if (PackPopulationSites(candidates).Count < requiredSites) continue;
                course.OptionalTrailTiles = index;
                break;
            }
            if (course.OptionalTrailTiles == 0)
                throw new InvalidOperationException("Could not fit the required sites on continuous solid ground: " + course.Map.Id);

            float newInnerEdge = root.TransformPoint(new Vector3(range.y, 0f, 0f)).x + 1.5f;
            wall.transform.position += Vector3.right * (newInnerEdge - innerEdge);
            RecordDiscoveryOverride(wall.transform);
            AuthorCourseBoundaries(view.gameObject, course.Map.Id);
            Debug.Log($"OPTIONAL_TRAIL {course.Map.Id} treads={course.OptionalTrailTiles} range={range}");
            return range;
        }

        private static GameObject SaveOptionalTread(BoxCollider2D source, PopulationCourse course, List<string> newAssets)
        {
            string name = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(course.Template)) + "OptionalTrailTread";
            string path = CampaignRoot + "Prefabs/" + name + ".prefab";
            if (File.Exists(path) || File.Exists(path + ".meta") ||
                !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets)))
                throw new InvalidOperationException("Preserve the existing optional tread asset: " + path);
            var copy = UnityEngine.Object.Instantiate(source.gameObject);
            try
            {
                copy.name = name;
                copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                copy.transform.localScale = source.transform.localScale;
                newAssets.Add(path);
                return PrefabUtility.SaveAsPrefabAsset(copy, path) ??
                    throw new InvalidOperationException("Could not save reusable optional terrain: " + path);
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }

        private static string[] ReadPopulationLocations(Scene scene, PopulationCourse course)
        {
            var view = FindPopulationCourseView(scene, course);
            var fields = new SerializedObject(view);
            var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
            var presenter = view.GetComponent<PlatformerStoryPresentation>();
            var controls = fields.FindProperty("_controls").objectReferenceValue as PlatformerTouchControls;
            if (course.Map?.Nodes == null || presenter == null || controls == null)
                throw new InvalidOperationException("The saved course is missing its map, presenter or controls: " + course.ScenePath);
            foreach (var item in course.Plan)
            {
                var node = course.Map.Nodes.SingleOrDefault(candidate => candidate?.Id == item.Node.Id);
                if (node == null || !node.StandaloneGameplay || node.Trigger != item.Node.Trigger ||
                    course.Template.SupportsLocation(course.Map.Id, node.Id))
                    throw new InvalidOperationException("Expected the newly saved scene-owned map location: " + item.Node.Id);
                VerifyPopulationActor(view, presenter, controls, course.Map, node, points);
            }

            var ids = course.Map.Nodes.Where(node => node != null && view.SupportsLocation(course.Map.Id, node.Id) &&
                !course.Template.SupportsLocation(course.Map.Id, node.Id)).Select(node => node.Id).ToArray();
            foreach (string id in ids)
            {
                var point = points.Single(match => match.Matches(course.Map.Id, id));
                var checkpointFields = new SerializedObject(point);
                if (checkpointFields.FindProperty("_checkpoint").objectReferenceValue == null ||
                    checkpointFields.FindProperty("_player").objectReferenceValue == null ||
                    checkpointFields.FindProperty("_respawn").objectReferenceValue == null)
                    throw new InvalidOperationException("The scene-owned location cannot restore: " + course.Map.Id + "/" + id);
            }
            return ids;
        }

        private static void SavePopulationRegistry(PopulationCourse[] courses, Dictionary<string, byte[]> backups)
        {
            var atlas = OpenPopulationScene(ScenePath, out bool opened);
            try
            {
                var data = PopulationAtlasData(atlas);
                foreach (var course in courses)
                {
                    var locations = PopulationAtlasEntry(data, course.Map).FindPropertyRelative("SceneOnlyLocations");
                    var previous = ReadPopulationRegistryLocations(locations);
                    if (SamePopulationLocations(previous, course.SceneOnlyLocations)) continue;
                    var expected = new HashSet<string>(course.SceneOnlyLocations, StringComparer.Ordinal);
                    var ids = previous.Where(expected.Contains).Concat(course.SceneOnlyLocations).Distinct(StringComparer.Ordinal).ToArray();
                    locations.arraySize = ids.Length;
                    for (int i = 0; i < ids.Length; i++) locations.GetArrayElementAtIndex(i).stringValue = ids[i];
                }
                if (data.hasModifiedProperties)
                {
                    backups.Add(ScenePath, File.ReadAllBytes(ScenePath));
                    data.ApplyModifiedPropertiesWithoutUndo();
                    EditorSceneManager.MarkSceneDirty(atlas);
                    if (!EditorSceneManager.SaveScene(atlas)) throw new InvalidOperationException("Could not save the Atlas checkpoint registry.");
                }
            }
            finally { if (opened) EditorSceneManager.CloseScene(atlas, true); }

            var savedAtlas = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var data = PopulationAtlasData(savedAtlas);
                foreach (var course in courses)
                {
                    var entry = PopulationAtlasEntry(data, course.Map);
                    if (entry.FindPropertyRelative("ScenePath").stringValue != course.ScenePath ||
                        CourseTemplate(entry) != course.Template ||
                        !SamePopulationLocations(ReadPopulationRegistryLocations(entry.FindPropertyRelative("SceneOnlyLocations")),
                            course.SceneOnlyLocations))
                        throw new InvalidOperationException("Could not reopen the exact saved Atlas checkpoints for " + course.Map.Id);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(savedAtlas); }
        }

        private static Scene OpenPopulationScene(string path, out bool opened)
        {
            var scene = SceneManager.GetSceneByPath(path);
            opened = !scene.IsValid() || !scene.isLoaded;
            return opened ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive) : scene;
        }

        private static PlatformerAdventureView FindPopulationCourseView(Scene scene, PopulationCourse course)
        {
            var view = scene.GetRootGameObjects().Select(root => root.GetComponent<PlatformerAdventureView>())
                .SingleOrDefault(candidate => candidate != null);
            if (view == null || view.CourseCamera == null || PrefabUtility.GetCorrespondingObjectFromSource(view) != course.Template)
                throw new InvalidOperationException("The saved course must use its registered root template: " + course.ScenePath);
            return view;
        }

        private static SerializedObject PopulationAtlasData(Scene atlas) => new SerializedObject(atlas.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single());

        private static SerializedProperty PopulationAtlasEntry(SerializedObject atlas, MapDefinition map)
        {
            var entries = atlas.FindProperty("_courseScenes");
            return Enumerable.Range(0, entries.arraySize).Select(entries.GetArrayElementAtIndex)
                .Single(entry => entry.FindPropertyRelative("Map").objectReferenceValue == map);
        }

        private static string[] ReadPopulationRegistryLocations(SerializedProperty locations) => Enumerable.Range(0, locations.arraySize)
            .Select(index => locations.GetArrayElementAtIndex(index).stringValue).ToArray();

        private static bool SamePopulationLocations(string[] previous, string[] expected) => previous.Length == expected.Length &&
            new HashSet<string>(previous, StringComparer.Ordinal).SetEquals(expected);
    }
}
