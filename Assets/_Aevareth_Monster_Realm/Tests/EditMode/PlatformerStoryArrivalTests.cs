using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Aevareth.Tests.EditMode
{
    public sealed class PlatformerStoryArrivalTests
    {
        private static readonly int[] SuccessorIndexes = Enumerable.Range(1, RealmAdventureContent.WorldIds.Length - 1).ToArray();
        private Scene _scene;
        private WorldMapScreen _screen;
        private WorldSession _session;
        private MapDefinition _map;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.OpenPreviewScene("Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity");
            _screen = _scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<WorldMapScreen>(true)).Single();
            _map = AssetDatabase.LoadAssetAtPath<MapDefinition>("Assets/_Aevareth_Monster_Realm/Data/Adventure/Maps/verdant-reach.asset");
            _session = new WorldSession();
            _session.SelectMap(_map);
            typeof(WorldMapScreen).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_screen, _session);
            _screen.PreviewMap(_map);
        }

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded) EditorSceneManager.ClosePreviewScene(_scene);
        }

        private MonsterDefinition[] Monsters() =>
            AssetDatabase.FindAssets("t:MonsterDefinition", new[] { "Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters" })
                .Select(g => AssetDatabase.LoadAssetAtPath<MonsterDefinition>(AssetDatabase.GUIDToAssetPath(g))).ToArray();

        private void StartAdventure()
        {
            Assert.That(_session.TryInitializeAdventure(RealmAdventureCatalog.Load(), CommerceCatalog.Load(), "leafkit", Monsters()), Is.True, _session.LastError);
            _session.SelectMap(_map);
        }

        /// <summary>Runs the body with an in-memory app root that owns the session, like the running game.</summary>
        private void WithAppRoot(System.Action body)
        {
            var existing = AppRoot.Instance;
            var appObject = new GameObject("In-memory app root");
            appObject.SetActive(false);
            var app = appObject.AddComponent<AppRoot>();
            typeof(AppRoot).GetField("_world", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(app, _session);
            var instanceSetter = typeof(AppRoot).GetProperty("Instance").GetSetMethod(true);
            instanceSetter.Invoke(null, new object[] { app });
            try { body(); }
            finally
            {
                instanceSetter.Invoke(null, new object[] { existing });
                Object.DestroyImmediate(appObject);
            }
        }

        private AdventureActivityView OpenActivityView() =>
            (AdventureActivityView)typeof(RealmAdventureHost).GetField("_activity", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(_screen.GetComponent<RealmAdventureHost>());

        [Test]
        public void ABlockedDestinationCannotMoveTheSavedLocationOrOpenAnEncounter()
        {
            var before = _session.GetCurrentNode(_map);
            int coins = _session.Progress.Coins;
            Assert.That(_screen.TryEnterPlatformerLocation("guardian"), Is.False);
            Assert.That(_session.GetCurrentNode(_map), Is.SameAs(before));
            Assert.That(_session.Progress.Coins, Is.EqualTo(coins));
            Assert.That(_session.IsTravelling, Is.False);
            Assert.That(_screen.PendingNode, Is.Null);
        }



        [Test]
        public void RequiredCampaignAndOriginLocationsUseTheirRegisteredCourses()
        {
            var catalog = RealmAdventureCatalog.Load();
            var entries = new SerializedObject(_screen).FindProperty("_courseScenes");
            Assert.That(entries.arraySize, Is.EqualTo(catalog.Worlds.Length));
            foreach (var map in catalog.Worlds)
            {
                var entry = Enumerable.Range(0, entries.arraySize).Select(entries.GetArrayElementAtIndex)
                    .Single(item => item.FindPropertyRelative("Map").objectReferenceValue == map);
                var registered = new[] { "TemplateLocations", "SceneOnlyLocations" }
                    .Select(entry.FindPropertyRelative).SelectMany(field => Enumerable.Range(0, field.arraySize)
                        .Select(index => field.GetArrayElementAtIndex(index).stringValue)).ToArray();
                var required = map.Nodes.Where(node => node.Trigger == NodeTrigger.Portal || node.Id == "arrival" ||
                    node.Id == map.GuardianChallengeNodeId || map.IsEndless && node.EndlessGameplay).Select(node => node.Id);
                if (!map.IsEndless)
                {
                    var story = catalog.WorldStories.Single(item => item.WorldId == map.Id);
                    var main = story.GameplayObjectives.Where(item => item.Kind == GameplayObjectiveKind.Main).ToArray();
                    Assert.That(main, Is.Not.Empty, map.Id);
                    required = required.Concat(main.SelectMany(item => item.Requirements.All.Concat(item.Requirements.Any))
                        .Where(condition => condition.Kind == ScenarioConditionKind.DefeatedEncounter ||
                            condition.Kind == ScenarioConditionKind.ResolvedEncounter || condition.Kind == ScenarioConditionKind.OpenedTreasure ||
                            condition.Kind == ScenarioConditionKind.DiscoveredLocation).Select(condition => condition.Key));
                }
                var saved = EditorSceneManager.OpenPreviewScene(entry.FindPropertyRelative("ScenePath").stringValue);
                try
                {
                    var published = saved.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                    foreach (string location in required.Distinct())
                    {
                        Assert.That(registered, Does.Contain(location), map.Id + "/" + location);
                        Assert.That(published.CanRestoreLocation(map.Id, location), Is.True, map.Id + "/" + location);
                    }
                }
                finally { EditorSceneManager.ClosePreviewScene(saved); }
            }
        }



        [Test]
        public void PhysicalArrivalDoesNotRequireAnObsoleteMapEdge()
        {
            var map = ScriptableObject.CreateInstance<MapDefinition>();
            map.Id = "platformer-test";
            var entry = new MapNodeDefinition { Id = "entry", Title = "Entry", NeighborNodeIds = new[] { "trail" }, AllowReplay = false };
            var trail = new MapNodeDefinition { Id = "trail", Title = "Trail", NeighborNodeIds = new[] { "entry", "destination" }, AllowReplay = false };
            var destination = new MapNodeDefinition { Id = "destination", Title = "Destination", NeighborNodeIds = new[] { "trail" }, PrerequisiteNodeIds = new[] { "entry" }, AllowReplay = false };
            map.Nodes = new[] { entry, trail, destination };
            try
            {
                var session = new WorldSession();
                session.SelectMap(map);
                Assert.That(session.VisitNode(map, "entry", 0), Is.EqualTo(NodeVisitResult.Empty));
                typeof(WorldMapScreen).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_screen, session);
                typeof(WorldMapScreen).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_screen, map);
                Assert.That(session.CanTravelTo(map, destination, out _), Is.False, "The legacy map still requires its adjacent edges.");
                destination.RequiredStoryFlag = "missing";
                Assert.That(_screen.TryEnterPlatformerLocation("destination"), Is.False);
                Assert.That(session.GetCurrentNode(map), Is.SameAs(entry));
                destination.RequiredStoryFlag = null;
                Assert.That(session.TryBeginTravel(map, "trail"), Is.True);
                Assert.That(_screen.TryEnterPlatformerLocation("destination"), Is.False, "A reserved trip still blocks another arrival.");
                session.CancelTravel();
                Assert.That(_screen.TryEnterPlatformerLocation("destination"), Is.True);
                Assert.That(session.GetCurrentNode(map), Is.SameAs(destination));
                Assert.That(session.Progress.HasCompleted(map.Id, "trail"), Is.False);
                Assert.That(session.Progress.HasCompleted(map.Id, "destination"), Is.True);
            }
            finally { Object.DestroyImmediate(map); }
        }
    }
}
