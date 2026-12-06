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

namespace Aevareth.Editor
{
    /// <summary>
    /// Dedicated, separate-package Android test build with fully unlocked disposable
    /// monster data. All generated Resources disappear when the build finishes.
    /// Call with Unity -batchmode -buildTarget Android -executeMethod.
    /// </summary>
    public static class AndroidFullCheatTestBuild
    {
        public const string PackageId = "com.aevareth.monster.fullcheat.test";
        private const string Root = "Assets/_Aevareth_Monster_Realm/";
        private const string ResourcesFolder = Root + "Resources/AevarethTestData";
        private const string MonsterFolder = Root + "Data/Adventure/Monsters";
        private const string WorldMapScene = Root + "Scenes/World Map/World Map.unity";

        [Serializable] private sealed class MapPosition { public string mapId, nodeId; public int facing; }
        [Serializable] private sealed class MonsterExperience { public string monsterId; public int experience; }
        [Serializable] private sealed class SkillRecord { public string monsterId; public string[] skillIds; }
        [Serializable] private sealed class InventoryRecord { public string itemId; public int count; }
        [Serializable] private sealed class ProgressFixture
        {
            public int version = WorldSession.CurrentSaveVersion;
            public ExperienceCurveProfile experienceCurve = GameBalance.Current.ExperienceCurve;
            public string currentMapId = "verdant-reach";
            public string activeMonsterId = "leafkit";
            public int coins = 9999999, crystals = 9999999;
            public string[] capturedMonsterIds, seenMonsterIds, equippedMonsterIds, storyFlags;
            public MapPosition[] currentNodes;
            public MonsterExperience[] monsterExperience;
            public SkillRecord[] learnedSkills, equippedSkills;
            public InventoryRecord[] inventory;
        }

        [MenuItem("Tools/Aevareth/Testing/Build Full-Cheat Android Test APK (Batch Only)")]
        public static void Build()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Run in a batch Editor with AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new InvalidOperationException("Launch Unity with -buildTarget Android.");
            if (Directory.Exists(ResourcesFolder))
                throw new InvalidOperationException(
                    "Leftover AevarethTestData Resources folder found. Inspect and remove it before building.");

            string apk = AndroidPlaytestBuild.NewPath("AEVARETH_PLAYTEST_APK", ".apk");
            string save = Path.ChangeExtension(apk, ".aevsave");
            if (File.Exists(save) || Directory.Exists(save))
                throw new InvalidOperationException("Choose a new output name for the full-cheat APK and save.");

            string oldFlag = Environment.GetEnvironmentVariable("AEVARETH_ANDROID_CHEAT_BUILD");
            try
            {
                Directory.CreateDirectory(ResourcesFolder);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                CreateTestSave();
                Directory.CreateDirectory(Path.GetDirectoryName(save));
                var location = new SaveLocation(ResourcesFolder, isTestSession: true);
                var exported = PortableJourneySaves.Export(location, save);
                if (!exported.Success)
                    throw new InvalidOperationException("Failed to export the portable test save: " + exported.Message);
                var preview = PortableJourneySaves.ReadPreview(location, save);
                if (!preview.Success)
                    throw new InvalidOperationException("Failed to read the exported test save: " + preview.Message);
                Debug.Log("AEVARETH_FULL_CHEAT_TEST_SAVE " + save);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Environment.SetEnvironmentVariable("AEVARETH_ANDROID_CHEAT_BUILD", "1");
                AndroidPlaytestBuild.BuildIsolated(PackageId, "Aevareth FULL CHEAT TEST");
                Debug.Log("AEVARETH_FULL_CHEAT_TEST_APK_SUCCEEDED package=" + PackageId);
            }
            finally
            {
                Environment.SetEnvironmentVariable("AEVARETH_ANDROID_CHEAT_BUILD", oldFlag);
                if (AssetDatabase.IsValidFolder(ResourcesFolder))
                    AssetDatabase.DeleteAsset(ResourcesFolder);
                else if (Directory.Exists(ResourcesFolder))
                    Directory.Delete(ResourcesFolder, true);
                AssetDatabase.Refresh();
            }
        }

