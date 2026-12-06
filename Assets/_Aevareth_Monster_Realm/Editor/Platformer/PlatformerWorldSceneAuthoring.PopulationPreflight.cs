using System;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Aevareth.Editor
{
    public static partial class PlatformerWorldSceneAuthoring
    {
        [MenuItem("Tools/Aevareth/Platformer/Preflight Campaign Gameplay Population")]
        public static void PreflightCampaignGameplayPopulation()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");

            string selected = Environment.GetEnvironmentVariable("AEVARETH_AUTHOR_WORLD");
            var catalog = RealmAdventureCatalog.Load();
            var maps = catalog?.Worlds;
            if (maps == null || maps.Length == 0 || maps.Any(map => map == null) ||
                maps.Select(map => map.Id).Distinct(StringComparer.Ordinal).Count() != maps.Length)
                throw new InvalidOperationException("Expected a valid campaign world order.");
            if (!string.IsNullOrEmpty(selected) && !maps.Any(map => map.Id == selected))
                throw new InvalidOperationException("AEVARETH_AUTHOR_WORLD must name a registered campaign world.");

            (MapDefinition Map, string ScenePath, string TemplatePath)[] courses;
            var atlas = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var owner = atlas.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var entries = new SerializedObject(owner).FindProperty("_courseScenes");
                courses = Enumerable.Range(0, entries.arraySize).Select(index =>
                {
                    var entry = entries.GetArrayElementAtIndex(index);
                    return (entry.FindPropertyRelative("Map").objectReferenceValue as MapDefinition,
                        entry.FindPropertyRelative("ScenePath").stringValue,
                        CourseTemplatePath(entry));
                }).ToArray();
            }
            finally { EditorSceneManager.ClosePreviewScene(atlas); }

            var commerce = CommerceCatalog.Load();
            var buildScenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            bool hasChestTemplate = AssetDatabase.LoadAssetAtPath<GameObject>(ChestTemplatePath) != null;
            for (int index = 0; index < maps.Length; index++)
            {
                var map = maps[index];
                if (!string.IsNullOrEmpty(selected) && map.Id != selected) continue;
                var matches = courses.Where(course => course.Map == map).ToArray();
                if (matches.Length != 1 || string.IsNullOrEmpty(matches[0].TemplatePath) ||
                    !buildScenes.Contains(matches[0].ScenePath, StringComparer.Ordinal))
                {
                    Debug.LogWarning("GAMEPLAY_POPULATION_PREFLIGHT chapter=" + (index + 1) + " world=" + map.Id +
                        " error=missing or duplicate saved course registration");
                    continue;
                }

                var course = matches[0];
                var scene = EditorSceneManager.OpenPreviewScene(course.ScenePath);
                try
                {
                    var view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                    ReportGameplayPopulation(view, map, index + 1, commerce, hasChestTemplate, course.ScenePath, course.TemplatePath);
                }
                catch (InvalidOperationException error)
                {
                    Debug.LogWarning("GAMEPLAY_POPULATION_PREFLIGHT chapter=" + (index + 1) + " world=" + map.Id +
                        " error=" + error.Message + " scene=" + course.ScenePath);
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
        }

        private static void ReportGameplayPopulation(PlatformerAdventureView view, MapDefinition map, int chapter,
            CommerceCatalog commerce, bool hasChestTemplate, string scenePath, string templatePath)
        {
            var desired = GameBalance.Current.CampaignPopulationFor(chapter, map);
            var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
            var presenter = view.GetComponent<PlatformerStoryPresentation>();
            var controls = (PlatformerTouchControls)new SerializedObject(view).FindProperty("_controls").objectReferenceValue;
            if (presenter == null || controls == null || map.Nodes == null)
                throw new InvalidOperationException("Expected a saved course actor presenter, controls, and map nodes.");

            bool IsDivine(MapNodeDefinition node) => node.Trigger == NodeTrigger.Wild && node.FixedMonster?.Kind == MonsterKind.Divine;
            var named = map.Nodes.Where(node => node != null && !node.IsRetired &&
                (node.StandaloneGameplay || node.StandaloneWildEncounter || node.Id == map.GuardianChallengeNodeId) &&
                (node.Trigger == NodeTrigger.Wild || node.Trigger == NodeTrigger.Trainer ||
                    node.Trigger == NodeTrigger.Treasure || node.Trigger == NodeTrigger.Boss)).ToArray();
            var existing = named.Where(node =>
            {
                try
                {
                    VerifyPopulationActor(view, presenter, controls, map, node, points);
                    return true;
                }
                catch (InvalidOperationException) { return false; }
            }).ToArray();
            var physical = new GameplayPopulation(existing.Count(node => node.Trigger == NodeTrigger.Wild && !IsDivine(node)),
                existing.Count(node => node.Trigger == NodeTrigger.Trainer), existing.Count(node => node.Trigger == NodeTrigger.Treasure));
            var prospective = new GameplayPopulation(Math.Max(0, desired.WildCount - physical.WildCount),
                Math.Max(0, desired.TrainerCount - physical.TrainerCount), Math.Max(0, desired.ChestCount - physical.ChestCount));

            var candidates = GroundedPopulationCandidates(view, map, points, out _, out _);
            int capacity = PackPopulationSites(candidates).Count;
            long shortfall = Math.Max(0, (long)prospective.WildCount + prospective.TrainerCount + prospective.ChestCount - capacity);
            var loot = TreasureRewardAuthoring.LoadWorldTable(map);
            string lootStatus = loot == null ? "missing" : loot.IsValid(commerce) ? "valid" : "invalid";
            Debug.Log("GAMEPLAY_POPULATION_PREFLIGHT chapter=" + chapter + " world=" + map.Id +
                " desired=" + FormatPopulation(desired) + " existing=" + FormatPopulation(physical) +
                " prospective=" + FormatPopulation(prospective) + " capacity=" + capacity +
                " shortfall=" + shortfall + " boss=" + existing.Count(node => node.Trigger == NodeTrigger.Boss) +
                " divine=" + existing.Count(IsDivine) + " loot=" + lootStatus + " chestTemplate=" + hasChestTemplate +
                " unbound=[" + string.Join(",", named.Except(existing).Select(node => node.Id)) + "]" +
                " scene=" + scenePath + " template=" + templatePath);
        }

        private static string FormatPopulation(GameplayPopulation value) =>
            "[wild:" + value.WildCount + ",trainer:" + value.TrainerCount + ",chest:" + value.ChestCount + "]";
    }
}
