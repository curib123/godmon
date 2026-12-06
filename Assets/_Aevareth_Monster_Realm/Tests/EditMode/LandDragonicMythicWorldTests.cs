using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Aevareth.Adventure;
using Aevareth.Editor;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Aevareth.Tests.EditMode
{
    public sealed class LandDragonicMythicWorldTests
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/";
        private static readonly string[] NewIds = { "terra-crown-badlands", "dragonspire-aerie", "mythveil-gardens" };
        private static readonly string[] Names = { "Terra Crown Badlands", "Dragonspire Aerie", "Mythveil Gardens" };
        private static MapDefinition Map(string id) => AssetDatabase.LoadAssetAtPath<MapDefinition>(Root + "Data/Adventure/Maps/" + id + ".asset");
        private static string Prefab(int index) => Root + "Prefabs/" + Names[index].Replace(" ", "") + "Course.prefab";

        [Test]
        public void AtlasKeepsTheThreeWorldsAndTheirRegisteredCourses()
        {
            var scene = EditorSceneManager.OpenPreviewScene(Root + "Scenes/World Map/World Map.unity");
            try
            {
                var owner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var view = owner.GetComponentInChildren<WorldSelectionView>(true);
                var data = new SerializedObject(view); var nodes = data.FindProperty("_nodes");
                var markers = Enumerable.Range(0, nodes.arraySize).Select(i => (WorldSelectionNodeView)nodes.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
                Assert.That(markers.Select(node => node.Map.Id), Is.SupersetOf(NewIds));
                // Every chapter sits on the serpentine story road (AtlasStorySequenceAuthoring).
                Assert.That(markers.Select(node => node.Position), Is.EqualTo(Enumerable.Range(0, markers.Length).Select(AtlasStorySequenceAuthoring.Position)));
                var continents = view.Scroll.content.GetComponentsInChildren<AtlasContinent>(true);
                Assert.That(continents.Select(item => item.Map.Id), Is.SupersetOf(PostgameRules.WorldIds.Concat(NewIds)));
                Assert.That(view.Scroll.content.GetComponentsInChildren<MapRouteGraphic>(true).Length, Is.EqualTo(markers.Length - 1));
                Assert.That(view.Scroll.content.rect.height, Is.GreaterThanOrEqualTo(2600f));
                var registry = new SerializedObject(owner).FindProperty("_courseScenes");
                Assert.That(registry.arraySize, Is.EqualTo(RealmAdventureCatalog.Load().Worlds.Length));
                for (int i = 0; i < 3; i++)
                {
                    var entry = Enumerable.Range(0, registry.arraySize).Select(registry.GetArrayElementAtIndex)
                        .Single(item => item.FindPropertyRelative("Map").objectReferenceValue == Map(NewIds[i]));
                    Assert.That(entry.FindPropertyRelative("ScenePath").stringValue, Is.EqualTo(Root + "Scenes/Platformer/" + Names[i] + ".unity"));
                    Assert.That(Aevareth.Editor.PlatformerWorldSceneAuthoring.CourseTemplate(entry), Is.Not.Null);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase("Home/Home")]
        [TestCase("World Map/World Map")]
        public void EverySavedMapConsumerIncludesTheThreeWorlds(string name)
        {
            var scene = EditorSceneManager.OpenPreviewScene(Root + "Scenes/" + name + ".unity");
            try
            {
                int consumers = 0;
                foreach (var component in scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)))
                {
                    if (component == null) continue;
                    var maps = new SerializedObject(component).FindProperty("_maps");
                    if (maps == null || !maps.isArray) continue;
                    var ids = Enumerable.Range(0, maps.arraySize).Select(i => ((MapDefinition)maps.GetArrayElementAtIndex(i).objectReferenceValue).Id).ToArray();
                    Assert.That(ids, Is.SupersetOf(PostgameRules.WorldIds.Concat(NewIds)), component.name);
                    consumers++;
                }
                Assert.That(consumers, Is.GreaterThan(0));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void NewMapsHaveMatchingNativeFamiliesAndMeasuredGround()
        {
            var catalog = RealmAdventureCatalog.Load();
            for (int i = 0; i < NewIds.Length; i++)
            {
                var map = Map(NewIds[i]);
                Assert.That(map, Is.Not.Null, NewIds[i]);
                Assert.That(map.Element, Is.EqualTo((MapElement)(10 + i)));
                Assert.That(map.MapArt, Is.Not.Null); Assert.That(map.ExplorationArt, Is.Not.Null); Assert.That(map.BattleArt, Is.Not.Null);
                const int expectedFamilies = 5;
                Assert.That(map.EncounterPool, Has.Length.EqualTo(expectedFamilies), map.Id);
                Assert.That(map.EncounterPool.Select(monster => monster.Element), Is.All.EqualTo(map.Element), map.Id);
                var travelNodes = map.Nodes.Where(node => node.Trigger == NodeTrigger.None || node.Trigger == NodeTrigger.Portal).ToArray();
                Assert.That(travelNodes.Select(node => node.Id), Is.EqualTo(new[] { "arrival", "passage-back", "passage-next-landing", "world-passage" }));
                Assert.That(map.Nodes.Count(node => node.Trigger == NodeTrigger.Boss && node.Id == map.GuardianChallengeNodeId), Is.EqualTo(1));
                Assert.That(map.Nodes.Count(node => node.Trigger == NodeTrigger.Wild && node.StandaloneWildEncounter),
                    Is.EqualTo(expectedFamilies));
                Assert.That(ScenarioValidation.ValidateGameplayObjectives(catalog, map.Id), Is.Empty, map.Id);
                Assert.That(map.Nodes.Select(node => node.Id), Is.Unique, map.Id);
                string path = Root + "Scenes/Platformer/" + Names[i] + ".unity";
                Assert.That(EditorBuildSettings.scenes.Count(scene => scene.enabled && scene.path == path), Is.EqualTo(1));
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    var view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                    Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(view.gameObject), Is.EqualTo(Prefab(i)));
                    Assert.That(view.GetComponentsInChildren<PlatformerStoryPoint>(true).Length, Is.EqualTo(map.Nodes.Length));
                    foreach (var node in map.Nodes) Assert.That(view.SupportsLocation(map.Id, node.Id), Is.True);
                    Assert.That(view.SupportsLocation(map.Id, "future-unauthored-checkpoint"), Is.False);
                    Assert.That(new SerializedObject(view.GetComponent<PlatformerParallax>()).FindProperty("_layers").arraySize, Is.EqualTo(9));
                    Assert.That(view.GetComponentsInChildren<PlatformerClimate>(true).Length, Is.EqualTo(1));
                    AssertMeasuredTreads(view, map);
                    AssertSupportedCheckpoints(view);
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            Assert.That(RealmAdventureContent.WorldIds, Has.Length.EqualTo(10));
            Assert.That(PostgameRules.WorldIds, Has.Length.EqualTo(10));
        }

        private static void AssertMeasuredTreads(PlatformerAdventureView view, MapDefinition map)
        {
            var layout = PlatformerWorldArtImport.ReadAdditionalLayout(map.Id);
            foreach (var art in view.GetComponentsInChildren<SpriteRenderer>(true).Where(item => item.enabled && (item.sprite?.name == "Platform" || item.sprite?.name == "Terrain")))
            {
                var support = art.GetComponentInParent<BoxCollider2D>();
                if (support == null || support.isTrigger || support.name.Contains("Boundary")) continue;
                float sourceHeight = art.sprite.texture.height;
                float edge = art.sprite.name == "Platform" ? layout.platform_walking_edge_y_from_top : layout.terrain_walking_edge_y_from_top;
                float local = (sourceHeight - edge - art.sprite.rect.y - art.sprite.pivot.y) / art.sprite.pixelsPerUnit;
                float top = support.transform.TransformPoint(support.offset + Vector2.up * support.size.y * .5f).y;
                Assert.That(art.transform.TransformPoint(0f, local, 0f).y, Is.EqualTo(top).Within(.005f), art.name);
            }
        }

        private static void AssertSupportedCheckpoints(PlatformerAdventureView view)
        {
            var ground = view.GetComponentsInChildren<BoxCollider2D>(true).Where(item => item.enabled && !item.isTrigger && !item.name.Contains("Boundary")).ToArray();
            foreach (var point in view.GetComponentsInChildren<PlatformerStoryPoint>(true))
            {
                var data = new SerializedObject(point);
                foreach (string field in new[] { "_entry", "_checkpoint" })
                {
                    var anchor = data.FindProperty(field).objectReferenceValue as Transform;
                    if (anchor == null) continue;
                    Assert.That(ground.Any(box =>
                    {
                        var center = box.transform.TransformPoint(box.offset);
                        float half = Mathf.Abs(box.size.x * box.transform.lossyScale.x) * .5f;
                        float top = box.transform.TransformPoint(box.offset + Vector2.up * box.size.y * .5f).y;
                        return anchor.position.x >= center.x - half + .3f && anchor.position.x <= center.x + half - .3f && Mathf.Abs(anchor.position.y - top) < .1f;
                    }), Is.True, point.name + "/" + field);
                }
                if (data.FindProperty("_passage").boolValue)
                {
                    Assert.That(data.FindProperty("_tapArtwork").objectReferenceValue, Is.Not.Null);
                    Assert.That(data.FindProperty("_passageLabel").objectReferenceValue, Is.Not.Null);
                    Assert.That(point.RequiresTap, Is.True);
                }
            }
        }

        [Test]
        public void PassagesConnectBothWaysAndTheFinalEasternExitLeadsOnToTheNextChapter()
        {
            for (int i = 0; i < NewIds.Length; i++)
            {
                var map = Map(NewIds[i]);
                int chapter = Array.IndexOf(AtlasStorySequenceTests.Order, map.Id);
                var back = map.Nodes.Single(node => node.Id == "passage-back");
                Assert.That(back.TargetWorldId, Is.EqualTo(AtlasStorySequenceTests.Order[chapter - 1]));
                var next = map.Nodes.Single(node => node.Id == "world-passage");
                Assert.That(next.TargetWorldId, Is.EqualTo(AtlasStorySequenceTests.Order[chapter + 1]));
                foreach (var node in new[] { back, next }) Assert.That(Map(node.TargetWorldId).Nodes.Any(target => target.Id == node.TargetNodeId), Is.True);
            }
        }

        [TestCase("terra-crown-badlands", "bgm_world_emberfall_peaks")]
        [TestCase("dragonspire-aerie", "bgm_world_stormforge_reach")]
        [TestCase("mythveil-gardens", "bgm_world_dawnspire_sanctuary")]
        public void NewWorldUsesAnExistingCalmMusicCue(string id, string cue) => Assert.That(MusicContextResolver.WorldCue(id), Is.EqualTo(cue));

        [Test]
        public void BattleContactsUseTheReferenceLandingSurfaces()
        {
            var scene = EditorSceneManager.OpenPreviewScene(Root + "Scenes/Battle/Battle.unity");
            try
            {
                var stage = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleStageLayout>(true)).Single();
                var anchors = new SerializedObject(stage).FindProperty("_elementGroundAnchors");
                for (int i = 0; i < 3; i++)
                {
                    int element = 10 + i;
                    var anchor = Enumerable.Range(0, anchors.arraySize).Select(index => anchors.GetArrayElementAtIndex(index)).Single(item => item.FindPropertyRelative("Element").intValue == element);
                    var measured = PlatformerWorldArtImport.ReadAdditionalLayout(NewIds[i]).battle;
                    var size = new Vector2(measured.width, measured.height);
                    Assert.That(Vector2.Distance(anchor.FindPropertyRelative("Player").vector2Value,
                        BattleStageLayout.PaintingContact(measured.player_contact_from_top, size)), Is.LessThan(.001f));
                    const float referenceCanvasWidth = 1080f;
                    const float authoredInset = .012f;
                    var enemyContact = BattleStageLayout.PaintingContact(measured.enemy_contact_from_top, size) -
                        Vector2.right * (referenceCanvasWidth * authoredInset);
                    Assert.That(Vector2.Distance(anchor.FindPropertyRelative("Enemy").vector2Value, enemyContact), Is.LessThan(.001f));
                    Assert.That(anchor.FindPropertyRelative("PaintingContacts").boolValue, Is.True);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void MissingOrIncompleteMeasuredLayoutsFailClosedWithTheSourcePath()
        {
            var reader = typeof(PlatformerWorldArtImport).GetMethod("ReadAdditionalLayoutAt", BindingFlags.Static | BindingFlags.NonPublic);
            string path = Path.Combine(Path.GetTempPath(), "aevareth-layout-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var missing = Assert.Throws<TargetInvocationException>(() => reader.Invoke(null, new object[] { NewIds[0], path }));
                Assert.That(missing.InnerException, Is.TypeOf<InvalidOperationException>());
                Assert.That(missing.InnerException.Message, Does.Contain(path));
                File.WriteAllText(path, "{\"id\":\"terra-crown-badlands\"}");
                var incomplete = Assert.Throws<TargetInvocationException>(() => reader.Invoke(null, new object[] { NewIds[0], path }));
                Assert.That(incomplete.InnerException, Is.TypeOf<InvalidOperationException>());
                Assert.That(incomplete.InnerException.Message, Does.Contain("environment_row_boundaries_from_top").And.Contain(path));
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test]
        public void PaintingPixelsConvertFromTopLeftToTheExistingAnchorSpace()
        {
            Assert.That(BattleStageLayout.PaintingContact(new Vector2(470.5f, 836f), new Vector2(941f, 1672f)), Is.EqualTo(new Vector2(540f, 960f)));
            Assert.That(BattleStageLayout.PaintingContact(Vector2.zero, new Vector2(941f, 1672f)), Is.EqualTo(new Vector2(0f, 1920f)));
        }

        [Test]
        public void OriginalCourseScenePrefabAndMapGuidsArePreserved()
        {
            var existingWorldIds = PostgameRules.WorldIds.Concat(PlatformerWorldSceneAuthoring.AdditionalWorldIds).ToArray();
            var paths = existingWorldIds.Select(id => Root + "Scenes/Platformer/" + Map(id).DisplayName + ".unity")
                .Concat(PlatformerCourseAudit.CoursePrefabs.Take(existingWorldIds.Length).Select(file => Root + "Prefabs/" + file))
                .Concat(existingWorldIds.Select(id => Root + "Data/Adventure/Maps/" + id + ".asset"))
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
            string Hash(byte[] bytes)
            {
                using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            }
            Assert.That(paths, Has.Length.EqualTo(66));
            string receipt = string.Join("\n", paths.Select(path => path + ".meta:" + AssetDatabase.AssetPathToGUID(path)));
            Assert.That(Hash(Encoding.UTF8.GetBytes(receipt)), Is.EqualTo("7626e8cf21993bd2a0e1c559cd831e96a481c216d64a9952e49bd8e0a98c986f"),
                "The first 22 courses retain the map, prefab and scene GUIDs from d9e26b0f.");
        }

        [Test]
        public void RepeatingTheCompleteAuthoringOperationDoesNotWriteAnyOutput()
        {
            var paths = NewIds.SelectMany((id, i) => new[] { Root + "Data/Adventure/Maps/" + id + ".asset", Prefab(i), Root + "Scenes/Platformer/" + Names[i] + ".unity",
                Root + "Prefabs/UI/AtlasContinents/" + id + ".prefab", PlatformerClimateAuthoring.PrefabPath(new[] { "Terra", "Dragonic", "Mythic" }[i]) })
                .Concat(new[] { Root + "Scenes/World Map/World Map.unity", Root + "Scenes/Home/Home.unity", Root + "Scenes/Battle/Battle.unity",
                    WorldSceneBackdropAuthoring.CatalogPath, Root + "Data/Adventure/Maps/astral-reverie.asset", "ProjectSettings/EditorBuildSettings.asset" }).ToArray();
            var before = paths.ToDictionary(path => path, File.ReadAllBytes);
            PlatformerWorldSceneAuthoring.AuthorLandDragonicMythicWorlds();
            foreach (var pair in before) Assert.That(File.ReadAllBytes(pair.Key), Is.EqualTo(pair.Value), pair.Key);
        }
    }
}
