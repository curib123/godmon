using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
        private const string MapPath =
            "Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity";
        private const string BattlePath =
            "Assets/_Aevareth_Monster_Realm/Scenes/Battle/Battle.unity";
        private const string HomePath =
            "Assets/_Aevareth_Monster_Realm/Scenes/Home/Home.unity";
        private const float TimeoutSeconds = 12f;
        // Functional scene activation budget: measured cold Battle loads took up to
        // 87 seconds under Editor memory/I/O pressure. This is not a scene-load performance certification.
        private const float SceneLoadTimeoutSeconds = 180f;
        private JourneyProfileFileScope _profileFiles;
        private JourneyProfileFileScope _worldFiles;
        private AdTestStorageScope _adFiles;
        private BackgroundInputScope _inputScope;
        private Mouse _mouse;
        private Keyboard _keyboard;
        private Action<InputEventPtr, InputDevice> _ignoreHostState;
        private Action _restoreBlockedWorldPath;
        private Action _restoreMotionPreference;

        private static string ProfilePath => JourneySavePaths.ProfilePath;
        private static string WorldPath => JourneySavePaths.WorldPath;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return DestroyAppRoots();
            try
            {
                // VFX scenarios need a reproducible preference, scoped to this validation identity.
                bool hadMotion=PlayerPrefs.HasKey(AevarethUiPreferences.ReducedMotionKey);int motion=PlayerPrefs.GetInt(AevarethUiPreferences.ReducedMotionKey,0);
                _restoreMotionPreference=()=>{if(hadMotion)PlayerPrefs.SetInt(AevarethUiPreferences.ReducedMotionKey,motion);else PlayerPrefs.DeleteKey(AevarethUiPreferences.ReducedMotionKey);PlayerPrefs.Save();};AevarethUiPreferences.ReducedMotion=false;
                // Each scope preserves the original document and existing store backups independently.
                _profileFiles = new JourneyProfileFileScope(ProfilePath);
                _worldFiles = new JourneyProfileFileScope(WorldPath);
                _adFiles = new AdTestStorageScope();
                new JourneyProfileStore(ProfilePath).Save(new JourneyProfile("wanderer", "flampio", "Aelia", 21, JourneyOnboardingStage.Complete));
                _inputScope = new BackgroundInputScope();
                _mouse = InputSystem.AddDevice<Mouse>();
                _ignoreHostState = (eventPtr, device) =>
                {
                    if (device != _mouse && device != _keyboard && device != _scrollTouch &&
                        (eventPtr.IsA<StateEvent>() || eventPtr.IsA<DeltaStateEvent>()))
                        eventPtr.handled = true;
                };
                InputSystem.onEvent += _ignoreHostState;
            }
            catch
            {
                DisposeFixture();
                throw;
            }
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _restoreAtlasPreferences?.Invoke(); _restoreAtlasPreferences=null;
            try
            {
                // Unload views before restoring saves so no view coroutine can write into restored data.
                Scene previous = SceneManager.GetActiveScene();
                Scene cleanup = SceneManager.CreateScene("AdventureFlowCleanup-" + Guid.NewGuid().ToString("N"));
                SceneManager.SetActiveScene(cleanup);
                if (previous.IsValid() && previous.isLoaded)
                {
                    AsyncOperation unloading = SceneManager.UnloadSceneAsync(previous);
                    if (unloading != null)
                        yield return unloading;
                }
                yield return DestroyAppRoots();
            }
            finally
            {
                DisposeFixture();
            }
        }

        [UnityTest]
        public IEnumerator WorldSelectionStartsWith25WorldStatesAndReadOnlyHoverFocusPreviews()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return LoadScene(MapPath);
            string initializedSave = File.ReadAllText(WorldPath);
            WorldMapScreen screen = CurrentMapScreen();
            MapDefinition[] maps = RealmAdventureCatalog.Load().Worlds;
            Assert.That(screen.IsWorldSelectionOpen, Is.True);
            Assert.That(screen.IsPlatformerOpen || screen.IsSelectingWorld, Is.False);
            Assert.That(maps, Has.Length.EqualTo(25));
            Assert.That(WorldNodeStatus(maps[0]), Is.EqualTo("CURRENT"));
            Assert.That(WorldNodeStatus(maps[1]), Is.EqualTo("LOCKED"));
            Assert.That(AppRoot.Instance.World.Progress.CurrentMapId, Is.Empty);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(initializedSave));
            EventSystem.current.SetSelectedGameObject(FindButton("WorldNode_" + maps[0].Id).gameObject);
            yield return PressCollectionKey(Key.UpArrow);
            Assert.That(FindText("WorldDescriptionTitle").text, Is.EqualTo(maps[1].DisplayName));
            Assert.That(FindText("WorldDescription").text, Is.EqualTo(AppRoot.Instance.World.GetWorldLockedReason(maps[1])));
            var atlas = SceneComponent<WorldSelectionView>();
            var locked = FindButton("WorldNode_" + maps[1].Id);
            yield return WaitForAtlasNodePointer(locked);
            yield return Hover(locked);
            Assert.That(FindText("WorldDescriptionTitle").text, Is.EqualTo(maps[1].DisplayName));
            Assert.That(FindText("WorldDescription").text, Is.EqualTo(AppRoot.Instance.World.GetWorldLockedReason(maps[1])));
            var tideglass = maps.Single(map => map.Id == "tideglass-coast");
            atlas.FocusRealm(tideglass);
            var tideglassButton = FindButton("WorldNode_" + tideglass.Id);
            yield return WaitForAtlasNodePointer(tideglassButton);
            atlas.Inspect(maps[1]);
            yield return Hover(tideglassButton);
            Assert.That(atlas.InspectedMap, Is.SameAs(tideglass));
            for (int index = 0; index < 5; index++)
            {
                Assert.That(FindImage("WorldMonsterPortrait" + index).sprite, Is.SameAs(tideglass.EncounterPool[index].Front));
                Assert.That(FindImage("WorldMonsterPortrait" + index).color, Is.EqualTo(Color.black));
                Assert.That(FindText("WorldMonsterName" + index).gameObject.activeSelf, Is.False);
            }
            Assert.That(FindButton("WorldSelectionExploreButton", false).interactable, Is.False);
            Vector2 avatar = atlas.AvatarPosition;
            atlas.FocusRealm(maps[1]);
            yield return WaitForAtlasNodePointer(locked);
            yield return Click(locked);
            Assert.That(screen.IsWorldSelectionOpen, Is.True);
            Assert.That(screen.IsSelectingWorld || screen.IsPlatformerOpen, Is.False);
            Assert.That(SceneComponent<WorldSelectionView>().AvatarPosition, Is.EqualTo(avatar));
            Assert.That(FindText("WorldDescription").text, Does.Contain("Verdant Reach"));
            Assert.That(AppRoot.Instance.World.Progress.CurrentMapId, Is.Empty);
            Assert.That(AppRoot.Instance.World.Progress.SeenMonsterIds, Is.Empty);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(initializedSave), "Inspecting or choosing a locked world must not change initialized companion progress.");
        }

        [UnityTest]
        public IEnumerator WorldSelectionKeyboardRevealsTheLastRealmWithoutUnlockingOrSavingIt()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return LoadScene(MapPath);
            string initializedSave = File.ReadAllText(WorldPath);
            MapDefinition[] maps = RealmAdventureCatalog.Load().Worlds;
            WorldSelectionView selection = SceneComponent<WorldSelectionView>();
            Vector2 before = selection.Scroll.content.anchoredPosition;
            EventSystem.current.SetSelectedGameObject(FindButton("WorldNode_" + maps[0].Id).gameObject);
            for (int chapter = 1; chapter < maps.Length; chapter++) yield return PressCollectionKey(Key.UpArrow);
            Assert.That(selection.InspectedMap, Is.SameAs(maps.Last()));
            var last = FindButton("WorldNode_" + maps.Last().Id);
            yield return WaitForAtlasNodePointer(last);
            Assert.That(Vector2.Distance(before, selection.Scroll.content.anchoredPosition), Is.GreaterThan(1f));
            var target = (RectTransform)last.transform;
            Assert.That(selection.Scroll.viewport.rect.Contains(selection.Scroll.viewport.InverseTransformPoint(
                target.TransformPoint(target.rect.center))), Is.True);
            yield return PressCollectionKey(Key.Enter);
            Assert.That(CurrentMapScreen().IsWorldSelectionOpen, Is.True);
            Assert.That(CurrentMapScreen().IsSelectingWorld, Is.False);
            Assert.That(AppRoot.Instance.World.Progress.CurrentMapId, Is.Empty);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(initializedSave));
        }

        [UnityTest]
        public IEnumerator WorldSelectionAnimatesBeforeCommitAndDisableRollsTheAvatarBack()
        {
            yield return LoadScene(MapPath);
            string initializedSave = File.ReadAllText(WorldPath);
            WorldMapScreen screen = CurrentMapScreen();
            WorldSelectionView selection = SceneComponent<WorldSelectionView>();
            MapDefinition first = WorldMaps()[0];
            Vector2 origin = selection.AvatarPosition;
            var firstNode = FindButton("WorldNode_" + first.Id);
            yield return WaitForAtlasNodePointer(firstNode);
            yield return Click(firstNode);
            Assert.That(selection.InspectedMap, Is.SameAs(first));
            Assert.That(screen.IsSelectingWorld, Is.False, "Inspecting an island is read-only.");
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(initializedSave));
            yield return Click(FindButton("WorldSelectionExploreButton"));
            yield return WaitFor(() => screen.IsSelectingWorld && Vector2.Distance(selection.AvatarPosition, origin) > 0.1f,
                "Entering a world must visibly move the character before committing the destination.");
            Assert.That(screen.IsPlatformerOpen, Is.False);
            Assert.That(AppRoot.Instance.World.Progress.CurrentMapId, Is.Empty);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(initializedSave));
            Assert.That(FindButton("WorldNode_" + first.Id, false).IsInteractable(), Is.False);
            Assert.That(FindButton("WorldSelectionExploreButton", false).IsInteractable(), Is.False);
            Assert.That(Resources.FindObjectsOfTypeAll<Button>().Any(button => button.name == "Realm Journal Button" &&
                button.gameObject.scene == SceneManager.GetActiveScene() && button.gameObject.activeInHierarchy), Is.False,
                "The Atlas Journal control is no longer shown during travel.");
            Assert.That(selection.Scroll.enabled, Is.False);
            Assert.That(screen.CanOpenCommerce, Is.False);
            Assert.That(Resources.FindObjectsOfTypeAll<Button>().Any(button => button.gameObject.scene == SceneManager.GetActiveScene() &&
                (button.name == "WorldSelectionHomeButton" || button.name == "WorldSelectionCompanionsButton") && button.gameObject.activeInHierarchy), Is.False,
                "Retired footer scaffolding is not a visible travel control.");
            screen.GoHome(); screen.OpenCodex();
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(MapPath));
            Assert.That(screen.IsSelectingWorld, Is.True); Assert.That(screen.IsModalOpen, Is.False);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(initializedSave));
            screen.enabled = false;
            yield return null;
            Assert.That(screen.IsSelectingWorld, Is.False);
            Assert.That(Vector2.Distance(selection.AvatarPosition, origin), Is.LessThan(0.01f));
            Assert.That(AppRoot.Instance.World.Progress.CurrentMapId, Is.Empty);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(initializedSave));
            screen.enabled = true;
            yield return null;
            yield return EnterWorld(first.Id);
            Assert.That(new WorldSession(WorldPath).Progress.CurrentMapId, Is.EqualTo(first.Id));
            Assert.That(AppRoot.Instance.World.GetCurrentNode(first).Id, Is.EqualTo("arrival"));
            Assert.That(AppRoot.Instance.World.Progress.CompletedNodes.All(id => id == first.Id + "/arrival"), Is.True,
                "The course spawn may trigger its arrival stop, but must not complete any later location.");
        }

        [UnityTest]
        public IEnumerator GuardianVictoryUnlocksTheNextAuthoredWorldAndPreservesTheRevisitedCheckpoint()
        {
            // This fixture proves native unlock/revisit behavior, not a level-one boss balance claim.
            const int veteranLevel = 40;
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + MonsterGrowth.ExperienceForLevel(veteranLevel) + "}]}");
            yield return OpenMap(legacyRoute: true);
            MapDefinition grass = CurrentMapScreen().CurrentMap;
            MapDefinition next = WorldMaps().Single(map => map.Id == "terra-crown-badlands");
            Assert.That(AppRoot.Instance.World.IsWorldUnlocked(next), Is.False);
            MapNodeDefinition guardian = grass.Nodes.Single(node => node.Id == grass.GuardianChallengeNodeId);
            yield return CompleteVerdantHuntFixture(grass);
            Assert.That(AppRoot.Instance.World.IsWorldUnlocked(next), Is.False, "The hunt still requires the Guardian victory.");
            yield return ReachCourseLocation(guardian);
            yield return EnterPilotBattle(guardian);
            Assert.That(CurrentBattleScreen().State.PlayerLevel, Is.EqualTo(veteranLevel));
            Assert.That(CurrentBattleScreen().State.EnemyLevel, Is.EqualTo(guardian.Level));
            yield return WinCurrentBattle();
            yield return FinishResultProgression();
            Assert.That(FindButton("BattleReturnButton").interactable, Is.True);
            Assert.That(AppRoot.Instance.World.IsWorldCompleted(grass), Is.True);
            Assert.That(AppRoot.Instance.World.IsWorldUnlocked(next), Is.True);
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            if (CurrentMapScreen().IsWorldUnlockOpen)
            {
                yield return Click(FindButton("WorldUnlockSkipButton"));
                yield return null;
            }
            Assert.That(CurrentMapScreen().IsPlatformerOpen, Is.True);
            yield return OpenJourneyWorldSelection();
            Assert.That(CurrentMapScreen().CanEnterPlatformerWorld(next), Is.True);
            yield return EnterWorld(next.Id);
            var nextCourse = ActiveCampaignCourse();
            AssertCampaignCourseBindings(nextCourse, next);
            var saved = new WorldSession(WorldPath);
            Assert.That(saved.Progress.CurrentMapId, Is.EqualTo(next.Id));
            Assert.That(saved.GetCurrentNode(next).Id, Is.EqualTo("arrival"));
            Assert.That(saved.IsWorldUnlocked(next), Is.True);
            yield return ChooseCampaignDestination(nextCourse, "Adventure");
            yield return EnterWorld(grass.Id);
            var returned = ActiveCampaignCourse();
            var motor = returned.GetComponentInChildren<PlatformerMotor>();
            yield return WaitFor(() => motor.Grounded, "The revisited guardian checkpoint must settle on the Verdant course.");
            Assert.That(Vector2.Distance(CampaignPlayerBody(motor).position, CampaignCheckpoint(returned, grass.Id, guardian.Id)), Is.LessThan(.2f));
            Assert.That(AppRoot.Instance.World.GetCurrentNode(CurrentMapScreen().CurrentMap).Id, Is.EqualTo(guardian.Id));
            Assert.That(CurrentMapScreen().IsModalOpen, Is.False);
            saved = new WorldSession(WorldPath);
            Assert.That(saved.Progress.HasCompleted(grass.Id, guardian.Id), Is.True);
            Assert.That(saved.Progress.HasGameplayEncounterVictory(grass.Id, guardian.Id), Is.True);
            Assert.That(saved.IsWorldCompleted(grass), Is.True);
            Assert.That(saved.GetCurrentNode(next).Id, Is.EqualTo("arrival"));
        }

        [UnityTest]
        public IEnumerator ReturningFromBattleRestoresTheExactLiveCoursePosition()
        {
            int initialExperience = MonsterGrowth.ExperienceForLevel(40);
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + initialExperience + "}]}");
            yield return OpenMap();
            MapDefinition map = CurrentMapScreen().CurrentMap;
            MapNodeDefinition wild = PilotNode(map, "gameplay-wild-002", NodeTrigger.Wild);
            yield return ReachCourseLocation(wild);
            var body = SceneComponent<PlatformerMotor>().GetComponent<Rigidbody2D>();
            body.position += new Vector2(.35f, 0f);
            body.linearVelocity = Vector2.zero;
            float expectedX = body.position.x;
            yield return FinishStorySection();
            yield return WaitForScene(BattlePath);
            yield return WinCurrentBattle();
            yield return FinishResultProgression();
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            yield return WaitFor(() => CurrentMapScreen().IsPlatformerOpen, "The course must reopen after battle.");
            var returned = SceneComponent<PlatformerMotor>().GetComponent<Rigidbody2D>();
            Assert.That(returned.position.x, Is.EqualTo(expectedX).Within(.05f), "Return to the live battle-entry position, not the authored checkpoint.");
        }

        [UnityTest]
        public IEnumerator ActualBattleDiscoversItsSpeciesAfterRetreatAndSelectorReload()
        {
            yield return OpenMap();
            MapDefinition map = CurrentMapScreen().CurrentMap;
            MapNodeDefinition wild = PilotNode(map, "gameplay-wild-002", NodeTrigger.Wild);
            var seen = new HashSet<string>(AppRoot.Instance.World.Progress.SeenMonsterIds);
            yield return ReachCourseLocation(wild);
            seen.Add(AppRoot.Instance.World.Encounter.Enemy.Id);
            Assert.That(CurrentMapScreen().IsModalOpen, Is.True);
            Assert.That(new WorldSession(WorldPath).Progress.SeenMonsterIds, Is.EquivalentTo(seen),
                "Showing the actual creature in the map invitation must save its discovery.");
            string afterPresentation = File.ReadAllText(WorldPath);
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(afterPresentation));
            Assert.That(AppRoot.Instance.World.Progress.SeenMonsterIds, Is.EquivalentTo(seen),
                "The timed presentation preserves discovery without completing the encounter.");
            string encountered = AppRoot.Instance.World.Encounter.Enemy.Id;
            seen.Add(encountered);
            Assert.That(seen.Count, Is.InRange(1, 5), "Field sightings and encounters discover the local pool without capturing it.");
            Assert.That(new WorldSession(WorldPath).Progress.SeenMonsterIds, Is.EquivalentTo(seen));
            yield return FinishStorySection();
            yield return WaitForScene(BattlePath);
            Assert.That(new WorldSession(WorldPath).Progress.HasSeenMonster(encountered), Is.True);
            Assert.That(AppRoot.Instance.World.Progress.CapturedMonsterIds, Is.Empty);
            yield return WaitForBattleAction();
            yield return ConfirmBattleRetreat();
            yield return WaitForBattleAction();
            Assert.That(CurrentBattleScreen().State.IsOver, Is.True,
                "The native retreat must commit before Return becomes available. " + AppRoot.Instance.World.LastError);
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath, loadingOverlayTimeout: 60f);
            if (CurrentMapScreen().IsWorldUnlockOpen)
            {
                yield return Click(FindButton("WorldUnlockSkipButton"));
                yield return null;
            }
            Assert.That(CurrentMapScreen().IsPlatformerOpen, Is.True);
            yield return OpenJourneyWorldSelection();
            var returnedSeen = new HashSet<string>(new WorldSession(WorldPath).Progress.SeenMonsterIds);
            Assert.That(seen.All(returnedSeen.Contains), Is.True,
                "Returning to exploration must preserve every earlier sighting.");
            Assert.That(returnedSeen.Except(seen).All(id => map.EncounterPool.Any(monster => monster.Id == id)), Is.True,
                "The reopened field may add actual native sightings, never unrelated species.");
            Assert.That(AppRoot.Instance.World.Progress.SeenMonsterIds, Is.EquivalentTo(returnedSeen));
            TestContext.WriteLine("DISCOVERY_RETURN before=" + string.Join(",", seen) + " after=" + string.Join(",", returnedSeen));
            seen = returnedSeen;
            AssertAtlasDiscovery();
            Assert.That(AppRoot.Instance.World.Progress.HasCompleted(map.Id, wild.Id), Is.False);
            yield return DestroyAppRoots();
            yield return LoadScene(MapPath);
            Assert.That(CurrentMapScreen().IsWorldSelectionOpen, Is.True);
            Assert.That(AppRoot.Instance.World.Progress.SeenMonsterIds, Is.EquivalentTo(seen));
            AssertAtlasDiscovery();
            Assert.That(AppRoot.Instance.World.Progress.CapturedMonsterIds, Is.Empty);

            void AssertAtlasDiscovery()
            {
                var families = map.EncounterPool.Where(monster => !monster.IsRetired && monster.Kind == MonsterKind.Wild)
                    .GroupBy(monster => monster.Id).Select(group => group.First()).ToArray();
                for (int index = 0; index < families.Length; index++)
                {
                    MonsterDefinition monster = families[index];
                    bool discovered = seen.Contains(monster.Id);
                    Assert.That(FindImage("WorldMonsterPortrait" + index).color, Is.EqualTo(discovered ? Color.white : Color.black));
                    var name = FindText("WorldMonsterName" + index);
                    Assert.That(name.text, Is.EqualTo(discovered ? monster.DisplayName : string.Empty));
                    Assert.That(name.gameObject.activeSelf, Is.EqualTo(discovered));
                }
                Assert.That(FindText("World Discovery Count").text,
                    Does.Contain("Families " + families.Count(monster => seen.Contains(monster.Id)) + "/" + families.Length));
            }
        }

        [UnityTest]
        public IEnumerator TrailGuideAndWildEncounterReturnToTheSameSavedCourse()
        {
            yield return OpenMap();
            var root = AppRoot.Instance;
            var map = CurrentMapScreen().CurrentMap;
            var guide = PilotNode(map, "gameplay-guide-001", NodeTrigger.Npc);
            var wild = PilotNode(map, GameBalance.Current.OpeningEnemyNodeId, NodeTrigger.Wild);
            var world = root.World;
            Assert.That(world.Progress.HasGameplayObjective(map.Id, "trail-guide"), Is.False);
            int coins = world.Progress.Coins;

            yield return WalkToPilotActorAndTap(map, guide);
            yield return WaitFor(() => SceneComponent<StoryDialogueView>().IsOpen, "The Trail Guide speaks.");
            Assert.That(CurrentMapScreen().PendingNode, Is.SameAs(guide));
            yield return FinishStorySection();
            yield return WaitFor(() => !CurrentMapScreen().IsModalOpen, "The course resumes after the Guide stops speaking.");
            var guideSave = new WorldSession(WorldPath).Progress;
            Assert.That(guideSave.GetCurrentNodeId(map.Id), Is.EqualTo(guide.Id));
            Assert.That(guideSave.HasGameplayDiscovery(map.Id, guide.Id), Is.True);
            Assert.That(guideSave.HasGameplayObjective(map.Id, "trail-guide"), Is.True);
            Assert.That(guideSave.Coins, Is.EqualTo(coins));
            Assert.That(world.GetQuestObjective(), Is.EqualTo("Win a wild battle."));

            yield return ReachCourseLocation(wild);
            var encounter = world.Encounter;
            Assert.That(encounter.Node, Is.SameAs(wild));
            Assert.That(encounter.Map, Is.SameAs(map));
            Assert.That(encounter.Enemy, Is.SameAs(wild.FixedMonster));
            yield return EnterPilotBattle(wild);
            Assert.That(CurrentBattleScreen().State, Is.Not.Null);
            Assert.That(world.Encounter, Is.SameAs(encounter));
            Assert.That(FindImage("Enemy Front Art").sprite, Is.SameAs(encounter.Enemy.GetFrontForStage(encounter.Stage)));
            Assert.That(FindImage("Player Back Art").sprite, Is.Not.Null);
            Assert.That(FindImage("Battle Environment").sprite, Is.SameAs(map.BattleArt));

            yield return WaitForBattleAction();
            yield return ConfirmBattleRetreat();
            yield return WaitForBattleAction();
            Assert.That(CurrentBattleScreen().State.IsOver, Is.True);
            Assert.That(CurrentBattleScreen().State.Victory, Is.False);
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath, loadingOverlayTimeout: 60f);
            Assert.That(AppRoot.Instance, Is.SameAs(root));
            Assert.That(CurrentMapScreen().CurrentMap.Id, Is.EqualTo(map.Id));
            Assert.That(CurrentMapScreen().IsPlatformerOpen, Is.True);
            Assert.That(CurrentMapScreen().IsModalOpen, Is.False);
            Assert.That(world.Encounter, Is.Null);
            var returned = new WorldSession(WorldPath).Progress;
            Assert.That(returned.GetCurrentNodeId(map.Id), Is.EqualTo(wild.Id));
            Assert.That(returned.HasGameplayEncounterVictory(map.Id, wild.Id), Is.False);
            Assert.That(returned.Coins, Is.EqualTo(coins));
        }

        [UnityTest]
        public IEnumerator PointerSkillsDefeatTrainerAndSaveCompletionWithoutAllowingCapture()
        {
            // Train a legal veteran so this interaction test exercises two turns and a saved victory.
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" +
                MonsterGrowth.ExperienceForLevel(15) + "}],\"statAllocations\":[{\"monsterId\":\"flampio\",\"defence\":14}]}");
            yield return OpenMap();
            MapDefinition map = CurrentMapScreen().CurrentMap;
            MapNodeDefinition trainer = PilotNode(map, "gameplay-trainer-001", NodeTrigger.Trainer);
            yield return OpenFixtureBattle(map, trainer, requireRegisteredCourse: true);
            BattleState state = CurrentBattleScreen().State;
            Assert.That(state, Is.Not.Null);
            Assert.That(state.Skills.Count, Is.GreaterThanOrEqualTo(2), "The fixture must unlock both moves it exercises.");
            var captureItems=CommerceCatalog.Load().Items.Where(item=>item.IsPrism).ToArray();
            var captureStock=captureItems.Select(item=>AppRoot.Instance.World.Progress.GetItemCount(item.Id)).ToArray();
            int captureTurn=state.TurnNumber;
            int initialPlayerHp = state.PlayerHp;
            int initialEnemyHp = state.EnemyHp;
            yield return Click(FindButton("BattleItemsButton"));
            var trainerDrawer=SceneComponent<BattleItemView>();
            var trainerPrism=ActiveCommerceButton("BattleItem_"+captureItems[0].Id);
            CommerceUi.Reveal(trainerDrawer.GetComponentsInChildren<ScrollRect>().Single(s=>s.name=="Battle Item Products"),trainerPrism.gameObject);
            yield return null;
            yield return Click(trainerPrism);
            Assert.That(state.ItemUseError(captureItems[0]),Does.Contain("trainer"));
            Assert.That(FindButton("Use Battle Item",false).gameObject.activeInHierarchy,Is.False);
            yield return Click(ActiveCommerceButton("Close Battle Items"));
            Assert.That(state.PlayerHp, Is.EqualTo(initialPlayerHp));
            Assert.That(state.EnemyHp, Is.EqualTo(initialEnemyHp));
            Assert.That(state.Captured, Is.False);
            Assert.That(SceneComponent<BattleItemView>().IsOpen,Is.False);
            Assert.That(captureItems.Select(item=>AppRoot.Instance.World.Progress.GetItemCount(item.Id)),Is.EqualTo(captureStock));
            Assert.That(state.TurnNumber,Is.EqualTo(captureTurn));

            yield return Click(FindButton("BattleMoveButton0"));
            yield return WaitForBattleAction();
            Assert.That(state.LastPlayerSkill?.Id, Is.EqualTo("fire-cinder-brand"));
            var enemyHealth = FindObject("Enemy Health Panel").GetComponent<MonsterHealthPanel>();
            var playerHealth = FindObject("Player Health Panel").GetComponent<MonsterHealthPanel>();
            yield return WaitFor(() => Mathf.Abs(enemyHealth.HealthFill.fillAmount - state.EnemyHp / (float)state.EnemyMaxHp) < .001f &&
                Mathf.Abs(playerHealth.HealthFill.fillAmount - state.PlayerHp / (float)state.PlayerMaxHp) < .001f,
                "Both shared health panels must show the resolved trainer turn.");
            Assert.That(enemyHealth.HealthLabel.text, Is.EqualTo($"{state.EnemyHp}/{state.EnemyMaxHp} HP"));
            Assert.That(playerHealth.HealthLabel.text, Is.EqualTo($"{state.PlayerHp}/{state.PlayerMaxHp} HP"));
            Assert.That(state.IsOver, Is.False, "The sample trainer should survive one attack.");
            int afterAttack = state.EnemyHp;
            Assert.That(SceneComponent<BattleSkillPanel>().IsOpen,Is.True);
            Assert.That(state.EnemyHp, Is.EqualTo(afterAttack), "Browsing skills must not consume a turn.");
            int secondMoveUses = state.GetSkillUses(1);
            yield return Click(FindButton("BattleMoveButton1"));
            yield return WaitForBattleAction();
            Assert.That(state.LastPlayerSkill?.Id, Is.EqualTo("air-featherfan-flurry"));
            Assert.That(state.GetSkillUses(1), Is.EqualTo(secondMoveUses - 1));

            yield return WinCurrentBattle(state);
            Assert.That(state.IsOver, Is.True);
            Assert.That(state.Victory, Is.True, "The sample trainer must be beatable by the saved starter.");
            Assert.That(state.Captured, Is.False);
            yield return FinishResultProgression();
            Assert.That(FindButton("BattleReturnButton").interactable, Is.True);
            WorldProgress saved = new WorldSession(WorldPath).Progress;
            Assert.That(saved.HasCompleted(map.Id, trainer.Id), Is.True);
            Assert.That(saved.CapturedMonsterIds, Is.Empty);
            Assert.That(AppRoot.Instance.World.Encounter, Is.Null);
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            if (CurrentMapScreen().IsWorldUnlockOpen)
            {
                yield return Click(FindButton("WorldUnlockSkipButton"));
                yield return null;
            }
            Assert.That(CurrentMapScreen().CurrentMap.Id, Is.EqualTo(map.Id));
        }

        [UnityTest]
        public IEnumerator PointerWildCaptureEitherSavesTheSpeciesOrRetaliatesBeforeRetreat()
        {
            yield return OpenWildBattle(MapElement.Grass);
            WorldSession world=AppRoot.Instance.World;EncounterContext encounter=world.Encounter;
            string mapId=encounter.Map.Id,nodeId=encounter.Node.Id,enemyId=encounter.Enemy.Id;
            BattleState state=CurrentBattleScreen().State;var catalog=CommerceCatalog.Load();
            var prism=catalog.Items.First(item=>item.IsPrism&&world.Progress.GetItemCount(item.Id)>0);
            int quantity=world.Progress.GetItemCount(prism.Id),turn=state.TurnNumber,enemyHp=state.EnemyHp;
            Assert.That(CurrentBattleScreen().PrismCaptureChance(prism),Is.GreaterThan(0));
            yield return Click(FindButton("BattleItemsButton"));
            var drawer=SceneComponent<BattleItemView>();
            CommerceUi.Reveal(drawer.GetComponentsInChildren<ScrollRect>().Single(s=>s.name=="Battle Item Products"),ActiveCommerceButton("BattleItem_"+prism.Id).gameObject);yield return null;
            yield return Click(ActiveCommerceButton("BattleItem_"+prism.Id));
            Assert.That(SceneComponent<BattleItemView>().GetComponentsInChildren<Text>().Any(t=>t.text.Contains("% capture chance")),Is.True);
            yield return Click(ActiveCommerceButton("Use Battle Item"));
            yield return WaitFor(() => world.Progress.GetItemCount(prism.Id) == quantity - 1,
                "A Prism click must commit exactly one item use. " + world.LastError);
            var screen = CurrentBattleScreen();
            yield return WaitFor(() => state.Captured ? screen.CaptureResultVisible :
                    state.IsOver ? screen.ResultPanelVisible : screen.AwaitingPlayerChoice,
                "The Prism presentation must reach the capture card, battle result or next choice.", 45f);
            Assert.That(state.TurnNumber,Is.EqualTo(turn+1));Assert.That(world.Progress.GetItemCount(prism.Id),Is.EqualTo(quantity-1));
            Assert.That(new WorldSession(WorldPath).Progress.GetItemCount(prism.Id),Is.EqualTo(quantity-1));
            Assert.That(FindText("BattleMessage").text,Is.EqualTo(state.LastMessage));Assert.That(state.LastMessage,Is.Not.Empty);
            Assert.That(state.EnemyHp,Is.EqualTo(enemyHp),"A Prism attempt does not damage the wild monster.");
            bool captured=state.Captured;
            yield return UiAuditRecorder.Capture(captured?"realm-prism-attempt-success":"realm-prism-attempt-failure");
            if(captured)
            {
                Assert.That(state.Victory&&state.IsOver,Is.True);var saved=new WorldSession(WorldPath).Progress;
                Assert.That(saved.CapturedMonsterIds,Does.Contain(enemyId));Assert.That(saved.HasCompleted(mapId,nodeId),Is.True);
            }
            else
            {
                Assert.That(state.LastEnemyActed,Is.True);Assert.That(world.Progress.HasCompleted(mapId,nodeId),Is.False);
                if(!state.IsOver)
                {
                    int hp=state.PlayerHp,remainingEnemyHp=state.EnemyHp,savedTurn=state.TurnNumber;
                    yield return DestroyAppRoots();yield return SceneManager.LoadSceneAsync(MapPath);yield return WaitForScene(BattlePath);
                    world=AppRoot.Instance.World;state=CurrentBattleScreen().State;
                    Assert.That(state.PlayerHp,Is.EqualTo(hp));Assert.That(state.EnemyHp,Is.EqualTo(remainingEnemyHp));Assert.That(state.TurnNumber,Is.EqualTo(savedTurn));
                    Assert.That(world.Progress.GetItemCount(prism.Id),Is.EqualTo(quantity-1));Assert.That(world.Encounter.Node.Id,Is.EqualTo(nodeId));
                    yield return ConfirmBattleRetreat();yield return WaitForBattleAction();
                }
            }
            if(captured)
            {
                yield return WaitForScene(MapPath);yield return DestroyAppRoots();yield return LoadScene(HomePath);
                yield return AssertCapturedCompanionInHome(enemyId);
                Assert.That(AppRoot.Instance.World.Progress.GetItemCount(prism.Id),Is.EqualTo(quantity-1));
            }
            else
            {
                yield return ReturnFromBattle();
                yield return WaitForScene(state.PlayerHp<=0?HomePath:MapPath);
                Assert.That(AppRoot.Instance.World.Encounter,Is.Null);Assert.That(AppRoot.Instance.World.Progress.GetItemCount(prism.Id),Is.EqualTo(quantity-1));
            }
        }

        [UnityTest]
        public IEnumerator DirectBattleWithoutAnEncounterOffersPointerReturnToTheMap()
        {
            yield return LoadScene(BattlePath);
            Assert.That(CurrentBattleScreen().State, Is.Null);
            Assert.That(FindObject("Battle Result Content").activeInHierarchy, Is.True);
            Assert.That(FindText("BattleMessage").text, Does.Contain("No encounter"));
            Assert.That(AppRoot.Instance.World.Encounter, Is.Null);

            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            if (CurrentMapScreen().IsWorldUnlockOpen)
            {
                yield return Click(FindButton("WorldUnlockSkipButton"));
                yield return null;
            }
            Assert.That(CurrentMapScreen().CurrentMap, Is.Not.Null);
            Assert.That(CurrentMapScreen().IsModalOpen, Is.False);
            Assert.That(AppRoot.Instance.World.Encounter, Is.Null);
        }

        [UnityTest]
        public IEnumerator EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesGrass() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Grass);

        [UnityTest]
        public IEnumerator EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesWater() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Water);

        [UnityTest] public IEnumerator BattleStageGroundingFire() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Fire);
        [UnityTest] public IEnumerator BattleStageGroundingAir() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Air);
        [UnityTest] public IEnumerator BattleStageGroundingElectric() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Electric);
        [UnityTest] public IEnumerator BattleStageGroundingIce() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Ice);
        [UnityTest] public IEnumerator BattleStageGroundingLight() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Light);
        [UnityTest] public IEnumerator BattleStageGroundingDark() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Dark);
        [UnityTest] public IEnumerator BattleStageGroundingPoison() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Poison);
        [UnityTest] public IEnumerator BattleStageGroundingPsychic() => EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement.Psychic);

        private IEnumerator EveryBattleStageKeepsBothCompanionsGroundedAcrossDisplayShapesFor(MapElement element)
        {
            yield return OpenWildBattle(element);
            MapDefinition map = AppRoot.Instance.World.Encounter.Map;
            Image environment = FindImage("Battle Stage Environment");
            Image painting = FindImage("Battle Environment");
            Assert.That(environment.enabled,Is.False);Assert.That(painting.enabled,Is.True);
            RectTransform content = FindComponent<RectTransform>("Battle Arena");
            Image enemy = FindImage("Enemy Front Art");
            Image player = FindImage("Player Back Art");
            RectTransform enemyShadow = FindComponent<RectTransform>("Enemy Contact Shadow");
            RectTransform playerShadow = FindComponent<RectTransform>("Player Contact Shadow");
            Assert.That(environment.sprite, Is.SameAs(map.BattleArt));
            foreach (RectTransform rect in new[]
                     { environment.rectTransform, enemy.rectTransform, player.rectTransform, enemyShadow, playerShadow })
                Assert.That(rect.parent, Is.SameAs(content),
                    "The arena geometry, companions and contact shadows share the portrait composition.");
            Assert.That(enemyShadow.GetSiblingIndex(), Is.LessThan(enemy.transform.GetSiblingIndex()));
            Assert.That(playerShadow.GetSiblingIndex(), Is.LessThan(player.transform.GetSiblingIndex()));
            AssertBattleContacts(enemy, player, enemyShadow, playerShadow);
            Vector2 enemyGround = GroundPointInStage(environment, enemy.rectTransform);
            Vector2 playerGround = GroundPointInStage(environment, player.rectTransform);
            Assert.That(enemyGround.y, Is.GreaterThan(playerGround.y),
                "The opponent must stand farther into the arena than the player's companion.");
            Assert.That(environment.rectTransform.rect.Contains(
                environment.rectTransform.InverseTransformPoint(enemy.transform.position)), Is.True);
            Assert.That(environment.rectTransform.rect.Contains(
                environment.rectTransform.InverseTransformPoint(player.transform.position)), Is.True);

            float idleDeadline = Time.realtimeSinceStartup + 0.65f;
            while (Time.realtimeSinceStartup < idleDeadline)
            {
                yield return null;
                AssertBattleContacts(enemy, player, enemyShadow, playerShadow);
                AssertGroundPoint(environment, enemy.rectTransform, enemyGround);
                AssertGroundPoint(environment, player.rectTransform, playerGround);
            }

            Canvas canvas = environment.GetComponentInParent<Canvas>();
            Camera camera = canvas.worldCamera;
            Assert.That(camera, Is.Not.Null, "The authored battle must use its portrait camera.");
            RenderTexture previousTarget = camera.targetTexture;
            float previousAspect = camera.aspect;
            var targets = new List<RenderTexture>();
            try
            {
                foreach (Vector2Int size in new[]
                         { new Vector2Int(360, 640), new Vector2Int(360, 800),
                             new Vector2Int(768, 1024), new Vector2Int(960, 540) })
                {
                    var target = new RenderTexture(size.x, size.y, 24);
                    targets.Add(target);
                    target.Create();
                    camera.targetTexture = target;
                    camera.aspect = (float)size.x / size.y;
                    yield return null;
                    canvas.GetComponent<PortraitFrame>().ApplyLayout();
                    Canvas.ForceUpdateCanvases();
                    yield return null;
                    AssertBattleContacts(enemy, player, enemyShadow, playerShadow, atRest: true);
                    AssertArenaMeshCoverage(CaptureRenderedGraphic(painting), painting);
                }
            }
            finally
            {
                camera.targetTexture = previousTarget;
                camera.aspect = previousAspect;
                canvas.GetComponent<PortraitFrame>().ApplyLayout();
                Canvas.ForceUpdateCanvases();
                foreach (RenderTexture target in targets)
                {
                    target.Release();
                    Object.Destroy(target);
                }
            }
        }

        [UnityTest]
        public IEnumerator BattleStrikesMoveContactShadowsAndDisablingRestoresTheGroundedPose()
        {
            yield return OpenAuthoredSkillBattle("duskmink", "dark-moonclaw-rend", 100,
                encounterNodeId: "gameplay-wild-002", encounterWorldId: "eclipse-eternum", battleSeed: 7);
            yield return WaitForBattleAction();
            BattleScreen screen = CurrentBattleScreen();
            BattleState state = screen.State;
            Image enemy = FindImage("Enemy Front Art");
            Image player = FindImage("Player Back Art");
            RectTransform enemyShadow = FindComponent<RectTransform>("Enemy Contact Shadow");
            RectTransform playerShadow = FindComponent<RectTransform>("Player Contact Shadow");
            Vector2 enemyOrigin = enemy.rectTransform.anchoredPosition;
            Vector2 playerOrigin = player.rectTransform.anchoredPosition;
            int initialEnemyHp = state.EnemyHp;
            bool sawPlayerStrike = false;
            bool sawEnemyStrike = false;

            yield return Click(FindButton("BattleMoveButton0"));
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!FindButton("BattleMoveButton0", false).interactable &&
                   Time.realtimeSinceStartup < deadline)
            {
                AssertBattleContacts(enemy, player, enemyShadow, playerShadow, airborne: true);
                sawPlayerStrike |= Vector2.Distance(player.rectTransform.anchoredPosition, playerOrigin) > 1f;
                sawEnemyStrike |= Vector2.Distance(enemy.rectTransform.anchoredPosition, enemyOrigin) > 1f;
                yield return null;
            }
            yield return WaitForBattleAction();
            Assert.That(state.LastPlayerDamage, Is.GreaterThan(0), "The pointer action must execute the live strike even when the enemy heals on its response.");
            Assert.That(state.EnemyHpAfterPlayerAction, Is.LessThan(initialEnemyHp));
            Assert.That(state.IsOver, Is.False, "The fixture encounter must permit an interrupted second action.");
            Assert.That(sawPlayerStrike, Is.True, "The player's contact point must move during its strike.");
            Assert.That(sawEnemyStrike, Is.True, "The opponent's contact point must move during retaliation.");
            AssertBattleOrigins(enemy, player, enemyShadow, playerShadow, enemyOrigin, playerOrigin);

            yield return Click(FindButton("BattleMoveButton0"));
            yield return WaitFor(() => Vector2.Distance(player.rectTransform.anchoredPosition, playerOrigin) > 1f,
                "The second strike must be in motion before the battle view is disabled.");
            AssertBattleContacts(enemy, player, enemyShadow, playerShadow, airborne: true);
            screen.enabled = false;
            yield return null;
            AssertBattleOrigins(enemy, player, enemyShadow, playerShadow, enemyOrigin, playerOrigin, true);
            yield return null;
            AssertBattleOrigins(enemy, player, enemyShadow, playerShadow, enemyOrigin, playerOrigin, true);
            screen.enabled = true;
            yield return null;
            Assert.That(FindButton("BattleMoveButton0", false).interactable, Is.True,
                "Reenabling the battle must release the cancelled animation and restore the action controls.");
            AssertBattleOrigins(enemy, player, enemyShadow, playerShadow, enemyOrigin, playerOrigin);
        }

        [UnityTest]
        public IEnumerator BattleAtmosphereMovesNativeMeshesAndKeepsThePaintedFootingStillGrass() => BattleAtmosphereMovesNativeMeshesAndKeepsThePaintedFootingStillFor(MapElement.Grass);

        [UnityTest]
        public IEnumerator BattleAtmosphereMovesNativeMeshesAndKeepsThePaintedFootingStillWater() => BattleAtmosphereMovesNativeMeshesAndKeepsThePaintedFootingStillFor(MapElement.Water);

        private IEnumerator BattleAtmosphereMovesNativeMeshesAndKeepsThePaintedFootingStillFor(MapElement element)
        {
            yield return OpenParallaxBattle(element);
            BattleEnvironmentMotion motion = SceneComponent<BattleEnvironmentMotion>();
            Image environment = FindImage("Battle Environment");
            BattleBackdropMesh backdrop = environment.GetComponent<BattleBackdropMesh>();
            Image[] paintings = ScenePaintingOverlays();
            var planes = paintings.Select(painting => painting.GetComponent<BattleBackdropMesh>()).ToArray();
            Image enemy = FindImage("Enemy Front Art");
            Image player = FindImage("Player Back Art");
            RectTransform enemyShadow = FindComponent<RectTransform>("Enemy Contact Shadow");
            RectTransform playerShadow = FindComponent<RectTransform>("Player Contact Shadow");
            BattleAtmosphereGraphic[] layers = SceneAtmosphereLayers();
            Assert.That(backdrop, Is.Not.Null, "The authored arena must render its static ground plane.");
            Assert.That(backdrop.Depth, Is.EqualTo(BattleBackdropMesh.Plane.Battlefield));
            Assert.That(planes.Select(plane => plane.Depth), Is.EqualTo(new[] { BattleBackdropMesh.Plane.Background,
                BattleBackdropMesh.Plane.Midground, BattleBackdropMesh.Plane.Foreground }));
            Assert.That(environment.sprite, Is.SameAs(AppRoot.Instance.World.Encounter.Map.BattleArt));
            AssertPaintingSprites(environment.sprite, paintings);
            Assert.That(motion.Element, Is.EqualTo(element));
            Assert.That(layers, Has.Length.EqualTo(2));
            Assert.That(layers.Select(layer => layer.Foreground), Is.EquivalentTo(new[] { false, true }));
            foreach (BattleAtmosphereGraphic layer in layers)
            {
                Assert.That(layer.Element, Is.EqualTo(element));
                Assert.That(layer.raycastTarget, Is.False);
                Assert.That(layer.transform.parent, Is.SameAs(player.transform.parent));
                if (layer.Foreground)
                    Assert.That(layer.transform.GetSiblingIndex(), Is.GreaterThan(player.transform.GetSiblingIndex()));
                else
                    Assert.That(layer.transform.GetSiblingIndex(), Is.LessThan(enemy.transform.GetSiblingIndex()));
                Assert.That(layer.canvasRenderer.absoluteDepth,
                    Is.LessThan(FindButton("BattleMoveButton0").GetComponent<Image>().canvasRenderer.absoluteDepth),
                    "Ambient geometry must stay beneath the battle controls.");
            }
            Assert.That(environment.raycastTarget, Is.False);
            Vector2 enemyOrigin = enemy.rectTransform.anchoredPosition;
            Vector2 playerOrigin = player.rectTransform.anchoredPosition;
            Vector2 enemyShadowOrigin = enemyShadow.anchoredPosition;
            Vector2 playerShadowOrigin = playerShadow.anchoredPosition;
            Vector2 enemyPoint = environment.rectTransform.InverseTransformPoint(enemy.transform.position);
            Vector2 playerPoint = environment.rectTransform.InverseTransformPoint(player.transform.position);

            yield return WaitFor(() => motion.IsAnimating && motion.Phase > 0.05f,
                "A live encounter should start its own ambient clock.");
            var liveBefore = paintings.Select(CaptureRenderedGraphic).ToArray();
            float phaseBefore = motion.Phase;
            yield return WaitFor(() => motion.Phase > phaseBefore + 0.16f,
                "The live ambient clock must advance without a preview call.");
            var liveAfter = paintings.Select(CaptureRenderedGraphic).ToArray();
            Assert.That(liveBefore.Where((mesh, index) => MaximumUvChange(mesh, liveAfter[index]) > 0f), Is.Not.Empty,
                "A live encounter must advance the texture on its rendered parallax planes.");
            AssertSteadyFooting();

            // Stop the automatic clock so two authored samples compare exactly the same rendered surface.
            motion.enabled = false;
            RenderedGraphicSnapshot still = CaptureRenderedGraphic(environment);
            AssertArenaMeshCoverage(still, environment);
            Vector2 stillEnemyUv = RenderedUvAt(still, enemyPoint);
            Vector2 stillPlayerUv = RenderedUvAt(still, playerPoint);
            motion.PreviewAt(1.25f);
            RenderedGraphicSnapshot early = CaptureRenderedGraphic(environment);
            var earlyPaintings = paintings.Select(CaptureRenderedGraphic).ToArray();
            Vector2[] samples = (from x in Enumerable.Range(1, 9) from y in Enumerable.Range(1, 9)
                select new Vector2(x * .1f, y * .1f)).ToArray();
            var profileCoordinates = planes.Select(plane => samples.Select(plane.ProjectPaintingPoint).ToArray()).ToArray();
            var earlyProfile = planes.Select((plane, index) => profileCoordinates[index].Select(plane.GetSampleUv).ToArray()).ToArray();
            RenderedGraphicSnapshot[] earlyLayers = layers.Select(CaptureRenderedGraphic).ToArray();
            motion.PreviewAt(8.5f);
            RenderedGraphicSnapshot late = CaptureRenderedGraphic(environment);
            var latePaintings = paintings.Select(CaptureRenderedGraphic).ToArray();
            RenderedGraphicSnapshot[] lateLayers = layers.Select(CaptureRenderedGraphic).ToArray();
            float previousTravel = 0f;
            for (int i = 0; i < paintings.Length; i++)
            {
                float travel = profileCoordinates[i].Select((point, index) =>
                    Vector2.Distance(earlyProfile[i][index], planes[i].GetSampleUv(point))).Max();
                Assert.That(travel, Is.GreaterThan(previousTravel), paintings[i].name + " must travel farther at nearer depth.");
                previousTravel = travel;
                CollectionAssert.AreEqual(earlyPaintings[i].Vertices, latePaintings[i].Vertices, paintings[i].name);
                Rect rect = paintings[i].GetPixelAdjustedRect();
                bool visible = latePaintings[i].Colors.Any(color => color.a > 0);
                if (rect.width <= rect.height && i < paintings.Length - 1)
                    Assert.That(visible, Is.True, paintings[i].name + " must be visible in portrait.");
                if (planes[i].Depth == BattleBackdropMesh.Plane.Foreground)
                {
                    Vector2 left = planes[i].ProjectPaintingPoint(new Vector2(.20f, .31f));
                    float right = planes[i].ProjectPaintingPoint(new Vector2(.80f, .31f)).x;
                    Assert.That(latePaintings[i].Vertices.Length > 0, Is.EqualTo(left.y > 0f && (left.x > 0f || right < 1f)),
                        "Only a cover crop outside both authored foreground strips may omit this plane.");
                }
                if (!visible) continue;
                Assert.That(MaximumUvChange(earlyPaintings[i], latePaintings[i]), Is.GreaterThan(0f), paintings[i].name);
                for (int vertex = 0; vertex < latePaintings[i].Vertices.Length; vertex++)
                {
                    Vector2 normalized = Rect.PointToNormalized(rect, latePaintings[i].Vertices[vertex]);
                    Assert.That(Vector2.Distance(latePaintings[i].Uvs[vertex], planes[i].GetSampleUv(normalized)),
                        Is.LessThan(0.000001f), paintings[i].name + " must use its sampled UVs in the rendered mesh.");
                }
            }
            foreach (RenderedGraphicSnapshot sampled in new[] { early, late })
            {
                CollectionAssert.AreEqual(still.Vertices, sampled.Vertices, "Parallax must retain the arena's covered geometry.");
                Assert.That(MaximumUvChange(still, sampled), Is.EqualTo(0f), "The battlefield texture must remain static.");
                AssertArenaMeshCoverage(sampled, environment);
                Assert.That(Vector2.Distance(RenderedUvAt(sampled, enemyPoint), stillEnemyUv), Is.LessThan(0.000001f),
                    "Interpolated native UVs under the distant fighter must stay pinned to the painted ground.");
                Assert.That(Vector2.Distance(RenderedUvAt(sampled, playerPoint), stillPlayerUv), Is.LessThan(0.000001f),
                    "Interpolated native UVs under the player's feet must stay pinned to the painted ground.");
            }
            for (int index = 0; index < layers.Length; index++)
            {
                AssertVisibleElementAtmosphere(earlyLayers[index], element);
                AssertVisibleElementAtmosphere(lateLayers[index], element);
                Assert.That(GeometryChanged(earlyLayers[index], lateLayers[index]), Is.True,
                    "Each depth layer must move visible native geometry over time.");
            }
            AssertSteadyFooting();

            void AssertSteadyFooting()
            {
                Assert.That(Vector2.Distance(enemy.rectTransform.anchoredPosition, enemyOrigin), Is.LessThan(.05f));
                Assert.That(Vector2.Distance(player.rectTransform.anchoredPosition, playerOrigin), Is.LessThan(.05f));
                Assert.That(Vector2.Distance(enemyShadow.anchoredPosition, enemyShadowOrigin), Is.LessThan(.05f));
                Assert.That(Vector2.Distance(playerShadow.anchoredPosition, playerShadowOrigin), Is.LessThan(.05f));
            }
        }

        [UnityTest]
        public IEnumerator BattleAtmosphereResetsAcrossDisabledFinishedAndMissingEncountersAndKeepsPointerActionsWorking()
        {
            yield return OpenParallaxBattle(MapElement.Grass);
            BattleScreen screen = CurrentBattleScreen();
            BattleState state = screen.State;
            BattleEnvironmentMotion motion = SceneComponent<BattleEnvironmentMotion>();
            Image environment = FindImage("Battle Environment");
            Image[] paintings = ScenePaintingOverlays();
            BattleAtmosphereGraphic[] layers = SceneAtmosphereLayers();
            yield return WaitFor(() => motion.IsAnimating && motion.Phase > 0.08f,
                "The encounter must animate before testing its lifecycle.");

            screen.enabled = false;
            yield return null;
            AssertAtmosphereStopped(motion, layers);
            yield return AssertPaintingOverlaysAtRest(paintings);
            AssertAtmosphereStopped(motion, layers);
            screen.enabled = true;
            yield return WaitFor(() => motion.IsAnimating && motion.Phase > 0.05f,
                "Reenabling the battle owner must restart the atmosphere.");

            motion.enabled = false;
            AssertAtmosphereStopped(motion, layers);
            motion.enabled = true;
            Assert.That(motion.Phase, Is.EqualTo(0f), "Enabling the ambient component must begin from its rest sample.");
            yield return WaitFor(() => motion.IsAnimating && motion.Phase > 0.05f,
                "Reenabling the ambient component must resume a live encounter.");
            int enemyHp = state.EnemyHp;
            yield return Click(FindButton("BattleMoveButton0"));
            yield return WaitForBattleAction();
            Assert.That(state.LastPlayerDamage, Is.GreaterThan(0),
                "The pointer must resolve a strike even when an enemy passive restores HP on its response.");
            Assert.That(state.EnemyHpAfterPlayerAction, Is.LessThan(enemyHp));
            Assert.That(state.IsOver, Is.False, "The fixture should allow retreat after the pointer attack.");
            yield return ConfirmBattleRetreat();
            yield return WaitForBattleAction();
            AssertAtmosphereStopped(motion, layers);
            yield return AssertPaintingOverlaysAtRest(paintings);
            AssertAtmosphereStopped(motion, layers);

            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            if (CurrentMapScreen().IsWorldUnlockOpen)
            {
                yield return Click(FindButton("WorldUnlockSkipButton"));
                yield return null;
            }
            Assert.That(SceneAtmosphereLayers(), Is.Empty, "Battle effects must not appear in the world map.");
            Assert.That(Resources.FindObjectsOfTypeAll<BattleEnvironmentMotion>().Count(candidate =>
                candidate.gameObject.scene == SceneManager.GetActiveScene()), Is.EqualTo(0));
            yield return LoadScene(BattlePath);
            Assert.That(CurrentBattleScreen().State, Is.Null);
            motion = SceneComponent<BattleEnvironmentMotion>();
            layers = SceneAtmosphereLayers();
            environment = FindImage("Battle Environment");
            paintings = ScenePaintingOverlays();
            AssertAtmosphereStopped(motion, layers);
            yield return AssertPaintingOverlaysAtRest(paintings);
            AssertAtmosphereStopped(motion, layers);

            // Exercise every painted world on the same loaded stage without creating extra encounters.
            screen = CurrentBattleScreen();
            var stage = screen.GetComponent<BattleStageLayout>();
            var worlds = RealmAdventureCatalog.Load().Worlds.Where(map => map != null && map.BattleArt != null).ToArray();
            Assert.That(worlds.Select(map => map.BattleArt), Is.Unique);
            motion.BindWorld(worlds.Last());
            foreach (MapDefinition map in worlds)
            {
                motion.PreviewAt(8.5f);
                screen.PreparePresentation(map);
                stage.Configure(map, state.EnemyMonster, state.PlayerMonster, state.EnemyLevel, state.PlayerLevel,
                    state.EnemyStage, state.PlayerStage);
                Assert.That(motion.Element, Is.EqualTo(map.Element), map.Id);
                Assert.That(environment.sprite, Is.SameAs(map.BattleArt), map.Id);
                AssertPaintingSprites(map.BattleArt, paintings);
                AssertAtmosphereStopped(motion, layers);
                AssertArenaMeshCoverage(CaptureRenderedGraphic(environment), environment);
                AssertRestingPaintingUvs(paintings);
            }
            Debug.Log($"BATTLE_WORLD_LIVE_REBINDS_CHECKED: {worlds.Length} map paintings and motion resets.");
        }

        [UnityTest]
        public IEnumerator MapReturnsHomeForInlineCompanionSelectionAndPreservesTheSavedFieldLocation()
        {
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"currentMapId\":\"verdant-reach\",\"currentNodes\":[{\"mapId\":\"verdant-reach\",\"nodeId\":\"gameplay-chest-002\"}]," +
                "\"completedNodes\":[\"verdant-reach/arrival\",\"verdant-reach/gameplay-chest-002\"]," +
                "\"capturedMonsterIds\":[\"flampio\",\"aquafin\"],\"equippedMonsterIds\":[\"flampio\",\"aquafin\"],\"activeMonsterId\":\"flampio\"}");
            yield return OpenMap();
            var map=CurrentMapScreen().CurrentMap;string mapId=map.Id,nodeId=AppRoot.Instance.World.Progress.GetCurrentNodeId(map.Id),profile=File.ReadAllText(ProfilePath);int coins=AppRoot.Instance.World.Progress.Coins;
            AssertRetiredUiUnavailable("FieldCompanionsButton","WorldSelectionCompanionsButton");
            yield return ReturnHomeFromJourney();yield return WaitForScene(HomePath);
            AssertRetiredUiUnavailable("CompanionsButton");yield return RevealCurrentHomeCard("aquafin");yield return SelectCurrentHomeCardWithPointer("aquafin");
            Assert.That(new WorldSession(WorldPath).Progress.ActiveMonsterId,Is.EqualTo("aquafin"));
            yield return Click(FindButton("ExploreButton"));
            yield return WaitForScene(MapPath);
            if (CurrentMapScreen().IsWorldSelectionOpen) yield return EnterWorld(mapId);
            yield return WaitFor(() => CurrentMapScreen().IsPlatformerOpen, "Continuing from Home restores the saved course.");
            Assert.That(CurrentMapScreen().IsPlatformerOpen,Is.True);Assert.That(AppRoot.Instance.World.Progress.GetCurrentNodeId(mapId),Is.EqualTo(nodeId));
            Assert.That(AppRoot.Instance.World.Progress.ActiveMonsterId,Is.EqualTo("aquafin"));Assert.That(AppRoot.Instance.World.Progress.Coins,Is.EqualTo(coins));
            Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(profile));Assert.That(SceneComponent<PlatformerAdventureView>().gameObject.activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator PointerBossEncounterDisablesCaptureAndRetreatPreservesItsSavedLocation()
        {
            yield return OpenMap(legacyRoute: true);
            MapDefinition map = CurrentMapScreen().CurrentMap;
            var boss = map.Nodes.Single(node => node.Id == map.GuardianChallengeNodeId && node.Trigger == NodeTrigger.Boss);
            yield return CompleteVerdantHuntFixture(map);
            yield return ReachCourseLocation(boss);
            Assert.That(AppRoot.Instance.World.Encounter.IsTrainer, Is.True);
            yield return FinishTrainerIntroductionIfPresent();
            yield return FinishStorySection();
            yield return WaitForScene(BattlePath);
            BattleState state = CurrentBattleScreen().State;
            Assert.That(state, Is.Not.Null);
            int playerHp = state.PlayerHp;
            int enemyHp = state.EnemyHp;
            Assert.That(state.ItemUseError(CommerceCatalog.Load().Items.First(item=>item.IsPrism)),Does.Contain("trainer"));

            Assert.That(state.PlayerHp, Is.EqualTo(playerHp));
            Assert.That(state.EnemyHp, Is.EqualTo(enemyHp));
            Assert.That(state.Captured, Is.False);
            yield return WaitForBattleAction();
            yield return ConfirmBattleRetreat();
            yield return WaitForBattleAction();
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            if (CurrentMapScreen().IsWorldUnlockOpen)
            {
                yield return Click(FindButton("WorldUnlockSkipButton"));
                yield return null;
            }
            WorldSession session = AppRoot.Instance.World;
            Assert.That(session.GetCurrentNode(CurrentMapScreen().CurrentMap).Id, Is.EqualTo(boss.Id));
            Assert.That(session.Progress.HasCompleted(map.Id, boss.Id), Is.False);
            Assert.That(session.Progress.CapturedMonsterIds, Is.Empty);
            Assert.That(session.Encounter, Is.Null);
        }

        [UnityTest]
        public IEnumerator HomeInlineCollectionOpensGrowthAndRestoresNavigationWhenClosed()
        {
            yield return LoadScene(HomePath);string profile=File.ReadAllText(ProfilePath),saved=File.ReadAllText(WorldPath);
            AssertRetiredUiUnavailable("CompanionsButton");var home=SceneComponent<HomeScreen>();
            Assert.That(CurrentHomeCard("flampio").gameObject.activeInHierarchy,Is.True);
            yield return Click(CurrentVisibleUi<Button>("Companion Nameplate"));
            Assert.That(SceneComponent<MonsterCodexView>().IsDetailOpen,Is.True);
            yield return Click(FindButton("Monster Growth Tab"));
            Assert.That(SceneComponent<MonsterCodexView>().IsDetailOpen&&home.IsCollectionOpen,Is.True);
            Assert.That(home.CollectionView.IsOpen,Is.False,"Growth remains inside the shared monster view.");
            Assert.That(FindButton("ExploreButton",false).interactable,Is.False);
            Assert.That(CurrentHomeCard("flampio").GetComponent<Button>().interactable,Is.False);
            yield return Click(FindButton("CodexDetailBack"));
            yield return WaitFor(() => !home.IsCollectionOpen, "Closing shared growth must restore Home navigation.");
            Assert.That(FindButton("ExploreButton").interactable,Is.True);
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(CurrentVisibleUi<Button>("Companion Nameplate").gameObject));
            Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(profile));Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(saved));
        }

        [UnityTest]
        public IEnumerator HomeRestCardsPreserveInjuriesAndSelectionAcrossReload()
        {
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"monsterHealth\":[{\"monsterId\":\"flampio\",\"hp\":5}]," +
                "\"capturedMonsterIds\":[\"aquafin\"],\"equippedMonsterIds\":[\"flampio\",\"aquafin\"]}");
            yield return LoadScene(HomePath);
            var card = CurrentHomeCard("flampio");
            var session = AppRoot.Instance.World;
            Assert.That(session.TrySetMonsterSleeping(card.Monster, true), Is.True, session.LastError);
            yield return WaitFor(() => card.IsSleeping, "The injured companion's recovery card must update.");
            yield return RevealCurrentHomeCard("aquafin");
            yield return SelectCurrentHomeCardWithPointer("aquafin");
            Assert.That(session.Progress.ActiveMonsterId, Is.EqualTo("aquafin"));
            Assert.That(session.Progress.GetMonsterHp(card.Monster), Is.LessThan(session.Progress.GetMonsterStats(card.Monster).MaxHp));
            yield return DestroyAppRoots();
            yield return LoadScene(HomePath);
            card = CurrentHomeCard("flampio");
            session = AppRoot.Instance.World;
            Assert.That(card.IsSleeping, Is.True);
            Assert.That(session.Progress.ActiveMonsterId, Is.EqualTo("aquafin"));
            Assert.That(session.Progress.GetMonsterHp(card.Monster), Is.LessThan(session.Progress.GetMonsterStats(card.Monster).MaxHp));
            Assert.That(Object.FindAnyObjectByType<SanctuaryScreen>(), Is.Null);
        }

        [UnityTest]
        public IEnumerator HomeHpRecoveryPreservesFiniteMoveUses()
        {
            BattleSkill move = BattleSkills.ForElement(MapElement.Fire)[0];
            File.WriteAllText(WorldPath, "{\"version\":9,\"monsterHealth\":[{\"monsterId\":\"flampio\",\"hp\":5}],\"skillUses\":[{\"monsterId\":\"flampio\",\"skillId\":\"" + move.Id + "\",\"spent\":3}]}");
            yield return LoadScene(HomePath);
            var card = Object.FindAnyObjectByType<MonsterRestCard>(); int coins = AppRoot.Instance.World.Progress.Coins;
            Assert.That(AppRoot.Instance.World.Progress.GetSkillUses("flampio", move), Is.EqualTo(move.MaxUses - 3));
            Assert.That(AdvanceAutomaticRestBy(TimeSpan.FromMinutes(20)), Is.True);
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(card.IsSleeping, Is.False);
            Assert.That(new WorldSession(WorldPath).Progress.GetSkillUses("flampio", move), Is.EqualTo(move.MaxUses - 3));
            Assert.That(AppRoot.Instance.World.Progress.Coins, Is.EqualTo(coins));
        }

        [UnityTest]
        public IEnumerator EvolvedRestCardLabelsKeepLevelAndHpInsideTheirCard()
        {
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"capturedMonsterIds\":[\"bramblekin\"],\"equippedMonsterIds\":[\"bramblekin\"],\"monsterExperience\":[{\"monsterId\":\"bramblekin\",\"experience\":" + MonsterGrowth.ExperienceForLevel(40) + "}]}");
            yield return LoadScene(HomePath);
            var card = Object.FindObjectsByType<MonsterRestCard>().Single(item => item.Monster.Id == "bramblekin");
            Text label = card.transform.Find("Monster Name").GetComponent<Text>();
            Text condition = card.transform.Find("Rest Status").GetComponent<Text>();
            Text health = card.GetComponentsInChildren<Text>(true).Single(text => text.name == "Rest ETA");
            Assert.That(label.text, Is.EqualTo(card.Monster.GetFormName(AppRoot.Instance.World.Progress.GetMonsterStage(card.Monster))));
            Assert.That(condition.text, Does.Contain("Lv. 40").And.Contain("Ready"));
            int maximum = AppRoot.Instance.World.Progress.GetMonsterStats(card.Monster).MaxHp;
            Assert.That(health.text, Is.EqualTo(maximum + " / " + maximum + " HP"));
            foreach (Text text in new[] { label, condition, health })
            {
                Assert.That(text.isActiveAndEnabled, Is.True);
                var settings = text.GetGenerationSettings(text.rectTransform.rect.size);
                settings.resizeTextForBestFit = false; settings.fontSize = text.resizeTextMinSize;
                float needed = text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text, settings) / text.pixelsPerUnit;
                Assert.That(needed, Is.LessThanOrEqualTo(text.rectTransform.rect.height + 1f), text.name + " must remain inside its shared card band.");
            }
            yield return CaptureFarmIfRequested("home-evolved-rest-card");
        }

        private static IEnumerator CaptureFarmIfRequested(string name)
        {
            string directory = Environment.GetEnvironmentVariable("AEVARETH_FARM_CAPTURE_DIR");
            if (string.IsNullOrEmpty(directory)) yield break;
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory,name+".png");
            yield return null;
            ScreenCapture.CaptureScreenshot(path);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!File.Exists(path) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(File.Exists(path), Is.True, "Requested native player capture must finish.");
        }

        [UnityTest]
        public IEnumerator FailedAutomaticRecoveryKeepsInjuryVisibleAndCanBeRetried()
        {
            string original = "{\"version\":9,\"monsterHealth\":[{\"monsterId\":\"flampio\",\"hp\":5}]}";
            File.WriteAllText(WorldPath, original); yield return LoadScene(HomePath);
            var card = CurrentHomeCard("flampio");
            var session = AppRoot.Instance.World;
            Assert.That(session.TrySetMonsterSleeping(card.Monster, true), Is.True, session.LastError);
            string recoverySave = File.ReadAllText(WorldPath);
            _restoreBlockedWorldPath = () => { if (Directory.Exists(WorldPath)) Directory.Delete(WorldPath); File.WriteAllText(WorldPath, recoverySave); };
            File.Delete(WorldPath); Directory.CreateDirectory(WorldPath);
            try
            {
                Assert.That(AdvanceAutomaticRestBy(TimeSpan.FromMinutes(20)), Is.False);
                Object.FindAnyObjectByType<HomeScreen>().RefreshParty();
                Assert.That(FindText("Error").text, Does.Contain("could not be saved"));
                Assert.That(AppRoot.Instance.World.Progress.GetMonsterHp(card.Monster), Is.EqualTo(5));
            }
            finally { RestoreBlockedWorldPath(); }
            Assert.That(AppRoot.Instance.World.TryUpdateRecovery(), Is.True);
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(card.IsSleeping, Is.False);
            var persisted = new WorldSession(WorldPath).Progress;
            Assert.That(persisted.GetMonsterHp(card.Monster), Is.EqualTo(persisted.GetMonsterStats(card.Monster).MaxHp));
        }

        [UnityTest]
        public IEnumerator HomeGrowthClosesWithEscapeWithoutChangingProgress()
        {
            _keyboard=InputSystem.AddDevice<Keyboard>();yield return LoadScene(HomePath);string saved=File.ReadAllText(WorldPath);
            AssertRetiredUiUnavailable("CompanionsButton");yield return Click(CurrentVisibleUi<Button>("Companion Nameplate"));
            Assert.That(SceneComponent<MonsterCodexView>().IsDetailOpen,Is.True);
            yield return Click(FindButton("Monster Growth Tab"));
            Assert.That(SceneComponent<MonsterCodexView>().IsDetailOpen,Is.True);
            yield return PressCollectionKey(Key.Escape);
            yield return WaitFor(() => !SceneComponent<HomeScreen>().IsCollectionOpen, "Escape from shared growth must restore Home navigation.");
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(CurrentVisibleUi<Button>("Companion Nameplate").gameObject));
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(saved));Assert.That(SceneComponent<HomeHubScreen>().IsSanctuary,Is.False);
        }

        [UnityTest]
        public IEnumerator DefeatSavesZeroHpAndRecoversAutomaticallyAtHome()
        {
            // This returning journey has a level-3 companion with two free points.
            int initialExperience = MonsterGrowth.ExperienceForLevel(3);
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterHealth\":[{\"monsterId\":\"flampio\",\"hp\":1}],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + initialExperience + "}]}");
            yield return OpenWildBattle(MapElement.Grass);
            yield return Click(FindButton("BattleMoveButton0")); yield return WaitForBattleAction();
            Assert.That(CurrentBattleScreen().State.PlayerHp, Is.Zero);
            AssertMinimalResultOutcome("DEFEAT");
            yield return UiAuditRecorder.Capture("minimal-result-defeat");
            Assert.That(FindImage("Result Monster Art").sprite, Is.SameAs(ActiveDefinition().GetBackForLevel(3)));
            Assert.That(FindText("Result Monster Name").text, Is.EqualTo(ActiveDefinition().DisplayName));
            Assert.That(FindText("Result Current Level").text, Is.EqualTo("Lv. 3"));
            Assert.That(FindText("Result Next Level").text, Is.EqualTo("Lv. 4"));
            Assert.That(FindText("Result Available Points").text, Is.EqualTo("2"));
            yield return Click(FindButton("Result Add Defence"));
            Assert.That(new WorldSession(WorldPath).Progress.GetAllocation("flampio").Defence, Is.EqualTo(1));
            Assert.That(FindText("Result Available Points").text, Is.EqualTo("1"));
            yield return Click(FindButton("Result Add Defence"));
            Assert.That(new WorldSession(WorldPath).Progress.GetAllocation("flampio").Defence, Is.EqualTo(2));
            Assert.That(FindText("Result Available Points").text, Is.EqualTo("0"));
            Assert.That(FindButton("Result Add Defence", false).interactable, Is.False);
            Assert.That(FindButton("BattleReturnButton").interactable, Is.True);
            Assert.That(FindButton("BattleReturnButton").GetComponentInChildren<Text>().text, Is.EqualTo("BACK TO HOME"));
            int coins = AppRoot.Instance.World.Progress.Coins;
            yield return ReturnFromBattle(); yield return WaitForScene(HomePath);
            var world = AppRoot.Instance.World;
            var card = Object.FindAnyObjectByType<MonsterRestCard>();
            var monster = card.Monster;
            Assert.That(card.IsSleeping, Is.True);
            Assert.That(world.Progress.GetMonsterHp(monster), Is.Zero);
            Assert.That(new WorldSession(WorldPath).IsMonsterRecoveringFromFaint(monster), Is.True);
            var sleep = CurrentVisibleUi<Button>("Home Sleep Toggle");
            Assert.That(sleep.interactable, Is.False);
            Assert.That(AdvanceAutomaticRestBy(TimeSpan.FromMinutes(1)), Is.True);
            int recovered = world.Progress.GetMonsterHp(monster);
            Assert.That(recovered, Is.GreaterThan(0).And.LessThan(world.Progress.GetMonsterStats(monster).MaxHp));
            Assert.That(world.IsMonsterRecoveringFromFaint(monster), Is.True);
            Assert.That(sleep.interactable, Is.False);
            Assert.That(AdvanceAutomaticRestBy(TimeSpan.FromMinutes(20)), Is.True);
            yield return WaitFor(() => !card.IsSleeping, "The Home card wakes when the battle injury is fully recovered.");
            Assert.That(world.IsMonsterSleeping(monster), Is.False);
            var saved = new WorldSession(WorldPath).Progress;
            Assert.That(saved.GetMonsterHp(monster), Is.EqualTo(saved.GetMonsterStats(monster).MaxHp));
            Assert.That(saved.Coins, Is.EqualTo(coins));
        }

        [UnityTest]
        public IEnumerator CapturedCompanionCanBeSelectedReloadedAndUsedInTheNextBattle()
        {
            const int seed = 1;
            WritePrismFixture(MapElement.Grass);
            yield return LoadScene(MapPath);
            var map = CurrentMapScreen().CurrentMap;
            var world = AppRoot.Instance.World;
            Assert.That(world.VisitNode(map, PrismFixtureHabitat, seed), Is.EqualTo(NodeVisitResult.Battle), world.LastError);
            var captured = world.Encounter.Enemy;
            Assert.That(captured.Id, Is.Not.EqualTo("flampio"));
            var battle = world.CreateBattle("flampio", Resources.FindObjectsOfTypeAll<MonsterDefinition>(), seed);
            var prism = CommerceCatalog.Load().PrismFor(MapElement.Grass);
            Assert.That(battle.PrismChance(prism.PrismElement), Is.GreaterThan(new System.Random(seed).NextDouble()));
            Assert.That(world.TryUseBattleItem(battle, prism, "home-reload-capture"), Is.True, world.LastError);
            Assert.That(battle.Captured, Is.True);
            Assert.That(new WorldSession(WorldPath).Progress.CapturedMonsterIds, Does.Contain(captured.Id));
            string profileBefore = File.ReadAllText(ProfilePath);

            yield return LoadScene(HomePath);
            AssertRetiredUiUnavailable("CompanionsButton");
            // Capturing adds ownership; the Home collection shows equipped companions.
            // Equip through the same Codex control a player uses before selecting the card.
            yield return Click(FindButton("MonsterCodexButton"));
            yield return Click(FindButton("Captured Equipped Monsters"));
            var capturedEntry=FindButton("CodexEntry_"+captured.Id);
            Assert.That(FindPartySlot((MonsterCodexView)CodexView(),captured.Id), Is.Null);
            yield return Click(capturedEntry);
            yield return Click(FindButton("Codex Party Toggle"));
            yield return Click(FindButton("CodexDetailBack"));
            Assert.That(FindPartySlot((MonsterCodexView)CodexView(),captured.Id), Is.Not.Null);
            ((MonsterCodexView)CodexView()).Close();yield return null;
            yield return RevealCurrentHomeCard(captured.Id);yield return SelectCurrentHomeCardWithPointer(captured.Id);
            Assert.That(FindText("StarterName").text, Is.EqualTo(captured.DisplayName));
            Assert.That(FindImage("Starter Portrait").sprite, Is.SameAs(captured.Front));
            Assert.That(new WorldSession(WorldPath).Progress.ActiveMonsterId, Is.EqualTo(captured.Id));
            Assert.That(File.ReadAllText(ProfilePath), Is.EqualTo(profileBefore));

            yield return DestroyAppRoots();
            yield return LoadScene(HomePath);
            Assert.That(FindText("StarterName").text, Is.EqualTo(captured.DisplayName));
            Assert.That(AppRoot.Instance.Profile.StarterId, Is.EqualTo("flampio"));
            yield return Click(FindButton("ExploreButton"));
            yield return WaitForScene(MapPath);
            if (CurrentMapScreen().IsWorldSelectionOpen) yield return EnterWorld(CurrentMapScreen().CurrentMap.Id);
            map = CurrentMapScreen().CurrentMap;
            var trainer = PilotNode(map, "gameplay-trainer-001", NodeTrigger.Trainer);
            yield return OpenFixtureBattle(map, trainer);
            Assert.That(AppRoot.Instance.World.Encounter.Node.Id, Is.EqualTo(trainer.Id));

            int capturedLevel = AppRoot.Instance.World.Progress.GetMonsterLevel(captured.Id);
            Assert.That(CurrentBattleScreen().State, Is.Not.Null,
                "The selected companion must enter a live battle. Result: " + FindText("ResultDescription").text);
            var playerPanel=FindObject("Player Health Panel").GetComponent<MonsterHealthPanel>();
            Assert.That(playerPanel.NameLabel.text, Is.EqualTo(captured.DisplayName));
            Assert.That(playerPanel.LevelLabel.text, Does.Contain(capturedLevel.ToString()));
            Assert.That(FindImage("Player Back Art").sprite,
                Is.SameAs(captured.GetBackForLevel(capturedLevel)));
            Assert.That(CurrentBattleScreen().State.PlayerLevel, Is.EqualTo(capturedLevel));
            Assert.That(CurrentBattleScreen().State.PlayerMaxHp,
                Is.EqualTo(AppRoot.Instance.World.Progress.GetMonsterStats(captured).MaxHp));
            int enemyHp = CurrentBattleScreen().State.EnemyHp;
            yield return Click(FindButton("BattleMoveButton0"));
            yield return WaitForBattleAction();
            BattleState turn = CurrentBattleScreen().State;
            Assert.That(turn.LastPlayerDamage, Is.GreaterThan(0));
            Assert.That(turn.EnemyHp, Is.EqualTo(Math.Max(0, enemyHp - turn.LastPlayerDamage - turn.LastPlayerPoisonDamage) + turn.LastEnemyHealing));
            var enemyPanel=FindObject("Enemy Health Panel").GetComponent<MonsterHealthPanel>();
            yield return WaitFor(()=>Mathf.Abs(enemyPanel.HealthFill.fillAmount-turn.EnemyHp/(float)turn.EnemyMaxHp)<.001f&&
                Mathf.Abs(playerPanel.HealthFill.fillAmount-turn.PlayerHp/(float)turn.PlayerMaxHp)<.001f,
                "Both shared panels must show the resolved battle HP.");
            Assert.That(enemyPanel.HealthLabel.text,Does.Contain(turn.EnemyHp.ToString()));
            Assert.That(playerPanel.HealthLabel.text,Does.Contain(turn.PlayerHp.ToString()));
            yield return ConfirmBattleRetreat();
            yield return WaitForBattleAction();
            Assert.That(new WorldSession(WorldPath).Progress.ActiveMonsterId, Is.EqualTo(captured.Id),
                "Resolving an encounter must preserve the selected companion.");
        }

        [UnityTest]
        public IEnumerator InlinePartyKeyboardSelectionReachesEveryEquippedCompanionAndGrowthRestoresFocus()
        {
            var families = new[] { "aquafin", "barkskip", "bramblekin", "broncalf", "glovik", "leafkit", "mantarill",
                "mosshellet", "rillkit", "tideclaw", "tuskroot", "shalecrest", "siltwhisk", "dunelarva" };
            var equipped = new[] { "flampio", "aquafin", "leafkit", "mosshellet" };
            static string Ids(string[] ids) => string.Join(",", ids.Select(id => "\"" + id + "\""));
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"capturedMonsterIds\":[" +
                Ids(families) + "],\"equippedMonsterIds\":[" + Ids(equipped) + "]}");
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return LoadScene(HomePath);
            AssertRetiredUiUnavailable("CompanionsButton");
            var home = SceneComponent<HomeScreen>();
            var scroll = CurrentVisibleUi<ScrollRect>("Monster Collection");
            Assert.That(scroll.horizontal, Is.True);
            var cards = scroll.content.GetComponentsInChildren<MonsterRestCard>();
            Assert.That(cards.Select(card => card.Monster.Id), Is.EquivalentTo(equipped));
            var root = AppRoot.Instance;
            Assert.That(root.World.GetOwnedMonsters(root.Profile.StarterId, home.MonsterCatalog).Count, Is.EqualTo(15));
            string before = File.ReadAllText(WorldPath);

            EventSystem.current.SetSelectedGameObject(cards[0].gameObject);
            yield return null;
            for (int i = 1; i < cards.Length; i++)
            {
                yield return PressCollectionKey(Key.RightArrow);
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.SameAs(cards[i].gameObject));
                var row = (RectTransform)cards[i].transform;
                var centre = scroll.viewport.InverseTransformPoint(row.TransformPoint(row.rect.center));
                Assert.That(scroll.viewport.rect.Contains(centre), Is.True);
            }
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(before), "Directional browsing is read-only.");
            var last = cards.Last();
            yield return PressCollectionKey(Key.Enter);
            Assert.That(new WorldSession(WorldPath).Progress.ActiveMonsterId, Is.EqualTo(last.Monster.Id));
            yield return Click(last.DetailsButton);
            yield return Click(FindButton("Monster Growth Tab"));
            Assert.That(SceneComponent<MonsterCodexView>().IsDetailOpen, Is.True);
            yield return PressCollectionKey(Key.Escape);
            yield return WaitFor(() => !home.IsCollectionOpen, "Escape from shared growth must restore Home navigation.");
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.SameAs(last.DetailsButton.gameObject));
            Assert.That(FindButton("ExploreButton").interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator EquippedBattleSkillsUseOneElementalFaceAndRemainClickable()
        {
            new JourneyProfileStore(ProfilePath).Save(new JourneyProfile("wanderer", "leafkit", "Aelia", 21, JourneyOnboardingStage.Complete));
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"monsterExperience\":[{\"monsterId\":\"leafkit\",\"experience\":" +
                MonsterGrowth.ExperienceForLevel(15) + "}]}");
            yield return OpenWildBattle(MapElement.Grass);
            var battle = CurrentBattleScreen().State;
            Assert.That(battle.Skills.Count, Is.EqualTo(4), "Level 15 unlocks four equipped moves.");
            for (int index = 0; index < 4; index++)
            {
                var button = FindButton("BattleMoveButton" + index);
                var card = button.GetComponent<SkillCardPanel>();
                var face = button.GetComponent<Image>();
                Assert.That(button.transform.Find("Battle Skill Frame"), Is.Null, button.name);
                Assert.That(button.targetGraphic, Is.SameAs(face));
                Assert.That(card.Skill, Is.SameAs(battle.Skills[index]));
                Assert.That(face.sprite.name, Is.EqualTo("battle_command_plate"));
                Assert.That(card.Icon.sprite, Is.SameAs(SkillArtworkView.Resolve(battle.Skills[index])));
            }
            int uses = battle.GetSkillUses(0);
            yield return Click(FindButton("BattleMoveButton0"));
            yield return WaitFor(() => battle.TurnNumber == 1, "The authored skill completes at contact.");
            Assert.That(battle.GetSkillUses(0), Is.EqualTo(uses - 1), "A pointer tap still resolves exactly one move.");
        }

        [UnityTest]
        public IEnumerator ElementalSkillsShowFourMovesAndAnimateTheSelectedCompanionGrass() => ElementalSkillsShowFourMovesAndAnimateTheSelectedCompanionFor(MapElement.Grass);

        [UnityTest]
        public IEnumerator ElementalSkillsShowFourMovesAndAnimateTheSelectedCompanionWater() => ElementalSkillsShowFourMovesAndAnimateTheSelectedCompanionFor(MapElement.Water);

        private IEnumerator ElementalSkillsShowFourMovesAndAnimateTheSelectedCompanionFor(MapElement element)
        {
            string starter = element == MapElement.Grass ? "leafkit" : "aquafin";
            string worldId = element == MapElement.Grass ? "verdant-reach" : "tideglass-coast";
            new JourneyProfileStore(ProfilePath).Save(new JourneyProfile("wanderer", starter, "Aelia", 21, JourneyOnboardingStage.Complete));
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"monsterExperience\":[{\"monsterId\":\"" + starter + "\",\"experience\":" + MonsterGrowth.ExperienceForLevel(15) + "}]," +
                "\"storyFlags\":[\"campaign-legacy-access:" + worldId + "\"]}");
            yield return LoadScene(MapPath);
            var map = WorldMaps().Single(world => world.Id == worldId);
            var wild = map.Nodes.First(node => node != null && node.Trigger == NodeTrigger.Wild && !node.RequiresCapture &&
                (node.StandaloneGameplay || node.StandaloneWildEncounter) && AppRoot.Instance.World.GetWildPreview(map, node, 17) != null);
            yield return OpenFixtureBattle(map, wild, requireRegisteredCourse: true);

            var screen = CurrentBattleScreen();
            var state = screen.State;
            var panel = SceneComponent<BattleSkillPanel>();
            var cinematic = SceneComponent<BattleCinematicPlayer>();
            Assert.That(state.PlayerElement, Is.EqualTo(element));
            Assert.That(panel.Inline && panel.IsOpen, Is.True);
            Assert.That(state.Skills.Count, Is.EqualTo(4));
            AssertRetiredUiUnavailable("BattleFightButton", "BattleSkillButton");
            for (int index = 0; index < 4; index++)
            {
                var card = FindButton("BattleMoveButton" + index).GetComponent<SkillCardPanel>();
                Assert.That(card.Skill, Is.SameAs(state.Skills[index]));
                var labels = card.GetComponentsInChildren<Text>().Select(text => text.text).ToArray();
                Assert.That(labels, Does.Contain(state.Skills[index].DisplayName));
                Assert.That(labels, Does.Contain(state.Skills[index].Type + " · " + Elements.DisplayName(state.Skills[index].Element)),
                    "The compact card names the move type and element in text.");
                Assert.That(card.GetComponentsInChildren<Text>().Single(text => text.name == "Skill Uses").text,
                    Is.EqualTo(state.GetSkillUses(index) + "/" + state.Skills[index].MaxUses));
                Assert.That(card.GetComponentsInChildren<Text>(true).Single(text => text.name == "Skill State").gameObject.activeSelf, Is.False);
                Assert.That(card.Icon.enabled, Is.True);
            }

            int enemyHp = state.EnemyHp, uses = state.GetSkillUses(0);
            yield return Click(FindButton("BattleMoveButton0"));
            yield return WaitFor(() => cinematic.IsPlaying, "The real elemental cast must start.");
            var active = NativeField<BattleSkillPresentation>(cinematic, "_active");
            Assert.That(active.SkillId, Is.EqualTo(state.Skills[0].Id));
            var score = active.AuthoredSequence;
            Assert.That(score, Is.Not.Null);
            yield return WaitFor(() => score.Sprites.Any(track => track.Image != null && track.Image.enabled && track.Image.color.a > .15f) ||
                score.Particles.Concat(score.ImpactParticles).Any(track => track.System != null && track.System.particleCount > 0),
                "The saved elemental sequence must display artwork during the cast.");
            Assert.That(panel.IsOpen, Is.True, "Equipped cards stay visible during the cast.");
            yield return WaitForBattleAction();
            Assert.That(state.EnemyHpAfterPlayerAction, Is.LessThan(enemyHp));
            Assert.That(state.GetSkillUses(0), Is.EqualTo(uses - 1));
            Assert.That(active.gameObject.activeSelf, Is.False);
            Assert.That(score.Particles.Concat(score.ImpactParticles).All(track => track.System == null || track.System.particleCount == 0), Is.True);
            Assert.That(new WorldSession(WorldPath).Progress.GetSkillUses(starter, state.Skills[0]), Is.EqualTo(uses - 1));
        }

        [UnityTest]
        public IEnumerator InlineBattleNavigationReachesAllTwoByTwoCardsAndVisibleActions()
        {
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" +
                MonsterGrowth.ExperienceForLevel(15) + "}]}");
            _keyboard=InputSystem.AddDevice<Keyboard>();yield return OpenWildBattle(MapElement.Grass);
            Assert.That(CurrentBattleScreen().State.Skills.Count,Is.EqualTo(4),"All four navigation targets must be unlocked.");
            EventSystem.current.SetSelectedGameObject(FindButton("BattleMoveButton0").gameObject);
            yield return PressCollectionKey(Key.RightArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleMoveButton1").gameObject));
            yield return PressCollectionKey(Key.DownArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleMoveButton3").gameObject));
            yield return PressCollectionKey(Key.LeftArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleMoveButton2").gameObject));
            yield return PressCollectionKey(Key.UpArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleMoveButton0").gameObject));
            yield return PressCollectionKey(Key.DownArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleMoveButton2").gameObject));
            yield return PressCollectionKey(Key.DownArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleItemsButton").gameObject));
            yield return PressCollectionKey(Key.RightArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleRetreatButton").gameObject));
            yield return PressCollectionKey(Key.UpArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleMoveButton3").gameObject));
            yield return PressCollectionKey(Key.UpArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleMoveButton1").gameObject));
            Assert.That(CurrentBattleScreen().State.TurnNumber,Is.Zero);
        }

        [UnityTest]
        public IEnumerator InlineNavigationStillReachesItemsAfterCompletingAMove()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return OpenWildBattle(MapElement.Grass);
            BattleState state = CurrentBattleScreen().State;
            yield return Click(FindButton("BattleMoveButton0"));
            yield return WaitForBattleAction();
            Assert.That(state.IsOver, Is.False, "The first wild encounter must survive this opening move.");
            Assert.That(FindButton("BattleItemsButton").interactable, Is.True);
            var ready=Enumerable.Range(0,4).Select(i=>FindButton("BattleMoveButton"+i,false)).First(button=>button.interactable);EventSystem.current.SetSelectedGameObject(ready.gameObject);
            yield return NavigateGildedTo(FindButton("BattleItemsButton"));
            Assert.That(EventSystem.current.currentSelectedGameObject,
                Is.SameAs(FindButton("BattleItemsButton").gameObject));
            yield return PressCollectionKey(Key.RightArrow);
            Assert.That(EventSystem.current.currentSelectedGameObject,
                Is.SameAs(FindButton("BattleRetreatButton").gameObject));
            yield return PressCollectionKey(Key.LeftArrow);
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleItemsButton").gameObject));
            Assert.That(state.TurnNumber, Is.EqualTo(1), "Navigating the actions must not advance combat.");
        }

        [UnityTest]
        public IEnumerator ExhaustedSkillsStayVisibleAndRetreatReturnsHome()
        {
            new JourneyProfileStore(ProfilePath).Save(new JourneyProfile("wanderer","aquafin","Aelia",21,JourneyOnboardingStage.Complete));
            string[] ids = { "water-pressure-needle", "water-riptide-lance", "dark-gloomshard-spread", "wood-bough-lever" };
            var spent = ids.ToDictionary(id => id, id => BattleSkills.Find(id).MaxUses - (id == ids[1] ? 1 : 0));
            yield return OpenAuthoredSkillBattle("aquafin", ids[0], 15, additionalSkills: ids.Skip(1).ToArray(),
                encounterNodeId: "gameplay-wild-001", encounterWorldId: "tideglass-coast", spentBySkill: spent);
            BattleState state=CurrentBattleScreen().State;
            Assert.That(state.Skills.Select(skill => skill.Id), Is.EqualTo(ids));
            Assert.That(state.GetSkillUses(1), Is.EqualTo(1), "The party must be allowed to enter with its last legal skill use.");
            yield return Click(FindButton("BattleMoveButton1"));
            yield return WaitForBattleAction();
            int turn = state.TurnNumber;
            Assert.That(turn, Is.EqualTo(1));
            Assert.That(SceneComponent<BattleSkillPanel>().IsOpen,Is.True);
            for(int i=0;i<4;i++)
            {
                var button=FindButton("BattleMoveButton"+i,false);
                Assert.That(button.gameObject.activeInHierarchy,Is.True); Assert.That(button.interactable,Is.False);
                Assert.That(button.GetComponent<SkillCardPanel>().GetComponentsInChildren<Text>().Single(t=>t.name=="Skill State").text,Does.Contain("Depleted").And.Contain("Rest"));
                Assert.That(button.GetComponentsInChildren<Text>().Single(t=>t.name=="Skill Uses").text,Is.EqualTo("0/"+state.Skills[i].MaxUses));
            }
            yield return Click(FindButton("BattleMoveButton0",false),false); Assert.That(state.TurnNumber,Is.EqualTo(turn));
            yield return ConfirmBattleRetreat(); yield return WaitForBattleAction();
            Assert.That(NativeField<Text>(CurrentBattleScreen(), "_resultDescription").text, Does.Contain("Rest at Home to refill"));
            yield return ReturnFromBattle(); yield return WaitForScene(HomePath);
            foreach (var skill in ids.Select(BattleSkills.Find))
                Assert.That(new WorldSession(WorldPath).Progress.GetSkillUses("aquafin", skill), Is.Zero);
            Assert.That(AppRoot.Instance.World.Encounter,Is.Null);
        }

        [UnityTest]
        public IEnumerator SkillKeyboardCancelAndInterruptedAnimationRestoreUsableControls()
        {
            _keyboard=InputSystem.AddDevice<Keyboard>(); yield return OpenWildBattle(MapElement.Grass);
            BattleScreen screen=CurrentBattleScreen(); BattleState state=screen.State;
            var panel=SceneComponent<BattleSkillPanel>(); var effect=SceneComponent<BattleSkillGraphic>();
            Assert.That(panel.Inline && panel.IsOpen,Is.True);
            for(int i=0;i<6;i++)
            {
                yield return PressCollectionKey(Key.DownArrow);
                GameObject selected=EventSystem.current.currentSelectedGameObject;
                Assert.That(selected.transform.IsChildOf(panel.transform) || selected.name=="BattleItemsButton" || selected.name=="BattleRetreatButton" || selected.name=="BattleSwitchButton",Is.True);
            }
            yield return PressCollectionKey(Key.Escape);
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleRetreatButton").gameObject));
            Assert.That(state.TurnNumber,Is.Zero);
            EventSystem.current.SetSelectedGameObject(FindButton("BattleMoveButton0").gameObject);
            yield return PressCollectionKey(Key.Enter);
            yield return WaitFor(() => state.TurnNumber == 1, "The selected skill must commit once at contact.");
            int uses=state.Skills[0].MaxUses-1; Assert.That(state.GetSkillUses(0),Is.EqualTo(uses));
            string committedSave = File.ReadAllText(WorldPath);
            var loaded = new WorldSession(WorldPath);
            var monsters = NativeField<MonsterDefinition[]>(screen, "_monsters");
            string starterId = AppRoot.Instance.Profile.StarterId;
            Assert.That(loaded.TryResumeItemBattle(new[] { screen.MusicEncounter.Map }, monsters, starterId),
                Is.True, loaded.LastError);
            var committed = loaded.CreateBattle(starterId, monsters, 0);
            Assert.That(committed.TurnNumber, Is.EqualTo(1));
            Assert.That(committed.GetSkillUses(0), Is.EqualTo(uses));
            screen.enabled=false; yield return null;
            Assert.That(CaptureRenderedGraphic(effect).Vertices,Is.Empty);
            screen.ChooseSkill(0); Assert.That(state.GetSkillUses(0),Is.EqualTo(uses));
            screen.enabled=true; yield return null;
            Assert.That(state.TurnNumber, Is.EqualTo(committed.TurnNumber));
            Assert.That(state.GetSkillUses(0), Is.EqualTo(uses));
            Assert.That(state.EnemyHp, Is.EqualTo(committed.EnemyHp));
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(committedSave));
            Assert.That(FindButton("BattleMoveButton0", false).interactable, Is.EqualTo(state.CanUseSkill(0)),
                "Interrupting presentation must preserve the committed move availability.");
            int next = Enumerable.Range(0, state.Skills.Count).First(state.CanUseSkill);
            int remaining = state.GetSkillUses(next);
            yield return Click(FindButton("BattleMoveButton" + next)); yield return WaitForBattleAction();
            Assert.That(state.GetSkillUses(next),Is.EqualTo(remaining-1),"Reenable must not duplicate move listeners.");
        }

        [UnityTest]
        public IEnumerator VictoryLevelsTheParticipantAndPersistsGrowthIntoCollectionAndNextBattle()
        {
            // The saved course reaches the first Verdant wild (wild-meadow) after four trials, around level 7.
            // Spend earned training points and start one XP below the next level in a current habitat.
            const int startLevel = 15;
            Assert.That(startLevel,Is.GreaterThan(GameBalance.Current.StarterLevel));
            int initialExperience=MonsterGrowth.ExperienceForLevel(startLevel+1)-1;
            int healthPoints = MonsterGrowth.PointBudget(startLevel) - 10;
            File.WriteAllText(WorldPath,"{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":"+initialExperience+"}]," +
                "\"statAllocations\":[{\"monsterId\":\"flampio\",\"offence\":6,\"defence\":4,\"hp\":" + healthPoints + "}]}");
            yield return LoadScene(MapPath);
            var map = WorldMaps().Single(world => world.Id == "verdant-reach");
            var firstNode = PilotNode(map, "gameplay-wild-001", NodeTrigger.Wild);
            yield return OpenFixtureBattle(map, firstNode, requireRegisteredCourse: true);
            BattleScreen screen = CurrentBattleScreen();
            BattleState firstBattle = screen.State;
            EncounterContext encounter = AppRoot.Instance.World.Encounter;
            Assert.That(encounter.CompanionId, Is.EqualTo("flampio"));
            Assert.That(firstBattle.PlayerLevel, Is.EqualTo(startLevel));
            Assert.That(firstBattle.EnemyLevel, Is.EqualTo(MonsterGrowth.ClampLevel(encounter.Level)));
            Assert.That(firstBattle.EnemyMaxHp,
                Is.EqualTo(GameBalance.Current.EnemyStats(encounter.Map, encounter.Node, encounter.Enemy, encounter.Level).MaxHp));
            int reward = MonsterGrowth.RewardExperience(firstBattle.EnemyLevel, false, false, firstBattle.PlayerLevel, firstBattle.DifficultyTier);
            int afterFirst=initialExperience+reward;
            string profileBefore = File.ReadAllText(ProfilePath);
            yield return WinCurrentBattle();
            Assert.That(firstBattle.PlayerLevel, Is.EqualTo(startLevel), "A battle keeps its starting stat snapshot.");
            WorldProgress saved = new WorldSession(WorldPath).Progress;
            Assert.That(saved.GetMonsterExperience("flampio"), Is.EqualTo(afterFirst));
            int newLevel = MonsterGrowth.LevelFromExperience(afterFirst);
            Assert.That(newLevel, Is.GreaterThan(startLevel));
            yield return FinishResultProgression();
            Assert.That(FindText("Result Current Level").text, Is.EqualTo("Lv. " + newLevel));
            Assert.That(FindText("Result Next Level").text, Is.EqualTo("Lv. " + (newLevel + 1)));
            RectTransform fill = FindImage("Result Experience Fill").rectTransform;
            Assert.That(fill.anchorMax.x, Is.EqualTo((float)MonsterGrowth.ExperienceIntoLevel(afterFirst) /
                MonsterGrowth.ExperienceToNextLevel(afterFirst)).Within(0.001f));
            screen.enabled = false;
            yield return null;
            screen.enabled = true;
            yield return null;
            Assert.That(new WorldSession(WorldPath).Progress.GetMonsterExperience("flampio"), Is.EqualTo(afterFirst));
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            if (CurrentMapScreen().IsWorldUnlockOpen)
            {
                yield return Click(FindButton("WorldUnlockSkipButton"));
                yield return null;
            }
            yield return ReturnHomeFromJourney();yield return WaitForScene(HomePath);
            AssertRetiredUiUnavailable("CompanionsButton");var row=CurrentHomeCard("flampio");
            Assert.That(string.Join(" ",row.GetComponentsInChildren<Text>().Select(t=>t.text)),Does.Contain("Lv. "+newLevel));
            Assert.That(AppRoot.Instance.World.Progress.GetMonsterExperience("flampio"),Is.EqualTo(afterFirst));
            Assert.That(File.ReadAllText(ProfilePath), Is.EqualTo(profileBefore));

            yield return DestroyAppRoots();
            yield return LoadScene(HomePath);
            AssertRetiredUiUnavailable("CompanionsButton");
            Assert.That(string.Join(" ",CurrentHomeCard("flampio").GetComponentsInChildren<Text>().Select(t=>t.text)),Does.Contain("Lv. "+newLevel));
            // Recover from any injuries before the next battle.
            var participant = ActiveDefinition();
            var world = AppRoot.Instance.World;
            if (world.Progress.GetMonsterHp(participant) < world.Progress.GetMonsterStats(participant).MaxHp)
                Assert.That(world.TrySetMonsterSleeping(participant, true), Is.True, world.LastError);
            Assert.That(AdvanceAutomaticRestBy(TimeSpan.FromMinutes(20)), Is.True);
            Assert.That(world.IsMonsterSleeping(participant), Is.False);
            Assert.That(AppRoot.Instance.World.Progress.GetMonsterHp(participant),
                Is.EqualTo(AppRoot.Instance.World.Progress.GetMonsterStats(participant).MaxHp));
            int coinsBeforeNextBattle = world.Progress.Coins;
            yield return LoadScene(MapPath);
            var nextNode = PilotNode(map, "gameplay-wild-002", NodeTrigger.Wild);
            yield return OpenFixtureBattle(map, nextNode, requireRegisteredCourse: true);
            BattleState nextBattle = CurrentBattleScreen().State;
            Assert.That(nextBattle.PlayerLevel, Is.EqualTo(newLevel));
            Assert.That(nextBattle.PlayerHp, Is.EqualTo(nextBattle.PlayerMaxHp));
            Assert.That(nextBattle.PlayerMaxHp, Is.GreaterThan(firstBattle.PlayerMaxHp));
            int nextReward = MonsterGrowth.RewardExperience(nextBattle.EnemyLevel, false, false, nextBattle.PlayerLevel, nextBattle.DifficultyTier);
            yield return WinCurrentBattle();
            saved = new WorldSession(WorldPath).Progress;
            Assert.That(saved.GetMonsterExperience("flampio"), Is.EqualTo(afterFirst + nextReward));
            Assert.That(saved.Coins, Is.EqualTo(coinsBeforeNextBattle + nextNode.RewardCoins));
        }

        [UnityTest]
        public IEnumerator VictoryAnimatesExperienceAndLevelInsideResultModal()
        {
            int initialExperience = MonsterGrowth.ExperienceForLevel(41) - 1;
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + initialExperience + "}]}");
            yield return OpenWildBattle(MapElement.Grass);
            yield return WinCurrentBattle();
            var progression = SceneComponent<ProgressionSequenceController>();
            Assert.That(progression.IsPlaying, Is.True);
            Assert.That(FindObject("Battle Result Card").activeInHierarchy, Is.True, "Progression plays within the result card.");
            var monster = ActiveDefinition();
            Assert.That(FindText("Result Monster Name").text, Is.EqualTo(monster.GetFormName(monster.GetEvolutionStage(40))));
            Assert.That(FindText("Result Current Level").text, Is.EqualTo("Lv. 40"));
            Assert.That(FindText("Result Next Level").text, Is.EqualTo("Lv. 41"));
            var receipt = AppRoot.Instance.World.LastBattleProgression[0];
            var resultFill = FindImage("Result Experience Fill").rectTransform;
            Assert.That(FindText("Result Stat Value HP").text, Is.EqualTo(receipt.BeforeStats.MaxHp.ToString()));
            yield return WaitFor(() => FindText("Result Current Level").text == "Lv. 41", "The current level updates after the XP bar fills.");
            Assert.That(FindText("Result Next Level").text, Is.EqualTo("Lv. 42"));
            Assert.That(progression.Phase, Is.EqualTo(ProgressionPhase.LevelUp));
            Assert.That(progression.DisplayedSkills, Does.Contain("HP +").And.Contain("CRIT +"));
            Assert.That(FindText("BattleGrowthProgress").text, Is.EqualTo($"Lv. 41   XP 0 / {MonsterGrowth.ExperienceToNextLevel(progression.DisplayedExperience)}"));
            Assert.That(resultFill.anchorMax.x, Is.Zero);
            Assert.That(FindText("Result Stat Value HP").text, Is.EqualTo(receipt.AfterStats.MaxHp.ToString()));
            yield return FinishResultProgression();
            Assert.That(FindText("Result Current Level").text, Is.EqualTo("Lv. 41"));
            Assert.That(resultFill.anchorMax.x, Is.EqualTo((float)MonsterGrowth.ExperienceIntoLevel(receipt.AfterExperience) /
                MonsterGrowth.ExperienceToNextLevel(receipt.AfterExperience)).Within(.001f));
            Assert.That(FindButton("BattleReturnButton").interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator EvolutionBlendsTheResultPortraitBeforeRevealingTheNewForm()
        {
            int initialExperience = MonsterGrowth.ExperienceForLevel(40) - 1;
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + initialExperience + "}]}");
            yield return OpenWildBattle(MapElement.Grass);
            var monster = ActiveDefinition();
            var before = monster.GetFrontForLevel(39);
            var after = monster.GetFrontForLevel(40);
            Assert.That(after, Is.Not.SameAs(before));
            yield return WinCurrentBattle();
            var progression = SceneComponent<ProgressionSequenceController>();
            yield return WaitFor(() => progression.Phase == ProgressionPhase.Evolution, "The committed evolution should animate in the result card.");
            float began = Time.realtimeSinceStartup;
            Assert.That(FindObject("Battle Result Card").activeInHierarchy, Is.True);
            Assert.That(FindImage("Result Monster Art").sprite, Is.SameAs(before));
            Assert.That(FindText("Result Current Level").text, Is.EqualTo("Lv. 40"));
            yield return WaitFor(() => progression.CelebrationProgress >= progression.EvolutionRevealMoment,
                "The evolution should reach its synchronized reveal beat.");
            var incoming = FindImage("Result Evolution Art");
            Assert.That(incoming.sprite, Is.SameAs(after));
            Assert.That(incoming.color.a, Is.GreaterThan(0f).And.LessThan(1f), "Both stages blend in the same portrait socket.");
            yield return WaitFor(() => progression.Phase == ProgressionPhase.EvolutionComplete, "The evolved form should finish automatically.");
            Assert.That(progression.DisplayedSkills, Does.Contain("HP +").And.Contain("OFF +").And.Contain("DEF +").And.Contain("CRIT +"));
            Assert.That(Time.realtimeSinceStartup - began, Is.InRange(2f, 5f));
            yield return WaitFor(() => !progression.IsPlaying, "Evolution should finish without a second Continue action.");
            Assert.That(FindImage("Result Monster Art").sprite, Is.SameAs(after));
            Assert.That(FindText("Result Next Level").text, Is.EqualTo("Lv. 41"));
            Assert.That(FindButton("BattleReturnButton").interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator VictoryResultShowsFrontArtAndSavesAllocatedPoints()
        {
            int initialExperience = MonsterGrowth.ExperienceForLevel(40);
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + initialExperience + "}]}");
            yield return OpenWildBattle(MapElement.Grass);
            yield return WinCurrentBattle();
            yield return FinishResultProgression();
            Assert.That(AppRoot.Instance.World.Progress.GetMonsterExperience("flampio"), Is.GreaterThan(initialExperience));
            Assert.That(FindText("Result Current Level").text, Is.EqualTo("Lv. 40"), "XP below the next threshold must not change the current level.");
            Assert.That(FindText("Result Next Level").text, Is.EqualTo("Lv. 41"));
            Assert.That(FindImage("Result Experience Fill").rectTransform.anchorMax.x, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(FindObject("Battle Result Content").GetComponent<Image>(), Is.Not.Null);
            AssertMinimalResultOutcome("VICTORY");
            yield return UiAuditRecorder.Capture("minimal-result-victory");
            var progress = AppRoot.Instance.World.Progress;
            int level = progress.GetMonsterLevel("flampio");
            Assert.That(FindImage("Result Monster Art").sprite, Is.SameAs(ActiveDefinition().GetFrontForLevel(level)));
            int points = progress.GetFreeStatPoints(ActiveDefinition());
            int allocation = progress.GetAllocation("flampio").Offence;
            string original = File.ReadAllText(WorldPath);
            _restoreBlockedWorldPath = () =>
            {
                if (Directory.Exists(WorldPath)) Directory.Delete(WorldPath);
                File.WriteAllText(WorldPath, original);
            };
            File.Delete(WorldPath); Directory.CreateDirectory(WorldPath);
            try
            {
                yield return Click(FindButton("Result Add Offence"));
                Assert.That(AppRoot.Instance.World.Progress.GetFreeStatPoints(ActiveDefinition()), Is.EqualTo(points));
                Assert.That(AppRoot.Instance.World.Progress.GetAllocation("flampio").Offence, Is.EqualTo(allocation));
                Assert.That(FindText("ResultDescription").gameObject.activeInHierarchy, Is.True, "A failed point save must be visible and retryable.");
            }
            finally { RestoreBlockedWorldPath(); }
            yield return Click(FindButton("Result Add Offence"));
            Assert.That(AppRoot.Instance.World.Progress.GetFreeStatPoints(ActiveDefinition()), Is.EqualTo(points - 1));
            Assert.That(new WorldSession(WorldPath).Progress.GetAllocation("flampio").Offence, Is.EqualTo(allocation + 1));
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var battle = CurrentBattleScreen().State;
            var uses = (Dictionary<string, int>)typeof(BattleState).GetField("_playerUses", flags).GetValue(battle);
            foreach (string id in uses.Keys.ToArray()) uses[id] = 0;
            typeof(BattleScreen).GetMethod("ShowResult", flags).Invoke(CurrentBattleScreen(), null);
            Assert.That(FindButton("BattleReturnButton").GetComponentInChildren<Text>().text, Is.EqualTo("CONTINUE"),
                "A victory continues to the course even when every move is exhausted.");
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
        }

        [UnityTest]
        public IEnumerator FailedBattleSaveHidesGrowthAndReturnRetriesTheSameRewardOnce()
        {
            int initialExperience = MonsterGrowth.ExperienceForLevel(40);
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + initialExperience + "}]}");
            yield return OpenWildBattle(MapElement.Grass);
            BattleScreen screen=CurrentBattleScreen(); BattleState state=screen.State;
            int reward = MonsterGrowth.RewardExperience(state.EnemyLevel, false, false, state.PlayerLevel, state.DifficultyTier);
            screen.enabled=false;
            // Prepare a terminal domain snapshot without the presenter committing it immediately.
            // Native per-cast writes are covered separately; this scenario isolates result retry.
            for(int turn=0;turn<12 && !state.IsOver;turn++)
            {
                int choice=Enumerable.Range(0,state.Skills.Count).Where(state.CanUseSkill)
                    .OrderByDescending(state.PreviewSkillDamage).First();
                Assert.That(state.TryUseSkill(choice),Is.True);
            }
            Assert.That(state.Victory,Is.True,"The authored encounter must remain winnable.");
            string original=File.ReadAllText(WorldPath);
            _restoreBlockedWorldPath=() =>
            {
                if(Directory.Exists(WorldPath)) Directory.Delete(WorldPath);
                File.WriteAllText(WorldPath,original);
            };
            File.Delete(WorldPath); Directory.CreateDirectory(WorldPath);
            try
            {
                screen.enabled=true;
                yield return null;
                Assert.That(AppRoot.Instance.World.Progress.GetMonsterExperience("flampio"), Is.EqualTo(initialExperience));
                Assert.That(AppRoot.Instance.World.Encounter, Is.Not.Null);
                Assert.That(FindText("BattleGrowthSummary").gameObject.activeInHierarchy, Is.False);
                Assert.That(FindText("ResultDescription").text, Does.Contain("could not be saved"));
                Assert.That(FindButton("Result Add Offence", false).interactable, Is.False, "A pending result cannot spend points.");
                yield return ReturnFromBattle();
                Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(BattlePath));
                Assert.That(AppRoot.Instance.World.Progress.GetMonsterExperience("flampio"), Is.EqualTo(initialExperience));
                Assert.That(FindText("BattleGrowthSummary").gameObject.activeInHierarchy, Is.False);
            }
            finally
            {
                RestoreBlockedWorldPath();
            }
            var mapPath = typeof(BattleScreen).GetField("_mapScenePath", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            mapPath.SetValue(screen, "Assets/missing-result-return.unity");
            yield return ReturnFromBattle();
            Assert.That(AppRoot.Instance.World.Progress.GetMonsterExperience("flampio"), Is.EqualTo(initialExperience + reward));
            yield return FinishResultProgression();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Adventure world map scene is not enabled"));
            yield return ReturnFromBattle();
            Assert.That(FindObject("Battle Result Card").activeInHierarchy, Is.True);
            Assert.That(FindText("ResultDescription").text, Does.Contain("unavailable"));
            Assert.That(AppRoot.Instance.World.Progress.GetMonsterExperience("flampio"), Is.EqualTo(initialExperience + reward));
            mapPath.SetValue(screen, MapPath);
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            if (CurrentMapScreen().IsWorldUnlockOpen)
            {
                yield return Click(FindButton("WorldUnlockSkipButton"));
                yield return null;
            }
            Assert.That(AppRoot.Instance.World.Encounter, Is.Null);
            Assert.That(new WorldSession(WorldPath).Progress.GetMonsterExperience("flampio"), Is.EqualTo(initialExperience + reward));
        }

        private static IEnumerator FinishResultProgression()
        {
            yield return SettleProgression();
            yield return WaitFor(() => FindObject("Battle Result Card").activeInHierarchy,
                "The authored result modal must open after progression.");
            yield return null;
        }

        /// <summary>
        /// Skips the remaining motion, keeps any full loadout unchanged and confirms each settled skill card, exactly
        /// as a player who taps Skip, Skip and Continue would. Skill cards never close on their own.
        /// </summary>
        private static IEnumerator SettleProgression()
        {
            var progression = Object.FindFirstObjectByType<ProgressionSequenceController>();
            float deadline = Time.realtimeSinceStartup + SceneLoadTimeoutSeconds;
            while (progression != null && progression.IsPlaying && Time.realtimeSinceStartup < deadline)
            {
                if (progression.Phase == ProgressionPhase.SkillChoice)
                {
                    var skip = FindButton("Progression Skip Skill", false);
                    if (skip.isActiveAndEnabled && skip.IsInteractable()) skip.onClick.Invoke();
                }
                else if (progression.IsAwaitingSkillContinue) progression.ContinueSkill();
                else progression.SkipAnimation();
                yield return null;
            }
            Assert.That(progression == null || !progression.IsPlaying, Is.True, "The progression queue must settle.");
        }

        /// <summary>The Victory card's Continue is offered only after the whole progression queue has finished.</summary>
        private IEnumerator ReturnFromBattle()
        {
            yield return SettleProgression();
            yield return Click(FindButton("BattleReturnButton"));
        }

        private IEnumerator WinCurrentBattle(BattleState preparedBattle = null, int turnLimit = 12)
        {
            BattleState state = CurrentBattleScreen().State;
            if (preparedBattle != null)
                Assert.That(state, Is.SameAs(preparedBattle), "The native presenter must use the actual seeded authoritative battle.");
            for (int turn = 0; turn < turnLimit && !state.IsOver; turn++)
            {
                int choice = HighestDamageSampleSkill(state);
                int beforeTurn = state.TurnNumber;
                int beforeUses = state.GetSkillUses(choice);
                var panel = SceneComponent<BattleSkillPanel>();
                var card = panel.MoveButton(choice);
                yield return WaitFor(() => panel.IsOpen && card != null && card.isActiveAndEnabled && card.IsInteractable(),
                    "The equipped move must become selectable after the battle entrance and turn presentation.");
                yield return Click(card);
                yield return WaitFor(() => state.TurnNumber > beforeTurn,
                    "A click on " + state.Skills[choice].DisplayName + " must spend the turn.", 45f);
                yield return WaitFor(() => state.IsOver
                        ? CurrentBattleScreen().ResultPanelVisible || CurrentBattleScreen().ProgressionPlaying
                        : CurrentBattleScreen().AwaitingPlayerChoice,
                    "Combat presentation must reach the next choice or victory sequence.", 45f);
                Assert.That(state.TurnNumber, Is.EqualTo(beforeTurn + 1), "One native skill click must commit exactly one turn.");
                Assert.That(state.GetSkillUses(choice), Is.EqualTo(beforeUses - 1), "One accepted native cast must spend exactly one move use.");
            }
            var encounter = AppRoot.Instance.World.Encounter;
            Assert.That(state.IsOver && state.Victory && !state.Captured && state.EnemyHp == 0, Is.True,
                "The sample fixture must earn a real combat victory. " + encounter?.Map.Id + "/" + encounter?.Node.Id +
                " turn=" + state.TurnNumber + " ended=" + state.IsOver + " player=" + state.PlayerHp + " HP/Lv." + state.PlayerLevel +
                " enemy=" + state.EnemyHp + " HP/Lv." + state.EnemyLevel + " skills=" + string.Join(",", state.Skills.Select(skill => skill.Id)));
        }

        private MonsterDefinition ActiveDefinition()
        {
            var root = AppRoot.Instance;
            var catalog = Resources.FindObjectsOfTypeAll<MonsterDefinition>();
            return root.World.GetActiveMonster(root.Profile.StarterId,catalog);
        }

        private IEnumerator PressCollectionKey(Key key)
        {
            if(_keyboard==null||!_keyboard.added)_keyboard=InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        private static bool RequiresNode(MapNodeDefinition node, string nodeId)
        {
            return node.PrerequisiteNodeIds != null && node.PrerequisiteNodeIds.Contains(nodeId);
        }

        private static MapNodeDefinition EntryNode(MapDefinition map)
        {
            return map.Nodes.First(node => node.Trigger == NodeTrigger.None &&
                (node.PrerequisiteNodeIds == null || node.PrerequisiteNodeIds.Length == 0) &&
                string.IsNullOrEmpty(node.RequiredStoryFlag));
        }

        private static void CompleteRequirements(MapDefinition map, MapNodeDefinition node, HashSet<string> visiting)
        {
            Assert.That(visiting.Add(node.Id), Is.True, "The sample route must not contain a prerequisite cycle: " + map.Id + "/" + node.Id);
            if (node.PrerequisiteNodeIds != null)
                foreach (string id in node.PrerequisiteNodeIds)
                    CompleteFixtureNode(map, map.Nodes.Single(candidate => candidate.Id == id), visiting);
            if (!string.IsNullOrEmpty(node.RequiredStoryFlag) &&
                !AppRoot.Instance.World.Progress.HasStoryFlag(node.RequiredStoryFlag))
            {
                MapNodeDefinition grant = map.Nodes.Single(candidate => candidate.GrantedStoryFlag == node.RequiredStoryFlag);
                CompleteFixtureNode(map, grant, visiting);
            }
            visiting.Remove(node.Id);
        }

        private static void CompleteFixtureNode(MapDefinition map, MapNodeDefinition node, HashSet<string> visiting)
        {
            WorldSession session = AppRoot.Instance.World;
            if (session.Progress.HasCompleted(map.Id, node.Id)) return;
            CompleteRequirements(map, node, visiting);
            if (node.Id == "guardian")
                Assert.That(PostgameRules.IsLegacy(session.Progress), Is.True,
                    "Legacy presentation helpers must not bypass a fresh guardian's authored investigations.");
            Assert.That(session.CompleteNode(map, node), Is.True,
                "The test route fixture must save prerequisite " + map.Id + "/" + node.Id +
                "; currentMap=" + session.Progress.CurrentMapId + "; legacy=" + PostgameRules.IsLegacy(session.Progress) +
                "; reason=" + session.LastError + "; gate=" + session.GetLockedReason(map, node));
            Assert.That(session.Progress.HasCompleted(map.Id, node.Id), Is.True,
                "The fixture's accepted prerequisite must appear in committed progress: " + map.Id + "/" + node.Id);
        }

        private static void MoveFixtureToNode(MapDefinition map, MapNodeDefinition destination)
        {
            WorldSession session = AppRoot.Instance.World;
            MapNodeDefinition start = session.GetCurrentNode(map);
            var previous = new Dictionary<string, MapNodeDefinition> { { start.Id, null } };
            var queue = new Queue<MapNodeDefinition>();
            queue.Enqueue(start);
            while (queue.Count > 0 && !previous.ContainsKey(destination.Id))
            {
                MapNodeDefinition current = queue.Dequeue();
                foreach (string id in current.NeighborNodeIds)
                {
                    MapNodeDefinition next = map.Nodes.Single(candidate => candidate.Id == id);
                    if (next.Id.StartsWith("adv-", StringComparison.Ordinal) || !next.NeighborNodeIds.Contains(current.Id) || previous.ContainsKey(next.Id)) continue;
                    previous.Add(next.Id, current);
                    queue.Enqueue(next);
                }
            }
            Assert.That(previous.ContainsKey(destination.Id), Is.True,
                "The sample route must connect the fixture destination with reciprocal edges.");
            var route = new Stack<MapNodeDefinition>();
            for (MapNodeDefinition node = destination; node != start; node = previous[node.Id])
                route.Push(node);
            while (route.Count > 0)
            {
                MapNodeDefinition next = route.Pop();
                CompleteRequirements(map, next, new HashSet<string>());
                Assert.That(session.TryBeginTravel(map, next.Id), Is.True, session.LastError);
                Assert.That(session.ArriveAtNode(), Is.True, session.LastError);
            }
            Assert.That(session.GetCurrentNode(map), Is.SameAs(destination));
        }

        private IEnumerator ReachCourseLocation(MapNodeDefinition node)
        {
            var screen = CurrentMapScreen();
            var course = ActiveCampaignCourse();
            Assert.That(screen.IsPlatformerOpen, Is.True);
            Assert.That(course.SupportsLocation(screen.CurrentMap.Id, node.Id), Is.True,
                "A live fixture needs an authored checkpoint: " + node.Id);
            PrepareBattleFixtureStory(AppRoot.Instance.World, screen.CurrentMap, node);
            var point = course.GetComponentsInChildren<PlatformerStoryPoint>().Single(p => p.Matches(screen.CurrentMap.Id, node.Id));
            var body = course.GetComponentInChildren<PlatformerMotor>().GetComponent<Rigidbody2D>();
            var player = body.GetComponent<Collider2D>();
            Vector2 offset = (Vector2)player.bounds.center - body.position;
            Vector2 target = (Vector2)point.GetComponent<Collider2D>().bounds.center - offset;
            body.linearVelocity = Vector2.zero;
            if (point.RequiresTap)
                Assert.That(point.RestoreCheckpoint(), Is.True, "Missing saved landing for " + node.Id);
            else
            {
                body.transform.position = new Vector3(target.x, target.y, body.transform.position.z);
                body.position = target;
            }
            Physics2D.SyncTransforms();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            if (point.RequiresTap)
            {
                yield return WaitFor(() => screen.CanProcessPlatformerStory, "Discovery input must be available at " + node.Id);
                Assert.That(point.TryTap(), Is.True, node.Id + " must accept a deliberate tap from its saved landing. Player=" +
                    body.position + " target=" + point.GuidePosition + " reason=" + AppRoot.Instance.World.LastError);
                yield return WaitFor(() => !screen.IsPlatformerDiscoveryPlaying,
                    "The authored discovery reaction must finish before its conversation is acknowledged.");
            }
            Assert.That(AppRoot.Instance.World.GetCurrentNode(screen.CurrentMap).Id, Is.EqualTo(node.Id),
                "The authored trigger must commit the reached location. " + AppRoot.Instance.World.LastError);
        }

        private IEnumerator OpenJourneyWorldSelection()
        {
            yield return Click(CoursePauseButton("Pause Button"));
            yield return Click(CoursePauseButton("Adventure"));
            yield return WaitFor(() => CurrentMapScreen().IsWorldSelectionOpen && !CurrentMapScreen().IsModalOpen,
                "Course navigation must return to the world atlas.");
        }

        private IEnumerator ReturnHomeFromJourney()
        {
            if (CurrentMapScreen().IsPlatformerOpen)
            {
                yield return Click(CoursePauseButton("Pause Button"));
                yield return Click(CoursePauseButton("Home"));
            }
            else CurrentMapScreen().GoHome();
        }

        private IEnumerator OpenParallaxBattle(MapElement element)
        {
            ValidationSession.RequireSafeStorage();
            string mapId = element == MapElement.Water ? "tideglass-coast" : "verdant-reach";
            var prerequisites = RealmAdventureCatalog.Load().Worlds.TakeWhile(map => map.Id != mapId)
                .Select(map => "\"" + map.Id + "/" + (string.IsNullOrEmpty(map.CampaignGuardianNodeId)
                    ? map.CampaignCompletionNodeId : map.CampaignGuardianNodeId) + "\"");
            File.WriteAllText(WorldPath, "{\"version\":12,\"completedNodes\":[" + string.Join(",", prerequisites) + "]}");
            yield return LoadScene(MapPath);
            var session = AppRoot.Instance.World;
            session.ExplorationContent = true;
            var map = WorldMaps().Single(candidate => candidate.Id == mapId);
            var habitat = map.Nodes.First(node => node.Trigger == NodeTrigger.Wild && !node.RequiresCapture &&
                session.HasNodeEvent(map, node) && session.GetWildPreview(map, node, 17) != null);
            yield return OpenFixtureBattle(map, habitat);
        }

        private IEnumerator OpenWildBattle(MapElement element)
        {
            if (element != MapElement.Grass)
                SeedLegacyRouteWorld(RealmAdventureCatalog.Load().Worlds.Single(world => world.Element == element).Id);
            yield return LoadScene(MapPath);
            var map = WorldMaps().Single(candidate => candidate.Element == element);
            var session = AppRoot.Instance.World;
            var wild = map.Nodes.FirstOrDefault(node => node != null && node.Trigger == NodeTrigger.Wild &&
                (node.StandaloneGameplay || node.StandaloneWildEncounter) && !node.RequiresCapture &&
                session.GetWildPreview(map, node, 17) != null);
            Assert.That(wild, Is.Not.Null, map.Id + " must offer a current authored wild encounter.");
            yield return OpenFixtureBattle(map, wild, requireRegisteredCourse: true);
            var encounter = session.Encounter;
            Assert.That(encounter, Is.Not.Null);
            Assert.That(encounter.Node.Id, Is.EqualTo(wild.Id));
            Assert.That(FindImage("Enemy Front Art").sprite, Is.SameAs(encounter.Enemy.GetCanonicalForStage(encounter.Stage)));
        }

        private IEnumerator OpenFixtureBattle(MapDefinition map, MapNodeDefinition node, bool requireRegisteredCourse = false,
            int? battleSeed = null)
        {
            // These presentation checks start from a saved battle checkpoint. The live-course tests exercise walking and quest rewards.
            var mapScreen = CurrentMapScreen();
            mapScreen.OpenWorldSelection();
            var session = AppRoot.Instance.World;
            Assert.That(session.IsWorldUnlocked(map), Is.True,
                "Seed an accessible saved world before opening a presentation fixture: " + map.Id);
            session.SelectMap(map);
            Assert.That(session.Progress.CurrentMapId, Is.EqualTo(map.Id), session.LastError);
            PrepareBattleFixtureStory(session, map, node);
            CompleteRequirements(map, node, new HashSet<string>());
            if (session.Progress.IsWildDepleted(map.Id, node.Id))
                ArriveAtBattleFixtureLocation(session, map, EntryNode(map));
            ArriveAtBattleFixtureLocation(session, map, node);
            if (requireRegisteredCourse)
                Assert.That(mapScreen.CanEnterPlatformerWorld(map), Is.True,
                    map.Id + "/" + node.Id + " must be a restorable checkpoint in the registered course.");
            Assert.That(session.VisitNode(map, node.Id, 17), Is.EqualTo(NodeVisitResult.Battle), session.LastError);
            var encounter = session.Encounter;
            if (battleSeed.HasValue)
            {
                var monsters = NativeField<MonsterDefinition[]>(mapScreen, "_monsterCatalog");
                session.CreateBattle(AppRoot.Instance.Profile.StarterId, monsters, battleSeed.Value);
                Assert.That(session.HasPendingBattle, Is.True, session.LastError);
            }
            yield return LoadScene(BattlePath);
            var screen=CurrentBattleScreen();
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var result=typeof(BattleScreen).GetField("_resultDescription",flags)?.GetValue(screen) as Text;
            var message=typeof(BattleScreen).GetField("_message",flags)?.GetValue(screen) as Text;
            Assert.That(screen.State, Is.Not.Null,
                "Battle initialization failed. Session error: "+session.LastError+
                "; result: "+(result!=null?result.text:"<unbound>")+
                "; message: "+(message!=null?message.text:"<unbound>")+
                "; encounter: "+(encounter?.Node?.Id??"<none>")+
                "; enemy: "+(encounter?.Enemy?.Id??"<none>")+
                "; companion: "+(encounter?.CompanionId??"<none>"));
            Assert.That(session.Encounter, Is.SameAs(encounter));
        }

        // These presentation fixtures start at a chosen encounter. Keep HP, XP and items from the test.
        private static void PrepareBattleFixtureStory(WorldSession session, MapDefinition map, MapNodeDefinition node)
        {
            if (PostgameRules.IsLegacy(session.Progress)) return;
            string openingId = GameBalance.Current.OpeningEnemyNodeId;
            if (map.Id == GameBalance.Current.OpeningEnemyMapId && !session.CanReachPlatformerLocation(map, node, out _) &&
                node.GameplayRequirements?.Any?.Any(rule => rule.Kind == ScenarioConditionKind.ResolvedEncounter && rule.Key == openingId) == true)
            {
                ValidationSession.RequireSafeStorage();
                const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var opening = map.Nodes.Single(location => location.Id == openingId);
                var progress = (WorldProgress)typeof(WorldProgress).GetMethod("Copy", members).Invoke(session.Progress, null);
                var record = typeof(WorldProgress).GetMethod("RecordGameplayBattle", members);
                record.Invoke(progress, new object[] { map.Id, openingId, opening.FixedMonster.Id, true, false });
                // A committed battle publishes a new progress snapshot, which refreshes the course actors.
                typeof(WorldSession).GetProperty(nameof(WorldSession.Progress)).SetValue(session, progress);
                Assert.That(session.Save(), Is.True, session.LastError);
            }
            var missing = (node.AdventureRequiredFlags ?? Array.Empty<string>()).Where(flag => !session.Progress.HasStoryFlag(flag)).ToArray();
            if (missing.Length == 0) return;
            ValidationSession.RequireSafeStorage();
            var grant = typeof(WorldProgress).GetMethod("GrantStoryFlag", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (string flag in missing)
                grant.Invoke(session.Progress, new object[] { flag });
            Assert.That(session.Save(), Is.True, session.LastError);
        }

        private static void ArriveAtBattleFixtureLocation(WorldSession session, MapDefinition map, MapNodeDefinition node)
        {
            Assert.That(session.TryBeginPlatformerTravel(map, node.Id), Is.True, map.Id + "/" + node.Id + ": " + session.LastError);
            Assert.That(session.ArriveAtNode(), Is.True, session.LastError);
        }

        private static void AssertBattleContacts(Image enemy, Image player,
            RectTransform enemyShadow, RectTransform playerShadow, bool atRest = false, bool airborne = false)
        {
            var stage = SceneComponent<BattleStageLayout>();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var groundContact = typeof(BattleStageLayout).GetMethod("GroundContact", flags);
            var shadowOffset = typeof(BattleStageLayout).GetMethod("ShadowOffset", flags);
            foreach (var pair in new[]
                     { (art: enemy, shadow: enemyShadow), (art: player, shadow: playerShadow) })
            {
                var arguments = new object[] { pair.art };
                Vector2 ground = (Vector2)groundContact.Invoke(stage, arguments);
                if (atRest)
                {
                    Vector2 arenaContact = pair.art == enemy ? stage.EnemyGround : stage.PlayerGround;
                    Assert.That(Vector2.Distance(arenaContact, ground), Is.LessThan(.05f),
                        "The idle companion stands on the arena contact projected for this display shape.");
                }
                Vector2 offset = (Vector2)shadowOffset.Invoke(stage, arguments);
                Vector2 expected = ground + offset;
                if (airborne)
                {
                    Assert.That(pair.shadow.anchoredPosition.y, Is.LessThanOrEqualTo(expected.y + .05f),
                        "The contact shadow stays below a lifted companion.");
                    expected.y = pair.shadow.anchoredPosition.y;
                }
                var art = pair.art.rectTransform;
                Vector3 expectedWorld = art.position + art.parent.TransformVector(expected - art.anchoredPosition);
                Assert.That(Vector2.Distance(expected, pair.shadow.anchoredPosition), Is.LessThan(.05f),
                    "The contact shadow stays at the projected ground point with its authored offset.");
                Assert.That(Vector3.Distance(expectedWorld, pair.shadow.position), Is.LessThan(.05f),
                    "Scaling or refitting the portrait preserves the same contact point in world coordinates.");
            }
        }

        private static void AssertBattleOrigins(Image enemy, Image player, RectTransform enemyShadow,
            RectTransform playerShadow, Vector2 enemyOrigin, Vector2 playerOrigin, bool requireUnitScale = false)
        {
            AssertBattleContacts(enemy, player, enemyShadow, playerShadow);
            Assert.That(Vector2.Distance(enemy.rectTransform.anchoredPosition, enemyOrigin), Is.LessThan(0.05f));
            Assert.That(Vector2.Distance(player.rectTransform.anchoredPosition, playerOrigin), Is.LessThan(0.05f));
            if (requireUnitScale)
            {
                Assert.That(Vector3.Distance(enemy.transform.localScale, Vector3.one), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(player.transform.localScale, Vector3.one), Is.LessThan(0.001f));
            }
        }

        private static Vector2 GroundPointInStage(Image stage, RectTransform art)
        {
            Vector2 local = stage.rectTransform.InverseTransformPoint(art.position);
            Rect rect = stage.rectTransform.rect;
            return new Vector2((local.x - rect.xMin) / rect.width, (local.y - rect.yMin) / rect.height);
        }

        private static void AssertGroundPoint(Image stage, RectTransform art, Vector2 expected)
        {
            Assert.That(Vector2.Distance(GroundPointInStage(stage, art), expected), Is.LessThan(0.0001f),
                "Idle animation and display changes must keep the feet on the same painted arena ground.");
        }

        private static BattleAtmosphereGraphic[] SceneAtmosphereLayers() =>
            Resources.FindObjectsOfTypeAll<BattleAtmosphereGraphic>().Where(candidate =>
                candidate.gameObject.scene == SceneManager.GetActiveScene()).OrderBy(candidate => candidate.Foreground).ToArray();

        private static Image[] ScenePaintingOverlays() => new[] { FindImage("Battle Distant Painting"),
            FindImage("Battle Midground Painting"), FindImage("Battle Foreground Painting") };

        private static void AssertPaintingSprites(Sprite source, Image[] paintings)
        {
            Assert.That(source, Is.Not.Null);
            foreach (Image painting in paintings)
            {
                Assert.That(painting.overrideSprite, Is.SameAs(source), painting.name + " must share the original realm Sprite.");
                Assert.That(painting.raycastTarget, Is.False, painting.name);
            }
        }

        private static IEnumerator AssertPaintingOverlaysAtRest(Image[] paintings)
        {
            var still = paintings.Select(CaptureRenderedGraphic).ToArray();
            yield return new WaitForSecondsRealtime(0.12f);
            for (int i = 0; i < paintings.Length; i++)
                Assert.That(MaximumUvChange(still[i], CaptureRenderedGraphic(paintings[i])), Is.EqualTo(0f), paintings[i].name);
            AssertRestingPaintingUvs(paintings);
        }

        private static void AssertRestingPaintingUvs(Image[] paintings)
        {
            foreach (Image painting in paintings)
            {
                var plane = painting.GetComponent<BattleBackdropMesh>();
                Vector2 point = plane.ProjectPaintingPoint(new Vector2(.1f, plane.Depth == BattleBackdropMesh.Plane.Foreground ? .1f : .86f));
                Assert.That(plane.GetSampleUv(point), Is.EqualTo(plane.GetBaseUv(point)), painting.name + " must return to rest UVs.");
            }
        }

        private static RenderedGraphicSnapshot CaptureRenderedGraphic(Graphic graphic)
        {
            Canvas.ForceUpdateCanvases();
            Mesh mesh = graphic.canvasRenderer.GetMesh();
            return new RenderedGraphicSnapshot(mesh);
        }

        private static void AssertAtmosphereStopped(BattleEnvironmentMotion motion, BattleAtmosphereGraphic[] layers)
        {
            Assert.That(motion.IsAnimating, Is.False);
            Assert.That(motion.Phase, Is.EqualTo(0f));
            foreach (BattleAtmosphereGraphic layer in layers)
            {
                Assert.That(layer.MotionStrength, Is.EqualTo(0f));
                Assert.That(CaptureRenderedGraphic(layer).Vertices, Is.Empty,
                    "Inactive encounters must clear the native atmosphere mesh.");
            }
        }

        private static float MaximumUvChange(RenderedGraphicSnapshot first, RenderedGraphicSnapshot second)
        {
            Assert.That(second.Uvs.Length, Is.EqualTo(first.Uvs.Length));
            float maximum = 0f;
            for (int index = 0; index < first.Uvs.Length; index++)
                maximum = Mathf.Max(maximum, Vector2.Distance(first.Uvs[index], second.Uvs[index]));
            return maximum;
        }

        private static bool GeometryChanged(RenderedGraphicSnapshot first, RenderedGraphicSnapshot second)
        {
            if (first.Vertices.Length != second.Vertices.Length) return true;
            for (int index = 0; index < first.Vertices.Length; index++)
                if (Vector3.Distance(first.Vertices[index], second.Vertices[index]) > 0.01f) return true;
            return false;
        }

        private static void AssertArenaMeshCoverage(RenderedGraphicSnapshot mesh, Image image)
        {
            Assert.That(mesh.Vertices.Length, Is.GreaterThanOrEqualTo(4), "The static native surface must cover the viewport.");
            Assert.That(mesh.Triangles.Length, Is.GreaterThanOrEqualTo(6));
            Rect bounds = image.GetPixelAdjustedRect();
            Assert.That(mesh.Vertices.Min(point => point.x), Is.EqualTo(bounds.xMin).Within(0.001f));
            Assert.That(mesh.Vertices.Max(point => point.x), Is.EqualTo(bounds.xMax).Within(0.001f));
            Assert.That(mesh.Vertices.Min(point => point.y), Is.EqualTo(bounds.yMin).Within(0.001f));
            Assert.That(mesh.Vertices.Max(point => point.y), Is.EqualTo(bounds.yMax).Within(0.001f));
            foreach (Vector2 uv in mesh.Uvs)
            {
                Assert.That(uv.x, Is.InRange(0f, 1f));
                Assert.That(uv.y, Is.InRange(0f, 1f));
            }
            Vector2 left = RenderedUvAt(mesh, new Vector2(bounds.xMin, bounds.center.y));
            Vector2 right = RenderedUvAt(mesh, new Vector2(bounds.xMax, bounds.center.y));
            Vector2 bottom = RenderedUvAt(mesh, new Vector2(bounds.center.x, bounds.yMin));
            Vector2 top = RenderedUvAt(mesh, new Vector2(bounds.center.x, bounds.yMax));
            float horizontalTexelsPerUnit = (right.x - left.x) * image.sprite.texture.width / bounds.width;
            float verticalTexelsPerUnit = (top.y - bottom.y) * image.sprite.texture.height / bounds.height;
            Assert.That(horizontalTexelsPerUnit, Is.EqualTo(verticalTexelsPerUnit).Within(0.001f),
                "The arena must cover its rectangle without stretching the painted image.");
        }

        private static Vector2 RenderedUvAt(RenderedGraphicSnapshot mesh, Vector2 point)
        {
            for (int index = 0; index < mesh.Triangles.Length; index += 3)
            {
                int ia = mesh.Triangles[index];
                int ib = mesh.Triangles[index + 1];
                int ic = mesh.Triangles[index + 2];
                Vector2 a = mesh.Vertices[ia];
                Vector2 b = mesh.Vertices[ib];
                Vector2 c = mesh.Vertices[ic];
                Vector2 ab = b - a;
                Vector2 ac = c - a;
                Vector2 ap = point - a;
                float determinant = ab.x * ac.y - ab.y * ac.x;
                if (Mathf.Abs(determinant) < 0.00001f) continue;
                float u = (ap.x * ac.y - ap.y * ac.x) / determinant;
                float v = (ab.x * ap.y - ab.y * ap.x) / determinant;
                if (u < -0.0001f || v < -0.0001f || u + v > 1.0001f) continue;
                return mesh.Uvs[ia] * (1f - u - v) + mesh.Uvs[ib] * u + mesh.Uvs[ic] * v;
            }
            Assert.Fail("The rendered arena must cover the sampled ground or boundary point " + point + ".");
            return Vector2.zero;
        }

        private static void AssertVisibleElementAtmosphere(RenderedGraphicSnapshot mesh, MapElement element)
        {
            Assert.That(mesh.Vertices.Length, Is.InRange(12, 12000), "Ambient geometry must be visible and bounded.");
            Assert.That(mesh.Triangles.Length, Is.GreaterThan(6));
            Vector3 total = Vector3.zero;
            float weight = 0f;
            int visible = 0;
            foreach (Color32 color in mesh.Colors)
            {
                if (color.a <= 4) continue;
                visible++;
                float alpha = color.a / 255f;
                total += new Vector3(color.r, color.g, color.b) / 255f * alpha;
                weight += alpha;
            }
            Assert.That(visible, Is.GreaterThan(8), "Atmosphere needs visible colored vertices in each depth layer.");
            Vector3 tint = total / weight;
            if (element == MapElement.Water)
            {
                Assert.That(tint.z, Is.GreaterThan(tint.x + 0.08f), "Water mist and spray must carry a cool blue tint.");
                Assert.That(tint.y, Is.GreaterThan(tint.x));
            }
            else if (element == MapElement.Fire)
            {
                Assert.That(tint.x, Is.GreaterThan(tint.y + 0.2f), "Fire embers and glow must carry a warm tint.");
                Assert.That(tint.y, Is.GreaterThan(tint.z + 0.1f));
            }
            else
            {
                Assert.That(tint.y, Is.GreaterThan(tint.z + 0.08f), "Grass leaves and haze must carry a green and gold tint.");
                Assert.That(tint.x, Is.GreaterThan(tint.z));
            }
        }

        private sealed class RenderedGraphicSnapshot
        {
            public readonly Vector3[] Vertices;
            public readonly Vector2[] Uvs;
            public readonly Color32[] Colors;
            public readonly int[] Triangles;

            public RenderedGraphicSnapshot(Mesh mesh)
            {
                Vertices = mesh != null ? mesh.vertices : Array.Empty<Vector3>();
                Uvs = mesh != null ? mesh.uv : Array.Empty<Vector2>();
                Colors = mesh != null ? mesh.colors32 : Array.Empty<Color32>();
                Triangles = mesh != null ? mesh.triangles : Array.Empty<int>();
            }
        }

        private IEnumerator OpenMap(bool legacyRoute = false)
        {
            if (legacyRoute) SeedLegacyRouteWorld();
            yield return LoadScene(MapPath);
            Assert.That(AppRoot.Instance, Is.Not.Null);
            Assert.That(CurrentMapScreen().CurrentMap, Is.Not.Null,
                "The world must initialize before entering its course. reason=" + AppRoot.Instance.World.LastError +
                "; recovery=" + Resources.FindObjectsOfTypeAll<Button>().Any(button =>
                    button.gameObject.scene == SceneManager.GetActiveScene() && button.name == "Retry Journey Save" && button.gameObject.activeInHierarchy));
            Assert.That(CurrentMapScreen().IsModalOpen, Is.False);
            yield return EnterWorld(CurrentMapScreen().CurrentMap.Id);
        }

        private IEnumerator ReloadExploration()
        {
            yield return LoadScene(MapPath);
            if (CurrentMapScreen().IsWorldSelectionOpen)
                yield return EnterWorld(CurrentMapScreen().CurrentMap.Id);
            Assert.That(CurrentMapScreen().IsPlatformerOpen, Is.True);
        }

        private IEnumerator EnterWorld(string worldId)
        {
            WorldMapScreen screen = CurrentMapScreen();
            if(screen.IsPlatformerOpen&&screen.CurrentMap.Id==worldId)yield break;
            Assert.That(screen.IsWorldSelectionOpen, Is.True, "A different world is entered from its selection node.");
            var atlas = SceneComponent<WorldSelectionView>();
            MapDefinition destination = WorldMaps().Single(map => map.Id == worldId);
            WorldSession session = AppRoot.Instance.World;
            Assert.That(session.IsWorldUnlocked(destination), Is.True, session.GetWorldLockedReason(destination));
            Assert.That(screen.CanEnterPlatformerWorld(destination), Is.True, "The Atlas fixture needs an authored saved checkpoint.");
            // Center through the same authored atlas action as Recenter, away from the overlaid guide panel.
            atlas.FocusRealm(destination);
            atlas.RestoreFocus(destination);
            Button button = FindButton("WorldNode_" + worldId);
            yield return WaitForAtlasNodePointer(button);
            yield return Click(button);
            Assert.That(atlas.InspectedMap, Is.SameAs(destination));
            Assert.That(screen.IsSelectingWorld, Is.False, "Selecting an island only updates its preview.");
            yield return Click(FindButton("WorldSelectionExploreButton"));
            float entryStarted = Time.realtimeSinceStartup;
            float entryUnscaled = Time.unscaledTime;
            int entryFrame = Time.frameCount;
            Func<string> entryState = () => "WORLD_ENTRY target=" + worldId + "; current=" + screen.CurrentMap.Id +
                "; saved=" + session.Progress.CurrentMapId + "; selecting=" + screen.IsSelectingWorld +
                "; field=" + screen.IsPlatformerOpen + "; atlas=" + screen.IsWorldSelectionOpen +
                "; modal=" + screen.IsModalOpen + "; sessionTravel=" + session.IsTravelling +
                "; active=" + screen.isActiveAndEnabled + "; loading=" + screen.IsLoading +
                "; realtime=" + (Time.realtimeSinceStartup-entryStarted).ToString("F3") +
                "; unscaled=" + (Time.unscaledTime-entryUnscaled).ToString("F3") +
                "; frames=" + (Time.frameCount-entryFrame) + "; scale=" + Time.timeScale +
                "; avatar=" + atlas.AvatarPosition + "; destination=" + atlas.ArrivalPosition(destination) +
                "; reason=" + session.LastError + "; feedback=" + FindText("World Selection Feedback").text;
            TestContext.WriteLine(entryState());
            bool entryReported = false;
            yield return WaitFor(() =>
            {
                bool arrived = !screen.IsSelectingWorld && screen.IsPlatformerOpen && screen.CurrentMap.Id == worldId;
                if (!entryReported && (arrived || Time.realtimeSinceStartup-entryStarted >= TimeoutSeconds))
                { TestContext.WriteLine(entryState()); entryReported = true; }
                return arrived;
            },
                "The avatar must arrive at the selected world before its platformer course opens.");
            Assert.That(screen.IsWorldSelectionOpen, Is.False);
            Assert.That(AppRoot.Instance.World.Progress.CurrentMapId, Is.EqualTo(worldId));
            if (Object.FindAnyObjectByType<JourneyIntroductionView>()?.IsPlaying == true)
                yield return SkipAdventureCinematic("first-visit-" + worldId);
            yield return null;
        }

        private IEnumerator SkipAdventureCinematic(string receipt)
        {
            bool Seen() => AppRoot.Instance.World.Progress.HasStoryFlag("adventure-presentation/" + receipt);
            yield return WaitFor(() => Seen() ||
                Object.FindAnyObjectByType<JourneyIntroductionView>()?.IsPlaying == true,
                "The adventure cinematic should appear for " + receipt);
            if (!Seen())
            {
                var view = Object.FindAnyObjectByType<JourneyIntroductionView>();
                view.SendMessage("OnApplicationFocus", true);
                yield return WaitFor(() => Seen() || view.CanAdvancePresentation,
                    "The loading overlay must release the cinematic.");
                if (receipt == "campaign-ending" || receipt == "first-visit-aevareth-origin-realm")
                    yield return UiAuditRecorder.Capture(receipt);
                if (!Seen()) yield return Click(FindButton("IntroductionContinueButton"));
            }
            yield return WaitFor(Seen, "Closing the cinematic should save " + receipt);
            yield return null;
        }

        private static MapDefinition[] WorldMaps() => SceneComponent<WorldSelectionView>()
            .GetComponentsInChildren<WorldSelectionNodeView>(true).Select(node => node.Map)
            .Where(map => map != null).OrderBy(map => map.Element).ToArray();

        private static IEnumerator LoadScene(string path)
        {
            Assert.That(Application.CanStreamedLevelBeLoaded(path), Is.True, "The adventure scene must be enabled: " + path);
            AsyncOperation loading = SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
            Assert.That(loading, Is.Not.Null);
            yield return loading;
            if (path == MapPath)
                yield return WaitFor(() => CurrentMapScreen().CurrentMap != null,
                    "The independent starting course must load before the world is ready.", SceneLoadTimeoutSeconds);
            yield return WaitForScene(path);
            if (path == BattlePath)
                yield return WaitFor(() => !CurrentBattleScreen().IsPresentingAction,
                    "The authored prism deployment must finish before battle pointer interaction.");
            RecoveryTestClock.FreezeSystemClock(AppRoot.Instance?.World);
        }

        private static IEnumerator WaitForScene(string path, float loadingOverlayTimeout = TimeoutSeconds)
        {
            // Scene loading can remain asynchronous beyond an interaction deadline.
            // Keep native-input readiness on its normal interaction budget after the overlay releases.
            Action<string, float> report = (phase, started) => TestContext.WriteLine(
                "SCENE_TRANSITION phase=" + phase + " target=" + path +
                " actual=" + SceneManager.GetActiveScene().path +
                " loaderVisible=" + GildedLoadingScreen.IsVisible +
                " phaseBudgetSeconds=" + (phase == "activation" ? SceneLoadTimeoutSeconds : loadingOverlayTimeout) +
                " phaseElapsedSeconds=" + (Time.realtimeSinceStartup - started).ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
            float phaseStarted = Time.realtimeSinceStartup;
            bool reported = false;
            yield return WaitFor(() =>
            {
                bool ready = SceneManager.GetActiveScene().path == path;
                if (!reported && (ready || Time.realtimeSinceStartup - phaseStarted >= SceneLoadTimeoutSeconds))
                { report("activation", phaseStarted); reported = true; }
                return ready;
            }, "The requested adventure scene should become active: " + path, SceneLoadTimeoutSeconds);
            phaseStarted = Time.realtimeSinceStartup;
            reported = false;
            yield return WaitFor(() =>
            {
                bool ready = !GildedLoadingScreen.IsVisible;
                if (!reported && (ready || Time.realtimeSinceStartup - phaseStarted >= loadingOverlayTimeout))
                { report("loader-hidden", phaseStarted); reported = true; }
                return ready;
            }, "The activated adventure scene should finish its loading overlay: " + path, loadingOverlayTimeout);
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(path), "Dismissing the loading overlay must retain the requested destination.");
            yield return null;
            yield return WaitFor(() => EventSystem.current != null &&
                EventSystem.current.currentInputModule != null && EventSystem.current.currentInputModule.isActiveAndEnabled,
                "The authored scene should enable its native UI input module.");
            yield return WaitFor(() => Resources.FindObjectsOfTypeAll<CanvasGroup>()
                    .Where(group => group.gameObject.scene == SceneManager.GetActiveScene() &&
                        group.isActiveAndEnabled && group.GetComponent<Canvas>() != null)
                    .All(group => group.alpha >= 0.99f),
                "The visible scene entrance should finish before pointer interaction.");
            yield return null;
        }

        private static IEnumerator WaitForBattleAction()
        {
            yield return WaitFor(() => CurrentBattleScreen().State.IsOver
                    ? FindObject("Battle Result Content").activeInHierarchy
                    : FindButton("BattleRetreatButton", false).interactable,
                "The battle action should finish its feedback and enable the next action or result.");
            yield return null;
        }

        private IEnumerator Click(Selectable button, bool requireInteractable = true)
        {
            Assert.That(button.isActiveAndEnabled, Is.True, button.name + " must be visible.");
            if (requireInteractable)
                Assert.That(button.interactable, Is.True, button.name + " must be ready for a pointer click.");
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            Canvas canvas = button.GetComponentInParent<Canvas>();
            Vector2 position = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera,
                rect.TransformPoint(rect.rect.center));
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
            yield return null;
            InputSystem.QueueStateEvent(_mouse,
                new MouseState { position = position }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
            yield return null;
        }

        private IEnumerator Hover(Button button)
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            Canvas canvas = button.GetComponentInParent<Canvas>();
            Vector2 point = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera,
                rect.TransformPoint(rect.rect.center));
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = point });
            yield return null;
            yield return null;
        }

        private static IEnumerator WaitForAtlasNodePointer(Button button)
        {
            var hits = new List<RaycastResult>();
            var rect = (RectTransform)button.transform;
            var canvas = button.GetComponentInParent<Canvas>();
            Vector2? previous = null;
            yield return WaitFor(() =>
            {
                Canvas.ForceUpdateCanvases();
                Vector2 point = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, rect.TransformPoint(rect.rect.center));
                bool still = previous.HasValue && Vector2.Distance(previous.Value, point) < .5f;
                previous = point;
                if (!still) return false;
                hits.Clear();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
                return hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button;
            }, "The focused Atlas marker settles and accepts native pointer input: " + button.name);
        }

        private static string WorldNodeStatus(MapDefinition map) => FindButton("WorldNode_" + map.Id)
            .GetComponentsInChildren<Text>(true).Single(text => text.name == "World Node Status").text;

        private static Button FindButton(string name, bool requireInteractable = true)
        {
            Button button = FindComponent<Button>(name);
            if (requireInteractable)
                Assert.That(button.isActiveAndEnabled && button.interactable, Is.True, name + " must be ready.");
            return button;
        }

        private static void AssertMinimalResultOutcome(string outcome)
        {
            var title=FindText("Result Fallback Title");
            Assert.That(title.gameObject.activeInHierarchy,Is.True);
            Assert.That(title.text,Is.EqualTo(outcome));
            foreach(string name in new[]{"Result Title Artwork","Result Element Background"})
            {
                var image=FindImage(name);
                Assert.That(image.isActiveAndEnabled,Is.False,"Result refresh must preserve the plain parchment presentation.");
                Assert.That(image.sprite,Is.Null,"The replaced decoration must not retain an artwork dependency.");
            }
        }

        private static Image FindImage(string name) => FindComponent<Image>(name);
        private static Text FindText(string name) => FindComponent<Text>(name);

        private static T FindComponent<T>(string name) where T : Component
        {
            T component = Resources.FindObjectsOfTypeAll<T>().SingleOrDefault(candidate =>
                candidate.gameObject.scene == SceneManager.GetActiveScene() && candidate.name == name);
            Assert.That(component, Is.Not.Null, "The active scene should expose " + name + ".");
            return component;
        }

        private static GameObject FindObject(string name)
        {
            GameObject found = Resources.FindObjectsOfTypeAll<GameObject>().SingleOrDefault(candidate =>
                candidate.scene == SceneManager.GetActiveScene() && candidate.name == name);
            Assert.That(found, Is.Not.Null, "The active scene should expose " + name + ".");
            return found;
        }

        private static WorldMapScreen CurrentMapScreen() => SceneComponent<WorldMapScreen>();
        private static BattleScreen CurrentBattleScreen() => SceneComponent<BattleScreen>();

        private static T SceneComponent<T>() where T : Component
        {
            T component = Resources.FindObjectsOfTypeAll<T>().SingleOrDefault(candidate =>
                candidate.gameObject.scene == SceneManager.GetActiveScene());
            Assert.That(component, Is.Not.Null, "The active scene must own " + typeof(T).Name + ".");
            return component;
        }

        private static IEnumerator WaitFor(Func<bool> condition, string message, float timeoutSeconds = TimeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(condition(), Is.True, message);
        }

        private static IEnumerator DestroyAppRoots()
        {
            foreach (AppRoot root in Resources.FindObjectsOfTypeAll<AppRoot>().Where(root =>
                         root.gameObject.scene.IsValid() && root.gameObject.scene.isLoaded))
                Object.Destroy(root.gameObject);
            yield return null;
        }

        private void RestoreBlockedWorldPath()
        {
            Action restore = _restoreBlockedWorldPath; _restoreBlockedWorldPath = null; restore?.Invoke();
        }

        private void DisposeFixture()
        {
            _restoreMotionPreference?.Invoke();_restoreMotionPreference=null;
            RestoreBlockedWorldPath();
            if (_ignoreHostState != null) InputSystem.onEvent -= _ignoreHostState;
            _ignoreHostState = null;
            if (_mouse != null && _mouse.added) InputSystem.RemoveDevice(_mouse);
            _mouse = null;
            if (_scrollTouch != null && _scrollTouch.added) InputSystem.RemoveDevice(_scrollTouch);
            _scrollTouch = null;
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            _keyboard = null;
            _inputScope?.Dispose();
            _inputScope = null;
            try { _worldFiles?.Dispose(); }
            finally
            {
                _worldFiles = null;
                _profileFiles?.Dispose();
                _profileFiles = null;
                _adFiles?.Dispose();
                _adFiles = null;
            }
        }

        private sealed class BackgroundInputScope : IDisposable
        {
            private readonly InputSettings _settings = InputSystem.settings;
            private readonly InputSettings.BackgroundBehavior _background;
            private readonly InputSettings.EditorInputBehaviorInPlayMode _editorInput;

            public BackgroundInputScope()
            {
                _background = _settings.backgroundBehavior;
                _editorInput = _settings.editorInputBehaviorInPlayMode;
                _settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                _settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            }

            public void Dispose()
            {
                _settings.backgroundBehavior = _background;
                _settings.editorInputBehaviorInPlayMode = _editorInput;
            }
        }
    }
}
