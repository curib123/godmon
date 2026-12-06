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

namespace Aevareth.Editor
{
    public static partial class PlatformerWorldSceneAuthoring
    {
        private const string PopulationNodePrefix = "gameplay-";

        [MenuItem("Tools/Aevareth/Platformer/Plan Verdant Gameplay Population")]
        public static void PlanVerdantGameplayPopulation() => VisitVerdantGameplayPopulation(false);

        [MenuItem("Tools/Aevareth/Platformer/Author Verdant Gameplay Population")]
        public static void AuthorVerdantGameplayPopulation() => VisitVerdantGameplayPopulation(true);

        [MenuItem("Tools/Aevareth/Platformer/Author Verdant Gameplay Pilot")]
        public static void AuthorVerdantGameplayPilot()
        {
            AuthorVerdantGameplayPopulation();
            RegisterVerdantGameplayCheckpoints();
            VisitObjectiveCurve(true, new[] { "verdant-reach" });
        }

        [MenuItem("Tools/Aevareth/Platformer/Register Verdant Gameplay Checkpoints")]
        public static void RegisterVerdantGameplayCheckpoints()
        {
            var (_, map) = SavedVerdantPopulationMap();
            var savedLocations = new List<string>();
            var courseScene = EditorSceneManager.OpenPreviewScene(VerdantScene);
            try
            {
                var view = courseScene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                var presenter = view.GetComponent<PlatformerStoryPresentation>();
                var controls = new SerializedObject(view).FindProperty("_controls").objectReferenceValue as PlatformerTouchControls;
                var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
                if (presenter == null || controls == null)
                    throw new InvalidOperationException("The saved Verdant checkpoints need their presenter and controls.");
                foreach (var node in map.Nodes.Where(node => node != null && node.StandaloneGameplay && !node.IsRetired &&
                    node.Id != null && node.Id.StartsWith(PopulationNodePrefix, StringComparison.Ordinal)))
                {
                    VerifyPopulationActor(view, presenter, controls, map, node, points);
                    savedLocations.Add(node.Id);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(courseScene); }
            if (savedLocations.Count == 0)
                throw new InvalidOperationException("Author the Verdant gameplay locations before registering their checkpoints.");

            var atlas = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var owner = atlas.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var data = new SerializedObject(owner);
                var entries = data.FindProperty("_courseScenes");
                var entry = Enumerable.Range(0, entries.arraySize).Select(entries.GetArrayElementAtIndex).Single(course =>
                    (course.FindPropertyRelative("Map").objectReferenceValue as MapDefinition)?.Id == map.Id);
                var template = CourseTemplate(entry);
                if (template == null || entry.FindPropertyRelative("ScenePath").stringValue != VerdantScene ||
                    !EditorBuildSettings.scenes.Any(scene => scene.enabled && scene.path == VerdantScene))
                    throw new InvalidOperationException("Preserve the canonical Verdant scene and template binding.");

                var locations = entry.FindPropertyRelative("SceneOnlyLocations");
                int before = locations.arraySize;
                var registered = new HashSet<string>(Enumerable.Range(0, before)
                    .Select(index => locations.GetArrayElementAtIndex(index).stringValue), StringComparer.Ordinal);
                foreach (string id in savedLocations)
                {
                    if (template.SupportsLocation(map.Id, id) || !registered.Add(id)) continue;
                    int index = locations.arraySize;
                    locations.arraySize = index + 1;
                    locations.GetArrayElementAtIndex(index).stringValue = id;
                }
                int added = locations.arraySize - before;
                if (added > 0)
                {
                    data.ApplyModifiedPropertiesWithoutUndo();
                    EditorSceneManager.MarkSceneDirty(atlas);
                    if (!EditorSceneManager.SaveScene(atlas))
                        throw new InvalidOperationException("Could not save Verdant's cold checkpoint registry.");
                }
                Debug.Log("GAMEPLAY_CHECKPOINTS_REGISTERED " + map.Id + ": " + added + " new scene-only locations.");
            }
            finally { EditorSceneManager.CloseScene(atlas, true); }
        }

        [MenuItem("Tools/Aevareth/Platformer/Author Selected Campaign Gameplay")]
        public static void AuthorSelectedCampaignGameplay()
        {
            AuthorCampaignGameplayPopulation();
            AuthorObjectiveCurve();
        }

