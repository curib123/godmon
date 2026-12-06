using System;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Editor;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Aevareth.Tests.EditMode
{
    public sealed class ConvergenceCourseTests
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/";
        private static readonly string[] Worlds = PlatformerWorldSceneAuthoring.ConvergenceWorldIds;
        private static string CourseName(string id) => id == "psionic-crystal-nexus" ? "Psionic Crystal Nexus" :
            id == "eclipse-eternum" ? "Eclipse Eternum" : "Aevareth Origin Realm";

        [TestCaseSource(nameof(Worlds))]
        public void SavedCourseOwnsEveryCheckpointPassageAndRemappedPresentation(string id)
        {
            string name = CourseName(id);
            string scenePath = Root + "Scenes/Platformer/" + name + ".unity";
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(Root + "Data/Adventure/Maps/" + id + ".asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Prefabs/" + name.Replace(" ", "") + "Course.prefab");
            Assert.That(map, Is.Not.Null);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(map.BattleArt, Is.Not.Null, id + " needs a battle background.");
            Assert.That(EditorBuildSettings.scenes.Count(scene => scene.enabled && scene.path == scenePath), Is.EqualTo(1));
            var scene = EditorSceneManager.OpenPreviewScene(scenePath);
            try
            {
                var view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                Assert.That(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(view.gameObject)),
                    Is.EqualTo(Root + "Prefabs/" + name.Replace(" ", "") + "Course.prefab"));
                var fields = new SerializedObject(view);
                Assert.That(fields.FindProperty("_placeholderWorldId").stringValue, Is.Empty);
                Assert.That(view.CourseCamera, Is.Not.Null);
                Assert.That(view.GetComponent<PlatformerRespawn>(), Is.Not.Null);
                var controls = view.GetComponentInChildren<PlatformerTouchControls>(true);
                Assert.That(controls, Is.Not.Null);
                var targets = new SerializedObject(controls).FindProperty("_tapTargets");
                var taps = Enumerable.Range(0, targets.arraySize).Select(i => targets.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
                var motor = view.GetComponentInChildren<PlatformerMotor>(true);
                Assert.That(motor, Is.Not.Null);
                var body = motor.GetComponent<Rigidbody2D>();
                var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
                Assert.That(points.Length, Is.EqualTo(map.Nodes.Length));
                var savedPoints = fields.FindProperty("_storyPoints");
                Assert.That(Enumerable.Range(0, savedPoints.arraySize).Select(i => savedPoints.GetArrayElementAtIndex(i).objectReferenceValue), Is.EquivalentTo(points));
                var solids = view.GetComponentsInChildren<BoxCollider2D>(true).Where(box => box.enabled && !box.isTrigger).ToArray();
                foreach (var node in map.Nodes)
                {
                    Assert.That(view.SupportsLocation(id, node.Id), Is.True, id + "/" + node.Id);
                    var point = points.Single(candidate => candidate.Matches(id, node.Id));
                    var data = new SerializedObject(point);
                    Assert.That(data.FindProperty("_worldId").stringValue, Is.EqualTo(id));
                    Assert.That(data.FindProperty("_player").objectReferenceValue, Is.SameAs(body));
                    var checkpoint = data.FindProperty("_checkpoint").objectReferenceValue as Transform;
                    Assert.That(checkpoint, Is.Not.Null, node.Id);
                    Assert.That(checkpoint.IsChildOf(view.transform), Is.True);
                    Assert.That(solids.Any(box => SupportedBy(box, checkpoint.position)), Is.True, node.Id + " needs standable checkpoint ground.");
                    if (node.Trigger != NodeTrigger.Portal) continue;
                    Assert.That(data.FindProperty("_passage").boolValue, Is.True, node.Id);
                    Assert.That(taps, Does.Contain(point), node.Id);
                    var artwork = data.FindProperty("_tapArtwork").objectReferenceValue as SpriteRenderer;
                    Assert.That(artwork != null && artwork.sprite != null && artwork.transform.IsChildOf(view.transform), Is.True, node.Id);
                    var destination = RealmAdventureCatalog.Load().Worlds.Single(candidate => candidate.Id == node.TargetWorldId);
                    Assert.That(destination.Nodes.Count(candidate => candidate.Id == node.TargetNodeId), Is.EqualTo(1), node.Id + " has a real destination.");
                }
                var actors = new SerializedObject(view.GetComponent<PlatformerStoryPresentation>()).FindProperty("_actors");
                for (int i = 0; i < actors.arraySize; i++)
                {
                    var actor = actors.GetArrayElementAtIndex(i);
                    Assert.That(actor.FindPropertyRelative("WorldId").stringValue, Is.EqualTo(id));
                    Assert.That(map.Nodes.Any(node => node.Id == actor.FindPropertyRelative("LocationId").stringValue), Is.True);
                    var visual = actor.FindPropertyRelative("Visual").objectReferenceValue as GameObject;
                    Assert.That(visual != null && visual.transform.IsChildOf(view.transform), Is.True);
                }
                Assert.That(map.Nodes.Count(node => node.Id == "passage-next-landing"), Is.EqualTo(1));
                Assert.That(view.transform.Find("Floating Platform Trails"), Is.Not.Null);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void AtlasRegistersAllAuthoredWorldsInCampaignOrder()
        {
            var scene = EditorSceneManager.OpenPreviewScene(Root + "Scenes/World Map/World Map.unity");
            try
            {
                var owner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var entries = new SerializedObject(owner).FindProperty("_courseScenes");
                Assert.That(Enumerable.Range(0, entries.arraySize).Select(i =>
                    ((MapDefinition)entries.GetArrayElementAtIndex(i).FindPropertyRelative("Map").objectReferenceValue).Id),
                    Is.EqualTo(RealmAdventureCatalog.Load().Worlds.Select(map => map.Id)));
                foreach (string id in Worlds)
                {
                    var entry = Enumerable.Range(0, entries.arraySize).Select(entries.GetArrayElementAtIndex).Single(item =>
                        ((MapDefinition)item.FindPropertyRelative("Map").objectReferenceValue).Id == id);
                    Assert.That(Aevareth.Editor.PlatformerWorldSceneAuthoring.CourseTemplate(entry), Is.Not.Null);
                    Assert.That(entry.FindPropertyRelative("ScenePath").stringValue, Is.EqualTo(Root + "Scenes/Platformer/" + CourseName(id) + ".unity"));
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void RepeatingConvergenceAuthoringPreservesEverySavedOutput()
        {
            var paths = Worlds.SelectMany(id => new[]
            {
                Root + "Data/Adventure/Maps/" + id + ".asset",
                Root + "Prefabs/" + CourseName(id).Replace(" ", "") + "Course.prefab",
                Root + "Scenes/Platformer/" + CourseName(id) + ".unity"
            }).SelectMany(path => new[] { path, path + ".meta" }).Concat(new[]
            {
                Root + "Scenes/World Map/World Map.unity",
                WorldSceneBackdropAuthoring.CatalogPath,
                "ProjectSettings/EditorBuildSettings.asset"
            });
            var before = paths.ToDictionary(path => path, File.ReadAllBytes);
            PlatformerWorldSceneAuthoring.AuthorConvergenceWorlds();
            foreach (var pair in before) Assert.That(File.ReadAllBytes(pair.Key), Is.EqualTo(pair.Value), pair.Key);
        }

        private static bool SupportedBy(BoxCollider2D box, Vector3 checkpoint)
        {
            Vector3 center = box.transform.TransformPoint(box.offset);
            float halfWidth = Mathf.Abs(box.size.x * box.transform.lossyScale.x) * .5f;
            float top = box.transform.TransformPoint(box.offset + Vector2.up * box.size.y * .5f).y;
            return Mathf.Abs(checkpoint.y - top) < .12f && checkpoint.x > center.x - halfWidth + .15f && checkpoint.x < center.x + halfWidth - .15f;
        }
    }
}
