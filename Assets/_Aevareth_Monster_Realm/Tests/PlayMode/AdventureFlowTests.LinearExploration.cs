using System.Collections;
using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
        [UnityTest, Timeout(1200000)]
        public IEnumerator VerdantStoryWithATrainedCompanionReachesItsGuardianAndUnlocksTheNextChapter()
        {
            System.IO.File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + MonsterGrowth.ExperienceForLevel(40) + "}]}");
            yield return OpenMap();
            var verdant = CurrentMapScreen().CurrentMap;
            var world = AppRoot.Instance.World;
            var campaign = RealmAdventureCatalog.Load().Worlds;
            var next = campaign[1];
            var following = campaign[2];
            Assert.That(verdant.Id, Is.EqualTo("verdant-reach"));
            Assert.That(verdant, Is.SameAs(campaign[0]));
            Assert.That(world.Progress.CurrentMapId, Is.EqualTo(verdant.Id));
            Assert.That(world.IsWorldUnlocked(next), Is.False);

            var objectives = world.GetGameplayObjectives(verdant).Where(objective => !objective.Optional).ToArray();
            string bossObjective = "boss/" + verdant.GuardianChallengeNodeId;
            Assert.That(objectives.Length, Is.GreaterThan(1), "The opening must have required objectives before the Guardian.");
            Assert.That(objectives.Last().Id, Is.EqualTo(bossObjective));
            foreach (var objective in objectives)
            {
                Assert.That(world.IsWorldUnlocked(next), Is.False, objective.Id);
                var screen = CurrentMapScreen();
                yield return WaitFor(() => screen.CanProcessPlatformerStory, "The course should accept input for " + objective.Id);
                var destination = ExplorationGuidance.Destination(world, verdant);
                Assert.That(destination, Is.Not.Null, "Missing course objective for " + objective.Id);
                Assert.That(destination.Id, Is.EqualTo(objective.LocationId), objective.Id);
                AssertPilotObjectiveTarget(ActiveCampaignCourse(), destination.Id);
                yield return VisitGuidedVerdantStop(destination);
                Assert.That(world.GetGameplayObjectives(verdant).Single(current => current.Id == objective.Id).Completed,
                    Is.True, objective.Id);
            }
            Assert.That(world.Progress.HasGameplayEncounterVictory(verdant.Id, verdant.GuardianChallengeNodeId), Is.True);
            Assert.That(world.IsWorldCompleted(verdant), Is.True);
            yield return WaitFor(() => CurrentMapScreen().IsWorldUnlockOpen, "The final handoff must reveal " + next.DisplayName + ".");
            yield return Click(FindButton("WorldUnlockSkipButton"));
            yield return WaitFor(() => !CurrentMapScreen().IsModalOpen, "The reveal must return to Verdant.");
            Assert.That(world.IsWorldUnlocked(next), Is.True);
            Assert.That(new WorldSession(WorldPath).IsWorldUnlocked(next), Is.True);
            Assert.That(world.Progress.CurrentMapId, Is.EqualTo("verdant-reach"));
            Assert.That(new WorldSession(WorldPath).PendingWorldUnlock(WorldMaps()), Is.Null,
                "The acknowledged reveal must not replay after reloading.");
            yield return ChooseCampaignDestination(ActiveCampaignCourse(), "Adventure");
            yield return EnterWorld(next.Id);
            Assert.That(world.Progress.CurrentMapId, Is.EqualTo(next.Id));
            Assert.That(world.IsWorldCompleted(next), Is.False);
            Assert.That(world.IsWorldUnlocked(following), Is.False);
        }

        private IEnumerator VisitGuidedVerdantStop(MapNodeDefinition node)
        {
            yield return ReachCourseLocation(node);
            if (AppRoot.Instance.World.Encounter != null)
            {
                yield return EnterPilotBattle(node);
                yield return WinAndReturnFromPilotBattle(turnLimit: 16);
                yield return WaitFor(() => CurrentMapScreen().IsPlatformerOpen, "The course must reopen after " + node.Id);
            }
            else
            {
                var dialogue = SceneComponent<StoryDialogueView>();
                for (int section = 0; section < 20 && dialogue.IsOpen; section++)
                    yield return FinishStorySection();
                yield return WaitFor(() => !CurrentMapScreen().IsModalOpen || CurrentMapScreen().IsWorldUnlockOpen,
                    "The interaction must close at " + node.Id);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator CourseJournalAndWorldNavigationPreserveTheSavedLocation()
        {
            yield return OpenMap();
            var screen = CurrentMapScreen();
            var world = AppRoot.Instance.World;
            var map = screen.CurrentMap;
            string saved = System.IO.File.ReadAllText(WorldPath);
            var course = SceneComponent<PlatformerAdventureView>();
            var canvas = screen.GetComponent<Canvas>();
            Assert.That(screen.IsPlatformerOpen, Is.True);
            Assert.That(canvas.worldCamera, Is.EqualTo(course.CourseCamera));
            int highestScenery = course.GetComponentsInChildren<SpriteRenderer>().Max(renderer => renderer.sortingOrder);
            Assert.That(canvas.sortingOrder, Is.GreaterThan(highestScenery), "Story panels must draw above course scenery.");
            screen.ShowMapDetails();
            yield return null;
            Assert.That(screen.IsModalOpen, Is.True);
            yield return Click(VisibleLegacyRouteRealmCloseButton());
            yield return WaitFor(() => !screen.IsModalOpen, "Closing the journal must return to the course.");
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(saved));
            yield return Click(CoursePauseButton("Pause Button"));
            yield return Click(CoursePauseButton("Adventure"));
            Assert.That(screen.IsWorldSelectionOpen, Is.True);
            Assert.That(course.gameObject.activeInHierarchy, Is.False);
            Assert.That(canvas.worldCamera, Is.Not.EqualTo(course.CourseCamera));
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(saved));
            yield return EnterWorld(map.Id);
            Assert.That(world.GetCurrentNode(map).Id, Is.EqualTo("arrival"));
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(saved));
        }

        [UnityTest]
        public IEnumerator UnsupportedSavedSideLocationStaysOnAtlasWithoutChangingProgress()
        {
            Assert.That(JourneySavePaths.IsTestSession, Is.True);
            const string archived = "unsupported-side-location";
            WriteVerdantCheckpoint(archived);
            yield return LoadScene(MapPath);
            AppRoot.Instance.World.RequestExplorationReturn();
            yield return LoadScene(MapPath);
            var screen = CurrentMapScreen();
            var map = screen.CurrentMap;
            string saved = System.IO.File.ReadAllText(WorldPath);
            Assert.That(screen.IsWorldSelectionOpen, Is.True);
            Assert.That(screen.IsPlatformerOpen, Is.False);
            Assert.That(screen.CanEnterPlatformerWorld(map), Is.False);
            screen.SelectWorld(map.Id);
            yield return null;
            Assert.That(screen.IsSelectingWorld, Is.False);
            Assert.That(screen.IsWorldSelectionOpen, Is.True);
            Assert.That(AppRoot.Instance.World.Progress.GetCurrentNodeId(map.Id), Is.EqualTo(archived));
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(saved));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator CedarheartDivineRequiresTheEarnedMilestonesAndRestoresTheCourseAfterRetreat()
        {
            const string worldId = "cedarheart-grove";
            const string locationId = "gameplay-divine-001";
            foreach (bool guardianWon in new[] { false, true })
            {
                yield return DestroyAppRoots();
                string guardian = guardianWon ? ",\"gameplay-proof/victory/cedarheart-grove/guardian\"" : "";
                System.IO.File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                    ",\"currentMapId\":\"" + worldId + "\",\"storyFlags\":[\"campaign-legacy-access:cedarheart-grove\"]," +
                    "\"completedNodes\":[\"cedarheart-grove/gameplay-chest-001\"],\"scenarios\":{\"achievements\":[" +
                    "\"gameplay-proof/victory/cedarheart-grove/gameplay-trainer-001\"," +
                    "\"gameplay-proof/objective/cedarheart-grove/trail-guide-002\"" + guardian + "]}}");
                yield return LoadScene(MapPath);
                if (CurrentMapScreen().IsWorldSelectionOpen) yield return EnterWorld(worldId);
                var screen = CurrentMapScreen();
                yield return WaitFor(() => screen.IsPlatformerOpen, "Open Cedarheart's actual saved course.");
                var map = screen.CurrentMap;
                Assert.That(map.Id, Is.EqualTo(worldId));
                var world = AppRoot.Instance.World;
                var secret = PilotNode(map, locationId, NodeTrigger.Wild);
                Assert.That(secret.FixedMonster.Kind, Is.EqualTo(MonsterKind.Divine));
                Assert.That(world.HasNodeEvent(map, secret), Is.EqualTo(guardianWon));
                Assert.That(screen.TryGetPlatformerActorState(worldId, locationId, out bool visible, out bool needed), Is.True);
                Assert.That(visible && needed, Is.EqualTo(guardianWon));
                while (SceneComponent<StoryDialogueView>().IsOpen) yield return FinishStorySection();
                yield return WaitFor(() => screen.CanProcessPlatformerStory, "The saved course must accept normal movement.");

                var course = ActiveCampaignCourse();
                var point = course.GetComponentsInChildren<PlatformerStoryPoint>(true)
                    .Single(candidate => candidate.Matches(worldId, locationId));
                Assert.That(point.RequiresTap, Is.False, "The saved Divine discovery starts on contact after it is earned.");
                Assert.That(point.RestoreCheckpoint(), Is.True, "The authored Divine site must have a landing checkpoint.");
                if (!guardianWon)
                {
                    var body = course.GetComponentInChildren<PlatformerMotor>().GetComponent<Rigidbody2D>();
                    var trigger = point.GetComponent<BoxCollider2D>();
                    Vector2 offset = (Vector2)body.GetComponent<Collider2D>().bounds.center - body.position;
                    body.position = (Vector2)trigger.transform.TransformPoint(trigger.offset) - offset;
                    body.transform.position = body.position;
                    Physics2D.SyncTransforms();
                    for (int frame = 0; frame < 8; frame++) yield return new WaitForFixedUpdate();
                    Assert.That(world.Encounter, Is.Null, "The other three receipts cannot bypass the Guardian requirement.");
                    continue;
                }
                yield return ReachCourseLocation(secret);
                yield return WaitFor(() => world.Encounter?.Node == secret, "Contact must begin the unlocked Divine encounter.");
                Assert.That(world.Encounter.Enemy, Is.SameAs(secret.FixedMonster));
                Assert.That(world.Encounter.Level, Is.EqualTo(secret.Level));
                Assert.That(world.GetCurrentNode(map).Id, Is.EqualTo(locationId));
                float entryX = course.GetComponentInChildren<PlatformerMotor>().GetComponent<Rigidbody2D>().position.x;

                yield return EnterPilotBattle(secret);
                yield return ConfirmBattleRetreat();
                yield return WaitForBattleAction();
                yield return ReturnFromBattle();
                yield return WaitForScene(MapPath);
                yield return WaitFor(() => CurrentMapScreen().IsPlatformerOpen, "The saved course must resume after retreat.");
                yield return new WaitForSecondsRealtime(.8f);
                Assert.That(world.Encounter, Is.Null, "Returning cannot immediately reopen the Divine encounter.");
                Assert.That(world.GetCurrentNode(CurrentMapScreen().CurrentMap).Id, Is.EqualTo(locationId));
                var returned = ActiveCampaignCourse().GetComponentInChildren<PlatformerMotor>().GetComponent<Rigidbody2D>();
                Assert.That(returned.position.x, Is.EqualTo(entryX).Within(.1f));
            }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator LeavingAWildBattleRestoresTheExactCoursePositionWithoutRetriggering()
        {
            yield return OpenMap();
            var map = CurrentMapScreen().CurrentMap;
            var wild = PilotNode(map, "gameplay-wild-002", NodeTrigger.Wild);
            yield return ReachCourseLocation(wild);
            float entryX = SceneComponent<PlatformerMotor>().GetComponent<Rigidbody2D>().position.x;
            Assert.That(AppRoot.Instance.World.Encounter?.Node, Is.SameAs(wild),
                "The physical wild encounter must open. " + AppRoot.Instance.World.LastError);
            var enemyElement=AppRoot.Instance.World.Encounter.Enemy.Element;
            yield return FinishStorySection();
            yield return WaitForScene(BattlePath);
            yield return WaitForBattleAction();
            yield return ConfirmBattleRetreat();
            yield return WaitForBattleAction();
            yield return ReturnFromBattle();
            var overlay=UnityEngine.Object.FindAnyObjectByType<GildedLoadingScreen>();
            Assert.That(overlay,Is.Not.Null);
            var returnIris=overlay.GetComponentInChildren<BattleIrisGraphic>(true);
            Assert.That(returnIris.gameObject.activeInHierarchy,Is.True,
                "Returning from a wild battle must close the same iris before restoring the course.");
            Assert.That((Color)typeof(BattleIrisGraphic).GetField("_elementColor",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(returnIris),
                Is.EqualTo(MapElementGraphic.ElementColor(enemyElement)),"The returning iris keeps the encountered monster's element.");
            yield return WaitForScene(MapPath);
            yield return new WaitForSecondsRealtime(.8f);
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, Is.EqualTo(MapPath),
                "Returning inside an encounter trigger must not immediately reopen battle.");
            Assert.That(AppRoot.Instance.World.Encounter, Is.Null);
            var returned = SceneComponent<PlatformerAdventureView>();
            Assert.That(returned.gameObject.activeInHierarchy, Is.True, "Battle return should resume the selected walking route.");
            Assert.That(AppRoot.Instance.World.GetCurrentNode(CurrentMapScreen().CurrentMap).Id, Is.EqualTo(wild.Id));
            Assert.That(returned.GetComponentInChildren<PlatformerMotor>().GetComponent<Rigidbody2D>().position.x,
                Is.EqualTo(entryX).Within(.1f), "The iris must reopen at the player's actual saved position.");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator GuardianUnlockRevealReturnsToTheVerdantCourse()
        {
            const int veteranLevel = 40;
            System.IO.File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + MonsterGrowth.ExperienceForLevel(veteranLevel) + "}]}");
            yield return OpenMap(legacyRoute: true);
            var map = CurrentMapScreen().CurrentMap;
            var guardian = map.Nodes.Single(node => node.Id == map.GuardianChallengeNodeId);
            yield return CompleteVerdantHuntFixture(map);
            yield return ReachCourseLocation(guardian);
            yield return EnterPilotBattle(guardian);
            yield return WinCurrentBattle();
            yield return FinishResultProgression();
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            var screen = CurrentMapScreen();
            Assert.That(screen.IsWorldUnlockOpen, Is.True);
            yield return Click(FindButton("WorldUnlockSkipButton"));
            yield return WaitFor(() => !screen.IsModalOpen, "The unlock reveal must return control to Verdant.");
            Assert.That(screen.IsWorldSelectionOpen, Is.False);
            Assert.That(SceneComponent<PlatformerAdventureView>().gameObject.activeInHierarchy, Is.True);
            Assert.That(AppRoot.Instance.World.Progress.HasCompleted(map.Id, guardian.Id), Is.True);
            Assert.That(AppRoot.Instance.World.Progress.HasGameplayEncounterVictory(map.Id, guardian.Id), Is.True);
            Assert.That(new WorldSession(WorldPath).PendingWorldUnlock(WorldMaps()), Is.Null);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator LegacyCompletedGuardianStaysClearedOnTheSavedCourseWithoutAnotherReward()
        {
            System.IO.File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"currentMapId\":\"verdant-reach\",\"currentNodes\":[{\"mapId\":\"verdant-reach\",\"nodeId\":\"guardian\"}]," +
                "\"completedNodes\":[\"verdant-reach/arrival\",\"verdant-reach/shrine\",\"verdant-reach/guardian\"]," +
                "\"storyFlags\":[\"realm-expansion-legacy-cohort\",\"verdant-reach-shrine\"]," +
                "\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + MonsterGrowth.ExperienceForLevel(40) + "}]}");
            yield return OpenMap(legacyRoute: true);
            var screen = CurrentMapScreen();
            var map = screen.CurrentMap;
            var guardian = map.Nodes.Single(node => node.Id == "guardian");
            var world = AppRoot.Instance.World;
            Assert.That(world.Progress.HasCompleted(map.Id, guardian.Id), Is.True);
            Assert.That(world.Progress.CapturedMonsterIds, Does.Not.Contain("oakwarden"));
            Assert.That(world.HasNodeEvent(map, guardian), Is.False, "The completed challenge stays closed.");
            Assert.That(screen.TryGetPlatformerActorState(map.Id, guardian.Id, out bool visible, out bool needed), Is.True);
            Assert.That(visible, Is.False);
            Assert.That(needed, Is.False);
            var point = SceneComponent<PlatformerAdventureView>().GetComponentsInChildren<PlatformerStoryPoint>(true)
                .Single(item => item.Matches(map.Id, guardian.Id));
            int coins = world.Progress.Coins;
            string saved = System.IO.File.ReadAllText(WorldPath);
            Assert.That(point.TryTap(), Is.False);
            Assert.That(world.Encounter, Is.Null);
            var loaded = new WorldSession(WorldPath);
            Assert.That(loaded.Progress.HasCompleted(map.Id, guardian.Id), Is.True);
            Assert.That(loaded.Progress.CapturedMonsterIds, Does.Not.Contain("oakwarden"));
            Assert.That(loaded.Progress.Coins, Is.EqualTo(coins));
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(saved), "An unavailable interaction cannot rewrite progress.");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator MissingCourseSceneDoesNotCommitAtlasTravel()
        {
            yield return OpenMap(legacyRoute: true);
            var screen = CurrentMapScreen();
            var world = AppRoot.Instance.World;
            var map = screen.CurrentMap;
            var destination = WorldMaps().Single(candidate => candidate.Id == "terra-crown-badlands");
            yield return UnlockPassageDestination(map, destination);
            screen.ShowWorldMap();
            var entries = (System.Array)typeof(WorldMapScreen).GetField("_courseScenes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(screen);
            object terra = entries.Cast<object>().Single(entry =>
                entry.GetType().GetField("Map").GetValue(entry) == destination);
            var path = terra.GetType().GetField("ScenePath");
            string original = (string)path.GetValue(terra);
            string saved = System.IO.File.ReadAllText(WorldPath);
            try
            {
                path.SetValue(terra, "Assets/missing-terra.unity");
                Assert.That(screen.SelectWorld(destination.Id), Is.False);
                Assert.That(screen.IsSelectingWorld, Is.False, "A missing scene must leave the Atlas available.");
                Assert.That(screen.IsWorldSelectionOpen, Is.True);
                var atlas = SceneComponent<WorldSelectionView>();
                Assert.That(atlas.GetComponentsInChildren<Text>().Any(text =>
                    text.text == "This platform adventure is not available yet. Your saved progress is preserved."), Is.True);
                Assert.That(world.Progress.CurrentMapId, Is.EqualTo(map.Id));
                Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(saved));
            }
            finally { path.SetValue(terra, original); }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator UnlockedTerraCanBeEnteredFromTheAtlasWithoutUnlockingTideglass()
        {
            yield return OpenMap(legacyRoute: true);
            var screen = CurrentMapScreen();
            var world = AppRoot.Instance.World;
            var verdant = screen.CurrentMap;
            var maps = WorldMaps();
            var terra = maps.Single(map => map.Id == "terra-crown-badlands");
            var tideglass = maps.Single(map => map.Id == "tideglass-coast");
            yield return UnlockPassageDestination(verdant, terra);
            Assert.That(world.Progress.CurrentMapId, Is.EqualTo(verdant.Id));
            screen.ShowWorldMap();
            yield return EnterWorld(terra.Id);
            AssertCampaignCourseBindings(ActiveCampaignCourse(), terra);
            Assert.That(world.IsWorldCompleted(terra), Is.False);
            Assert.That(world.IsWorldUnlocked(tideglass), Is.False);
            Assert.That(new WorldSession(WorldPath).Progress.CurrentMapId, Is.EqualTo(terra.Id));
            world.RequestExplorationReturn();
            yield return LoadScene(MapPath);
            screen = CurrentMapScreen();
            yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap.Id == terra.Id,
                "The saved Terra entry must reopen without changing its checkpoint.");
            Assert.That(Resources.FindObjectsOfTypeAll<PlatformerAdventureView>().Any(view =>
                view.gameObject.scene == SceneManager.GetActiveScene() && view.SupportsLocation(verdant.Id, "arrival")), Is.False,
                "Resuming Terra must not require loading Verdant's independent course.");
            Assert.That(AppRoot.Instance.World.IsWorldUnlocked(tideglass), Is.False);
            screen.ShowWorldMap();
            yield return EnterWorld(verdant.Id);
            Assert.That(screen.CurrentMap.Id, Is.EqualTo(verdant.Id));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator MousePassageAndTouchReturnRestoreSavedCourseLandings()
        {
            yield return OpenMap(legacyRoute: true);
            var screen = CurrentMapScreen();
            var world = AppRoot.Instance.World;
            var source = screen.CurrentMap;
            var destination = WorldMaps().Single(map => map.Id == "terra-crown-badlands");
            var sourceCourse = ActiveCampaignCourse();
            var outward = CoursePassage(sourceCourse, source, destination);
            yield return UnlockPassageDestination(source, destination);
            Assert.That(outward.TryTap(), Is.False, "An unlocked passage still requires a nearby player.");
            yield return PlacePlayerAtPassage(sourceCourse, outward);
            var player = CampaignPlayerBody(sourceCourse.GetComponentInChildren<PlatformerMotor>());
            var passageTrigger = outward.GetComponent<BoxCollider2D>();
            string before = System.IO.File.ReadAllText(WorldPath);
            player.position = new Vector2(passageTrigger.bounds.center.x, player.position.y);
            Physics2D.SyncTransforms();
            yield return new WaitForFixedUpdate();
            Assert.That(passageTrigger.bounds.Intersects(player.GetComponent<Collider2D>().bounds), Is.True,
                "The avatar must overlap the passage trigger to verify that entry is deliberate.");
            Assert.That(screen.IsSelectingWorld, Is.False);
            Assert.That(world.Progress.CurrentMapId, Is.EqualTo(source.Id));
            Assert.That(world.Progress.HasCompleted(source.Id, "world-passage"), Is.False);
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(before),
                "Standing in the passage trigger does not travel or commit the milestone.");
            yield return WaitFor(() => PassageLabel(outward).Contains(destination.DisplayName) &&
                PassageLabel(outward).Contains("Tap"), "A nearby passage names its destination and offers travel.");

            yield return TapCoursePassage(sourceCourse, outward, touch: false);
            yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap == destination &&
                !screen.IsSelectingWorld, "A mouse click opens the destination course.", 90f);
            var destinationCourse = ActiveCampaignCourse();
            AssertCampaignCourseBindings(destinationCourse, destination);
            Assert.That(sourceCourse.gameObject.activeInHierarchy, Is.False);
            Assert.That(world.Progress.GetCurrentNodeId(source.Id), Is.EqualTo("world-passage"));
            Assert.That(world.Progress.HasGameplayEncounterVictory(source.Id, "guardian"), Is.True);
            Assert.That(world.IsWorldCompleted(source), Is.True);
            yield return SkipAdventureCinematic("first-visit-" + destination.Id);
            AssertPassageLanding(destinationCourse, destination, "arrival", firstEntry: true);
            Assert.That(new WorldSession(WorldPath).Progress.CurrentMapId, Is.EqualTo(destination.Id));
            Assert.That(world.IsWorldUnlocked(WorldMaps().Single(map => map.Id == "tideglass-coast")), Is.False);

            var back = CoursePassage(destinationCourse, destination, source);
            yield return PlacePlayerAtPassage(destinationCourse, back);
            yield return WaitFor(() => PassageLabel(back).Contains(source.DisplayName),
                "The return passage identifies the earlier world.");
            yield return TapCoursePassage(destinationCourse, back, touch: true);
            yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap == source &&
                !screen.IsSelectingWorld, "A touch tap can return to the previously unlocked world.", 90f);
            Assert.That(ActiveCampaignCourse(), Is.SameAs(sourceCourse));
            AssertCampaignCourseBindings(sourceCourse, source);
            AssertPassageLanding(sourceCourse, source, "world-passage");
            Assert.That(new WorldSession(WorldPath).Progress.GetCurrentNodeId(destination.Id), Is.EqualTo("passage-back"));
            RequirePassageArtwork(outward);
            yield return new WaitForFixedUpdate();
            Assert.That(screen.IsSelectingWorld, Is.False, "Landing inside the return trigger cannot send the player back.");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator PassageBloomsAPortalOverTheOldCourseSwapsBehindItAndUnwindsOnTheNewOne()
        {
            yield return OpenMap(legacyRoute: true);
            var screen = CurrentMapScreen();
            var world = AppRoot.Instance.World;
            var source = screen.CurrentMap;
            var destination = WorldMaps().Single(map => map.Id == "terra-crown-badlands");
            var sourceCourse = ActiveCampaignCourse();
            var outward = CoursePassage(sourceCourse, source, destination);
            yield return UnlockPassageDestination(source, destination);
            yield return PlacePlayerAtPassage(sourceCourse, outward);
            Assert.That(PortalTransitionPresenter.IsShowing, Is.False, "No overlay while the player only stands at the passage.");
            string before = System.IO.File.ReadAllText(WorldPath);

            yield return TapCoursePassage(sourceCourse, outward, touch: false);
            Assert.That(PortalTransitionPresenter.IsShowing, Is.True, "Tapping the passage blooms the portal at once.");
            var portal = Object.FindAnyObjectByType<PortalTransitionPresenter>();
            Assert.That(portal.GetComponentInChildren<PortalVortexGraphic>().raycastTarget, Is.True, "The closing cover swallows touches.");
            // The old course is never swapped out before the vortex has fully covered it, and nothing is saved while it closes.
            bool swapped = false;
            float deadline = Time.realtimeSinceStartup + 90f;
            while (!swapped && Time.realtimeSinceStartup < deadline)
            {
                if (screen.CurrentMap == destination)
                {
                    swapped = true;
                    Assert.That(portal.IsCovered, Is.True, "The swap happens behind a fully covered screen.");
                }
                else Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(before), "Nothing is saved while the vortex closes.");
                yield return null;
            }
            Assert.That(swapped, Is.True, "The passage reaches its destination.");
            yield return WaitFor(() => !PortalTransitionPresenter.IsShowing, "The unwinding vortex removes itself.", 10f);
            Assert.That(screen.IsPlatformerOpen, Is.True);
            Assert.That(sourceCourse.gameObject.activeInHierarchy, Is.False);
            Assert.That(new WorldSession(WorldPath).Progress.CurrentMapId, Is.EqualTo(destination.Id), "The journey was saved exactly once, after the cover.");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator GuardianChallengeOpensWhenThePlayerTouchesItsAuthoredTrigger()
        {
            var verdant = RealmAdventureCatalog.Load().Worlds[0];
            System.IO.File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"currentMapId\":\"terra-crown-badlands\",\"completedNodes\":[\"" + verdant.Id + "/" + verdant.CampaignCompletionNodeId + "\"]," +
                "\"storyFlags\":[\"campaign-legacy-access:terra-crown-badlands\"]}");
            yield return OpenMap();
            var world = AppRoot.Instance.World;
            var screen = CurrentMapScreen();
            var terra = screen.CurrentMap;
            Assert.That(terra.Id, Is.EqualTo("terra-crown-badlands"));
            var course = ActiveCampaignCourse();
            var guardian = terra.Nodes.Single(node => node.Id == terra.GuardianChallengeNodeId);
            var point = course.GetComponentsInChildren<PlatformerStoryPoint>(true).Single(value => value.Matches(terra.Id, guardian.Id));
            Assert.That(world.ExplorationContent, Is.False);
            Assert.That(point.RequiresTap, Is.False, "A Guardian challenge is never tapped; it triggers on contact.");
            Assert.That(point.TryTap(), Is.False);
            yield return PlacePlayerAtPassage(course, point);
            var body = CampaignPlayerBody(course.GetComponentInChildren<PlatformerMotor>());
            var trigger = point.GetComponent<BoxCollider2D>();
            body.position = new Vector2(trigger.bounds.center.x, body.position.y);
            Physics2D.SyncTransforms();
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.That(trigger.bounds.Intersects(body.GetComponent<Collider2D>().bounds), Is.True);
            yield return WaitFor(() => world.Encounter != null, "Touching the Guardian starts its challenge. " + world.LastError);
            Assert.That(world.Encounter, Is.Not.Null, world.LastError);
            Assert.That(world.Encounter.Enemy, Is.SameAs(guardian.TrainerMonster));
            Assert.That(world.Encounter.Stage, Is.EqualTo(guardian.TrainerMonster.GetEvolutionStage(world.Encounter.Level)),
                "A node without a saved form resolves the Guardian's form from its level.");
            Assert.That(SceneComponent<StoryDialogueView>().IsOpen, Is.True, "The Guardian's invitation opens after contact.");
            Assert.That(world.Progress.HasCompleted(terra.Id, terra.CampaignCompletionNodeId), Is.False);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator WildHabitatStartsItsEncounterWhenThePlayerWalksIntoItWithoutATap()
        {
            var verdant = RealmAdventureCatalog.Load().Worlds[0];
            System.IO.File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"currentMapId\":\"terra-crown-badlands\",\"completedNodes\":[\"" + verdant.Id + "/" + verdant.CampaignCompletionNodeId + "\"]," +
                "\"storyFlags\":[\"campaign-legacy-access:terra-crown-badlands\"]}");
            yield return OpenMap();
            var world = AppRoot.Instance.World;
            var terra = CurrentMapScreen().CurrentMap;
            var course = ActiveCampaignCourse();
            var habitat = terra.Nodes.First(node => node.Trigger == NodeTrigger.Wild && node.StandaloneWildEncounter &&
                course.SupportsLocation(terra.Id, node.Id));
            var point = course.GetComponentsInChildren<PlatformerStoryPoint>(true).Single(value => value.Matches(terra.Id, habitat.Id));
            Assert.That(point.RequiresTap, Is.False, "A wild habitat triggers on contact.");
            yield return PlacePlayerAtPassage(course, point);
            Assert.That(world.Encounter, Is.Null, "Standing near a habitat does not start it.");
            yield return WalkCourseOntoTrigger(course, point);
            yield return WaitFor(() => world.Encounter != null, "Touching the habitat starts its wild encounter. " + world.LastError);
            Assert.That(world.Encounter.Node, Is.SameAs(habitat));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator LockedPassageNamesDestinationAndLeavesSavedProgressUntouched()
        {
            yield return OpenMap(legacyRoute: true);
            var screen = CurrentMapScreen();
            var world = AppRoot.Instance.World;
            var source = screen.CurrentMap;
            var destination = WorldMaps().Single(map => map.Id == "terra-crown-badlands");
            Assert.That(world.IsWorldUnlocked(destination), Is.False);
            var course = ActiveCampaignCourse();
            var point = CoursePassage(course, source, destination);
            yield return PlacePlayerAtPassage(course, point);
            yield return WaitFor(() => PassageLabel(point).Contains(destination.DisplayName) &&
                PassageLabel(point).Contains("Locked"), "A locked passage visibly names its destination.");

            string before = System.IO.File.ReadAllText(WorldPath);
            yield return TapCoursePassage(course, point, touch: false);
            var notice = SceneComponent<StoryDialogueView>();
            yield return WaitFor(() => notice.IsOpen && notice.CurrentText.Contains(world.GetWorldLockedReason(destination)),
                "Clicking a locked passage explains the unmet progression requirement.");
            Assert.That(screen.IsSelectingWorld, Is.False);
            Assert.That(screen.CurrentMap, Is.SameAs(source));
            Assert.That(ActiveCampaignCourse(), Is.SameAs(course));
            Assert.That(world.Progress.HasCompleted(source.Id, "world-passage"), Is.False);
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(before));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator InterruptedPassageTravelPreservesProgressAndCanBeRetried()
        {
            yield return OpenMap(legacyRoute: true);
            var screen = CurrentMapScreen();
            var world = AppRoot.Instance.World;
            var source = screen.CurrentMap;
            var destination = WorldMaps().Single(map => map.Id == "terra-crown-badlands");
            yield return UnlockPassageDestination(source, destination);
            var course = ActiveCampaignCourse();
            var point = CoursePassage(course, source, destination);
            yield return PlacePlayerAtPassage(course, point);
            string before = System.IO.File.ReadAllText(WorldPath);
            Vector2 position = CampaignPlayerBody(course.GetComponentInChildren<PlatformerMotor>()).position;

            Assert.That(point.TryTap(), Is.True);
            Assert.That(screen.IsSelectingWorld, Is.True, "The passage starts an interruptible transition before saving.");
            var loads = (System.Collections.Generic.HashSet<string>)typeof(WorldMapScreen)
                .GetField("_loadingCourses", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(screen);
            yield return WaitFor(() => loads.Contains(destination.Id), "The destination scene load must be in flight.");
            Assert.That(screen.IsSelectingWorld, Is.True);
            screen.enabled = false;
            yield return null;
            screen.enabled = true;
            yield return WaitFor(() => screen.IsPlatformerOpen && !screen.IsSelectingWorld,
                "Reopening the owner after interruption restores the source course.");
            Assert.That(ActiveCampaignCourse(), Is.SameAs(course));
            Assert.That(Vector2.Distance(CampaignPlayerBody(course.GetComponentInChildren<PlatformerMotor>()).position, position),
                Is.LessThan(.25f));
            Assert.That(world.Progress.CurrentMapId, Is.EqualTo(source.Id));
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(before));
            yield return WaitFor(() => !loads.Contains(destination.Id), "The interrupted additive load must finish cleanup.", 120f);
            Assert.That(ActiveCampaignCourse(), Is.SameAs(course), "The completed background load must not activate the destination.");
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(before));

            yield return TapCoursePassage(course, point, touch: false);
            yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap == destination &&
                !screen.IsSelectingWorld, "Retry enters the destination after an interruption.", 90f);
            yield return SkipAdventureCinematic("first-visit-" + destination.Id);
            AssertPassageLanding(ActiveCampaignCourse(), destination, "arrival", firstEntry: true);
        }

        private IEnumerator UnlockPassageDestination(MapDefinition source, MapDefinition destination)
        {
            var screen = CurrentMapScreen();
            var world = AppRoot.Instance.World;
            yield return WinCampaignBossForTravelFixture(screen, source);
            yield return WaitFor(() => screen.IsPlatformerOpen && !screen.IsModalOpen,
                "The unlocked passage remains in the current course.");
            Assert.That(world.IsWorldUnlocked(destination), Is.True);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator FinalCoursesCompleteTheCampaignAndResumeAnEndlessConvergence()
        {
            var earlier = RealmAdventureCatalog.Load().Worlds.Take(21);
            string completions = string.Join(",", earlier.Select(map => "\"" + map.Id + "/" + map.CampaignCompletionNodeId + "\""));
            System.IO.File.WriteAllText(WorldPath, "{\"version\":22,\"currentMapId\":\"twinfold-confluence\",\"completedNodes\":[" + completions + "]}");
            yield return OpenMap();
            var screen = CurrentMapScreen();
            var session = AppRoot.Instance.World;
            var source = screen.CurrentMap;
            var next = WorldMaps().Single(map => map.Id == "psionic-crystal-nexus");
            Assert.That(source.Id, Is.EqualTo("twinfold-confluence"));
            Assert.That(session.IsWorldUnlocked(next), Is.False);
            Assert.That(screen.CanEnterPlatformerWorld(next), Is.True);
            var course = ActiveCampaignCourse();
            var passage = CoursePassage(course, source, next);
            Assert.That(passage.TryTap(), Is.False, "The course finish requires the player to be near the passage.");
            yield return PlacePlayerAtPassage(course, passage);
            Assert.That(session.IsWorldCompleted(source), Is.False, "Standing at the passage does not finish the chapter.");
            yield return WaitFor(() => PassageLabel(passage).Contains("Locked"),
                "The passage remains locked before winning the TwinFold boss.");
            yield return WinCampaignBossForTravelFixture(screen, source);
            Assert.That(session.IsWorldUnlocked(next), Is.True, session.GetWorldLockedReason(next));
            yield return PlacePlayerAtPassage(course, passage);
            yield return WaitFor(() => PassageLabel(passage).Contains("Tap / click to travel"),
                "The authored passage offers travel after the boss victory.");
            yield return TapCoursePassage(course, passage, touch: true, verifyTouchTarget: true);
            yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap == next && !screen.IsSelectingWorld,
                "The earned passage opens the saved Nexus course.", 90f);
            yield return SkipAdventureCinematic("first-visit-" + next.Id);
            Assert.That(session.IsWorldCompleted(source), Is.True);
            Assert.That(session.IsWorldUnlocked(next), Is.True);
            Assert.That(screen.IsSelectingWorld, Is.False);
            Assert.That(course.gameObject.activeInHierarchy, Is.False);
            AssertCampaignCourseBindings(ActiveCampaignCourse(), next);
            AssertPassageLanding(ActiveCampaignCourse(), next, "arrival", firstEntry: true);
            var restored = new WorldSession(WorldPath);
            Assert.That(restored.Progress.CurrentMapId, Is.EqualTo(next.Id));
            Assert.That(restored.Progress.GetCurrentNodeId(source.Id), Is.EqualTo(source.CampaignCompletionNodeId));
            Assert.That(restored.IsWorldCompleted(source), Is.True);
            Assert.That(restored.IsWorldUnlocked(next), Is.True);
            Assert.That(restored.CampaignCompleted, Is.False);

            foreach (string id in new[] { "psionic-crystal-nexus", "eclipse-eternum" })
            {
                var map = screen.CurrentMap;
                Assert.That(map.Id, Is.EqualTo(id));
                var active = ActiveCampaignCourse();
                var worlds = RealmAdventureCatalog.Load().Worlds;
                var destination = worlds[System.Array.IndexOf(worlds, map) + 1];
                Assert.That(session.IsWorldCompleted(map), Is.False);
                Assert.That(session.IsWorldUnlocked(destination), Is.False);
                var milestone = active.GetComponentsInChildren<PlatformerStoryPoint>(true)
                    .Single(point => point.Matches(id, map.CampaignCompletionNodeId));
                Assert.That(milestone.RestoreCheckpoint(), Is.True);
                var body = CampaignPlayerBody(active.GetComponentInChildren<PlatformerMotor>());
                body.position = new Vector2(milestone.transform.position.x, body.position.y);
                body.transform.position = new Vector3(body.position.x, body.position.y, body.transform.position.z);
                Physics2D.SyncTransforms();
                yield return new WaitForFixedUpdate();
                yield return WaitFor(() => session.Progress.GetCurrentNodeId(map.Id) == map.CampaignCompletionNodeId,
                    "Walking into the saved milestone restores the checkpoint in " + map.DisplayName);
                Assert.That(session.IsWorldCompleted(map), Is.False);
                Assert.That(session.IsWorldUnlocked(destination), Is.False);
                yield return WinCampaignBossForTravelFixture(screen, map);
                Assert.That(session.IsWorldCompleted(map), Is.True);
                Assert.That(session.IsWorldUnlocked(destination), Is.True);
                Assert.That(session.CampaignCompleted, Is.EqualTo(id == "eclipse-eternum"));
                var forward = CoursePassage(active, map, destination);
                yield return PlacePlayerAtPassage(active, forward);
                yield return TapCoursePassage(active, forward, touch: false);
                yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap == destination && !screen.IsSelectingWorld,
                    "The completed chapter travels to " + destination.DisplayName, 90f);
                yield return SkipAdventureCinematic("first-visit-" + destination.Id);
                AssertCampaignCourseBindings(ActiveCampaignCourse(), destination);
                AssertPassageLanding(ActiveCampaignCourse(), destination, "arrival", firstEntry: true);
            }

            var origin = screen.CurrentMap;
            Assert.That(origin.Id, Is.EqualTo("aevareth-origin-realm"));
            var originCourse = ActiveCampaignCourse();
            yield return AcknowledgeAdventureGuide("endless-welcome", "Origin reconnects");
            Assert.That(session.IsWorldCompleted(origin), Is.False, "The endless world has no campaign completion state.");
            var gate = CoursePassage(originCourse, origin, origin);
            yield return PlacePlayerAtPassage(originCourse, gate);
            Assert.That(session.Progress.Endless?.Depth ?? 0, Is.Zero, "Approaching the gate does not advance the run.");
            Assert.That(PassageLabel(gate), Does.Contain("Locked"));
            yield return WinCampaignBossForTravelFixture(screen, origin);
            yield return PlacePlayerAtPassage(originCourse, gate);
            Assert.That(PassageLabel(gate), Does.Contain("Tap / click to travel"));
            yield return TapCoursePassage(originCourse, gate, touch: true);
            yield return WaitFor(() => screen.IsPlatformerOpen && !screen.IsSelectingWorld && (session.Progress.Endless?.Depth ?? 0) == 1,
                "The Origin gate reopens its own saved course at the next convergence.", 90f);
            Assert.That(ActiveCampaignCourse(), Is.SameAs(originCourse));
            AssertPassageLanding(originCourse, origin, "arrival", firstEntry: true);
            Assert.That(session.Progress.Endless.BestDepth, Is.EqualTo(1));
            int seed = session.Progress.Endless.RunSeed;
            Assert.That(seed, Is.GreaterThan(0));
            var eclipse = WorldMaps().Single(map => map.Id == "eclipse-eternum");
            var returnPassage = CoursePassage(originCourse, origin, eclipse);
            yield return PlacePlayerAtPassage(originCourse, returnPassage);
            yield return TapCoursePassage(originCourse, returnPassage, touch: false);
            yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap == eclipse && !screen.IsSelectingWorld,
                "Origin's back passage returns to the authored Eclipse landing.", 90f);
            var eclipseCourse = ActiveCampaignCourse();
            AssertPassageLanding(eclipseCourse, eclipse, "passage-next-landing");
            var originPassage = CoursePassage(eclipseCourse, eclipse, origin);
            yield return PlacePlayerAtPassage(eclipseCourse, originPassage);
            yield return TapCoursePassage(eclipseCourse, originPassage, touch: false);
            yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap == origin && !screen.IsSelectingWorld,
                "The unlocked endless course can be entered again.", 90f);
            Assert.That(session.Progress.Endless.Depth, Is.EqualTo(1));
            yield return ChooseCampaignDestination(ActiveCampaignCourse(), "Home");
            yield return WaitForScene(HomePath);
            yield return Click(FindButton("ExploreButton"));
            yield return WaitForScene(MapPath, loadingOverlayTimeout: 45f);
            yield return WaitFor(() => CurrentMapScreen().IsPlatformerOpen && CurrentMapScreen().CurrentMap.Id == origin.Id,
                "Home continues the saved Origin convergence.", 90f);
            var continued = ActiveCampaignCourse();
            AssertPassageLanding(continued, CurrentMapScreen().CurrentMap, "arrival", firstEntry: true);
            var resumed = new WorldSession(WorldPath);
            Assert.That(resumed.CampaignCompleted, Is.True);
            Assert.That(resumed.Progress.Endless.Depth, Is.EqualTo(1));
            Assert.That(resumed.Progress.Endless.BestDepth, Is.EqualTo(1));
            Assert.That(resumed.Progress.Endless.RunSeed, Is.EqualTo(seed));
            yield return ChooseCampaignDestination(continued, "Adventure");
            yield return AcknowledgeAdventureGuide("endless-atlas", "Adventure Atlas");
            yield return EnterWorld(origin.Id);
            Assert.That(ActiveCampaignCourse(), Is.SameAs(continued));
            Assert.That(AppRoot.Instance.World.Progress.Endless.Depth, Is.EqualTo(1));
        }

        private IEnumerator WinCampaignBossForTravelFixture(WorldMapScreen screen, MapDefinition map)
        {
            CompleteCampaignMainObjectivesFixture(map);
            WinCampaignEncounterFixture(map, map.Nodes.Single(node => node.Id == map.GuardianChallengeNodeId));
            var session = AppRoot.Instance.World;
            int coins = session.Progress.Coins;
            int crystals = session.Progress.Crystals;
            screen.RefreshAdventurePresentation();
            yield return null;
            if (map.Id == "eclipse-eternum")
            {
                yield return SkipAdventureCinematic("campaign-ending");
                yield return WaitFor(() => screen.IsWorldUnlockOpen, "The final reveal should show Origin after the ending.");
                Assert.That(session.Progress.Coins, Is.EqualTo(coins));
                Assert.That(session.Progress.Crystals, Is.EqualTo(crystals));
            }
            if (screen.IsWorldUnlockOpen) yield return Click(FindButton("WorldUnlockSkipButton"));
            yield return SettleCourseFixtureProgression();
            yield return WaitFor(() => screen.CanProcessPlatformerStory, "A completed boss leaves the course ready for its forward passage.");
        }

        private static IEnumerator CompleteVerdantHuntFixture(MapDefinition map)
        {
            Assert.That(map.Id, Is.EqualTo("verdant-reach"));
            CompleteCampaignMainObjectivesFixture(map);
            yield return SettleCourseFixtureProgression();
        }

        private static IEnumerator SettleCourseFixtureProgression()
        {
            var world = AppRoot.Instance.World;
            if (!world.HasPendingProgression) yield break;
            yield return WaitFor(() => !world.HasPendingProgression ||
                Object.FindFirstObjectByType<ProgressionSequenceController>()?.IsPlaying == true,
                "The deferred battle progression starts on the course.");
            yield return SettleProgression();
            yield return WaitFor(() => !world.HasPendingProgression, "The course finishes acknowledging the battle progression.");
            yield return null;
        }

        private static void CompleteCampaignMainObjectivesFixture(MapDefinition map)
        {
            var story = RealmAdventureCatalog.Load().WorldStories.SingleOrDefault(item => item != null && item.WorldId == map.Id);
            if (story?.GameplayObjectives == null) return;
            var world = AppRoot.Instance.World;
            foreach (var objective in story.GameplayObjectives.Where(item => item.Kind == GameplayObjectiveKind.Main &&
                !world.Progress.HasGameplayObjective(map.Id, item.Id)))
            {
                foreach (var condition in objective.Requirements.All.Concat(objective.Requirements.Any.Take(1)))
                {
                    if (condition.Kind == ScenarioConditionKind.DefeatedEncounter || condition.Kind == ScenarioConditionKind.ResolvedEncounter)
                    {
                        if (!world.Progress.HasGameplayEncounterVictory(map.Id, condition.Key))
                            WinCampaignEncounterFixture(map, map.Nodes.Single(node => node.Id == condition.Key));
                    }
                    else if (condition.Kind == ScenarioConditionKind.DiscoveredLocation)
                    {
                        if (!world.Progress.HasGameplayDiscovery(map.Id, condition.Key))
                        {
                            Assert.That(world.TryBeginPlatformerTravel(map, condition.Key), Is.True, world.LastError);
                            Assert.That(world.ArriveAtNode(), Is.True, world.LastError);
                        }
                    }
                    else if (condition.Kind == ScenarioConditionKind.DistinctWildEncountersAtLeast)
                    {
                        int remaining = condition.Amount - world.Progress.DistinctGameplayWildEncounters(map.Id);
                        var wilds = map.Nodes.Where(node => node.Trigger == NodeTrigger.Wild && !node.RequiresCapture &&
                            (node.StandaloneGameplay || node.StandaloneWildEncounter) && world.HasNodeEvent(map, node) &&
                            !world.Progress.HasGameplayEncounterVictory(map.Id, node.Id)).Take(remaining).ToArray();
                        Assert.That(wilds, Has.Length.EqualTo(remaining), map.Id);
                        foreach (var wild in wilds) WinCampaignEncounterFixture(map, wild);
                    }
                    else Assert.Fail("Exercise the authored gameplay requirement: " + condition.Kind);
                }
                Assert.That(world.Progress.HasGameplayObjective(map.Id, objective.Id), Is.True, map.Id + "/" + objective.Id);
            }
        }

        private static void WinCampaignEncounterFixture(MapDefinition map, MapNodeDefinition node)
        {
            var root = AppRoot.Instance;
            var session = root.World;
            Assert.That(session.TryBeginPlatformerTravel(map, node.Id), Is.True, session.LastError);
            Assert.That(session.ArriveAtNode(), Is.True, session.LastError);
            Assert.That(session.VisitNode(map, node.Id, 1), Is.EqualTo(NodeVisitResult.Battle), session.LastError);
            var catalog = Resources.FindObjectsOfTypeAll<MonsterDefinition>();
            var original = session.GetActiveMonster(root.Profile.StarterId, catalog);
            var lead = Object.Instantiate(original);
            lead.MaxHp = 25000;
            lead.Attack = 5000;
            lead.Defence = 100;
            try
            {
                var battle = session.CreateBattle(root.Profile.StarterId,
                    catalog.Select(monster => monster.Id == lead.Id ? lead : monster).ToArray(), 1);
                for (int turn = 0; turn < 10 && !battle.IsOver; turn++)
                    Assert.That(session.TryBattleAttack(battle), Is.True, session.LastError);
                Assert.That(battle.IsOver && battle.Victory, Is.True);
                if (session.IsPostgameAdventureActive)
                    Assert.That(session.HasNodeEvent(map, node), Is.False, "The victory resolves its postgame slot.");
                else
                    Assert.That(session.Progress.HasGameplayEncounterVictory(map.Id, node.Id), Is.True);
            }
            finally { Object.Destroy(lead); }
        }

        private static PlatformerStoryPoint CoursePassage(PlatformerAdventureView course, MapDefinition map, MapDefinition destination)
        {
            var node = map.Nodes.Single(candidate => candidate.Trigger == NodeTrigger.Portal &&
                candidate.TargetWorldId == destination.Id);
            var point = course.GetComponentsInChildren<PlatformerStoryPoint>(true)
                .Single(candidate => candidate.Matches(map.Id, node.Id));
            Assert.That(point.RequiresTap, Is.True, map.Id + "/" + node.Id);
            return point;
        }

        private IEnumerator PlacePlayerAtPassage(PlatformerAdventureView course, PlatformerStoryPoint point)
        {
            Assert.That(point.RestoreCheckpoint(), Is.True, "The passage has an authored nearby landing.");
            Physics2D.SyncTransforms();
            yield return new WaitForFixedUpdate();
            yield return WalkCourseIntoInteractionRange(course, point);
            yield return null;
            course.CourseCamera.GetComponent<PlatformerCamera>().SnapToTarget();
            RequirePassageArtwork(point);
        }

        private static IEnumerator WalkCourseIntoInteractionRange(PlatformerAdventureView course, PlatformerStoryPoint point,
            float minimumMovement = 0f)
        {
            var motor = course.GetComponentInChildren<PlatformerMotor>();
            var body = CampaignPlayerBody(motor);
            var guide = point.GuidePosition;
            float range = (float)typeof(PlatformerStoryPoint)
                .GetField("_interactionDistance", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(point);
            if (minimumMovement == 0f && Vector2.Distance(body.position, guide) <= range) yield break;

            float start = body.position.x;
            Assert.That(Mathf.Abs(guide.x - start), Is.GreaterThan(minimumMovement), point.name + " has an approach from its landing.");
            var controls = course.GetComponentInChildren<PlatformerTouchControls>();
            // The batch Editor has no keyboard focus. Supply movement to the authored motor and keep its physics active.
            bool restoreControls = controls.enabled;
            controls.enabled = false;
            motor.SetInputEnabled(true);
            motor.SetMove(Mathf.Sign(guide.x - start));
            try
            {
                bool Reached() => Mathf.Abs(body.position.x - start) >= minimumMovement &&
                    Vector2.Distance(body.position, guide) <= range * .75f;
                float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
                while (!Reached() && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(Reached(), Is.True, $"Walk to {point.name}. Started at x={start}, stopped at {body.position}, " +
                    $"goal {guide}, interaction range {range}, grounded {motor.Grounded}.");
            }
            finally
            {
                motor.ClearInput();
                controls.enabled = restoreControls;
            }
        }

        private static SpriteRenderer RequirePassageArtwork(PlatformerStoryPoint point)
        {
            var artwork = (SpriteRenderer)typeof(PlatformerStoryPoint)
                .GetField("_tapArtwork", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(point);
            Assert.That(artwork, Is.Not.Null, "Passages use the saved tap artwork binding.");
            Assert.That(artwork.enabled && artwork.gameObject.activeInHierarchy, Is.True, "Passage artwork is visible in the active course.");
            return artwork;
        }

        private static string PassageLabel(PlatformerStoryPoint point)
        {
            var label = (TextMesh)typeof(PlatformerStoryPoint)
                .GetField("_passageLabel", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(point);
            Assert.That(label, Is.Not.Null, "Passages have a saved destination label.");
            Assert.That(label.gameObject.activeInHierarchy, Is.True);
            return label.text;
        }

        private IEnumerator TapCoursePassage(PlatformerAdventureView course, PlatformerStoryPoint point, bool touch,
            bool verifyTouchTarget = false)
        {
            if (touch && _scrollTouch == null)
            {
                _scrollTouch = InputSystem.AddDevice<Touchscreen>();
                yield return null;
            }
            Canvas.ForceUpdateCanvases();
            Vector3 projection = course.CourseCamera.WorldToScreenPoint(RequirePassageArtwork(point).bounds.center);
            var position = (Vector2)projection;
            Assert.That(projection.z, Is.GreaterThan(0));
            Assert.That(course.CourseCamera.pixelRect.Contains(position), Is.True, "A nearby passage is inside the course camera.");
            if (touch)
            {
                if (verifyTouchTarget)
                {
                    var controls = course.GetComponentInChildren<PlatformerTouchControls>();
                    var events = EventSystem.current;
                    var hits = new System.Collections.Generic.List<RaycastResult>();
                    events.RaycastAll(new PointerEventData(events) { position = position }, hits);
                    Assert.That(hits, Is.Not.Empty, $"No UI receives the touch at {position} for {point.name}.");
                    Assert.That(ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject), Is.SameAs(controls.gameObject),
                        $"{hits[0].gameObject.name} intercepts the touch at {position} for {point.name}.");
                }
                InputSystem.QueueStateEvent(_scrollTouch, new TouchState
                {
                    touchId = 1, position = position, phase = UnityEngine.InputSystem.TouchPhase.Began
                });
                yield return null;
                InputSystem.QueueStateEvent(_scrollTouch, new TouchState
                {
                    touchId = 1, position = position, phase = UnityEngine.InputSystem.TouchPhase.Ended
                });
            }
            else
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
                yield return null;
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = position }.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
            }
            yield return null;
        }

        private static void AssertPassageLanding(PlatformerAdventureView course, MapDefinition map, string nodeId, bool firstEntry = false)
        {
            var world = AppRoot.Instance.World;
            Assert.That(world.Progress.GetCurrentNodeId(map.Id), Is.EqualTo(nodeId));
            var body = CampaignPlayerBody(course.GetComponentInChildren<PlatformerMotor>());
            Vector2 landing = CampaignCheckpoint(course, map.Id, nodeId);
            if (firstEntry)
            {
                var point = course.GetComponentsInChildren<PlatformerStoryPoint>(true).Single(candidate => candidate.Matches(map.Id, nodeId));
                var entry = (Transform)typeof(PlatformerStoryPoint)
                    .GetField("_entry", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(point);
                if (entry != null)
                {
                    Assert.That(entry.IsChildOf(course.transform), Is.True, "The entry belongs to the destination course.");
                    landing = entry.position;
                }
            }
            Assert.That(Vector2.Distance(body.position, landing), Is.LessThan(.25f),
                "The player lands at the authored position for the saved destination.");
            Vector3 position = course.CourseCamera.transform.position;
            var camera = course.CourseCamera.GetComponent<PlatformerCamera>();
            camera.SnapToTarget();
            Assert.That(Vector3.Distance(course.CourseCamera.transform.position, position), Is.LessThan(.25f),
                "The active camera already follows the restored landing.");
            Assert.That(course.GetComponentsInChildren<PlatformerParallax>().Any(parallax => parallax.isActiveAndEnabled), Is.True);
        }

        [UnityTest]
        public IEnumerator TrainerPromptShowsTheLeadElementAndActualTeamBeforeBattle()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            const string mapId = "clearpane-terraces";
            System.IO.File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"currentMapId\":\"clearpane-terraces\",\"completedNodes\":[\"clearpane-terraces/arrival\"]," +
                "\"storyFlags\":[\"campaign-legacy-access:clearpane-terraces\"]}");
            yield return OpenMap();
            var screen = CurrentMapScreen();
            Assert.That(screen.CurrentMap.Id, Is.EqualTo(mapId));
            var trainer = PilotNode(screen.CurrentMap, "gameplay-trainer-003", NodeTrigger.Trainer);
            Assert.That(trainer.TryGetTrainerTeam(out var team, out string error), Is.True, error);
            Assert.That(team.Length, Is.GreaterThan(1));
            yield return ReachCourseLocation(trainer);
            var world = AppRoot.Instance.World;
            var dialogue = SceneComponent<StoryDialogueView>();
            Assert.That(dialogue.IsOpen, Is.True);
            Assert.That(world.Encounter.Enemy, Is.SameAs(team[0].Monster));
            Assert.That(dialogue.CurrentText, Does.Contain("Lead " + Elements.DisplayName(team[0].Monster.Element)));
            Assert.That(dialogue.CurrentText, Does.Contain(team.Length + " opponents"));
            Assert.That(world.HasPendingBattle, Is.False);
            string saved = System.IO.File.ReadAllText(WorldPath);
            yield return PressCollectionKey(Key.Escape);
            yield return WaitFor(() => world.Encounter == null && screen.IsPlatformerOpen && !dialogue.CoversInput &&
                screen.CanProcessPlatformerStory, "Deferring the trainer returns control to its course.");
            Assert.That(world.Progress.HasGameplayEncounterVictory(mapId, trainer.Id), Is.False);
            Assert.That(System.IO.File.ReadAllText(WorldPath), Is.EqualTo(saved));

            var course = ActiveCampaignCourse();
            var point = course.GetComponentsInChildren<PlatformerStoryPoint>().Single(candidate => candidate.Matches(mapId, trainer.Id));
            var trigger = point.GetComponent<Collider2D>();
            var body = CampaignPlayerBody(course.GetComponentInChildren<PlatformerMotor>());
            var collider = body.GetComponent<Collider2D>();
            body.linearVelocity = Vector2.zero;
            body.position += Vector2.right * (trigger.bounds.max.x - collider.bounds.min.x + .25f);
            body.transform.position = new Vector3(body.position.x, body.position.y, body.transform.position.z);
            Physics2D.SyncTransforms();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(trigger.bounds.Intersects(collider.bounds), Is.False, "Leaving the trainer trigger rearms it.");
            Assert.That(world.Encounter, Is.Null);

            yield return ReachCourseLocation(trainer);
            yield return WaitFor(() => dialogue.IsOpen && world.Encounter != null, "Re-entering the trainer opens its preview again.");
            Assert.That(world.Encounter.Enemy, Is.SameAs(team[0].Monster));
            yield return EnterPilotBattle(trainer);
            Assert.That(world.HasPendingBattle, Is.True);
            Assert.That(world.Progress.HasGameplayEncounterVictory(mapId, trainer.Id), Is.False);
        }

        [UnityTest]
        public IEnumerator WildEncounterShowsItsFrontSpriteInDialogueBeforeBattle()
        {
            yield return OpenMap();var screen=CurrentMapScreen();var map=screen.CurrentMap;
            var wild=PilotNode(map,"gameplay-wild-002",NodeTrigger.Wild);
            string guidance=(string)typeof(WorldMapScreen).GetMethod("FirstBattleGuidance",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(screen,null);
            yield return ReachCourseLocation(wild);
            var dialogue=SceneComponent<StoryDialogueView>();
            Assert.That(dialogue.IsOpen,Is.True);
            var encounter=AppRoot.Instance.World.Encounter;
            var portrait=(Image)typeof(StoryDialogueView).GetField("_portrait",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(dialogue);
            Assert.That(portrait.sprite,Is.SameAs(encounter.Enemy.GetFrontForLevel(encounter.Level)));
            Assert.That(dialogue.CurrentText,Does.Contain(encounter.Enemy.DisplayName));
            Assert.That(guidance, Is.Not.Empty, "This profile uses first-battle guidance.");
            Assert.That(dialogue.CurrentText, Does.Contain(guidance.Trim()), "Tell the player the capture cost before they enter battle.");
            Assert.That(screen.IsLoading,Is.False,"The player can read the encounter before battle begins.");
            yield return FinishStorySection();
            yield return WaitFor(()=>screen==null||screen.IsLoading,"Acknowledging the encounter starts battle.");
            var overlay=UnityEngine.Object.FindAnyObjectByType<GildedLoadingScreen>();
            Assert.That(overlay,Is.Not.Null,"Wild encounters use the existing loading owner.");
            var iris=overlay.GetComponentInChildren<BattleIrisGraphic>(true);
            Assert.That(iris,Is.Not.Null);Assert.That(iris.gameObject.activeInHierarchy,Is.True);
            Assert.That((Color)typeof(BattleIrisGraphic).GetField("_elementColor",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(iris),
                Is.EqualTo(MapElementGraphic.ElementColor(AppRoot.Instance.World.Encounter.Enemy.Element)));
            Assert.That(screen.IsModalOpen,Is.False,"The iris closes over the course without the old encounter delay.");
            yield return WaitForScene(BattlePath);Assert.That(CurrentBattleScreen().State,Is.Not.Null);
            Assert.That(FindText("BattleMessage").isActiveAndEnabled, Is.False, "The encounter guidance uses the shared dialogue.");
        }

        [UnityTest]
        public IEnumerator WildEncounterWithAnUnavailableBattleSceneOffersRetry()
        {
            yield return OpenMap();var screen=CurrentMapScreen();var map=screen.CurrentMap;
            var wild=PilotNode(map,"gameplay-wild-002",NodeTrigger.Wild);
            var path=typeof(WorldMapScreen).GetField("_battleScenePath",BindingFlags.Instance|BindingFlags.NonPublic);
            string original=(string)path.GetValue(screen);
            path.SetValue(screen,"Assets/missing-wild-battle.unity");
            try
            {
                yield return ReachCourseLocation(wild);
                var dialogue=SceneComponent<StoryDialogueView>();
                var error=(Text)typeof(StoryDialogueView).GetField("_error",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(dialogue);
                for(int taps=0;taps<100&&string.IsNullOrEmpty(error.text);taps++)
                {yield return new WaitForSecondsRealtime(.14f);yield return Click(dialogue);}
                Assert.That(error.text,Does.Contain("unavailable"),"An unavailable battle must offer a retry in the same dialogue.");
                Assert.That(screen.IsLoading,Is.False);
                Assert.That(AppRoot.Instance.World.Encounter,Is.Not.Null);
                Assert.That(screen.IsModalOpen,Is.True);
                path.SetValue(screen,original);
                yield return FinishStorySection();
                yield return WaitForScene(BattlePath);
                Assert.That(CurrentBattleScreen().State,Is.Not.Null);
            }
            finally { if (screen != null) path.SetValue(screen,original); }
        }

        [UnityTest]
        public IEnumerator WildEncounterCanBeDeferredFromTheSharedDialogue()
        {
            _keyboard=InputSystem.AddDevice<Keyboard>();
            yield return OpenMap();var screen=CurrentMapScreen();var map=screen.CurrentMap;
            var wild=PilotNode(map,"gameplay-wild-002",NodeTrigger.Wild);
            yield return ReachCourseLocation(wild);
            Assert.That(SceneComponent<StoryDialogueView>().IsOpen,Is.True);
            yield return PressCollectionKey(Key.Escape);
            Assert.That(AppRoot.Instance.World.Encounter,Is.Null);
            Assert.That(screen.IsLoading,Is.False);
            Assert.That(screen.IsPlatformerOpen,Is.True);
        }

        [UnityTest]
        public IEnumerator FaintedWildEncounterFocusesRecoveryAndReturnsHomeWithTheKeyboard()
        {
            _keyboard=InputSystem.AddDevice<Keyboard>();yield return OpenMap();var map=CurrentMapScreen().CurrentMap;
            var wild=PilotNode(map,"gameplay-wild-002",NodeTrigger.Wild);
            var world=AppRoot.Instance.World;typeof(WorldProgress).GetMethod("SetMonsterHp",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(world.Progress,new object[]{AppRoot.Instance.Profile.StarterId,0});
            yield return ReachCourseLocation(wild);
            var dialogue=SceneComponent<StoryDialogueView>();
            Assert.That(dialogue.IsOpen,Is.True);
            Assert.That(dialogue.CurrentText,Does.Contain("No battle-ready companions"));
            var recovery = dialogue.GetComponentsInChildren<Button>().Single(button => button.GetComponentInChildren<Text>()?.text == "Recovery");
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(recovery.gameObject));
            yield return PressCollectionKey(Key.Enter);
            yield return WaitForScene(HomePath);
            Assert.That(world.Encounter,Is.Null);
        }

    }
}
