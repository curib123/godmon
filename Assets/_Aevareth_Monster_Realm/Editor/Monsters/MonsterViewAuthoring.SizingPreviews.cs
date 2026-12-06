using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Aevareth.Editor
{
    public static partial class MonsterViewAuthoring
    {
        private static readonly Vector2Int[] SizingPreviewShapes = { new Vector2Int(540, 960), new Vector2Int(660, 880) };
        private static readonly int[] SizingPreviewStages = { 1, MonsterGrowth.MaxEvolutionStage };

        /// <summary>Renders the saved Home, collection and Codex portraits at each playable stage.</summary>
        public static void RenderSizingHomeAndDetails()
        {
            string output = SizingPreviewOutput();
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                Canvas canvas = OpenSizingScene("Home/Home.unity");
                var home = canvas.GetComponent<HomeScreen>();
                var hub = canvas.GetComponent<HomeHubScreen>();
                var collection = canvas.GetComponentInChildren<MonsterRestCollection>(true);
                var details = canvas.GetComponentInChildren<MonsterCodexView>(true);
                if (home == null || hub == null || collection == null || details == null)
                    throw new InvalidOperationException("The saved Home and shared monster owners are required.");
                var catalogProperty = new SerializedObject(home).FindProperty("_monsterCatalog");
                var catalog = Enumerable.Range(0, catalogProperty.arraySize).Select(index =>
                    catalogProperty.GetArrayElementAtIndex(index).objectReferenceValue as MonsterDefinition).Where(monster => monster != null).ToArray();
                var active = catalog.Single(monster => monster.Id == "leafkit");
                Image hero = SizingReference<Image>(home, "_starterPortrait");
                for (int stage = 1; stage <= MonsterGrowth.MaxEvolutionStage; stage++)
                {
                    int level = stage == MonsterGrowth.MaxEvolutionStage ? 80 : Enumerable.Range(1, MonsterGrowth.MaxLevel)
                        .First(candidate => active.GetEvolutionStage(candidate) == stage);
                    string fixture = SizingFixture(output, "home-stage-" + stage, level, true);
                    string saved = File.ReadAllText(fixture);
                    var session = new WorldSession(fixture);
                    details.Close();
                    hero.sprite = SizingSprite(active, stage);
                    SizingReference<Text>(home, "_starterName").text = active.DisplayName;
                    hub.RefreshParty(session, active);
                    collection.Bind(session, "leafkit", catalog);
                    hub.ShowHome();
                    CaptureSizing(canvas, output, "home", stage, active, hero, hub.ApplyLayout);

                    details.Open(session, "leafkit", null);
                    InvokeSizing(details, "ShowOwnedLibrary");
                    if (details.ResultCount != 2) throw new InvalidOperationException("The two reserve monsters were not bound.");
                    var card = details.GetComponentsInChildren<MonsterCodexCard>().Single(value => value.name == "CodexEntry_leafkit");
                    CaptureSizing(canvas, output, "collection", stage, active, card.Art, details.ApplyLayout);
                    details.Close();

                    if (!details.OpenDetail(session, "leafkit", active.Id, null))
                        throw new InvalidOperationException("The saved shared monster detail did not open.");
                    details.SelectForm(stage - 1);
                    CaptureSizing(canvas, output, "shared-monster-view", stage, active,
                        SizingReference<Image>(details, "_monsterArt"), details.ApplyLayout);
                    details.Close();
                    RequireSizingFixtureUnchanged(fixture, saved);
                }
                Debug.Log("MONSTER_SIZING_PREVIEWS Home, collection and shared details for all playable stages at " + output);
            }
            finally { StartupSceneBuilder.RestoreScenes(previous); }
        }

        /// <summary>Read-only saved shop and progression camera evidence; eight images.</summary>
        public static void RenderSizingCommerceAndProgression()
        {
            string output = SizingPreviewOutput();
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                Canvas canvas = OpenSizingScene("Home/Home.unity");
                var host = canvas.GetComponent<CommerceHost>();
                if (host == null) throw new InvalidOperationException("The saved commerce owner is missing.");
                var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>("Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters/aquafin.asset");
                string fixture = SizingFixture(output, "shop", 1, false);
                string saved = File.ReadAllText(fixture);
                var session = new WorldSession(fixture);
                var profile = new JourneyProfile("wanderer", "leafkit", "Aelia", 21, JourneyOnboardingStage.Complete);
                host.Preview(session, profile, 2);
                host.InventoryView.SelectMonster(monster);
                Image artwork = SizingReference<RectTransform>(host.InventoryView, "_shopModalSheet").Find("Detail Artwork").GetComponent<Image>();
                Sprite purchaseSprite = artwork.sprite;
                try
                {
                    foreach (int stage in SizingPreviewStages)
                    {
                        Sprite sprite = SizingSprite(monster, stage);
                        artwork.sprite = sprite;
                        CaptureSizing(canvas, output, "shop-detail", stage, monster, artwork,
                            () => { artwork.sprite = sprite; host.ApplyLayout(); }, stage != 1);
                    }
                }
                finally { artwork.sprite = purchaseSprite; host.Close(); }
                RequireSizingFixtureUnchanged(fixture, saved);

                canvas = OpenSizingScene("Battle/Battle.unity");
                var screen = canvas.GetComponent<BattleScreen>();
                var controller = canvas.GetComponentInChildren<ProgressionSequenceController>(true);
                monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>("Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters/leafkit.asset");
                if (screen == null || controller == null) throw new InvalidOperationException("The saved progression owner is missing.");
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>("Assets/_Aevareth_Monster_Realm/Data/Adventure/Maps/verdant-reach.asset");
                if (map == null || map.EncounterPool == null || map.EncounterPool.Length == 0)
                    throw new InvalidOperationException("The saved progression preview battle is missing.");
                Image portrait = SizingReference<Image>(screen, "_resultMonsterArt");
                foreach (int stage in SizingPreviewStages)
                {
                    SizingSprite(monster, stage);
                    int experience = MonsterGrowth.ExperienceForLevel(stage == 1 ? 1 : 80);
                    Action present = () =>
                    {
                        InvokeSizing(screen, "ResetResultMotion");
                        screen.PreviewBattle(map, map.EncounterPool[0], monster, false, experience, 1);
                        screen.PreviewResultModal(monster, MonsterGrowth.LevelFromExperience(experience), true);
                        controller.Preview(MonsterProgressionRecord.Preview(monster, experience, experience), ProgressionPhase.Summary, 1f);
                        // Production mirrors this hidden receipt controller into the authored result card.
                        var group = SizingReference<CanvasGroup>(screen, "_resultProgressionGroup");
                        group.alpha = 0f; group.interactable = false; group.blocksRaycasts = false;
                        InvokeSizing(screen, "CaptureResultMotion");
                        InvokeSizing(screen, "UpdateResultProgression", 0f);
                    };
                    present();
                    CaptureSizing(canvas, output, "progression", stage, monster, portrait,
                        present);
                }
                Debug.Log("MONSTER_SIZING_PREVIEWS Shop detail and progression: 8 camera images at " + output);
            }
            finally { StartupSceneBuilder.RestoreScenes(previous); }
        }

        private static string SizingPreviewOutput()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Sizing previews require a closed batch Editor and AEVARETH_TEST_SESSION.");
            string output = Environment.GetEnvironmentVariable("AEVARETH_PREVIEW_DIR");
            if (string.IsNullOrWhiteSpace(output)) throw new InvalidOperationException("Set AEVARETH_PREVIEW_DIR outside Assets.");
            output = Path.GetFullPath(output).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string assets = Path.GetFullPath(Application.dataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(output, assets, StringComparison.OrdinalIgnoreCase) ||
                output.StartsWith(assets + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Sizing preview evidence must be outside Assets.");
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new InvalidOperationException("Use a fresh empty sizing preview output directory.");
            if (MonsterStageSizing.Load() == null) throw new InvalidOperationException("The authored shared sizing policy is missing.");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "evidence.txt"),
                "Saved-scene camera previews at 540x960 and 660x880. Full render-target safe area; not device evidence.\n" +
                "All displayed forms use the current shared sizing policy. Scenes, assets and production saves are not saved.\n" +
                "The final stage replaces only the shop preview Image sprite. Purchase level, price and rules remain the authored values.\n" +
                "Progression uses zero-reward preview receipts at levels 1 and 80; no gameplay rewards are granted.\n");
            return output;
        }

        private static Canvas OpenSizingScene(string relative)
        {
            var scene = EditorSceneManager.OpenScene(Root + relative, OpenSceneMode.Single);
            var canvas = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Canvas>()).Single();
            if (canvas.worldCamera == null) throw new InvalidOperationException("The saved preview camera is missing: " + relative);
            return canvas;
        }

        private static string SizingFixture(string output, string name, int level, bool collection)
        {
            int experience = MonsterGrowth.ExperienceForLevel(level);
            string ids = collection ? "\"leafkit\",\"aquafin\",\"flampio\"" : "\"leafkit\"";
            string progress = string.Join(",", new[] { "leafkit", "aquafin", "flampio" }.Select(id =>
                "{\"monsterId\":\"" + id + "\",\"experience\":" + experience + "}"));
            string path = Path.Combine(output, name + "-fixture.json");
            string lead = collection ? "aquafin" : "leafkit";
            File.WriteAllText(path, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"coins\":100000,\"activeMonsterId\":\"" + lead + "\",\"capturedMonsterIds\":[" + ids +
                "],\"equippedMonsterIds\":[\"" + lead + "\"],\"seenMonsterIds\":[\"aquafin\"],\"completedNodes\":[\"verdant-reach/guardian\"],\"monsterExperience\":[" + progress + "]}");
            return path;
        }

        private static Sprite SizingSprite(MonsterDefinition monster, int stage)
        {
            if (monster == null || monster.EvolutionFront == null || monster.EvolutionFront.Length < stage)
                throw new InvalidOperationException("The preview family is missing its produced stage.");
            Sprite sprite = monster.EvolutionFront[stage - 1];
            var policy = MonsterStageSizing.Load();
            if (sprite == null || !policy.TryGetForm(sprite, out var family, out int mappedStage) || family != monster || mappedStage != stage)
                throw new InvalidOperationException("The shared sizing policy has not been authored for " + monster.Id + " stage " + stage);
            return sprite;
        }

        private static T SizingReference<T>(Object owner, string field) where T : Object
        {
            var value = new SerializedObject(owner).FindProperty(field)?.objectReferenceValue as T;
            if (value == null) throw new InvalidOperationException("Missing saved sizing preview binding: " + owner.name + "." + field);
            return value;
        }

        private static void InvokeSizing(object owner, string method, params object[] arguments)
        {
            var callback = owner.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            if (callback == null) throw new InvalidOperationException("Missing existing preview presentation boundary: " + method);
            callback.Invoke(owner, arguments);
        }

        private static void CaptureSizing(Canvas canvas, string output, string context, int stage, MonsterDefinition monster,
            Image artwork, Action layout, bool temporaryShopArtwork = false)
        {
            foreach (var size in SizingPreviewShapes)
            {
                string name = context + "-stage-" + stage + "-" + size.x + "x" + size.y + ".png";
                StartupSceneBuilder.RenderPreview(canvas, canvas.worldCamera, size.x, size.y, Path.Combine(output, name), () =>
                {
                    layout();
                    if (artwork == null || !artwork.isActiveAndEnabled || artwork.color.a <= .001f || artwork.sprite != SizingSprite(monster, stage))
                        throw new InvalidOperationException("The requested form is not visibly bound for " + name);
                });
                File.AppendAllText(Path.Combine(output, "evidence.txt"), name + " | " + monster.Id + " | sprite=" +
                    AssetDatabase.GetAssetPath(artwork.sprite) + " | temporary-shop-artwork=" + temporaryShopArtwork + "\n");
            }
        }

        private static void RequireSizingFixtureUnchanged(string path, string original)
        {
            if (File.ReadAllText(path) != original) throw new InvalidOperationException("A sizing preview modified its read-only fixture: " + path);
        }
    }
}