        private static void SaveGameplayObjectives(RealmAdventureCatalog catalog, MapDefinition map, RealmWorldStory story,
            GameplayObjectiveDefinition[] objectives)
        {
            const string parent = CampaignRoot + "Data/Adventure";
            const string folder = parent + "/WorldStories";
            bool create = story == null;
            string storyPath = create ? folder + "/" + map.Id + ".asset" : AssetDatabase.GetAssetPath(story);
            string catalogPath = AssetDatabase.GetAssetPath(catalog);
            if (create && (File.Exists(storyPath) || File.Exists(storyPath + ".meta")))
                throw new InvalidOperationException("Preserve the existing unbound world story asset: " + storyPath);
            if (create && Directory.Exists(folder) && !AssetDatabase.IsValidFolder(folder))
                throw new InvalidOperationException("Preserve the existing unimported world story folder.");
            byte[] originalStory = create ? null : File.ReadAllBytes(storyPath);
            byte[] originalCatalog = create ? File.ReadAllBytes(catalogPath) : null;
            bool createdFolder = false, createdStory = false;
            try
            {
                if (create)
                {
                    if (!AssetDatabase.IsValidFolder(folder))
                    {
                        if (AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(parent, "WorldStories")) != folder)
                            throw new InvalidOperationException("Could not create the canonical world story folder.");
                        createdFolder = true;
                    }
                    story = ScriptableObject.CreateInstance<RealmWorldStory>();
                    story.WorldId = map.Id;
                    story.GameplayObjectives = objectives;
                    AssetDatabase.CreateAsset(story, storyPath);
                    createdStory = true;
                    var binding = new SerializedObject(catalog);
                    var stories = binding.FindProperty("_worldStories");
                    int index = stories.arraySize;
                    stories.arraySize = index + 1;
                    stories.GetArrayElementAtIndex(index).objectReferenceValue = story;
                    binding.ApplyModifiedPropertiesWithoutUndo();
                }
                else story.GameplayObjectives = objectives;

                var errors = ScenarioValidation.ValidateGameplayObjectives(catalog, map.Id);
                if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
                EditorUtility.SetDirty(story);
                AssetDatabase.SaveAssetIfDirty(story);
                if (create) AssetDatabase.SaveAssetIfDirty(catalog);
            }
            catch
            {
                const ImportAssetOptions reload = ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport;
                if (create)
                {
                    File.WriteAllBytes(catalogPath, originalCatalog);
                    AssetDatabase.ImportAsset(catalogPath, reload);
                    if (createdStory) AssetDatabase.DeleteAsset(storyPath);
                    else if (story != null) UnityEngine.Object.DestroyImmediate(story);
                    if (createdFolder && !Directory.EnumerateFileSystemEntries(folder).Any()) AssetDatabase.DeleteAsset(folder);
                }
                else
                {
                    File.WriteAllBytes(storyPath, originalStory);
                    AssetDatabase.ImportAsset(storyPath, reload);
                }
                throw;
            }
        }