        private static void CreateTestSave()
        {
            string[] firstFour = { "leafkit", "barkskip", "aquafin", "bramblekin" };
            var monsters = ElementalWorldContent.ReadProductionMonsters().Where(family => !family.retired)
                .OrderBy(family => firstFour.Contains(family.id) ? Array.IndexOf(firstFour, family.id) : firstFour.Length)
                .ThenBy(family => family.id, StringComparer.Ordinal)
                .Select(family => AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterFolder + "/" + family.id + ".asset"))
                .ToArray();
            if (monsters.Any(monster => monster == null || monster.IsRetired || string.IsNullOrEmpty(monster.Id)) ||
                monsters.Select(monster => monster.Id).Distinct(StringComparer.Ordinal).Count() != monsters.Length)
                throw new InvalidOperationException("Every active family must have a unique monster definition.");
            if (!monsters.Take(firstFour.Length).Select(monster => monster.Id).SequenceEqual(firstFour))
                throw new InvalidOperationException("A test starter monster is missing.");

            var maps = LoadPlayableMaps();

            string[] openingSkills = { "light-zenith-crown-ray", "water-abyssal-pressure-beam",
                "electric-lightning-strike", "grass-root-aegis" };
            if (openingSkills.Any(id => BattleSkills.Find(id) == null))
                throw new InvalidOperationException("A featured test skill is missing from the published catalog.");
            var skills = openingSkills.Concat(BattleSkills.All.Select(skill => skill.Id))
                .Distinct(StringComparer.Ordinal).ToArray();
            var fixture = new ProgressFixture
            {
                inventory = new[] { new InventoryRecord { itemId = ItemIds.LearnSkillItem, count = GameBalance.Current.MaxItemStack } },
                capturedMonsterIds = monsters.Select(m => m.Id).ToArray(),
                seenMonsterIds = monsters.Select(m => m.Id).ToArray(),
                equippedMonsterIds = firstFour,
                storyFlags = maps.Select(map => "campaign-legacy-access:" + map.Id).ToArray(),
                currentNodes = maps.Select(map => new MapPosition
                {
                    mapId = map.Id,
                    nodeId = map.Nodes.First(n => n != null && !string.IsNullOrEmpty(n.Id)).Id
                }).ToArray(),
                monsterExperience = monsters.Select(m => new MonsterExperience
                {
                    monsterId = m.Id, experience = MonsterGrowth.MaxExperience
                }).ToArray(),
                learnedSkills = monsters.Select(m => new SkillRecord
                {
                    monsterId = m.Id, skillIds = skills
                }).ToArray(),
                equippedSkills = monsters.Select((m, i) => new SkillRecord
                {
                    monsterId = m.Id,
                    skillIds = Enumerable.Range(0, 4).Select(offset => skills[(i * 4 + offset) % skills.Length]).ToArray()
                }).ToArray()
            };

            if (fixture.equippedSkills.SelectMany(record => record.skillIds).Distinct(StringComparer.Ordinal).Count() != skills.Length)
                throw new InvalidOperationException("Every playable skill needs a pre-equipped test companion.");
            File.WriteAllText(ResourcesFolder + "/world-progress.json", JsonUtility.ToJson(fixture, true));
            new JourneyProfileStore(ResourcesFolder + "/journey-profile.json").Save(
                new JourneyProfile("wanderer", fixture.activeMonsterId, "Full Cheat Tester", 20,
                    JourneyOnboardingStage.Complete));
            var validation = new WorldSession(ResourcesFolder + "/world-progress.json");
            if (validation.LoadedSaveVersion != WorldSession.CurrentSaveVersion ||
                validation.GetOwnedMonsters(fixture.activeMonsterId, monsters).Count != monsters.Length ||
                monsters.Any(monster => validation.Progress.GetMonsterLevel(monster.Id) != MonsterGrowth.MaxLevel) ||
                !validation.Progress.EquippedMonsterIds.SequenceEqual(firstFour) ||
                maps.Any(map => !validation.IsWorldUnlocked(map) || !map.Nodes.Any(node =>
                    node != null && node.Id == validation.Progress.GetCurrentNodeId(map.Id))) ||
                validation.Progress.GetItemCount(ItemIds.LearnSkillItem) != GameBalance.Current.MaxItemStack)
                throw new InvalidOperationException("Full cheat test save validation failed: " + validation.LastError);
            Debug.Log($"AEVARETH_FULL_CHEAT_ROSTER monsters={monsters.Length} maps={maps.Length} skills={skills.Length}");
        }

        private static MapDefinition[] LoadPlayableMaps()
        {
            var scene = SceneManager.GetSceneByPath(WorldMapScene);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(WorldMapScene, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var catalog = RealmAdventureCatalog.Load();
                var maps = catalog.Worlds.Where(screen.CanEnterPlatformerWorld).ToArray();
                if (!maps.Any(map => map.Id == "verdant-reach"))
                    throw new InvalidOperationException("The saved Verdant Reach course must be playable in this build.");
                return maps;
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
