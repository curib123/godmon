using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Aevareth.Tests.EditMode
{
    public sealed class PlatformerWorldSceneBindingTests
    {
        private const string AtlasPath = "Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity";
        private static readonly string[] WorldIds = Aevareth.Editor.PlatformerCourseAudit.WorldIds;
        private static readonly string[] CampaignWorldIds = WorldIds.Where(id => id != "aevareth-origin-realm").ToArray();
        private IReadOnlyDictionary<string, (string MapPath, string ScenePath)> _savedCoursePaths;

        [Test]
        public void AtlasDoesNotLoadCourseTemplatesAsSceneDependencies()
        {
            var atlas = EditorSceneManager.OpenPreviewScene(AtlasPath);
            try
            {
                var owner = atlas.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var entries = new SerializedObject(owner).FindProperty("_courseScenes");
                var dependencies = AssetDatabase.GetDependencies(AtlasPath, true);
                Assert.That(entries.arraySize, Is.EqualTo(WorldIds.Length));
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var entry = entries.GetArrayElementAtIndex(i);
                    string path = Aevareth.Editor.PlatformerWorldSceneAuthoring.CourseTemplatePath(entry);
                    Assert.That(path, Is.Not.Empty);
                    Assert.That(dependencies, Does.Not.Contain(path), path);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(atlas); }
        }

        [TestCase("Tideglass Coast", 116, 169)]
        [TestCase("Stormforge Reach", 120, 201)]
        public void PaintedTreadTopsMeetTheSupportingColliders(string world, int treadPixels, int spritePixels)
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Aevareth_Monster_Realm/Scenes/Platformer/" + world + ".unity");
            try
            {
                var treads = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<SpriteRenderer>(true))
                    .Where(art => art.enabled && art.sprite != null && art.sprite.name == "Platform" &&
                        (art.name == "Elemental Surface Artwork" || art.name == "Elemental Terrain Artwork" || art.name == "Platform Artwork")).ToArray();
                Assert.That(treads.Select(tread => tread.name), Does.Contain("Elemental Surface Artwork").And.Contain("Platform Artwork"));
                foreach (var art in treads)
                {
                    var support = art.transform.parent.GetComponent<BoxCollider2D>();
                    Assert.That(support, Is.Not.Null);
                    Assert.That(support.isTrigger, Is.False);
                    float top = support.transform.TransformPoint(support.offset + Vector2.up * (support.size.y * .5f)).y;
                    var bounds = art.sprite.bounds;
                    float deck = art.transform.TransformPoint(0f, bounds.min.y + bounds.size.y * (treadPixels / (float)spritePixels), 0f).y;
                    Assert.That(deck, Is.EqualTo(top).Within(.006f), art.transform.parent.name);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCaseSource(nameof(WorldIds))]
        public void EveryWorldHasACompleteAuthoredPlatformerSceneAndRestorableCheckpoints(string worldId)
        {
            var atlas = EditorSceneManager.OpenPreviewScene(AtlasPath);
            try
            {
                var owner = atlas.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var entry = CourseEntry(owner, worldId);
                var map = (MapDefinition)entry.FindPropertyRelative("Map").objectReferenceValue;
                var template = Aevareth.Editor.PlatformerWorldSceneAuthoring.CourseTemplate(entry);
                var checkpoints = entry.FindPropertyRelative("TemplateLocations");
                var overrides = entry.FindPropertyRelative("SceneOnlyLocations");
                var sceneOnly = Enumerable.Range(0, overrides.arraySize).Select(i => overrides.GetArrayElementAtIndex(i).stringValue).ToArray();
                string path = entry.FindPropertyRelative("ScenePath").stringValue;
                Assert.That(template, Is.Not.Null, worldId);
                Assert.That(Enumerable.Range(0, checkpoints.arraySize).Select(i => checkpoints.GetArrayElementAtIndex(i).stringValue),
                    Is.EquivalentTo(map.Nodes.Where(node => node != null && template.CanRestoreLocation(map.Id, node.Id))
                        .Select(node => node.Id).Distinct()), worldId);
                Assert.That(EditorUtility.IsPersistent(template), Is.True, worldId + " needs a saved template asset.");
                Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(path), Is.Not.Null, path);
                Assert.That(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == path), Is.True, path);
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    var view = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                    Assert.That(view.CourseCamera, Is.Not.Null, path);
                    var flock = view.GetComponentsInChildren<PlatformerAmbientFlights>(true).Single();
                    var flightFields = new SerializedObject(flock);
                    Assert.That(flightFields.FindProperty("_camera").objectReferenceValue, Is.SameAs(view.CourseCamera), path);
                    Assert.That(flightFields.FindProperty("_course").objectReferenceValue, Is.SameAs(view), path);
                    var flights = flightFields.FindProperty("_flights");
                    Assert.That(flights.arraySize, Is.InRange(1, 3), path + " keeps a bounded authored flock.");
                    for (int i = 0; i < flights.arraySize; i++)
                    {
                        var flight = flights.GetArrayElementAtIndex(i);
                        var body = flight.FindPropertyRelative("Body").objectReferenceValue as SpriteRenderer;
                        Assert.That(body, Is.Not.Null, path);
                        Assert.That(body.transform.IsChildOf(flock.transform), Is.True, path);
                        var frames = flight.FindPropertyRelative("Frames");
                        Assert.That(frames.arraySize, Is.EqualTo(4), path);
                        for (int frame = 0; frame < frames.arraySize; frame++)
                            Assert.That(frames.GetArrayElementAtIndex(frame).objectReferenceValue, Is.Not.Null, path + " wing frame " + frame);
                    }
                    var fields = new SerializedObject(view);
                    Assert.That(fields.FindProperty("_placeholderWorldId").stringValue, Is.Empty, path);
                    Assert.That(fields.FindProperty("_placeholderEntryId").stringValue, Is.Empty, path);
                    Assert.That(fields.FindProperty("_worldsButton").objectReferenceValue, Is.Not.Null, path);
                    Assert.That(view.GetComponentInChildren<AevarethSafeArea>(true), Is.Not.Null, path);
                    var points = view.GetComponentsInChildren<PlatformerStoryPoint>(true);
                    Assert.That(points, Is.Not.Empty, path + " must contain its own story triggers.");
                    if (!string.IsNullOrEmpty(map.GuardianChallengeNodeId))
                    {
                        Assert.That(view.SupportsLocation(map.Id, map.GuardianChallengeNodeId), Is.True, path);
                        var guardian = points.Single(point => point.Matches(map.Id, map.GuardianChallengeNodeId));
                        var input = (PlatformerTouchControls)fields.FindProperty("_controls").objectReferenceValue;
                        var taps = new SerializedObject(input).FindProperty("_tapTargets");
                        Assert.That(guardian.RequiresTap, Is.False, path + " guardian triggers on contact.");
                        Assert.That(Enumerable.Range(0, taps.arraySize).Count(i => taps.GetArrayElementAtIndex(i).objectReferenceValue == guardian),
                            Is.EqualTo(1), path);
                        var presenter = view.GetComponents<PlatformerStoryPresentation>().Single();
                        var actors = new SerializedObject(presenter).FindProperty("_actors");
                        var actor = Enumerable.Range(0, actors.arraySize).Select(i => actors.GetArrayElementAtIndex(i))
                            .Single(value => value.FindPropertyRelative("LocationId").stringValue == map.GuardianChallengeNodeId);
                        var art = (SpriteRenderer)new SerializedObject(guardian).FindProperty("_tapArtwork").objectReferenceValue;
                        Assert.That(art.transform.IsChildOf(((GameObject)actor.FindPropertyRelative("Visual").objectReferenceValue).transform), Is.True, path);
                        Assert.That(actor.FindPropertyRelative("Trigger").objectReferenceValue, Is.SameAs(guardian.GetComponent<BoxCollider2D>()), path);
                        var guide = guardian.GuidePosition;
                        Assert.That(view.GetComponentsInChildren<BoxCollider2D>(true).Where(floor => floor.enabled && !floor.isTrigger).Any(floor =>
                        {
                            Vector3 top = floor.transform.TransformPoint(floor.offset + Vector2.up * floor.size.y * .5f);
                            float halfWidth = Mathf.Abs(floor.size.x * floor.transform.lossyScale.x) * .5f;
                            return Mathf.Abs(top.y - guide.y) < .1f && Mathf.Abs(top.x - guide.x) < halfWidth;
                        }), Is.True, path + " needs solid ground at the Guardian checkpoint.");
                    }
                    var boundPoints = fields.FindProperty("_storyPoints");
                    Assert.That(Enumerable.Range(0, boundPoints.arraySize)
                        .Select(i => boundPoints.GetArrayElementAtIndex(i).objectReferenceValue), Is.EquivalentTo(points),
                        path + " must bind every physical story point exactly once.");
                    Assert.That(map.Nodes.Select(n => n.Id), Is.Unique, worldId + " has duplicate map IDs.");
                    var pointLocations = points.SelectMany(point =>
                    {
                        var pointFields = new SerializedObject(point);
                        string location = pointFields.FindProperty("_locationId").stringValue;
                        string alternative = pointFields.FindProperty("_alternativeLocationId").stringValue;
                        return string.IsNullOrEmpty(alternative) ? new[] { location } : new[] { location, alternative };
                    });
                    // The exploration reset keeps map nodes whose course content was removed, so old saved checkpoints stay
                    // valid (AGENTS.md). Every physical point must still name a real node once, and entry and passages remain.
                    Assert.That(pointLocations, Is.Unique, path + " must name each location once, including alternative locations.");
                    Assert.That(pointLocations, Is.SubsetOf(map.Nodes.Select(n => n.Id)), path + " has a location that is not on its map.");
                    var catalog = RealmAdventureCatalog.Load();
                    int chapter = System.Array.IndexOf(catalog.Worlds, map) + 1;
                    var budget = GameBalance.Current.CampaignPopulationFor(chapter, map);
                    var active = map.Nodes.Where(node => !node.IsRetired && (node.StandaloneGameplay || node.StandaloneWildEncounter) &&
                        view.SupportsLocation(worldId, node.Id)).ToArray();
                    Assert.That(active.Count(node => node.Trigger == NodeTrigger.Wild && !node.RequiresCapture), Is.EqualTo(budget.WildCount), path);
                    Assert.That(active.Count(node => node.Trigger == NodeTrigger.Trainer), Is.EqualTo(budget.TrainerCount), path);
                    Assert.That(active.Count(node => node.Trigger == NodeTrigger.Treasure), Is.EqualTo(budget.ChestCount), path);
                    Assert.That(active.Where(node => node.Trigger == NodeTrigger.Wild).All(node => node.HasValidWildFormConfiguration), Is.True, path);
                    if (map.IsEndless)
                    {
                        // Every slot is endless; the Convergence Guide is a tapped Guide, not a slot.
                        Assert.That(active.Where(node => node.Trigger != NodeTrigger.Npc).All(node => node.EndlessGameplay), Is.True, path);
                        Assert.That(active.Count(node => node.Trigger == NodeTrigger.Boss && node.Id == map.GuardianChallengeNodeId), Is.EqualTo(1), path);
                        var divine = active.Where(node => node.RequiresCapture).SelectMany(node => node.WildPool).ToArray();
                        Assert.That(divine.Select(monster => monster.Id), Is.Unique, path);
                        Assert.That(divine.All(monster => !monster.IsRetired && monster.Kind == MonsterKind.Divine), Is.True, path);
                        Assert.That(divine, Has.Length.EqualTo(52), path);
                        Assert.That(map.EncounterPool.All(monster => !monster.IsRetired && monster.Kind == MonsterKind.Wild), Is.True, path);
                        Assert.That(map.EncounterPool, Has.Length.EqualTo(122), path);
                    }
                    else Assert.That(ScenarioValidation.ValidateGameplayObjectives(catalog, worldId), Is.Empty, path);
                    var portals = map.Nodes.Where(node => !node.IsRetired && node.Trigger == NodeTrigger.Portal).ToArray();
                    if (chapter > 1)
                        Assert.That(portals.Count(portal => portal.TargetWorldId == catalog.Worlds[chapter - 2].Id), Is.EqualTo(1),
                            worldId + " needs one physical passage to the previous world.");
                    if (chapter < catalog.Worlds.Length)
                        Assert.That(portals.Count(portal => portal.TargetWorldId == catalog.Worlds[chapter].Id), Is.EqualTo(1),
                            worldId + " needs one physical passage to the next world.");
                    foreach (var kept in map.Nodes.Take(1).Concat(portals))
                        Assert.That(view.SupportsLocation(worldId, kept.Id), Is.True, worldId + "/" + kept.Id + " (entry or passage) must stay authored.");
                    var controls = fields.FindProperty("_controls").objectReferenceValue as PlatformerTouchControls;
                    Assert.That(controls, Is.Not.Null, path);
                    var tapTargets = new SerializedObject(controls).FindProperty("_tapTargets");
                    Assert.That(sceneOnly, Is.EquivalentTo(map.Nodes.Where(n => view.SupportsLocation(worldId, n.Id) && !template.SupportsLocation(worldId, n.Id)).Select(n => n.Id)),
                        worldId + " cold entry must register exactly the scene-owned overrides.");
                    var coldEntry = typeof(WorldMapScreen).GetMethod("CanEnterPlatformerWorldAt", BindingFlags.Instance | BindingFlags.NonPublic);
                    foreach (string id in sceneOnly)
                        Assert.That(coldEntry.Invoke(owner, new object[] { map, id }), Is.True,
                            worldId + "/" + id + " must be restorable before the course has loaded.");
                    Assert.That(coldEntry.Invoke(owner, new object[] { map, "future-unauthored-checkpoint" }), Is.False);
                    foreach (var node in map.Nodes.Where(n => view.SupportsLocation(worldId, n.Id)))
                    {
                        string context = worldId + "/" + node.Id;
                        Assert.That(template.SupportsLocation(worldId, node.Id) || sceneOnly.Contains(node.Id), Is.True,
                            context + " needs a registered checkpoint in its template or saved scene.");
                        Assert.That(view.SupportsLocation(worldId, node.Id), Is.True, context + " is absent from the saved scene.");
                        var matching = points.Where(point => point.Matches(worldId, node.Id)).ToArray();
                        Assert.That(matching.Length, Is.EqualTo(1), context + " needs one unambiguous checkpoint.");
                        var point = matching.Single();
                        var pointFields = new SerializedObject(point);
                        var checkpoint = pointFields.FindProperty("_checkpoint").objectReferenceValue as Transform;
                        var player = pointFields.FindProperty("_player").objectReferenceValue as Rigidbody2D;
                        Assert.That(checkpoint, Is.Not.Null, context);
                        Assert.That(player, Is.Not.Null, context);
                        Assert.That(player.transform.IsChildOf(view.transform), Is.True, context + " must bind its own course player.");
                        Assert.That(pointFields.FindProperty("_respawn").objectReferenceValue, Is.Not.Null, context);
                        Assert.That(point.GetComponent<BoxCollider2D>().isTrigger, Is.True, context);
                        if (node.Trigger == NodeTrigger.Portal)
                        {
                            var destination = catalog.Worlds.Single(world => world.Id == node.TargetWorldId);
                            Assert.That(coldEntry.Invoke(owner, new object[] { destination, node.TargetNodeId }), Is.True,
                                context + " needs a saved arrival in " + destination.Id);
                            Assert.That(pointFields.FindProperty("_passage").boolValue, Is.True, context);
                            Assert.That(point.RequiresTap, Is.True, context);
                            var artwork = pointFields.FindProperty("_tapArtwork").objectReferenceValue as SpriteRenderer;
                            Assert.That(artwork, Is.Not.Null, context);
                            Assert.That(artwork.sprite, Is.Not.Null, context);
                            var label = pointFields.FindProperty("_passageLabel").objectReferenceValue as TextMesh;
                            var shadow = pointFields.FindProperty("_passageLabelShadow").objectReferenceValue as TextMesh;
                            Assert.That(label, Is.Not.Null, context);
                            Assert.That(shadow, Is.Not.Null, context);
                            Assert.That(label, Is.Not.SameAs(shadow), context);
                            Assert.That(Enumerable.Range(0, tapTargets.arraySize)
                                .Count(i => tapTargets.GetArrayElementAtIndex(i).objectReferenceValue == point), Is.EqualTo(1), context);
                        }
                        Assert.That(point.RestoreCheckpoint(), Is.True, context);
                        Assert.That(player.position, Is.EqualTo((Vector2)checkpoint.position), context);
                    }
                    Assert.That(view.SupportsLocation(worldId, "future-unauthored-checkpoint"), Is.False, path);
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            finally { EditorSceneManager.ClosePreviewScene(atlas); }
        }

        [TestCaseSource(nameof(CampaignWorldIds))]
        public void GuardianCourseArtShowsTheFormItsBattleUses(string worldId)
        {
            var paths = SavedCoursePaths(worldId);
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(paths.MapPath);
            Assert.That(map, Is.Not.Null, worldId + " needs a saved map asset.");
            var guardian = map.Nodes.Single(node => node.Id == map.GuardianChallengeNodeId);
            Assert.That(guardian.TryGetTrainerTeam(out var team, out string error), Is.True, worldId + ": " + error);
            int battleStage = team[0].Monster.ResolveEvolutionStage(team[0].Level, team[0].Stage);
            var scene = EditorSceneManager.OpenPreviewScene(paths.ScenePath);
            try
            {
                var view = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                var actors = new SerializedObject(view.GetComponents<PlatformerStoryPresentation>().Single()).FindProperty("_actors");
                var visual = (GameObject)Enumerable.Range(0, actors.arraySize).Select(i => actors.GetArrayElementAtIndex(i))
                    .Single(value => value.FindPropertyRelative("LocationId").stringValue == map.GuardianChallengeNodeId)
                    .FindPropertyRelative("Visual").objectReferenceValue;
                var sizing = MonsterStageSizing.Load();
                var bodies = visual.GetComponentsInChildren<SpriteRenderer>(true)
                    .Where(renderer => renderer.sprite != null && sizing.TryGetForm(renderer.sprite, out _, out _)).ToArray();
                Assert.That(bodies, Has.Length.EqualTo(1), worldId + " Guardian shows one monster body.");
                sizing.TryGetForm(bodies[0].sprite, out var shown, out int shownStage);
                Assert.That(shown.Id, Is.EqualTo(team[0].Monster.Id), worldId);
                Assert.That(shownStage, Is.EqualTo(battleStage), worldId + " Guardian course art must match its battle form.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCaseSource(nameof(WorldIds))]
        public void FirstEntryPlacesTheCharacterAtTheWestEdgeAndTheArrivalCheckpointStaysAtArrival(string worldId)
        {
            string path = SavedCoursePaths(worldId).ScenePath;
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var view = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                var wall = view.transform.Find("Course Boundaries/West Boundary").GetComponent<BoxCollider2D>();
                float inner = wall.transform.TransformPoint(wall.offset).x + wall.size.x * wall.transform.lossyScale.x * .5f;
                var arrival = view.GetComponentsInChildren<PlatformerStoryPoint>(true).Single(point => point.Matches(worldId, "arrival"));
                var fields = new SerializedObject(arrival);
                var player = (Rigidbody2D)fields.FindProperty("_player").objectReferenceValue;
                var respawn = (PlatformerRespawn)fields.FindProperty("_respawn").objectReferenceValue;
                Assert.That(arrival.RestoreEntry(), Is.True, worldId);
                Assert.That(player.position.x - inner, Is.InRange(0f, 3f), worldId + " must first respawn at the west edge.");
                var spawn = (Transform)new SerializedObject(respawn).FindProperty("_spawn").objectReferenceValue;
                Assert.That((Vector2)spawn.position, Is.EqualTo(player.position), worldId + " falls at the start return to it.");
                Assert.That(arrival.RestoreCheckpoint(), Is.True, worldId);
                Assert.That(Mathf.Abs(player.position.x - arrival.transform.position.x), Is.LessThan(3f), worldId + " arrival keeps its own checkpoint.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCaseSource(nameof(WorldIds))]
        public void SavedMonsterEncountersFitPortraitCameraAtEveryAuthoredCheckpoint(string worldId)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var paths = SavedCoursePaths(worldId);
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(paths.MapPath);
            Assert.That(map, Is.Not.Null, worldId + " needs a saved map asset.");
            var scene = EditorSceneManager.OpenPreviewScene(paths.ScenePath);
            try
            {
                var course = scene.GetRootGameObjects().SelectMany(item => item.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                var camera = course.CourseCamera;
                var follow = camera.GetComponent<PlatformerCamera>();
                typeof(PlatformerCamera).GetField("_camera", flags).SetValue(follow, camera);
                var followFields = new SerializedObject(follow);
                Assert.That(followFields.FindProperty("_minimumHorizontalHalfSpan").floatValue, Is.GreaterThan(0f));
                Rect level = followFields.FindProperty("_bounds").rectValue;
                var presenter = course.GetComponent<PlatformerStoryPresentation>();
                var actors = (PlatformerStoryPresentation.Actor[])typeof(PlatformerStoryPresentation).GetField("_actors", flags).GetValue(presenter);
                var points = course.GetComponentsInChildren<PlatformerStoryPoint>(true);
                var policy = MonsterStageSizing.Load();
                var theme = CommerceUiTheme.Load();
                foreach (var dimensions in new[] { new Vector2(540, 960), new Vector2(540, 1200), new Vector2(660, 880) })
                {
                    camera.aspect = dimensions.x / dimensions.y;
                    bool framedBoss = false;
                    foreach (var actor in actors.Where(actor => actor.Visual != null && actor.WorldId == worldId))
                    {
                        var monsters = actor.Visual.GetComponentsInChildren<SpriteRenderer>(true)
                            .Where(renderer => renderer.sprite != null && policy.TryGetForm(renderer.sprite, out _, out _)).ToArray();
                        if (monsters.Length == 0) continue;
                        var positions = monsters.ToDictionary(renderer => renderer, renderer => renderer.transform.position);
                        var point = points.Single(item => item.Matches(worldId, actor.LocationId));
                        var checkpoint = (Transform)new SerializedObject(point).FindProperty("_checkpoint").objectReferenceValue;
                        Vector3 originalCheckpoint = checkpoint.position;
                        Assert.That(point.RestoreCheckpoint(), Is.True);
                        follow.SnapToTarget();
                        foreach (var renderer in monsters)
                        {
                            Vector3 originalPosition = positions[renderer];
                            Rect visible = policy.VisibleBounds(renderer.sprite, theme.VisibleBounds(renderer.sprite));
                            Bounds bounds = renderer.sprite.bounds;
                            foreach (Vector2 corner in new[] { visible.min, visible.max, new Vector2(visible.xMin, visible.yMax), new Vector2(visible.xMax, visible.yMin) })
                            {
                                Vector3 local = new Vector3((bounds.min.x + bounds.size.x * corner.x) * (renderer.flipX ? -1f : 1f),
                                    (bounds.min.y + bounds.size.y * corner.y) * (renderer.flipY ? -1f : 1f), 0f);
                                Vector3 view = camera.WorldToViewportPoint(renderer.transform.TransformPoint(local));
                                string context = worldId + "/" + actor.LocationId + " at " + dimensions;
                                Assert.That(view.x, Is.InRange(.02f, .98f), context + " horizontal body clearance");
                                Assert.That(view.y, Is.InRange(0f, 1f), context + " vertical body clearance");
                            }
                            Assert.That(renderer.transform.position, Is.EqualTo(originalPosition));
                        }
                        framedBoss |= actor.LocationId == map.GuardianChallengeNodeId;
                        Assert.That(checkpoint.position, Is.EqualTo(originalCheckpoint), "Camera framing never relocates saved ground contacts.");
                        float halfWidth = camera.orthographicSize * camera.aspect;
                        Assert.That(camera.transform.position.x - halfWidth, Is.GreaterThanOrEqualTo(level.xMin - .001f));
                        Assert.That(camera.transform.position.x + halfWidth, Is.LessThanOrEqualTo(level.xMax + .001f));
                        Assert.That(camera.transform.position.y - camera.orthographicSize, Is.GreaterThanOrEqualTo(level.yMin - .001f));
                        Assert.That(camera.transform.position.y + camera.orthographicSize, Is.LessThanOrEqualTo(level.yMax + .001f));
                    }
                    Assert.That(framedBoss, Is.True, worldId + "/" + map.GuardianChallengeNodeId + " needs boss art inside the portrait camera at " + dimensions);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCaseSource(nameof(WorldIds))]
        public void GeneratedSceneryCoversThePortraitCameraAfterFarCheckpointBattleReturn(string worldId)
        {
            string path = SavedCoursePaths(worldId).ScenePath;
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var course = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerAdventureView>(true)).Single();
                course.gameObject.SetActive(true);
                var camera = course.CourseCamera;
                var follow = camera.GetComponent<PlatformerCamera>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(PlatformerCamera).GetField("_camera", flags).SetValue(follow, camera);
                var scenery = course.GetComponentsInChildren<SpriteRenderer>(true).Where(renderer => renderer.name == "World Distant Scenery" ||
                    renderer.name.StartsWith("Distant Valley", System.StringComparison.Ordinal) ||
                    renderer.name.StartsWith("Regional Distant Valley", System.StringComparison.Ordinal) ||
                    renderer.transform.parent != null && renderer.transform.parent.name == "Far Parallax").ToArray();
                Assert.That(scenery, Is.Not.Empty, worldId + " must have its saved far scenery.");
                foreach (var tile in scenery)
                    Assert.That(tile.gameObject.scene, Is.EqualTo(scene), worldId + " must bind scenery in its own saved scene.");
                var parallax = course.GetComponent<PlatformerParallax>();
                var parallaxFields = new SerializedObject(parallax);
                Assert.That(parallaxFields.FindProperty("_camera").objectReferenceValue, Is.SameAs(camera.transform), worldId);
                var layers = parallaxFields.FindProperty("_layers");
                for (int i = 0; i < layers.arraySize; i++)
                {
                    var layer = layers.GetArrayElementAtIndex(i).FindPropertyRelative("Transform").objectReferenceValue as Transform;
                    Assert.That(layer, Is.Not.Null, worldId);
                    Assert.That(layer.gameObject.scene, Is.EqualTo(scene), worldId + " must retain scene-owned layer references.");
                    Assert.That(layer.IsChildOf(course.transform), Is.True, worldId);
                }
                var points = course.GetComponentsInChildren<PlatformerStoryPoint>(true);
                var east = points.OrderBy(item => item.transform.position.x).Last();
                var west = points.OrderBy(item => item.transform.position.x).First();
                var high = points.OrderBy(item => ((Transform)new SerializedObject(item).FindProperty("_checkpoint").objectReferenceValue).position.y).Last();
                var player = new SerializedObject(east).FindProperty("_player").objectReferenceValue as Rigidbody2D;
                Assert.That(player, Is.Not.Null, worldId);
                Assert.That(player.gameObject.scene, Is.EqualTo(scene), worldId);
                Vector2 start = player.position;
                Vector3 cameraStart = camera.transform.position;
                var positions = scenery.ToDictionary(tile => tile, tile => tile.transform.position);
                var flips = scenery.ToDictionary(tile => tile, tile => tile.flipX);
                var sample = layers.GetArrayElementAtIndex(0);
                var sampleTile = (Transform)sample.FindPropertyRelative("Transform").objectReferenceValue;
                float verticalResponse = sample.FindPropertyRelative("Factor").vector2Value.y;
                foreach (var dimensions in new[] { new Vector2(540, 960), new Vector2(540, 1200), new Vector2(540, 1440), new Vector2(660, 880) })
                {
                    foreach (var tile in scenery) { tile.transform.position = positions[tile]; tile.flipX = flips[tile]; }
                    player.position = start; player.transform.position = new Vector3(start.x, start.y, player.transform.position.z);
                    camera.transform.position = cameraStart;
                    camera.aspect = dimensions.x / dimensions.y;
                    follow.SnapToTarget();
                    typeof(PlatformerParallax).GetMethod("OnEnable", flags).Invoke(parallax, null);
                    float startX = camera.transform.position.x;
                    foreach (var point in new[] { east, west, high }.Distinct())
                    {
                        float cameraY = camera.transform.position.y, tileY = sampleTile.position.y;
                        Assert.That(point.RestoreCheckpoint(), Is.True, worldId);
                        typeof(PlatformerAdventureView).GetMethod("RestoreBattlePosition", flags).Invoke(course, new object[] { player.position });
                        typeof(PlatformerParallax).GetMethod("LateUpdate", flags).Invoke(parallax, null);
                        Assert.That(sampleTile.position.y - tileY, Is.EqualTo((camera.transform.position.y - cameraY) * verticalResponse).Within(.002f),
                            worldId + " must retain its vertical parallax phase after a battle return");
                        if (point == east) Assert.That(camera.transform.position.x - startX, Is.GreaterThan(50f), worldId + " must exercise a distant saved checkpoint.");
                        AssertFarCoverage(camera, scenery, worldId + " at " + dimensions + "/" + point.name);
                    }
                    // Exercise the live tall-to-wide path without recaching the parallax tiles.
                    if (dimensions.y == 1200f)
                    {
                        camera.aspect = 3f / 4f;
                        follow.SnapToTarget();
                        typeof(PlatformerParallax).GetMethod("LateUpdate", flags).Invoke(parallax, null);
                        AssertFarCoverage(camera, scenery, worldId + " after resizing back to 3:4");
                    }
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static void AssertFarCoverage(Camera camera, SpriteRenderer[] scenery, string context)
        {
            float halfHeight = camera.orthographicSize, halfWidth = halfHeight * camera.aspect;
            var tiles = scenery.OrderBy(tile => tile.bounds.center.x).ToArray();
            Assert.That(tiles[0].bounds.min.x, Is.LessThanOrEqualTo(camera.transform.position.x - halfWidth + .01f), context + " background misses the left edge.");
            Assert.That(tiles[tiles.Length - 1].bounds.max.x, Is.GreaterThanOrEqualTo(camera.transform.position.x + halfWidth - .01f), context + " background misses the right edge.");
            foreach (var tile in tiles)
            {
                Assert.That(tile.bounds.min.y, Is.LessThanOrEqualTo(camera.transform.position.y - halfHeight + .01f), context + " background misses the lower edge.");
                Assert.That(tile.bounds.max.y, Is.GreaterThanOrEqualTo(camera.transform.position.y + halfHeight - .01f), context + " background misses the upper edge.");
            }
            for (int i = 1; i < tiles.Length; i++)
            {
                Assert.That(tiles[i].bounds.min.x, Is.EqualTo(tiles[i - 1].bounds.max.x).Within(.02f), context + " repeated scenery must retain its seam.");
                Assert.That(tiles[i].flipX, Is.Not.EqualTo(tiles[i - 1].flipX), context + " repeated scenery must retain its mirrored seam.");
            }
        }

        [Test]
        public void ReturnPositionUsesTheMotorsAuthoredRigidbody()
        {
            var motorObject = new GameObject("Motor", typeof(Rigidbody2D), typeof(PlatformerMotor));
            var bodyObject = new GameObject("Authored Body", typeof(Rigidbody2D));
            var controlsObject = new GameObject("Controls", typeof(PlatformerTouchControls));
            try
            {
                var motor = motorObject.GetComponent<PlatformerMotor>();
                var controls = controlsObject.GetComponent<PlatformerTouchControls>();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(PlatformerMotor).GetField("_body", flags).SetValue(motor, bodyObject.GetComponent<Rigidbody2D>());
                typeof(PlatformerTouchControls).GetField("_motor", flags).SetValue(controls, motor);
                Assert.That(typeof(PlatformerTouchControls).GetProperty("PlayerBody", flags).GetValue(controls),
                    Is.SameAs(bodyObject.GetComponent<Rigidbody2D>()));
            }
            finally
            {
                Object.DestroyImmediate(controlsObject); Object.DestroyImmediate(motorObject); Object.DestroyImmediate(bodyObject);
            }
        }

        [Test]
        public void SavedWorldSceneHasNoRetiredTopDownAdventure()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity");
            try
            {
                var legacy = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
                    .Where(owner => owner != null && new[] { "AdventureFieldView", "AdventureFieldCamera", "FieldNodeView", "FieldNodeButton", "MapNodeView", "MapScrollInput" }.Contains(owner.GetType().Name))
                    .Select(owner => owner.GetType().Name + "/" + owner.name).ToArray();
                Assert.That(legacy, Is.Empty, string.Join("\n", legacy));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void SavedWorldSceneUsesTheSharedDialogueWithoutTheLegacyEncounterOverlay()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity");
            try
            {
                var roots = scene.GetRootGameObjects();
                var owner = roots.SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var dialogue = new SerializedObject(owner).FindProperty("_storyDialogue").objectReferenceValue as StoryDialogueView;
                Assert.That(dialogue, Is.Not.Null, "The saved map must bind its existing conversation panel.");
                Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                    .Where(item => item.name == "Encounter Overlay"), Is.Empty);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void AtlasAvailabilityRequiresAnAuthoredSavedCheckpoint()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity");
            var unsupported = ScriptableObject.CreateInstance<MapDefinition>();
            try
            {
                var owner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var available = typeof(WorldMapScreen).GetMethod("CanEnterPlatformerWorld");
                Assert.That(available, Is.Not.Null, "Atlas entry needs a content-availability check before committing world travel.");
                var maps = new SerializedObject(owner).FindProperty("_maps");
                for (int i = 0; i < maps.arraySize; i++)
                {
                    var map = (MapDefinition)maps.GetArrayElementAtIndex(i).objectReferenceValue;
                    Assert.That(available.Invoke(owner, new object[] { map }), Is.True, map.Id);
                }
                unsupported.Id = "verdant-reach";
                unsupported.Nodes = new[] { new MapNodeDefinition { Id = "future-unauthored-checkpoint" } };
                var session = new WorldSession();
                session.SelectMap(unsupported);
                typeof(WorldMapScreen).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, session);
                Assert.That(available.Invoke(owner, new object[] { unsupported }), Is.False, "An unsupported checkpoint must remain saved, rather than teleporting to the entry.");
                Assert.That(session.Progress.CurrentMapId, Is.EqualTo(unsupported.Id));
                Assert.That(session.GetCurrentNode(unsupported).Id, Is.EqualTo("future-unauthored-checkpoint"));
                string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aevareth-unsupported-" + System.Guid.NewGuid().ToString("N") + ".json");
                const string document = "{\"version\":13,\"currentMapId\":\"verdant-reach\",\"currentNodes\":[{\"mapId\":\"verdant-reach\",\"nodeId\":\"future-checkpoint\"}]}";
                try
                {
                    System.IO.File.WriteAllText(path, document);
                    var unknown = new WorldSession(path);
                    typeof(WorldMapScreen).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, unknown);
                    var verdant = (MapDefinition)maps.GetArrayElementAtIndex(0).objectReferenceValue;
                    Assert.That(available.Invoke(owner, new object[] { verdant }), Is.False, "A checkpoint absent from current content must not fall back to arrival.");
                    Assert.That(unknown.Progress.GetCurrentNodeId(verdant.Id), Is.EqualTo("future-checkpoint"));
                    Assert.That(System.IO.File.ReadAllText(path), Is.EqualTo(document));
                }
                finally { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
            }
            finally { Object.DestroyImmediate(unsupported); EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void UnbuiltPassageDoesNotChangeWorldOrLeaveTravelRunning()
        {
            var scene = EditorSceneManager.OpenPreviewScene(AtlasPath);
            var source = ScriptableObject.CreateInstance<MapDefinition>();
            try
            {
                var owner = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                var passage = new MapNodeDefinition { Id = "passage", Title = "Unbuilt passage", Trigger = NodeTrigger.Portal,
                    TargetWorldId = "future-unauthored-world", GrantedStoryFlag = "passage-story" };
                source.Id = "passage-test";
                source.Nodes = new[] { passage };
                var session = new WorldSession();
                session.SelectMap(source);
                var progress = session.Progress;
                typeof(WorldMapScreen).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, session);
                typeof(WorldMapScreen).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, source);
                var arguments = new object[] { source.Id, passage.Id, null, null };
                var describe = typeof(WorldMapScreen).GetMethod("TryDescribePlatformerPassage", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(describe.Invoke(owner, arguments), Is.EqualTo(true));
                Assert.That(arguments[2], Is.EqualTo(passage.Title));
                Assert.That(arguments[3]?.ToString(), Is.EqualTo("Unavailable"));
                Assert.That(owner.TryEnterPlatformerLocation(passage.Id), Is.False);
                Assert.That(owner.IsTravelling, Is.False);
                Assert.That(owner.IsSelectingWorld, Is.False);
                Assert.That(session.Progress, Is.SameAs(progress));
                Assert.That(session.Progress.CurrentMapId, Is.EqualTo(source.Id));
                Assert.That(session.Progress.HasCompleted(source.Id, passage.Id), Is.False);
                Assert.That(session.Progress.HasStoryFlag("passage-story"), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(source);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void AtlasReferencesIndependentCourseScenesAndAuthoredTemplates()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity");
            try
            {
                var roots = scene.GetRootGameObjects();
                var owner = roots.SelectMany(r => r.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                Assert.That(roots.SelectMany(r => r.GetComponentsInChildren<PlatformerAdventureView>(true)), Is.Empty);
                var fields = new SerializedObject(owner);
                var entries = fields.FindProperty("_courseScenes");
                Assert.That(entries.arraySize, Is.EqualTo(RealmAdventureCatalog.Load().Worlds.Length));
                var worldIds = new System.Collections.Generic.HashSet<string>();
                var templates = new System.Collections.Generic.HashSet<string>();
                var scenes = new System.Collections.Generic.HashSet<string>();
                foreach (int i in Enumerable.Range(0, entries.arraySize))
                {
                    var entry = entries.GetArrayElementAtIndex(i);
                    var map = entry.FindPropertyRelative("Map").objectReferenceValue as MapDefinition;
                    var template = Aevareth.Editor.PlatformerWorldSceneAuthoring.CourseTemplate(entry);
                    Assert.That(map, Is.Not.Null);
                    Assert.That(template, Is.Not.Null);
                    Assert.That(worldIds.Add(map.Id), Is.True, "A world must be registered once: " + map.Id);
                    Assert.That(templates.Add(AssetDatabase.GetAssetPath(template)), Is.True, map.Id + " must own an independent template.");
                    var templateFields = new SerializedObject(template);
                    Assert.That(templateFields.FindProperty("_placeholderWorldId").stringValue, Is.Empty, map.Id);
                    Assert.That(templateFields.FindProperty("_placeholderEntryId").stringValue, Is.Empty, map.Id);
                    string path = entry.FindPropertyRelative("ScenePath").stringValue;
                    Assert.That(scenes.Add(path), Is.True, map.Id + " must own an independent course scene.");
                    Assert.That(EditorBuildSettings.scenes.Any(item => item.enabled && item.path == path), Is.True, path);
                }
                Assert.That(worldIds, Is.EquivalentTo(RealmAdventureCatalog.Load().Worlds.Select(map => map.Id)));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private (string MapPath, string ScenePath) SavedCoursePaths(string worldId)
        {
            if (_savedCoursePaths == null)
            {
                var paths = new Dictionary<string, (string MapPath, string ScenePath)>();
                var atlas = EditorSceneManager.OpenPreviewScene(AtlasPath);
                try
                {
                    var owner = atlas.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMapScreen>(true)).Single();
                    var entries = new SerializedObject(owner).FindProperty("_courseScenes");
                    for (int i = 0; i < entries.arraySize; i++)
                    {
                        var entry = entries.GetArrayElementAtIndex(i);
                        var map = entry.FindPropertyRelative("Map").objectReferenceValue as MapDefinition;
                        if (map != null && !paths.ContainsKey(map.Id))
                            paths.Add(map.Id, (AssetDatabase.GetAssetPath(map), entry.FindPropertyRelative("ScenePath").stringValue));
                    }
                }
                finally { EditorSceneManager.ClosePreviewScene(atlas); }
                _savedCoursePaths = paths;
            }

            bool registered = _savedCoursePaths.TryGetValue(worldId, out var course);
            Assert.That(registered, Is.True, worldId + " has no registered authored course.");
            return course;
        }

        private static SerializedProperty CourseEntry(WorldMapScreen owner, string worldId)
        {
            var entries = new SerializedObject(owner).FindProperty("_courseScenes");
            for (int i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                var map = entry.FindPropertyRelative("Map").objectReferenceValue as MapDefinition;
                if (map != null && map.Id == worldId) return entry;
            }
            Assert.Fail(worldId + " has no registered authored course.");
            return null;
        }
    }
}