        private static (RealmAdventureCatalog Catalog, MapDefinition Map) SavedVerdantPopulationMap()
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Use a clean batch Editor with an explicit AEVARETH_TEST_SESSION.");
            var catalog = RealmAdventureCatalog.Load();
            var map = catalog?.Worlds.FirstOrDefault();
            if (map == null || map.Id != "verdant-reach" || EditorUtility.IsDirty(map))
                throw new InvalidOperationException("The saved first chapter and clean Verdant map are required.");
            return (catalog, map);
        }

        private static void VisitVerdantGameplayPopulation(bool save)
        {
            var (_, map) = SavedVerdantPopulationMap();
            string mapPath = AssetDatabase.GetAssetPath(map);
            var originalNodes = map.Nodes;
            byte[] originalMap = save ? File.ReadAllBytes(mapPath) : null;
            byte[] originalScene = save ? File.ReadAllBytes(VerdantScene) : null;
            var scene = EditorSceneManager.OpenScene(VerdantScene, OpenSceneMode.Additive);
            bool writing = false;
            try
            {
                var view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                var plan = PlanGameplayPopulation(view, map, 1);
                string counts = string.Join(", ", plan.GroupBy(entry => entry.Node.Trigger)
                    .Select(group => group.Key + "=" + group.Count()));
                string locations = string.Join(", ", plan.Select(entry => entry.Node.Id + "@" + entry.Site.ToString("F1")));
                Debug.Log("GAMEPLAY_POPULATION_PLAN " + map.Id + ": " + plan.Length + " new [" + counts + "]. " + locations);
                if (!save || plan.Length == 0) return;

                writing = true;
                AuthorGameplayPopulation(view, map, plan);
                FitPopulationBudget(view, map, 1);
                EditorUtility.SetDirty(map);
                AssetDatabase.SaveAssetIfDirty(map);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the Verdant population.");
                Debug.Log("GAMEPLAY_POPULATION_AUTHORED " + map.Id + ": " + plan.Length + " locations.");
            }
            catch
            {
                if (writing)
                {
                    EditorSceneManager.CloseScene(scene, true);
                    map.Nodes = originalNodes;
                    File.WriteAllBytes(mapPath, originalMap);
                    File.WriteAllBytes(VerdantScene, originalScene);
                    const ImportAssetOptions reload = ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport;
                    AssetDatabase.ImportAsset(mapPath, reload);
                    AssetDatabase.ImportAsset(VerdantScene, reload);
                }
                throw;
            }
            finally { if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }

        private static (MapNodeDefinition Node, Vector2 Site)[] PlanGameplayPopulation(PlatformerAdventureView view,
            MapDefinition map, int chapter, Vector2? optionalTrail = null)
        {
            var target = GameBalance.Current.CampaignPopulationFor(chapter, map);
            var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
            var presenter = view.GetComponent<PlatformerStoryPresentation>();
            var controls = (PlatformerTouchControls)new SerializedObject(view).FindProperty("_controls").objectReferenceValue;
            if (presenter == null || controls == null || map.Nodes == null || map.Nodes.Any(node => node == null) ||
                map.Nodes.Select(node => node.Id).Distinct(StringComparer.Ordinal).Count() != map.Nodes.Length)
                throw new InvalidOperationException("The saved population needs clean world, actor, and input bindings: " + map.Id);

            var population = map.Nodes.Where(node => !node.IsRetired &&
                (node.StandaloneGameplay || node.StandaloneWildEncounter) &&
                (node.Trigger == NodeTrigger.Wild || node.Trigger == NodeTrigger.Trainer || node.Trigger == NodeTrigger.Treasure ||
                    node.Trigger == NodeTrigger.Npc && node.Id.StartsWith("gameplay-guide-", StringComparison.Ordinal))).ToArray();
            foreach (var node in population.Where(node => node.StandaloneGameplay || points.Any(point => point.Matches(map.Id, node.Id))))
                VerifyPopulationActor(view, presenter, controls, map, node, points);
            var saved = population.Where(node => points.Any(point => point.Matches(map.Id, node.Id))).ToArray();
            var roster = (map.EncounterPool ?? Array.Empty<MonsterDefinition>()).Where(monster => monster != null && !monster.IsRetired &&
                monster.Kind == MonsterKind.Wild && monster.HasValidLevelPolicy).Distinct().ToArray();
            if (roster.Length == 0) throw new InvalidOperationException("The course needs a native Wild roster: " + map.Id);

            var requested = new List<(NodeTrigger Trigger, int Number, float Dist, bool Divine)>();
            Request(NodeTrigger.Wild, target.WildCount);
            Request(NodeTrigger.Trainer, target.TrainerCount);
            Request(NodeTrigger.Treasure, target.ChestCount);
            RequestObjectiveSites();
            var divine = NextDivineSite(map, chapter);
            if (divine != null) requested.Add((NodeTrigger.Wild, 1, GroveProgress(view, CourseHubX(view, map, points)), true));
            if (requested.Count == 0) return Array.Empty<(MapNodeDefinition, Vector2)>();
            var slots = requested.OrderBy(entry => entry.Dist).ThenBy(entry => entry.Trigger).ToArray();
            var sites = new Vector2[slots.Length];
            // A hidden grove site only appears once its gate opens, so it takes the Guide's tighter clearance in a crowded lane.
            var general = Enumerable.Range(0, slots.Length).Where(i => slots[i].Trigger != NodeTrigger.Npc && !slots[i].Divine).ToArray();
            var guides = Enumerable.Range(0, slots.Length).Where(i => slots[i].Trigger == NodeTrigger.Npc || slots[i].Divine).ToArray();
            if (general.Length > 0)
            {
                var placed = FindPopulationSites(view, map, points, general.Select(i => slots[i].Dist).ToArray(),
                    optionalTrail: optionalTrail);
                for (int k = 0; k < general.Length; k++) sites[general[k]] = placed[k];
            }
            if (guides.Length > 0)
            {
                // A Guide is tapped, not touched, so it can stand closer to its neighbours than a fight can.
                var placed = FindPopulationSites(view, map, points, guides.Select(i => slots[i].Dist).ToArray(), GuideClearance,
                    general.Select(i => sites[i].x).ToArray());
                for (int k = 0; k < guides.Length; k++) sites[guides[k]] = placed[k];
            }
            var boss = map.Nodes.FirstOrDefault(node => node.Id == map.GuardianChallengeNodeId);
            int regionLevel = map.Nodes.FirstOrDefault(node => node.Id == "wild-meadow")?.Level ??
                Math.Max(1, (boss?.Level ?? GameBalance.Current.CampaignMinimum(chapter - 1) + 8) - 8);
            int baseline = map.IsEndless || chapter == 1
                ? saved.Where(IsOrdinaryWildSite).Select(node => node.Level).DefaultIfEmpty(regionLevel).Min()
                : GameBalance.Current.CampaignMinimum(chapter - 1);
            var levels = slots.Where(slot => slot.Trigger == NodeTrigger.Wild && !slot.Divine)
                .Select(slot => map.IsEndless
                    ? Mathf.Clamp(baseline + Math.Min(slot.Number - 1, 8), 1, MonsterGrowth.MaxLevel)
                    : chapter == 1 ? Math.Min(GameBalance.Current.CampaignBossLevel(chapter) - 3,
                        baseline + (slot.Dist < 0 ? 0 : Math.Min(slot.Number - 1, 2))) // the tutorial's west wild is the easiest
                    : GameBalance.Current.CampaignEncounterLevel(chapter, NodeTrigger.Wild, slot.Number - 1)).ToArray();
            var coverage = PlanWildCoverage(roster, levels, saved.Where(IsOrdinaryWildSite));
            var economy = slots.Any(slot => slot.Trigger == NodeTrigger.Treasure)
                ? TreasureRewardAuthoring.LoadWorldTable(map) : null;
            if (slots.Any(slot => slot.Trigger == NodeTrigger.Treasure) &&
                (AssetDatabase.LoadAssetAtPath<GameObject>(ChestTemplatePath) == null || economy == null || !economy.IsValid(CommerceCatalog.Load())))
                throw new InvalidOperationException("Author a valid world loot table and reuse the saved chest template: " + map.Id);

            var result = new (MapNodeDefinition, Vector2)[slots.Length];
            int wild = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                var (trigger, number, progress, divineSite) = slots[i];
                string id = divineSite ? "gameplay-divine-001" : PopulationNodePrefix + PopulationNodeKind(trigger) + "-" + number.ToString("000");
                if (map.Nodes.Any(node => node.Id == id) || view.SupportsLocation(map.Id, id))
                    throw new InvalidOperationException("Preserve the already stored location: " + id);
                var pos = new Vector2(progress, .5f);
                var node = new MapNodeDefinition
                {
                    Id = id, Position = pos, FieldPosition = pos, Trigger = trigger,
                    StandaloneGameplay = true, EventId = map.Id + "/" + id
                };
                if (divineSite)
                {
                    node.Title = divine.DisplayName;
                    node.Level = Mathf.Clamp(Math.Max(boss?.Level ?? baseline, baseline + 4), 1, MonsterGrowth.MaxLevel);
                    node.FixedMonster = divine;
                    node.RequiresCapture = true;
                    node.RespawnPolicy = WildRespawnPolicy.Cooldown;
                    node.RespawnCooldownSeconds = 120;
                    node.Strategy = EnemyStrategy.Adaptive;
                    node.GameplayRequirements = new ScenarioRequirements { All = new[]
                    {
                        new ScenarioCondition { Kind = ScenarioConditionKind.OpenedTreasure, Key = "gameplay-chest-001" },
                        new ScenarioCondition { Kind = ScenarioConditionKind.DefeatedEncounter, Key = "gameplay-trainer-001" }
                    }};
                }
                else if (trigger == NodeTrigger.Wild)
                {
                    var (family, stage) = coverage[wild];
                    // Coverage leaves a site unfixed once every form is placed; an extra site still fixes its species (never a starter,
                    // which a player already owns and cannot capture) and starts at the first form, so a tutorial battle never rolls.
                    if (family == null && !map.IsEndless)
                    {
                        var choices = roster.Where(monster => !JourneyProfile.IsValidStarterId(monster.Id)).DefaultIfEmpty().ToArray();
                        if (choices[0] == null) choices = roster;
                        family = choices[(number - 1) % choices.Length];
                        stage = 1;
                    }
                    node.Title = family != null ? family.DisplayName : "Wild Habitat";
                    node.Level = levels[wild++];
                    node.WildPool = roster;
                    node.FixedMonster = family;
                    node.GuaranteedWildEvolutionStage = stage;
                    node.RespawnPolicy = chapter >= 4 && number % 5 == 0 ? WildRespawnPolicy.Cooldown : WildRespawnPolicy.Revisit;
                    if (node.RespawnPolicy == WildRespawnPolicy.Cooldown) node.RespawnCooldownSeconds = 120;
                    node.RewardCoins = map.IsEndless ? 8 + chapter * 2 : GameBalance.Current.CampaignCoins(chapter, NodeTrigger.Wild);
                    if (!node.HasValidWildFormConfiguration) throw new InvalidOperationException("Invalid planned wild form: " + id);
                }
                else if (trigger == NodeTrigger.Trainer)
                {
                    ConfigureTrailTrainer(node, roster, baseline, chapter, number, map.Id == "eclipse-eternum" && number == 1, map.IsEndless);
                    if (!node.TryGetTrainerTeam(out _, out string error)) throw new InvalidOperationException(id + ": " + error);
                }
                else if (trigger == NodeTrigger.Treasure)
                {
                    node.Title = "Treasure Chest";
                    node.AllowReplay = false;
                    node.RandomTreasureRewards = economy;
                    if (chapter > 1) ConfigureTrailChest(node, map, target, number);
                }
                else
                {
                    node.Title = node.Speaker = "Trail Guide";
                    node.Dialogue = number == 1 ? TutorialGuideText : number == 2 ? "Trainers wait along this trail. Beat them to move on."
                        : "The Guardian is near. Heal up first.";
                    node.AllowReplay = true;
                }
                result[i] = (node, sites[i]);
            }
            return result;

            void Request(NodeTrigger trigger, int desired)
            {
                int loaded = saved.Count(node => node.Trigger == trigger && (trigger != NodeTrigger.Wild || IsOrdinaryWildSite(node)));
                string prefix = PopulationNodePrefix + PopulationNodeKind(trigger) + "-";
                int own = saved.Count(node => node.Trigger == trigger && node.Id.StartsWith(prefix, StringComparison.Ordinal));
                for (int index = loaded; index < desired; index++)
                    requested.Add((trigger, own + index - loaded + 1, (index + .5f) / desired, false));
            }

            // The objective route needs Guides, and sites behind arrival where the course has room: negative Dist is behind arrival.
            void RequestObjectiveSites()
            {
                var balance = GameBalance.Current;
                float hub = CourseHubX(view, map, points);
                bool wing = HasWing(view, hub);
                var kinds = ObjectiveStepPlanner.Kinds(balance.ObjectiveStepsFor(chapter, map), balance.ObjectiveStepKinds);
                var back = ObjectiveStepPlanner.Backward(kinds.Length, balance.BackwardStepPercent, wing);
                foreach (var (kind, behind, count) in ObjectiveStepPlanner.Needs(kinds, back, wing))
                {
                    var trigger = kind == ObjectiveStepKind.Npc ? NodeTrigger.Npc : kind == ObjectiveStepKind.Wild ? NodeTrigger.Wild : NodeTrigger.Trainer;
                    int have = saved.Count(node => node.Trigger == trigger && (trigger != NodeTrigger.Wild || IsOrdinaryWildSite(node)) &&
                            (CourseSiteX(view, map, points, node.Id) < hub - ObjectiveStepPlanner.HubSlack) == behind) +
                        requested.Count(item => item.Trigger == trigger && !item.Divine && (item.Dist < 0) == behind);
                    for (int more = 0; have + more < count; more++)
                        requested.Add((trigger, NextPopulationNumber(map, trigger, requested),
                            behind ? -Mathf.Min(1f, .35f + .3f * more) : trigger == NodeTrigger.Npc ? .08f + .22f * more : .2f + .15f * more, false));
                }
            }
        }

        private static int NextPopulationNumber(MapDefinition map, NodeTrigger trigger,
            IEnumerable<(NodeTrigger Trigger, int Number, float Dist, bool Divine)> requested)
        {
            string prefix = PopulationNodePrefix + PopulationNodeKind(trigger) + "-";
            int stored = map.Nodes.Where(node => node.Id.StartsWith(prefix, StringComparison.Ordinal))
                .Select(node => int.TryParse(node.Id.Substring(prefix.Length), out int number) ? number : 0).DefaultIfEmpty(0).Max();
            int pending = requested.Where(item => item.Trigger == trigger && !item.Divine).Select(item => item.Number).DefaultIfEmpty(0).Max();
            return Math.Max(stored, pending) + 1;
        }

        private static float CourseSiteX(PlatformerAdventureView view, MapDefinition map, PlatformerStoryPoint[] points, string id) =>
            view.transform.InverseTransformPoint(points.First(point => point.Matches(map.Id, id)).GuidePosition).x;

        private static float CourseHubX(PlatformerAdventureView view, MapDefinition map, PlatformerStoryPoint[] points) =>
            CourseSiteX(view, map, points, "arrival");

        private static MonsterDefinition[] _campaignAuthoringRoster;

        private static MonsterDefinition[] CampaignAuthoringRoster() => _campaignAuthoringRoster ??=
            AssetDatabase.FindAssets("t:MonsterDefinition", new[] { CampaignRoot + "Data/Adventure/Monsters" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<MonsterDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(monster => monster != null && !monster.IsRetired && monster.HasValidLevelPolicy && monster.Front != null)
                .OrderBy(monster => monster.Id, StringComparer.Ordinal).ToArray();

        // Worlds whose own element has no Divine family borrow one (docs/world-progression.md, "Divine groves"): the nearest
        // elements, in order, that still have a spare family. A guest keeps its identity, and no family stands in two campaign worlds.
        private static readonly Dictionary<string, MapElement[]> GuestDivineElements = new Dictionary<string, MapElement[]>(StringComparer.Ordinal)
        {
            { "stormforge-reach", new[] { MapElement.Air } },
            { "venomfen-marsh", new[] { MapElement.Dark } },
            { "steelcrest-citadel", new[] { MapElement.Fire } },
            { "clearpane-terraces", new[] { MapElement.Crystal } },
            { "neonvault-sanctum", new[] { MapElement.Psychic } },
            { "emberfrost-rift", new[] { MapElement.Fire, MapElement.Ice } },
            { "prismtide-lagoon", new[] { MapElement.Water, MapElement.Crystal } },
            { "stormroot-wilds", new[] { MapElement.Wood, MapElement.Electric } },
            { "twinfold-confluence", new[] { MapElement.Mythic } }
        };

        private static readonly HashSet<string> PlannedDivineIds = new HashSet<string>(StringComparer.Ordinal);

        private static IEnumerable<string> CampaignDivineIds() => (RealmAdventureCatalog.Load()?.Worlds ?? Array.Empty<MapDefinition>())
            .Where(map => map != null).SelectMany(map => map.Nodes ?? Array.Empty<MapNodeDefinition>())
            .Where(node => node != null && node.Id == "gameplay-divine-001" && node.FixedMonster != null).Select(node => node.FixedMonster.Id);

        private static MonsterDefinition NextDivineSite(MapDefinition map, int chapter)
        {
            if (chapter < 6 || map.IsEndless || map.Nodes.Any(node => node?.Id == "gameplay-divine-001")) return null;
            var divine = CampaignAuthoringRoster().Where(monster => monster.Kind == MonsterKind.Divine).ToArray();
            var choices = divine.Where(monster => monster.Element == map.Element).ToArray();
            if (choices.Length == 0)
                choices = divine.Where(monster => (map.ConvergingElements ?? Array.Empty<MapElement>()).Contains(monster.Element)).ToArray();
            if (choices.Length > 0) return Remember(choices[(chapter - 1) % choices.Length]);
            if (!GuestDivineElements.TryGetValue(map.Id, out var guestElements)) return null;
            var taken = new HashSet<string>(CampaignDivineIds().Concat(PlannedDivineIds), StringComparer.Ordinal);
            foreach (var element in guestElements)
            {
                var spare = divine.FirstOrDefault(monster => monster.Element == element && !taken.Contains(monster.Id));
                if (spare != null) return Remember(spare);
            }
            return null;

            MonsterDefinition Remember(MonsterDefinition monster) { PlannedDivineIds.Add(monster.Id); return monster; }
        }

        /// <summary>
        /// Where a world's Divine grove lies, as progress for <see cref="FindPopulationSites"/>: far behind arrival where the course has
        /// a west wing, otherwise in the lane after the Guardian.
        /// </summary>
        private static float GroveProgress(PlatformerAdventureView view, float hub)
        {
            if (!HasWing(view, hub)) return .91f;
            float wing = hub - CourseWestX(view).Value - WestMargin;
            float span = Mathf.Max(1f, Mathf.Min(wing, GameBalance.Current.MaxStepLegUnits * .8f));
            return -Mathf.Min(wing, GameBalance.Current.MaxStepLegUnits * GroveReachLegs) / span;
        }

        /// <summary>How far behind arrival a grove lies, in leg budgets: far enough to feel hidden, near enough to walk.</summary>
        internal const float GroveReachLegs = 1.25f;

        private static void FitCampaignGameplayPopulation(PlatformerAdventureView view, MapDefinition map, int chapter)
        {
            if (map.OverrideGameplayPopulation) return;
            var target = GameBalance.Current.CampaignPopulationFor(chapter, map);
            var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
            int capacity = PackPopulationSites(GroundedPopulationCandidates(view, map, points, out _, out _)).Count;
            if (NextDivineSite(map, chapter) != null) capacity--;
            var saved = map.Nodes.Where(node => node != null && !node.IsRetired && (node.StandaloneGameplay || node.StandaloneWildEncounter) &&
                points.Any(point => point.Matches(map.Id, node.Id))).ToArray();
            int wilds = saved.Count(IsOrdinaryWildSite), trainers = saved.Count(node => node.Trigger == NodeTrigger.Trainer),
                chests = saved.Count(node => node.Trigger == NodeTrigger.Treasure);
            int needWilds = Math.Max(0, target.WildCount - wilds), needTrainers = Math.Max(0, target.TrainerCount - trainers),
                needChests = Math.Max(0, target.ChestCount - chests);
            long requested = (long)needWilds + needTrainers + needChests;
            if (requested <= capacity) return;
            if (capacity < 4) throw new InvalidOperationException("The saved course needs enough ground for encounters, trainers, and chests: " + map.Id);
            double fraction = (double)capacity / requested;
            int fitTrainers = needTrainers == 0 ? 0 : Math.Max(1, (int)(needTrainers * fraction));
            int fitChests = needChests == 0 ? 0 : Math.Max(1, (int)(needChests * fraction));
            int fitWilds = Math.Min(needWilds, capacity - fitTrainers - fitChests);
            fitTrainers += Math.Min(needTrainers - fitTrainers, capacity - fitWilds - fitTrainers - fitChests);
            fitChests += Math.Min(needChests - fitChests, capacity - fitWilds - fitTrainers - fitChests);
            map.GameplayPopulationOverride = new GameplayPopulation(wilds + fitWilds, trainers + fitTrainers, chests + fitChests);
            map.OverrideGameplayPopulation = true;
            Debug.Log("GAMEPLAY_POPULATION_FIT " + map.Id + " target=" + FormatPopulation(target) +
                " authored=" + FormatPopulation(map.GameplayPopulationOverride) + " groundedNewSlots=" + capacity);
        }

        /// <summary>
        /// A course's physical wild, trainer and chest totals are its budget (a saved-scene test holds them equal). Sites added
        /// behind arrival raise the world's own override; a world already on budget keeps the Game Balance curve.
        /// </summary>
        private static bool FitPopulationBudget(PlatformerAdventureView view, MapDefinition map, int chapter)
        {
            if (map.IsEndless) return false;
            var active = map.Nodes.Where(node => !node.IsRetired && (node.StandaloneGameplay || node.StandaloneWildEncounter) &&
                view.SupportsLocation(map.Id, node.Id)).ToArray();
            var physical = new GameplayPopulation(active.Count(node => node.Trigger == NodeTrigger.Wild && !node.RequiresCapture),
                active.Count(node => node.Trigger == NodeTrigger.Trainer), active.Count(node => node.Trigger == NodeTrigger.Treasure));
            var budget = GameBalance.Current.CampaignPopulationFor(chapter, map);
            if (physical.WildCount == budget.WildCount && physical.TrainerCount == budget.TrainerCount && physical.ChestCount == budget.ChestCount)
                return false;
            map.GameplayPopulationOverride = physical;
            map.OverrideGameplayPopulation = true;
            return true;
        }

        private static bool IsOrdinaryWildSite(MapNodeDefinition node) =>
            node.Trigger == NodeTrigger.Wild && !node.RequiresCapture && node.FixedMonster?.Kind != MonsterKind.Divine;

        private static void ConfigureTrailTrainer(MapNodeDefinition node, MonsterDefinition[] roster, int baseline, int chapter, int number,
            bool eclipseVanguard, bool endless)
        {
            bool repeatable = chapter >= 4 && number % 3 == 0;
            node.Title = repeatable ? "Sparring Trainer" : chapter >= 5 && number == 1 ? "Trail Captain" : "Trail Trainer";
            node.Level = endless ? Mathf.Clamp(baseline + 2 + Math.Min(4, number / 3), 1, MonsterGrowth.MaxLevel)
                : GameBalance.Current.CampaignEncounterLevel(chapter, NodeTrigger.Trainer, number / 3);
            if (eclipseVanguard)
            {
                var counterparts = new[] { MapElement.Light, MapElement.Dark }.Select(element => CampaignAuthoringRoster()
                    .First(monster => monster.Kind == MonsterKind.Wild && monster.Element == element));
                roster = counterparts.Concat(roster).Distinct().ToArray();
                node.Title = "Eclipse Vanguard";
            }
            int teamSize = Math.Min(roster.Length, 1 + (chapter - 1) / 7);
            node.TrainerTeam = Enumerable.Range(0, teamSize).Select(member => new TrainerTeamMember
            {
                Monster = roster[(number - 1 + member) % roster.Length],
                Level = Mathf.Clamp(node.Level + member, 1, endless ? MonsterGrowth.MaxLevel : GameBalance.Current.CampaignBossLevel(chapter) - 1)
            }).ToArray();
            node.TrainerMonster = node.TrainerTeam[0].Monster;
            node.Strategy = eclipseVanguard ? EnemyStrategy.Adaptive : chapter < 3 ? EnemyStrategy.Balanced : (EnemyStrategy)((chapter + number) % 5);
            node.DifficultyTier = Math.Min(3, (chapter - 1) / 6);
            node.AllowReplay = repeatable;
            node.RespawnPolicy = repeatable ? WildRespawnPolicy.RepeatableTraining : WildRespawnPolicy.Once;
            node.RewardCoins = endless ? 18 + chapter * 2 : GameBalance.Current.CampaignCoins(chapter, NodeTrigger.Trainer);
        }

        private static void ConfigureTrailChest(MapNodeDefinition node, MapDefinition map, GameplayPopulation target, int number)
        {
            ScenarioCondition requirement = null;
            if (number == 2 && target.WildCount >= 2)
                requirement = new ScenarioCondition { Kind = ScenarioConditionKind.DistinctWildEncountersAtLeast, Amount = 2 };
            if (number == 3 && target.TrainerCount > 0)
                requirement = new ScenarioCondition { Kind = ScenarioConditionKind.DefeatedEncounter, Key = "gameplay-trainer-001" };
            if (number == 4 && !string.IsNullOrEmpty(map.GuardianChallengeNodeId))
                requirement = new ScenarioCondition { Kind = ScenarioConditionKind.DefeatedEncounter, Key = map.GuardianChallengeNodeId };
            if (number == 5)
                requirement = new ScenarioCondition { Kind = ScenarioConditionKind.GameplayObjectiveCompleted, Key = "trail-hunt" };
            if (requirement != null) node.GameplayRequirements = new ScenarioRequirements { All = new[] { requirement } };
        }

        private static string PopulationNodeKind(NodeTrigger trigger)
        {
            if (trigger == NodeTrigger.Treasure) return "chest";
            if (trigger == NodeTrigger.Npc) return "guide";
            return trigger.ToString().ToLowerInvariant();
        }

        private const float PopulationSlotClearance = 5.5f, GuideClearance = 3.2f;

        private static Vector2[] FindPopulationSites(PlatformerAdventureView view, MapDefinition map,
            PlatformerStoryPoint[] points, float[] progress, float clearance = PopulationSlotClearance,
            float[] taken = null, Vector2? optionalTrail = null)
        {
            var candidates = GroundedPopulationCandidates(view, map, points, out float entry, out float exit, clearance, taken,
                optionalTrail);
            var result = new Vector2[progress.Length];
            // Progress 0 to 1 runs from arrival to the exit; below 0 runs back from arrival into the wing, within one leg of it.
            float span = Mathf.Max(1f, Mathf.Min(entry - ((CourseWestX(view) ?? entry) + WestMargin), GameBalance.Current.MaxStepLegUnits * .8f));
            float Preferred(float value) => optionalTrail.HasValue ? Mathf.Lerp(optionalTrail.Value.x, optionalTrail.Value.y, value) :
                value < 0f ? entry + value * span : Mathf.Lerp(entry, exit, value);
            if (map.Id != "verdant-reach")
            {
                var sites = PackPopulationSites(candidates, clearance);
                if (sites.Count < result.Length)
                    throw new InvalidOperationException("Not enough grounded, separated slots for " + map.Id +
                        ": capacity " + sites.Count + ", requested " + result.Length + ".");
                if (entry > exit) sites.Reverse();
                int next = 0;
                for (int i = 0; i < progress.Length; i++)
                {
                    float preferred = Preferred(progress[i]);
                    int last = sites.Count - (result.Length - i);
                    int closest = next;
                    while (closest < last && Mathf.Abs(sites[closest + 1].x - preferred) < Mathf.Abs(sites[closest].x - preferred)) closest++;
                    result[i] = sites[closest];
                    next = closest + 1;
                }
                return result;
            }
            for (int i = 0; i < progress.Length; i++)
            {
                float preferred = Preferred(progress[i]);
                int best = -1;
                float distance = float.PositiveInfinity;
                for (int j = 0; j < candidates.Count; j++)
                {
                    float delta = Mathf.Abs(candidates[j].x - preferred);
                    if (delta >= distance || result.Take(i).Any(site => Mathf.Abs(site.x - candidates[j].x) < clearance)) continue;
                    best = j;
                    distance = delta;
                }
                if (best < 0)
                    throw new InvalidOperationException("Not enough grounded, separated slots for " + map.Id +
                        ": placed " + i + " of " + result.Length + " without moving existing actors.");
                result[i] = candidates[best];
            }
            return result;
        }

        private static List<Vector2> PackPopulationSites(List<Vector2> candidates, float clearance = PopulationSlotClearance)
        {
            var sites = new List<Vector2>();
            float last = float.NegativeInfinity;
            foreach (var candidate in candidates)
            {
                if (candidate.x - last < clearance) continue;
                sites.Add(candidate);
                last = candidate.x;
            }
            return sites;
        }

        private static List<Vector2> GroundedPopulationCandidates(PlatformerAdventureView view, MapDefinition map,
            PlatformerStoryPoint[] points, out float entryX, out float exitX, float clearance = PopulationSlotClearance,
            float[] taken = null, Vector2? optionalTrail = null)
        {
            const float arrivalClearance = 8f, standOffset = 1.4f;
            var course = view.transform;
            string exitId = map.IsEndless ? "convergence-gate" : map.CampaignCompletionNodeId;
            var entries = points.Where(point => point.Matches(map.Id, "arrival")).ToArray();
            var exits = points.Where(point => point.Matches(map.Id, exitId)).ToArray();
            if (entries.Length != 1 || exits.Length != 1)
                throw new InvalidOperationException("Expected unique arrival and " + exitId + " points in " + map.Id + ".");
            var entry = course.InverseTransformPoint(entries[0].GuidePosition);
            var exit = course.InverseTransformPoint(exits[0].GuidePosition);
            entryX = entry.x;
            exitX = exit.x;
            // A course with room behind arrival also offers that wing, clear of the start wall and its artwork.
            float first = HasWing(view, entryX) ? CourseWestX(view).Value + WestMargin : Mathf.Min(entryX, exitX) + arrivalClearance;
            float last = Mathf.Max(entryX, exitX) - arrivalClearance;
            if (optionalTrail.HasValue)
            {
                first = optionalTrail.Value.x;
                last = optionalTrail.Value.y;
            }
            var body = CampaignPlayerBody(view.gameObject);
            var capsule = body != null ? body.GetComponent<CapsuleCollider2D>() : null;
            if (capsule == null || last <= first) throw new InvalidOperationException("No measurable travel corridor: " + map.Id);
            float halfWidth = Mathf.Abs(capsule.size.x * capsule.transform.lossyScale.x * course.worldToLocalMatrix.m00) * .5f;
            var motor = body.GetComponent<PlatformerMotor>();
            int groundMask = new SerializedObject(motor).FindProperty("_groundLayers").intValue;
            var floors = view.GetComponentsInChildren<BoxCollider2D>(true)
                .Where(box => box.enabled && !box.isTrigger && box.GetComponentInParent<PlatformerMotor>() == null &&
                    (groundMask & (1 << box.gameObject.layer)) != 0 && ActiveInCourse(box.transform))
                .Select(box =>
                {
                    Vector2 top = box.offset + Vector2.up * box.size.y * .5f;
                    var a = course.InverseTransformPoint(box.transform.TransformPoint(top - Vector2.right * box.size.x * .5f));
                    var b = course.InverseTransformPoint(box.transform.TransformPoint(top + Vector2.right * box.size.x * .5f));
                    return (Left: Mathf.Min(a.x, b.x), Right: Mathf.Max(a.x, b.x), Top: a.y, Flat: Mathf.Abs(a.y - b.y) < .01f);
                }).Where(floor => floor.Flat && Mathf.Abs(floor.Top - entry.y) < .35f).ToArray();
            var occupied = points.Select(point => course.InverseTransformPoint(point.transform.position).x).Concat(taken ?? Array.Empty<float>()).ToArray();
            var candidates = new List<Vector2>();
            for (float x = first; x <= last; x += .5f)
            {
                float sample = x;
                if (Mathf.Abs(x - entryX) < arrivalClearance || occupied.Any(site => Mathf.Abs(site - sample) < clearance)) continue;
                foreach (var floor in floors)
                {
                    // A new collider and its return capsule share a stable surface beside the interaction.
                    if (x - standOffset - halfWidth < floor.Left || x + .7f > floor.Right) continue;
                    candidates.Add(new Vector2(x, floor.Top));
                    break;
                }
            }
            return candidates;

            bool ActiveInCourse(Transform item)
            {
                while (item != course)
                {
                    if (item == null || !item.gameObject.activeSelf) return false;
                    item = item.parent;
                }
                return true;
            }
        }

        private static void AuthorGameplayPopulation(PlatformerAdventureView view, MapDefinition map,
            (MapNodeDefinition Node, Vector2 Site)[] plan)
        {
            map.Nodes = map.Nodes.Concat(plan.Select(entry => entry.Node)).ToArray();
            var presenter = view.GetComponent<PlatformerStoryPresentation>();
            var controls = (PlatformerTouchControls)new SerializedObject(view).FindProperty("_controls").objectReferenceValue;
            foreach (var (node, site) in plan)
            {
                var point = AppendCourseLocations(view.gameObject, map, new[] { node }, site.x, 8f, site.y).Single();
                AppendActorBindings(view, map, node.Id);
                if (node.Trigger == NodeTrigger.Treasure) UseChestTemplate(view.gameObject, map, node);
                var visual = ExplorationVisual(view.gameObject, map, node.Id);
                var art = visual.GetComponentInChildren<SpriteRenderer>(true);
                var fields = new SerializedObject(point);
                fields.FindProperty("_tapToInteract").boolValue = node.RequiresTap;
                fields.FindProperty("_onlyWhenAvailable").boolValue = true;
                fields.FindProperty("_tapArtwork").objectReferenceValue = art;
                fields.ApplyModifiedPropertiesWithoutUndo();
                AppendGuardianReference(controls, "_tapTargets", point);
                PolishCampaignActorLabels(view, map, node.Id);
                var actorFields = new SerializedObject(presenter);
                var actors = actorFields.FindProperty("_actors");
                var actor = actors.GetArrayElementAtIndex(actors.arraySize - 1);
                actor.FindPropertyRelative("ScenarioSpawnId").stringValue = string.Empty;
                actor.FindPropertyRelative("ActivationDistance").floatValue = 18f;
                actorFields.ApplyModifiedPropertiesWithoutUndo();
            }
            var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
            foreach (var entry in plan) VerifyPopulationActor(view, presenter, controls, map, entry.Node, points);
        }

        private static void VerifyPopulationActor(PlatformerAdventureView view, PlatformerStoryPresentation presenter,
            PlatformerTouchControls controls, MapDefinition map, MapNodeDefinition node, PlatformerStoryPoint[] points)
        {
            var matching = points.Where(point => point.Matches(map.Id, node.Id)).ToArray();
            var actors = new SerializedObject(presenter).FindProperty("_actors");
            var bindings = Enumerable.Range(0, actors.arraySize).Select(actors.GetArrayElementAtIndex).Where(actor =>
                actor.FindPropertyRelative("WorldId").stringValue == map.Id &&
                actor.FindPropertyRelative("LocationId").stringValue == node.Id).ToArray();
            if (matching.Length != 1 || bindings.Length != 1 || !view.SupportsLocation(map.Id, node.Id))
                throw new InvalidOperationException("One saved point and actor are required: " + map.Id + "/" + node.Id);
            var point = matching[0];
            var fields = new SerializedObject(point);
            var visual = bindings[0].FindPropertyRelative("Visual").objectReferenceValue as GameObject;
            var art = fields.FindProperty("_tapArtwork").objectReferenceValue as SpriteRenderer;
            var trigger = point.GetComponent<BoxCollider2D>();
            var targets = new SerializedObject(controls).FindProperty("_tapTargets");
            if (visual == null || trigger == null || !trigger.isTrigger ||
                bindings[0].FindPropertyRelative("Trigger").objectReferenceValue != trigger ||
                fields.FindProperty("_checkpoint").objectReferenceValue == null ||
                fields.FindProperty("_player").objectReferenceValue == null ||
                fields.FindProperty("_respawn").objectReferenceValue == null ||
                !string.IsNullOrEmpty(bindings[0].FindPropertyRelative("ScenarioSpawnId").stringValue) ||
                art == null || art.sprite == null || !art.transform.IsChildOf(visual.transform) ||
                !Enumerable.Range(0, targets.arraySize).Any(index => targets.GetArrayElementAtIndex(index).objectReferenceValue == point) ||
                node.Trigger == NodeTrigger.Treasure && fields.FindProperty("_chest").objectReferenceValue == null)
                throw new InvalidOperationException("Incomplete population actor, art, tap, or checkpoint: " + map.Id + "/" + node.Id);
        }
    }
}
