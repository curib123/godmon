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
        /// <summary>One additive set of empty element worlds appended after the canonical ten (and after earlier batches).</summary>
        public sealed class WorldBatch
        {
            public string Name, Log, ArtFolder, BackWorld, BackWorldOriginalTarget, BackWorldOriginalNode;
            public string[] Ids, Names, Climates;
            public MapElement[] Elements;
            public Vector2[] Markers;
            public Vector2 MinimumContent;
            public int Prior;
        }

        public static readonly WorldBatch LdmWorlds = new WorldBatch
        {
            Name = "LDM", Log = "LDM_WORLDS", ArtFolder = "tools/artwork/land-dragonic-mythic/worlds/", Prior = 10,
            Ids = new[] { "terra-crown-badlands", "dragonspire-aerie", "mythveil-gardens" },
            Names = new[] { "Terra Crown Badlands", "Dragonspire Aerie", "Mythveil Gardens" },
            Climates = new[] { "Terra", "Dragonic", "Mythic" },
            Elements = new[] { MapElement.Land, MapElement.Dragonic, MapElement.Mythic },
            BackWorld = "astral-reverie", BackWorldOriginalTarget = "verdant-reach", BackWorldOriginalNode = "arrival",
            Markers = Enumerable.Range(10, 3).Select(AtlasStorySequenceAuthoring.Position).ToArray(),
            MinimumContent = new Vector2(3600f, 2600f),
        };

        public static readonly WorldBatch NewElementWorlds = new WorldBatch
        {
            Name = "New element", Log = "NEW_ELEMENT_WORLDS", ArtFolder = "tools/artwork/metal-crystal-wood-glass-hybrid-tech/worlds/", Prior = 13,
            // Story order: each Hybrid fusion follows the worlds of the elements it fuses; Twinfold closes the journey.
            Ids = new[] { "emberfrost-rift", "steelcrest-citadel", "sapphire-spires", "prismtide-lagoon", "cedarheart-grove",
                "stormroot-wilds", "clearpane-terraces", "neonvault-sanctum", "twinfold-confluence" },
            Names = new[] { "Emberfrost Rift", "Steelcrest Citadel", "Sapphire Spires", "Prismtide Lagoon", "Cedarheart Grove",
                "Stormroot Wilds", "Clearpane Terraces", "Neonvault Sanctum", "Twinfold Confluence" },
            Climates = new[] { "Hybrid", "Metal", "Crystal", "Hybrid", "Wood", "Hybrid", "Glass", "Tech", "Hybrid" },
            Elements = new[] { MapElement.Hybrid, MapElement.Metal, MapElement.Crystal, MapElement.Hybrid, MapElement.Wood,
                MapElement.Hybrid, MapElement.Glass, MapElement.Tech, MapElement.Hybrid },
            BackWorld = "mythveil-gardens", BackWorldOriginalTarget = "dragonspire-aerie", BackWorldOriginalNode = "passage-next-landing",
            Markers = Enumerable.Range(13, 9).Select(AtlasStorySequenceAuthoring.Position).ToArray(),
            MinimumContent = new Vector2(3600f, 3900f),
        };

        public static readonly WorldBatch[] AdditionalBatches = { LdmWorlds, NewElementWorlds };
        public static readonly string[] AdditionalWorldIds = AdditionalBatches.SelectMany(batch => batch.Ids).ToArray();
        public static WorldBatch BatchOf(string id) => AdditionalBatches.SingleOrDefault(batch => batch.Ids.Contains(id));
        private const string AdditionalMarker = "Authored Empty Elemental Course";
        private const string HomeScene = CampaignRoot + "Scenes/Home/Home.unity";
        private const string BattleScene = CampaignRoot + "Scenes/Battle/Battle.unity";
        internal static string AdditionalMapPath(string id) => CampaignRoot + "Data/Adventure/Maps/" + id + ".asset";
        private static string AdditionalPrefabPath(string id) => CampaignRoot + "Prefabs/" + PlatformerWorldArtImport.AdditionalFolder(id).Replace(" ", "") + "Course.prefab";
        private static string AdditionalScenePath(string id) => PlatformerScenes + "/" + PlatformerWorldArtImport.AdditionalFolder(id) + ".unity";
        internal static string WildHabitatPrefabPath(string id)
        {
            int index = Array.IndexOf(ConvergenceWorldIds, id);
            return index >= 0 ? ConvergencePrefab(index) : AdditionalPrefabPath(id);
        }

        [MenuItem("Tools/Aevareth/Platformer/Author Terra Wild Habitats")]
        public static void AuthorTerraWildHabitats()
            => AuthorWildHabitats("terra-crown-badlands", MapElement.Land, MonsterCanonicalSpriteAuthoring.LandRosterIds,
                "shalecrest", 5, new[] { 60f, 92f, 136f, 192f, 224f });

        [MenuItem("Tools/Aevareth/Platformer/Author Clearpane Wild Habitats")]
        public static void AuthorClearpaneWildHabitats()
            => AuthorWildHabitats("clearpane-terraces", MapElement.Glass, MonsterCanonicalSpriteAuthoring.GlassRosterIds,
                "prismotter", 47, new[] { 63.15f, 98.35f, 139.15f, 193.35f, 224.65f }, alternateApproach: true);

        [MenuItem("Tools/Aevareth/Platformer/Author Cedarheart Wild Habitats")]
        public static void AuthorCedarheartWildHabitats()
            => AuthorWildHabitats("cedarheart-grove", MapElement.Wood, MonsterCanonicalSpriteAuthoring.WoodRosterIds,
                "cedarhare", 27, new[] { 63.15f, 107.85f, 139.15f, 193.35f, 224.65f }, alternateApproach: true);

        [MenuItem("Tools/Aevareth/Platformer/Author Sapphire Wild Habitats")]
        public static void AuthorSapphireWildHabitats()
            => AuthorWildHabitats("sapphire-spires", MapElement.Crystal, MonsterCanonicalSpriteAuthoring.CrystalRosterIds,
                "sapphirlynx", 51, new[] { 63.15f, 88.85f, 139.15f, 193.35f, 224.65f }, alternateApproach: true);

        [MenuItem("Tools/Aevareth/Platformer/Author Neonvault Wild Habitats")]
        public static void AuthorNeonvaultWildHabitats()
            => AuthorWildHabitats("neonvault-sanctum", MapElement.Tech, MonsterCanonicalSpriteAuthoring.TechRosterIds,
                "voltsable", 55, new[] { 63.15f, 88.85f, 139.15f, 193.35f, 224.65f }, alternateApproach: true);

        [MenuItem("Tools/Aevareth/Platformer/Author Dragonspire Wild Habitats")]
        public static void AuthorDragonspireWildHabitats()
            => AuthorWildHabitats("dragonspire-aerie", MapElement.Dragonic, MonsterCanonicalSpriteAuthoring.DragonicRosterIds,
                "garnetdrake", 71, new[] { 63.15f, 88.85f, 139.15f, 193.35f, 224.65f }, alternateApproach: true);

        internal static void AuthorWildHabitats(string id, MapElement element, string[] families, string bossId,
            int firstLevel, float[] habitatX, bool alternateApproach = false)
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Use a closed, idle batch Editor with an explicit AEVARETH_TEST_SESSION.");

            const float passageX = 368f;
            string mapPath = AdditionalMapPath(id);
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(mapPath);
            var roster = families.Select(family => AssetDatabase.LoadAssetAtPath<MonsterDefinition>(
                CampaignRoot + "Data/Adventure/Monsters/" + family + ".asset")).ToArray();
            if (map == null || map.Element != element || roster.Any(monster => monster == null || monster.IsRetired ||
                monster.Element != element || monster.EvolutionFront == null ||
                monster.EvolutionFront.Length < MonsterGrowth.MaxEvolutionStage || monster.EvolutionFront.Take(MonsterGrowth.MaxEvolutionStage).Any(sprite => sprite == null)))
                throw new InvalidOperationException("Import the families and active forms for " + id);

            string[] habitatIds = families.Select(family => "habitat-" + family).ToArray();
            if (map.Nodes.Any(node => node.Trigger == NodeTrigger.Wild && !habitatIds.Contains(node.Id)))
                throw new InvalidOperationException("Preserve existing habitats outside this roster: " + id);
            var boss = map.Nodes.Single(node => node.Id == map.GuardianChallengeNodeId);
            if (boss.Trigger != NodeTrigger.Boss || boss.TrainerMonster != roster.Single(monster => monster.Id == bossId))
                throw new InvalidOperationException("Preserve the existing boss and its progression binding: " + id);

            string path = WildHabitatPrefabPath(id);
            string before = File.ReadAllText(path);
            string mapBefore = File.ReadAllText(mapPath);
            var course = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view = course.GetComponent<PlatformerAdventureView>();
                var presenter = course.GetComponent<PlatformerStoryPresentation>();
                if (view == null || presenter == null || !view.SupportsLocation(id, boss.Id) ||
                    !view.SupportsLocation(id, map.CampaignCompletionNodeId))
                    throw new InvalidOperationException("Preserve the existing course and its boss and passage checkpoints: " + id);
                var controls = (PlatformerTouchControls)new SerializedObject(view).FindProperty("_controls").objectReferenceValue;
                bool mapChanged = !map.EncounterPool.SequenceEqual(roster);
                map.EncounterPool = roster;
                var habitats = new MapNodeDefinition[roster.Length];
                for (int i = 0; i < habitats.Length; i++)
                {
                    var monster = roster[i];
                    string title = monster.DisplayName + " Habitat";
                    var node = map.Nodes.SingleOrDefault(value => value.Id == habitatIds[i]);
                    if (node == null)
                    {
                        var position = new Vector2(habitatX[i] / passageX, .5f);
                        node = new MapNodeDefinition { Id = habitatIds[i], Position = position, FieldPosition = position,
                            EventId = id + "/" + habitatIds[i], Trigger = NodeTrigger.Wild, AllowReplay = true,
                            StandaloneWildEncounter = true, WildPool = new[] { monster },
                            Level = GameBalance.Current.CampaignEncounterLevel(CampaignLevels.Chapter(map), NodeTrigger.Wild, i),
                            RewardCoins = GameBalance.Current.CampaignCoins(CampaignLevels.Chapter(map), NodeTrigger.Wild) };
                        map.Nodes = map.Nodes.Append(node).ToArray();
                        mapChanged = true;
                    }
                    else if (node.Trigger != NodeTrigger.Wild || !node.StandaloneWildEncounter || !node.WildPool.SequenceEqual(new[] { monster }))
                        throw new InvalidOperationException("Preserve the authored wild encounter at " + node.Id);
                    float normalizedX = habitatX[i] / passageX;
                    if (node.Position.x != normalizedX || node.FieldPosition.x != normalizedX)
                    {
                        node.Position.x = normalizedX;
                        node.FieldPosition.x = normalizedX;
                        mapChanged = true;
                    }
                    mapChanged |= node.Title != title;
                    node.Title = title;
                    habitats[i] = node;
                }
                string bossTitle = boss.TrainerMonster.DisplayName + " Challenge";
                mapChanged |= boss.Title != bossTitle;
                boss.Title = bossTitle;

                int created = 0;
                var points = course.GetComponentsInChildren<PlatformerStoryPoint>(true);
                for (int i = 0; i < habitats.Length; i++)
                {
                    var node = habitats[i];
                    var point = points.SingleOrDefault(value => value.Matches(id, node.Id));
                    if (point == null)
                    {
                        float step = alternateApproach && (i == 1 || i == 3) ? -8f : 8f;
                        point = AppendCourseLocations(course, map, new[] { node }, habitatX[i], step, 0f).Single();
                        created++;
                    }
                    AppendActorBindings(view, map, node.Id);
                    var renderer = PlatformerWorldEncounterAuthoring.SetMonsterVisual(presenter, id, node.Id, node.WildPool[0], node.Level);
                    PolishCampaignActorLabels(view, map, node.Id);
                    var interaction = new SerializedObject(point);
                    Vector3 offset = Vector3.right * (habitatX[i] - point.transform.localPosition.x);
                    var checkpoint = (Transform)interaction.FindProperty("_checkpoint").objectReferenceValue;
                    point.transform.localPosition += offset;
                    checkpoint.localPosition += offset;
                    renderer.transform.parent.parent.localPosition += offset;
                    interaction.FindProperty("_tapToInteract").boolValue = node.RequiresTap;
                    interaction.FindProperty("_tapArtwork").objectReferenceValue = renderer;
                    interaction.FindProperty("_onlyWhenAvailable").boolValue = true;
                    interaction.ApplyModifiedPropertiesWithoutUndo();
                    AppendGuardianReference(controls, "_tapTargets", point);
                }
                var bossRenderer = PlatformerWorldEncounterAuthoring.SetMonsterVisual(presenter, id, boss.Id, boss.TrainerMonster, boss.Level);
                var bossVisual = bossRenderer.transform.parent.parent;
                foreach (string labelName in new[] { "Location Label", "Location Label Shadow" })
                {
                    var label = bossVisual.Find(labelName)?.GetComponent<TextMesh>();
                    if (label != null) label.text = CampaignWrappedCaption(bossTitle);
                }
                if (PrefabUtility.SaveAsPrefabAsset(course, path) == null)
                    throw new InvalidOperationException("Cannot save the course habitats: " + id);
                if (created == 0)
                {
                    string authored = MonsterCanonicalSpriteAuthoring.MergeAuthoredFields(before, File.ReadAllText(path),
                        "m_Sprite", "m_LocalPosition", "m_LocalScale", "m_Text", "_tapToInteract", "_tapArtwork", "_onlyWhenAvailable");
                    File.WriteAllText(path, authored);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                }
                if (mapChanged)
                {
                    EditorUtility.SetDirty(map);
                    AssetDatabase.SaveAssetIfDirty(map);
                }
                Debug.Log("WILD_HABITATS_AUTHORED world=" + id + "; habitats=" + habitats.Length + "; new checkpoints=" + created);
            }
            catch
            {
                File.WriteAllText(path, before);
                File.WriteAllText(mapPath, mapBefore);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(mapPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                throw;
            }
            finally { PrefabUtility.UnloadPrefabContents(course); }
        }

        [MenuItem("Tools/Aevareth/Platformer/Author Land Dragonic Mythic Worlds")]
        public static void AuthorLandDragonicMythicWorlds() => AuthorAdditionalWorlds(LdmWorlds);

        [MenuItem("Tools/Aevareth/Platformer/Author New Element Worlds")]
        public static void AuthorNewElementWorlds() => AuthorAdditionalWorlds(NewElementWorlds);

        private static void AuthorAdditionalWorlds(WorldBatch batch)
        {
            RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Use a closed, idle batch Editor with an explicit AEVARETH_TEST_SESSION; preserve unsaved scenes/prefabs.");
            bool complete = PreflightAdditionalWorlds(batch);
            if (complete)
            {
                ValidateAdditionalWorlds(batch);
                Debug.Log(batch.Log + "_UNCHANGED: registered courses verified; no writes.");
                return;
            }
            var maps = batch.Ids.Select((id, index) =>
            {
                var map = ScriptableObject.CreateInstance<MapDefinition>();
                map.Id = id; map.DisplayName = batch.Names[index];
                map.Element = batch.Elements[index]; map.Accent = MapElementGraphic.ElementColor(map.Element);
                map.Nodes = AdditionalNodes(batch, index);
                return map;
            }).ToArray();
            try
            {
                // All source files, measured regions and saved owners passed preflight before the first import/save.
                for (int i = 0; i < maps.Length; i++)
                {
                    var map = maps[i];
                    PlatformerWorldArtImport.EnsureImported(map);
                    map.MapArt = PlatformerWorldArtImport.ImportAdditionalSingle(CampaignRoot + "Art/Worlds/Atlas/Continents/" + map.Id + ".png");
                    map.ExplorationArt = LoadElementalSprites(map)["Far"];
                    map.BattleArt = PlatformerWorldArtImport.ImportAdditionalSingle(CampaignRoot + "Art/Battle/V3/" + map.Id + "-battle.png");
                    AssetDatabase.CreateAsset(map, AdditionalMapPath(map.Id));
                    var climate = PlatformerClimateAuthoring.EnsureAdditionalPrefab(batch.Climates[i]);
                    AuthorAdditionalCourse(map, climate);
                }
                // Single-scene saves unload unsaved objects, so they wait until every map is a saved asset.
                foreach (var map in maps)
                    SaveAdditionalCourseScene(AdditionalScenePath(map.Id), AssetDatabase.LoadAssetAtPath<GameObject>(AdditionalPrefabPath(map.Id)));
                // Those scene switches unloaded the in-memory map objects; bind the saved assets instead.
                maps = batch.Ids.Select(id => AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(id))).ToArray();
                var back = AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(batch.BackWorld));
                var exit = back.Nodes.Single(node => node.Id == "world-passage");
                exit.TargetWorldId = maps[0].Id; exit.TargetNodeId = "arrival"; exit.Title = maps[0].DisplayName;
                EditorUtility.SetDirty(back);
                AppendAdditionalSceneBindings(batch, ScenePath, maps, true);
                AppendAdditionalSceneBindings(batch, HomeScene, maps, false);
                AppendAdditionalBattleAnchors(maps);
                WorldSceneBackdropAuthoring.AppendAdditionalWorlds(maps);
                var scenes = EditorBuildSettings.scenes.ToList();
                scenes.AddRange(maps.Select(map => new EditorBuildSettingsScene(AdditionalScenePath(map.Id), true)));
                EditorBuildSettings.scenes = scenes.ToArray();
                AssetDatabase.SaveAssets();
                ValidateAdditionalWorlds(batch);
                Debug.Log(batch.Log + "_AUTHORED: " + string.Join(", ", batch.Names) + "; empty courses, " + (batch.Prior + batch.Ids.Length) + " Atlas entries.");
            }
            finally
            {
                foreach (var map in maps) if (map != null && !EditorUtility.IsPersistent(map)) Object.DestroyImmediate(map);
            }
        }

        private static string WorldTitle(string id) => BatchOf(id) is WorldBatch batch ? batch.Names[Array.IndexOf(batch.Ids, id)] :
            AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(id)).DisplayName;

        private static MapNodeDefinition[] AdditionalNodes(WorldBatch batch, int index)
        {
            int last = batch.Ids.Length - 1;
            string previous = index == 0 ? batch.BackWorld : batch.Ids[index - 1];
            string next = index == last ? batch.Ids[last - 1] : batch.Ids[index + 1];
            var nodes = new[]
            {
                new MapNodeDefinition { Id = "arrival", Title = "Arrival", Position = new Vector2(.03f, .5f) },
                new MapNodeDefinition { Id = "passage-back", Title = WorldTitle(previous), Trigger = NodeTrigger.Portal,
                    TargetWorldId = previous, TargetNodeId = index == 0 ? "world-passage" : "passage-next-landing", Position = new Vector2(.01f, .5f) },
                new MapNodeDefinition { Id = "passage-next-landing", Title = "Passage landing", Position = new Vector2(.96f, .5f) },
                new MapNodeDefinition { Id = "world-passage", Title = WorldTitle(next), Trigger = NodeTrigger.Portal,
                    TargetWorldId = next, TargetNodeId = index == last ? "passage-next-landing" : "arrival", Position = new Vector2(.98f, .5f) },
            };
            foreach (var node in nodes)
            {
                node.FieldPosition = node.Position;
                node.NeighborNodeIds = nodes.Where(other => other != node).Select(other => other.Id).ToArray();
            }
            return nodes;
        }

        // Ordered world IDs that must precede a batch (the canonical ten are checked as a set).
        private static string[] EarlierBatchIds(WorldBatch batch) =>
            AdditionalBatches.TakeWhile(other => other != batch).SelectMany(other => other.Ids).ToArray();
        private static string[] LaterBatchIds(WorldBatch batch) =>
            AdditionalBatches.SkipWhile(other => other != batch).Skip(1).SelectMany(other => other.Ids).ToArray();

        private static bool PreflightAdditionalWorlds(WorldBatch batch)
        {
            foreach (string id in batch.Ids) PlatformerWorldArtImport.PreflightAdditionalWorld(id);
            string[] paths = batch.Ids.SelectMany((id, i) => new[] { AdditionalMapPath(id), AdditionalPrefabPath(id), AdditionalScenePath(id),
                CampaignRoot + "Prefabs/UI/AtlasContinents/" + id + ".prefab", PlatformerClimateAuthoring.PrefabPath(batch.Climates[i]) }).Distinct().ToArray();
            int existing = paths.Count(File.Exists);
            if (existing != 0 && existing != paths.Length)
                throw new InvalidOperationException("Partial/conflicting " + batch.Name + " authoring outputs. Preserve them and repair/restore the interrupted operation before retrying: " + string.Join(", ", paths.Where(File.Exists)));
            bool complete = existing == paths.Length;
            var worldOrder = RealmAdventureCatalog.Load()?.Worlds;
            string[] officialOrder = worldOrder?.Select(map => map.Id).ToArray() ?? Array.Empty<string>();
            if (officialOrder.Length > 0 && !complete)
                throw new InvalidOperationException("Restore the missing authored courses before running a historical world batch.");
            var allMaps = AssetDatabase.FindAssets("t:MapDefinition").Select(guid => AssetDatabase.LoadAssetAtPath<MapDefinition>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
            foreach (string id in batch.Ids)
                if (allMaps.Count(map => map != null && map.Id == id) != (complete ? 1 : 0))
                    throw new InvalidOperationException("Duplicate or unexpected map ID before authoring: " + id);
            foreach (string id in PostgameRules.WorldIds.Concat(EarlierBatchIds(batch)))
                if (AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(id))?.Id != id)
                    throw new InvalidOperationException("Author the earlier worlds first and preserve their maps: " + id);
            foreach (string path in paths.Where(File.Exists))
                if (EditorUtility.IsDirty(AssetDatabase.LoadMainAssetAtPath(path))) throw new InvalidOperationException("Preserve dirty authored asset: " + path);
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(CampaignRoot + "Prefabs/AstralReverieCourse.prefab");
            if (template == null || template.GetComponent<PlatformerAdventureView>()?.CourseCamera == null ||
                template.GetComponent<PlatformerRespawn>() == null || CampaignPlayerBody(template) == null ||
                template.GetComponentInChildren<PlatformerTouchControls>(true) == null || template.transform.Find("Platformer HUD") == null)
                throw new InvalidOperationException("The reset Astral course must retain its authored player, camera, HUD, controls and respawn.");
            if (!complete)
                foreach (var type in ExplorationContentReset.ContentComponents)
                    if (template.GetComponentsInChildren(type, true).Length > 0) throw new InvalidOperationException("The course template must be in its empty reset state: " + type.Name);
            foreach (string path in new[] { "Prefabs/TideglassPlatform.prefab", "Art/VFX/verdant-atmosphere.mat", "Art/VFX/elemental-mist.mat", "Resources/Aevareth/UI/WorldSceneCatalog.asset" })
                if (AssetDatabase.LoadMainAssetAtPath(CampaignRoot + path) == null) throw new InvalidOperationException("Missing required shared asset: " + path);
            foreach (var element in batch.Elements.Distinct())
                if (FantasyUiStyle.Sprite("Elements/element_" + Elements.AssetKey(element) + ".png") == null) throw new InvalidOperationException("Missing Atlas element icon: " + element);
            foreach (string path in new[] { ScenePath, HomeScene })
            {
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    int arrays = 0;
                    foreach (var component in scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)))
                    {
                        if (component == null) continue;
                        var maps = new SerializedObject(component).FindProperty("_maps");
                        if (maps == null || !maps.isArray) continue;
                        RequireAdditionalMapArray(batch, maps, complete, officialOrder); arrays++;
                    }
                    if (arrays == 0) throw new InvalidOperationException("Missing saved map consumers: " + path);
                    if (path == ScenePath)
                    {
                        var owner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                        var view = owner.GetComponentInChildren<WorldSelectionView>(true);
                        var nodes = new SerializedObject(view).FindProperty("_nodes");
                        string[] ids = Enumerable.Range(0, nodes.arraySize).Select(i => ((WorldSelectionNodeView)nodes.GetArrayElementAtIndex(i).objectReferenceValue)?.Map?.Id).ToArray();
                        if (!ExpectedOrder(batch, ids, complete, officialOrder)) throw new InvalidOperationException("Unexpected Atlas marker order/duplicates.");
                        if (view.Scroll?.content?.Find("Atlas Continent Artwork") == null || view.Scroll.content.GetComponentsInChildren<AtlasContinent>(true).Length != nodes.arraySize)
                            throw new InvalidOperationException("Preserve the existing continent layer and its one-to-one map bindings.");
                        var registry = new SerializedObject(owner).FindProperty("_courseScenes");
                        if (officialOrder.Length == 0 && registry.arraySize != nodes.arraySize)
                            throw new InvalidOperationException("Unexpected Atlas course registry size.");
                        if (officialOrder.Length > 0)
                        {
                            var authoredIds = PostgameRules.WorldIds.Concat(AdditionalWorldIds).Concat(ConvergenceWorldIds.Where(id =>
                                AssetDatabase.LoadAssetAtPath<GameObject>(ConvergencePrefab(Array.IndexOf(ConvergenceWorldIds, id))) != null)).ToArray();
                            var registered = Enumerable.Range(0, registry.arraySize).Select(i =>
                                (registry.GetArrayElementAtIndex(i).FindPropertyRelative("Map").objectReferenceValue as MapDefinition)?.Id);
                            if (!registered.SequenceEqual(officialOrder.Where(authoredIds.Contains)))
                                throw new InvalidOperationException("Unexpected Atlas course registry order.");
                        }
                    }
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            var back = AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(batch.BackWorld));
            var exit = back.Nodes.Single(node => node.Id == "world-passage");
            int index = Array.IndexOf(officialOrder, back.Id);
            string successor = index >= 0 && index + 1 < officialOrder.Length ? officialOrder[index + 1] : batch.Ids[0];
            bool linked = exit.TargetWorldId == successor && exit.TargetNodeId == "arrival";
            bool original = exit.TargetWorldId == batch.BackWorldOriginalTarget && exit.TargetNodeId == batch.BackWorldOriginalNode;
            if (exit.Trigger != NodeTrigger.Portal || !(complete ? linked : original) || EditorUtility.IsDirty(back))
                throw new InvalidOperationException("Preserve the unexpected/dirty final passage of " + batch.BackWorld + "; expected its original target or the reviewed " + successor + " connection.");
            var catalog = AssetDatabase.LoadAssetAtPath<WorldSceneCatalog>(WorldSceneBackdropAuthoring.CatalogPath);
            if (catalog == null || EditorUtility.IsDirty(catalog) || catalog.Entries.Count(entry => batch.Ids.Contains(entry.WorldId)) != (complete ? batch.Ids.Length : 0))
                throw new InvalidOperationException("Unexpected/dirty backdrop catalog entries.");
            var battle = EditorSceneManager.OpenPreviewScene(BattleScene);
            try
            {
                var stage = battle.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleStageLayout>(true)).Single();
                var anchors = new SerializedObject(stage).FindProperty("_elementGroundAnchors");
                var elements = Enumerable.Range(0, anchors.arraySize).Select(i => anchors.GetArrayElementAtIndex(i).FindPropertyRelative("Element").intValue).ToArray();
                var own = batch.Elements.Distinct().Select(element => (int)element).ToArray();
                if (elements.Distinct().Count() != elements.Length || elements.Count(own.Contains) != (complete ? own.Length : 0))
                    throw new InvalidOperationException("Unexpected or duplicate new battle floor anchors.");
            }
            finally { EditorSceneManager.ClosePreviewScene(battle); }
            if (batch.Ids.Any(id => EditorBuildSettings.scenes.Count(scene => scene.path == AdditionalScenePath(id)) != (complete ? 1 : 0)))
                throw new InvalidOperationException("Unexpected or duplicate new build scenes.");
            return complete;
        }

        // Canonical ten (any order), then earlier batches, then this batch when complete, then only later batches (in order).
        private static bool ExpectedOrder(WorldBatch batch, string[] ids, bool complete, string[] officialOrder)
        {
            if (officialOrder.Length > 0) return ids.SequenceEqual(officialOrder);
            if (ids.Length < 10 || !ids.Take(10).OrderBy(id => id).SequenceEqual(PostgameRules.WorldIds.OrderBy(id => id))) return false;
            var earlier = EarlierBatchIds(batch);
            if (!ids.Skip(10).Take(earlier.Length).SequenceEqual(earlier)) return false;
            var rest = ids.Skip(10 + earlier.Length).ToArray();
            if (!complete) return rest.Length == 0;
            if (!rest.Take(batch.Ids.Length).SequenceEqual(batch.Ids)) return false;
            var later = rest.Skip(batch.Ids.Length).ToArray();
            return later.SequenceEqual(LaterBatchIds(batch).Take(later.Length));
        }

        private static void RequireAdditionalMapArray(WorldBatch batch, SerializedProperty maps, bool complete, string[] officialOrder)
        {
            var values = Enumerable.Range(0, maps.arraySize).Select(i => (maps.GetArrayElementAtIndex(i).objectReferenceValue as MapDefinition)?.Id).ToArray();
            if (!ExpectedOrder(batch, values, complete, officialOrder))
                throw new InvalidOperationException("Preserve unexpected map list: " + maps.serializedObject.targetObject.name + "/" + maps.propertyPath);
        }

        private static void AuthorAdditionalCourse(MapDefinition map, GameObject climate)
        {
            var preview = EditorSceneManager.NewPreviewScene();
            GameObject course = null;
            try
            {
                course = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CampaignRoot + "Prefabs/AstralReverieCourse.prefab"), preview);
                course.SetActive(false);
                PrefabUtility.UnpackPrefabInstance(course, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                var body = CampaignPlayerBody(course);
                var view = course.GetComponent<PlatformerAdventureView>();
                var follow = view.CourseCamera.GetComponent<PlatformerCamera>();
                var hud = course.transform.Find("Platformer HUD");
                var spawn = course.transform.Find("Entry Spawn");
                Transform Top(Transform item) { while (item.parent != course.transform) item = item.parent; return item; }
                var keep = new[] { Top(body.transform), Top(follow.transform), hud, spawn };
                foreach (var child in course.transform.Cast<Transform>().Where(child => !keep.Contains(child)).ToArray()) Object.DestroyImmediate(child.gameObject);
                foreach (var old in follow.GetComponentsInChildren<PlatformerClimate>(true)) Object.DestroyImmediate(old.gameObject);
                course.name = map.DisplayName + " Course";
                new GameObject(AdditionalMarker).transform.SetParent(course.transform, false);
                var fields = new SerializedObject(view);
                fields.FindProperty("_owner").objectReferenceValue = null;
                fields.FindProperty("_storyPoints").arraySize = 0;
                fields.FindProperty("_questGuide").objectReferenceValue = null;
                fields.FindProperty("_placeholderWorldId").stringValue = string.Empty;
                fields.FindProperty("_placeholderEntryId").stringValue = string.Empty;
                fields.ApplyModifiedPropertiesWithoutUndo();
                view.CourseWidth = 376f; view.StoryWalkBudget = 360f;
                var presentation = new SerializedObject(course.GetComponent<PlatformerStoryPresentation>());
                presentation.FindProperty("_actors").arraySize = 0;
                presentation.FindProperty("_owner").objectReferenceValue = null;
                presentation.FindProperty("_player").objectReferenceValue = body.transform;
                presentation.ApplyModifiedPropertiesWithoutUndo();
                var ground = new GameObject("Campaign Ground").transform; ground.SetParent(course.transform, false);
                var platform = AssetDatabase.LoadAssetAtPath<GameObject>(CampaignRoot + "Prefabs/TideglassPlatform.prefab");
                AddGroundRoute(course, ground, platform, 0f, 376f, 0f, Color.white);
                AddCampaignElevations(course, platform, 100f, 0f, Color.white);
                var walls = new GameObject("Course Boundaries").transform; walls.SetParent(course.transform, false);
                foreach (var pair in new[] { ("West Boundary", -.2f), ("East Boundary", 376.2f) })
                {
                    var wall = new GameObject(pair.Item1, typeof(BoxCollider2D)); wall.transform.SetParent(walls, false);
                    wall.transform.localPosition = new Vector3(pair.Item2, 4f, 0f); wall.GetComponent<BoxCollider2D>().size = new Vector2(.4f, 18f);
                }
                spawn.localPosition = new Vector3(8f, .03f, 0f);
                body.transform.localPosition = spawn.localPosition; body.linearVelocity = Vector2.zero;
                CampaignReference(course.GetComponent<PlatformerRespawn>(), "_spawn", spawn);
                CampaignReference(course.GetComponent<PlatformerRespawn>(), "_player", body);
                follow.transform.localPosition = new Vector3(8f, 4f, -10f);
                var camera = new SerializedObject(follow);
                // Half a unit deeper than campaign courses: flat empty courses still need far cover on 9:24 lenses.
                camera.FindProperty("_bounds").rectValue = new Rect(0f, -5.5f, 376f, 18.5f);
                camera.FindProperty("_offset").vector2Value = new Vector2(0f, 4f);
                camera.FindProperty("_startBoundaryArtwork").objectReferenceValue = null;
                camera.FindProperty("_endBoundaryArtwork").objectReferenceValue = null;
                camera.ApplyModifiedPropertiesWithoutUndo();
                var points = AppendCourseLocations(course, map, map.Nodes, 8f, 8f, 0f);
                float[] positions = { 8f, 4f, 364f, 368f };
                for (int i = 0; i < points.Length; i++)
                {
                    points[i].transform.localPosition = new Vector3(positions[i], 1f, 0f);
                    var point = new SerializedObject(points[i]);
                    var checkpoint = (Transform)point.FindProperty("_checkpoint").objectReferenceValue;
                    checkpoint.localPosition = new Vector3(i == 1 ? 7f : i == 3 ? 365f : positions[i], .03f, 0f);
                    point.FindProperty("_onlyWhenAvailable").boolValue = false;
                    point.ApplyModifiedPropertiesWithoutUndo();
                }
                var sprites = LoadElementalSprites(map);
                var root = new GameObject(ElementalPresentationRoot).transform; root.SetParent(course.transform, false);
                // The depth helper replaces this existing socket; no historic scenery/actors are restored.
                if (follow.transform.Find("World Distant Scenery") == null)
                    new GameObject("World Distant Scenery", typeof(SpriteRenderer)).transform.SetParent(follow.transform, false);
                AuthorElementalDepths(course, root, view.CourseCamera, course.GetComponent<PlatformerParallax>(), sprites);
                AuthorElementalTerrain(course, sprites, 0f);
                CalibrateAdditionalTerrain(course, map);
                foreach (var point in points.Where(point => map.Nodes.Single(node => point.Matches(map.Id, node.Id)).Trigger == NodeTrigger.Portal))
                    AddAdditionalPassageVisual(course, map, point, sprites["Landmark"]);
                BindCoursePassages(view, map, map.Nodes.Where(node => node.Trigger == NodeTrigger.Portal).ToArray());
                var controls = (PlatformerTouchControls)new SerializedObject(view).FindProperty("_controls").objectReferenceValue;
                var controlsData = new SerializedObject(controls); var targets = controlsData.FindProperty("_tapTargets");
                var passages = points.Where(point => new SerializedObject(point).FindProperty("_passage").boolValue).ToArray();
                targets.arraySize = passages.Length;
                for (int i = 0; i < passages.Length; i++) targets.GetArrayElementAtIndex(i).objectReferenceValue = passages[i];
                controlsData.ApplyModifiedPropertiesWithoutUndo();
                // The same tallest-lens far coverage the campaign courses received.
                MonsterStageSizingAuthoring.AuthorWorldFarCoverage(course);
                PlaceFirstRespawn(course, map.Id);
                AuthorCourseBoundaries(course, map.Id);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(climate, follow.transform);
                instance.transform.localPosition = new Vector3(0f, 0f, 10f);
                var atmosphere = follow.transform.Find("Elemental Atmosphere");
                if (atmosphere != null)
                {
                    var systems = atmosphere.GetComponentsInChildren<ParticleSystem>(true);
                    for (int i = 0; i < systems.Length; i++) ApplyAtmosphereLook(systems[i], map.Accent, i);
                }
                var objective = course.GetComponentInChildren<PlatformerObjectivePanel>(true);
                if (objective != null)
                {
                    var data = new SerializedObject(objective);
                    if (data.FindProperty("_worldName").objectReferenceValue is Text title) title.text = map.DisplayName;
                    // The exploration reset removed the objective line from the template; empty courses have none.
                    if (data.FindProperty("_objective").objectReferenceValue is Text objectiveText) objectiveText.text = string.Empty;
                }
                VerifyAdditionalCourse(course, map);
                if (PrefabUtility.SaveAsPrefabAsset(course, AdditionalPrefabPath(map.Id)) == null) throw new InvalidOperationException("Could not save course: " + map.Id);
            }
            finally { if (course != null) Object.DestroyImmediate(course); EditorSceneManager.ClosePreviewScene(preview); }
        }

        // Batch mode refuses additive NewScene beside its untitled scene, so the course scene is the single loaded scene.
        private static void SaveAdditionalCourseScene(string path, GameObject prefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.SetActive(false);
            if (!EditorSceneManager.SaveScene(scene, path)) throw new InvalidOperationException("Could not save " + path);
        }

        private static void CalibrateAdditionalTerrain(GameObject course, MapDefinition map)
        {
            var layout = PlatformerWorldArtImport.ReadAdditionalLayout(map.Id);
            int sourceHeight = PlatformerWorldArtImport.ImageSize(PlatformerWorldArtImport.AdditionalDirectory(map.Id) + map.Id + "-kit.png").y;
            foreach (var solid in course.GetComponentsInChildren<BoxCollider2D>(true).Where(item => !item.isTrigger))
                foreach (var artwork in solid.GetComponentsInChildren<SpriteRenderer>(true).Where(item => item.transform != solid.transform && (item.sprite?.name == "Platform" || item.sprite?.name == "Terrain")))
                {
                    var sprite = artwork.sprite;
                    float edge = sprite.name == "Platform" ? layout.platform_walking_edge_y_from_top : layout.terrain_walking_edge_y_from_top;
                    float localY = (sourceHeight - edge - sprite.rect.y - sprite.pivot.y) / sprite.pixelsPerUnit;
                    float actual = artwork.transform.TransformPoint(new Vector3(0f, localY, 0f)).y;
                    artwork.transform.position += Vector3.up * (PresentationTop(solid) - actual);
                }
        }

        private static void AddAdditionalPassageVisual(GameObject course, MapDefinition map, PlatformerStoryPoint point, Sprite sprite)
        {
            var node = map.Nodes.Single(node => point.Matches(map.Id, node.Id));
            var visual = new GameObject("Course Visual - " + node.Id); visual.transform.SetParent(course.transform, false);
            visual.transform.localPosition = new Vector3(point.transform.localPosition.x, 0f, 0f);
            var artwork = new GameObject("Artwork").transform; artwork.SetParent(visual.transform, false);
            var renderer = new GameObject("Sprite", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>(); renderer.transform.SetParent(artwork, false);
            renderer.sprite = sprite; renderer.sortingOrder = 4;
            FitPresentationArtwork(artwork, sprite, visual.transform.position.x, 0f, 0f, 2.8f, true);
            var data = new SerializedObject(course.GetComponent<PlatformerStoryPresentation>()); var actors = data.FindProperty("_actors");
            var actor = actors.GetArrayElementAtIndex(actors.arraySize++);
            actor.FindPropertyRelative("Visual").objectReferenceValue = visual;
            actor.FindPropertyRelative("Trigger").objectReferenceValue = point.GetComponent<BoxCollider2D>();
            actor.FindPropertyRelative("WorldId").stringValue = map.Id;
            actor.FindPropertyRelative("LocationId").stringValue = node.Id;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AppendAdditionalSceneBindings(WorldBatch batch, string path, MapDefinition[] maps, bool atlas)
        {
            int count = batch.Prior + maps.Length;
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                foreach (var component in scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)))
                {
                    if (component == null) continue;
                    var fields = new SerializedObject(component); var array = fields.FindProperty("_maps");
                    if (array == null || !array.isArray) continue;
                    RequireAdditionalMapArray(batch, array, false, Array.Empty<string>());
                    array.arraySize = count;
                    for (int i = 0; i < maps.Length; i++) array.GetArrayElementAtIndex(batch.Prior + i).objectReferenceValue = maps[i];
                    fields.ApplyModifiedPropertiesWithoutUndo();
                }
                if (atlas)
                {
                    var owner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                    var data = new SerializedObject(owner); var registry = data.FindProperty("_courseScenes"); registry.arraySize = count;
                    for (int i = 0; i < maps.Length; i++)
                    {
                        var entry = registry.GetArrayElementAtIndex(batch.Prior + i);
                        entry.FindPropertyRelative("Map").objectReferenceValue = maps[i];
                        SetCourseTemplate(entry, AssetDatabase.LoadAssetAtPath<GameObject>(AdditionalPrefabPath(maps[i].Id)).GetComponent<PlatformerAdventureView>());
                        entry.FindPropertyRelative("ScenePath").stringValue = AdditionalScenePath(maps[i].Id);
                        entry.FindPropertyRelative("SceneOnlyLocations").arraySize = 0;
                    }
                    data.ApplyModifiedPropertiesWithoutUndo();
                    AtlasMarkerAuthoring.AppendAdditionalWorlds(owner.GetComponentInChildren<WorldSelectionView>(true), maps, batch.Prior, batch.Markers, batch.MinimumContent);
                }
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + path);
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        // One floor anchor per element; worlds that share an element (Hybrid) share its measured painting contacts.
        private static void AppendAdditionalBattleAnchors(MapDefinition[] maps)
        {
            var scene = EditorSceneManager.OpenScene(BattleScene, OpenSceneMode.Additive);
            try
            {
                var stage = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleStageLayout>(true)).Single();
                var data = new SerializedObject(stage); var anchors = data.FindProperty("_elementGroundAnchors");
                foreach (var map in maps.GroupBy(map => map.Element).Select(group => group.First()))
                {
                    var measurement = PlatformerWorldArtImport.ReadAdditionalLayout(map.Id).battle;
                    var anchor = anchors.GetArrayElementAtIndex(anchors.arraySize++);
                    anchor.FindPropertyRelative("Element").intValue = (int)map.Element;
                    anchor.FindPropertyRelative("Player").vector2Value = BattleStageLayout.PaintingContact(measurement.player_contact_from_top, new Vector2(measurement.width, measurement.height));
                    anchor.FindPropertyRelative("Enemy").vector2Value = BattleStageLayout.PaintingContact(measurement.enemy_contact_from_top, new Vector2(measurement.width, measurement.height));
                    anchor.FindPropertyRelative("PaintingContacts").boolValue = true;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save measured battle contacts.");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        private static void VerifyAdditionalCourse(GameObject course, MapDefinition map, bool published = false)
        {
            var view = course.GetComponent<PlatformerAdventureView>();
            if (course.transform.Find(AdditionalMarker) == null || view == null || CampaignPlayerBody(course) == null || view.CourseCamera == null || course.GetComponent<PlatformerRespawn>() == null)
                throw new InvalidOperationException("Missing authored course movement/HUD/camera: " + map.Id);
            if (!published)
                foreach (var type in ExplorationContentReset.ContentComponents)
                    if (course.GetComponentsInChildren(type, true).Length != 0) throw new InvalidOperationException("Unexpected exploration content: " + map.Id + "/" + type.Name);
            var points = course.GetComponentsInChildren<PlatformerStoryPoint>(true);
            foreach (var node in map.Nodes.Where(node => !published || !node.IsRetired))
                if (!view.SupportsLocation(map.Id, node.Id) || points.Count(point => point.Matches(map.Id, node.Id)) != 1)
                    throw new InvalidOperationException("Missing or duplicate authored checkpoint: " + map.Id + "/" + node.Id);
            VerifyElementalPresentation(course, map);
            if (course.GetComponentsInChildren<PlatformerClimate>(true).Length != 1) throw new InvalidOperationException("Missing new climate: " + map.Id);
        }

        public static void ValidateAdditionalWorlds() { foreach (var batch in AdditionalBatches) ValidateAdditionalWorlds(batch); }

        private static void ValidateAdditionalWorlds(WorldBatch batch)
        {
            bool published = RealmAdventureCatalog.Load()?.Worlds?.Length > 0;
            var courses = published ? PlatformerWayfarerGuideAuthoring.ReadRegisteredCourses().ToDictionary(course => course.World) : null;
            foreach (string id in batch.Ids)
            {
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(id));
                if (map == null || map.MapArt == null || map.ExplorationArt == null || map.BattleArt == null)
                    throw new InvalidOperationException("Incomplete new map: " + id);
                if (published)
                {
                    if (!courses.TryGetValue(id, out var entry) || entry.Scene != AdditionalScenePath(id) || entry.Prefab != AdditionalPrefabPath(id))
                        throw new InvalidOperationException("The Atlas needs the saved course for " + id);
                    var scene = EditorSceneManager.OpenPreviewScene(entry.Scene);
                    try
                    {
                        var view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                        if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(view.gameObject) != entry.Prefab)
                            throw new InvalidOperationException("The saved course lost its prefab: " + id);
                        VerifyAdditionalCourse(view.gameObject, map, published: true);
                    }
                    finally { EditorSceneManager.ClosePreviewScene(scene); }
                }
                else
                {
                    if (map.EncounterPool.Length != 0 || map.Nodes.Any(node => node.IsStory ||
                        node.Trigger != NodeTrigger.None && node.Trigger != NodeTrigger.Portal ||
                        !string.IsNullOrEmpty(node.QuestId) || !string.IsNullOrEmpty(node.AdventureId)))
                        throw new InvalidOperationException("A new foundation map must start empty: " + id);
                    VerifyAdditionalCourse(AssetDatabase.LoadAssetAtPath<GameObject>(AdditionalPrefabPath(id)), map);
                }
                if (!EditorBuildSettings.scenes.Any(scene => scene.enabled && scene.path == AdditionalScenePath(id))) throw new InvalidOperationException("Missing enabled build scene: " + id);
                foreach (var node in map.Nodes.Where(node => node.Trigger == NodeTrigger.Portal))
                {
                    var target = AssetDatabase.LoadAssetAtPath<MapDefinition>(AdditionalMapPath(node.TargetWorldId));
                    if (target == null || !target.Nodes.Any(location => location.Id == node.TargetNodeId)) throw new InvalidOperationException("Invalid passage landing: " + id + "/" + node.Id);
                }
            }
        }
    }
}
