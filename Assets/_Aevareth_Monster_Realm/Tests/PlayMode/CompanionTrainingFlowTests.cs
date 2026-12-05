using System;
using System.Collections;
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
    /// <summary>Authored-scene training flows; only the isolated validation identity may run these fixtures.</summary>
    public sealed class CompanionTrainingFlowTests
    {
        private const string HomePath = "Assets/_Aevareth_Monster_Realm/Scenes/Home/Home.unity";
        private const string MapPath = "Assets/_Aevareth_Monster_Realm/Scenes/World Map/World Map.unity";
        private const string StarterId = "flampio", TraineeId = "aquafin";
        private const float TimeoutSeconds = 12f;
        private const float SceneLoadTimeoutSeconds = 180f;
        private JourneyProfileFileScope _profileFiles, _worldFiles;
        private BackgroundInputScope _backgroundInput;
        private Mouse _mouse;
        private Keyboard _keyboard;
        private Gamepad _gamepad;
        private Action<InputEventPtr, InputDevice> _ignoreHostState;
        private bool _ownsFixture;
        private static string ProfilePath => JourneySavePaths.ProfilePath;
        private static string WorldPath => JourneySavePaths.WorldPath;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ValidationSession.RequireSafeStorage();
            _ownsFixture = true;
            yield return DestroyAppRoots();
            try
            {
                _profileFiles = new JourneyProfileFileScope(ProfilePath);
                _worldFiles = new JourneyProfileFileScope(WorldPath);
                new JourneyProfileStore(ProfilePath).Save(new JourneyProfile("wanderer", StarterId, "Train Aelia", 21, JourneyOnboardingStage.Complete));
                // A version-14 save keeps its unsaved recovery and skill fields; its EXP uses the legacy curve and migrates to level 45.
                File.WriteAllText(WorldPath, "{\"version\":14,\"activeMonsterId\":\"" + StarterId + "\"," +
                    "\"equippedMonsterIds\":[\"" + StarterId + "\",\"" + TraineeId + "\"]," +
                    "\"capturedMonsterIds\":[\"" + TraineeId + "\"],\"monsterExperience\":[{\"monsterId\":\"" + TraineeId +
                    "\",\"experience\":" + 10 * 44 * 47 + "}]," +
                    "\"inventory\":[{\"itemId\":\"" + ItemIds.LearnSkillItem + "\",\"count\":1}]," +
                    "\"monsterHealth\":[{\"monsterId\":\"" + TraineeId + "\",\"hp\":7}]}" );
                _backgroundInput = new BackgroundInputScope();
                _mouse = InputSystem.AddDevice<Mouse>();
                _keyboard = InputSystem.AddDevice<Keyboard>();
                _gamepad = InputSystem.AddDevice<Gamepad>();
                _ignoreHostState = (eventPtr, device) =>
                {
                    if (device != _mouse && device != _keyboard && device != _gamepad &&
                        (eventPtr.IsA<StateEvent>() || eventPtr.IsA<DeltaStateEvent>())) eventPtr.handled = true;
                };
                InputSystem.onEvent += _ignoreHostState;
            }
            catch { DisposeFixture(); throw; }
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (!_ownsFixture) yield break;
            try
            {
                Scene previous = SceneManager.GetActiveScene();
                Scene cleanup = SceneManager.CreateScene("CompanionTrainingCleanup-" + Guid.NewGuid().ToString("N"));
                SceneManager.SetActiveScene(cleanup);
                if (previous.IsValid() && previous.isLoaded)
                {
                    AsyncOperation unloading = SceneManager.UnloadSceneAsync(previous);
                    if (unloading != null) yield return unloading;
                }
                yield return DestroyAppRoots();
            }
            finally { DisposeFixture(); _ownsFixture = false; }
        }

        [UnityTest]
        public IEnumerator HomeInlinePortraitTrainsANonActiveCompanionAndReopeningSavesEachPointOnlyOnce()
        {
            yield return LoadScene(HomePath);var home=SceneComponent<HomeScreen>();var farm=Find<ScrollRect>("Monster Collection");var collection=home.CollectionView;
            var trainee=Definition(TraineeId);var session=AppRoot.Instance.World;int points=session.Progress.GetFreeStatPoints(trainee),hp=session.Progress.GetMonsterHp(trainee);
            var allocation=session.Progress.GetAllocation(TraineeId);var next=allocation;next.Hp++;
            int oldMaximum=session.Progress.GetMonsterStats(trainee).MaxHp,expectedMaximum=MonsterStats.For(trainee,session.Progress.GetMonsterLevel(TraineeId),next).MaxHp;
            int expectedHp=Math.Min(expectedMaximum,hp+expectedMaximum-oldMaximum);string profile=File.ReadAllText(ProfilePath);float timeScale=Time.timeScale;
            AssertRetiredTrainingRoutes();yield return OpenTrainingWithPointer(collection);
            Assert.That(home.IsCollectionOpen&&SceneComponent<MonsterCodexView>().IsDetailOpen,Is.True);Assert.That(collection.IsOpen,Is.False);
            yield return WaitFor(()=>!farm.enabled,"Growth pauses the underlying inline collection.");Assert.That(session.Progress.ActiveMonsterId,Is.EqualTo(StarterId));
            yield return FocusAndClick(Find<Button>("Monster Allocate Hp"));Assert.That(session.Progress.GetMonsterHp(trainee),Is.EqualTo(expectedHp));
            Assert.That(session.Progress.GetMonsterStats(trainee).MaxHp,Is.EqualTo(expectedMaximum));Assert.That(session.Progress.GetFreeStatPoints(trainee),Is.EqualTo(points-1));
            var skill = EligibleUnequippedSkill(session, trainee);
            yield return LearnAndEquip(skill, 2);
            var loaded=new WorldSession(WorldPath);
            Assert.That(loaded.Progress.GetAllocation(TraineeId).Hp,Is.EqualTo(1));Assert.That(loaded.Progress.GetKnownSkillIds(trainee),Does.Contain(skill.Id));
            Assert.That(loaded.Progress.GetEquippedSkills(trainee)[2].Id,Is.EqualTo(skill.Id));Assert.That(loaded.Progress.GetEquippedSkills(trainee).Select(m=>m.Id).Distinct().Count(),Is.EqualTo(4));
            Assert.That(loaded.Progress.GetItemCount(ItemIds.LearnSkillItem), Is.Zero);
            Assert.That(loaded.Progress.ActiveMonsterId,Is.EqualTo(StarterId));Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(profile));
            yield return Press(Key.Escape);
            yield return WaitFor(() => !SceneComponent<MonsterCodexView>().IsOpen && !home.IsCollectionOpen && !collection.IsOpen,
                "Closing shared growth must finish its card transition.");
            yield return WaitFor(()=>farm.enabled,"Closing direct Growth restores inline browsing.");Assert.That(Find<Button>("ExploreButton").interactable,Is.True);
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(TrainingButton(collection).gameObject));
            yield return OpenTrainingWithPointer(collection);yield return FocusAndClick(Find<Button>("Monster Allocate Offence"));loaded=new WorldSession(WorldPath);
            Assert.That(loaded.Progress.GetAllocation(TraineeId).Offence,Is.EqualTo(1));Assert.That(loaded.Progress.GetAllocation(TraineeId).Total,Is.EqualTo(2),"Reopening binds one point-spend listener.");
            Assert.That(loaded.Progress.GetFreeStatPoints(trainee),Is.EqualTo(points-2));Assert.That(loaded.Progress.GetMonsterHp(trainee),Is.EqualTo(expectedHp));
            string beforeDisable=File.ReadAllText(WorldPath);var codex=SceneComponent<MonsterCodexView>();codex.gameObject.SetActive(false);yield return null;
            Assert.That(codex.IsOpen||home.IsCollectionOpen,Is.False);Assert.That(farm.enabled,Is.True);Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(beforeDisable));
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(TrainingButton(collection).gameObject));
            int maximum=session.Progress.GetMonsterStats(trainee).MaxHp,coins=session.Progress.Coins;
            Assert.That(session.TryRecoverCompanions(StarterId,Resources.FindObjectsOfTypeAll<MonsterDefinition>()),Is.True,session.LastError);
            Assert.That(new WorldSession(WorldPath).Progress.GetMonsterHp(trainee),Is.EqualTo(maximum));Assert.That(session.Progress.Coins,Is.EqualTo(coins));
            Assert.That(session.Progress.ActiveMonsterId,Is.EqualTo(StarterId));Assert.That(Time.timeScale,Is.EqualTo(timeScale));Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(profile));
        }
        [UnityTest]
        public IEnumerator HomeGrowthAllocatesFixedStatGainsAndPersistsThem()
        {
            yield return LoadScene(HomePath);
            var home=SceneComponent<HomeScreen>();var trainee=Definition(TraineeId);var session=AppRoot.Instance.World;
            var before=session.Progress.GetMonsterStats(trainee);int hp=session.Progress.GetMonsterHp(trainee);
            int points=session.Progress.GetFreeStatPoints(trainee);
            yield return OpenTrainingWithPointer(home.CollectionView);
            yield return FocusAndClick(Find<Button>("Monster Allocate Hp"));
            Assert.That(session.Progress.GetMonsterStats(trainee).MaxHp,Is.EqualTo(before.MaxHp+5));
            Assert.That(session.Progress.GetMonsterHp(trainee),Is.EqualTo(hp+5));
            yield return FocusAndClick(Find<Button>("Monster Allocate Offence"));
            Assert.That(session.Progress.GetMonsterStats(trainee).Offence,Is.EqualTo(before.Offence+1));
            yield return FocusAndClick(Find<Button>("Monster Allocate Defence"));
            Assert.That(session.Progress.GetMonsterStats(trainee).Defence,Is.EqualTo(before.Defence+1));
            yield return FocusAndClick(Find<Button>("Monster Allocate Critical"));
            Assert.That(session.Progress.GetMonsterStats(trainee).CriticalChance,Is.EqualTo(before.CriticalChance+.005f).Within(.00001f));
            Assert.That(session.Progress.GetFreeStatPoints(trainee),Is.EqualTo(points-4));
            var reopened=new WorldSession(WorldPath);var stats=reopened.Progress.GetMonsterStats(trainee);
            Assert.That(stats.MaxHp,Is.EqualTo(before.MaxHp+5));Assert.That(stats.Offence,Is.EqualTo(before.Offence+1));
            Assert.That(stats.Defence,Is.EqualTo(before.Defence+1));Assert.That(stats.CriticalChance,Is.EqualTo(before.CriticalChance+.005f).Within(.00001f));
            Assert.That(reopened.Progress.GetMonsterHp(trainee),Is.EqualTo(hp+5));
            Assert.That(reopened.Progress.GetAllocation(TraineeId).Total,Is.EqualTo(4));
        }
        [UnityTest]
        public IEnumerator GrowthPreviewsTheNextSpecializedDefenceGainBeforeItSaves()
        {
            int spent = GameBalance.Current.DefenceSpecializationStart;
            string saved = File.ReadAllText(WorldPath).TrimEnd();
            File.WriteAllText(WorldPath, saved.Substring(0, saved.Length - 1) +
                ",\"statAllocations\":[{\"monsterId\":\"" + TraineeId + "\",\"defence\":" + spent + "}]}");
            yield return LoadScene(HomePath);
            var session = AppRoot.Instance.World;
            var trainee = Definition(TraineeId);
            int defence = session.Progress.GetMonsterStats(trainee).Defence;
            int free = session.Progress.GetFreeStatPoints(trainee);
            string before = File.ReadAllText(WorldPath);
            yield return OpenTrainingWithPointer(SceneComponent<HomeScreen>().CollectionView);
            var button = Find<Button>("Monster Allocate Defence");
            var value = button.transform.parent.GetComponentsInChildren<Text>().Single(label => label.name == "Monster Stat Value");
            Assert.That(value.text, Is.EqualTo(defence + " · +3"));
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AEVARETH_UI_AUDIT_DIR")))
                yield return AdventureFlowTests.CapturePartyUiPortrait(SceneComponent<MonsterCodexView>(), "defence-specialization-growth");
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(before));
            yield return FocusAndClick(button);
            var persisted = new WorldSession(WorldPath).Progress;
            Assert.That(persisted.GetAllocation(TraineeId).Defence, Is.EqualTo(spent + 1));
            Assert.That(persisted.GetMonsterStats(trainee).Defence, Is.EqualTo(defence + 3));
            Assert.That(persisted.GetFreeStatPoints(trainee), Is.EqualTo(free - 1));
        }

        [UnityTest]
        public IEnumerator GrowthPreviewsTheNextSpecializedCriticalGainBeforeItSaves()
        {
            int spent = GameBalance.Current.CriticalSpecializationStart;
            string saved = File.ReadAllText(WorldPath).TrimEnd();
            File.WriteAllText(WorldPath, saved.Substring(0, saved.Length - 1) +
                ",\"statAllocations\":[{\"monsterId\":\"" + TraineeId + "\",\"critical\":" + spent + "}]}");
            yield return LoadScene(HomePath);
            var session = AppRoot.Instance.World;
            var trainee = Definition(TraineeId);
            float chance = session.Progress.GetMonsterStats(trainee).CriticalChance;
            int free = session.Progress.GetFreeStatPoints(trainee);
            string before = File.ReadAllText(WorldPath);
            yield return OpenTrainingWithPointer(SceneComponent<HomeScreen>().CollectionView);
            var button = Find<Button>("Monster Allocate Critical");
            var value = button.transform.parent.GetComponentsInChildren<Text>().Single(label => label.name == "Monster Stat Value");
            Assert.That(value.text, Is.EqualTo((chance * 100f).ToString("0.#") + "% · +1%"));
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AEVARETH_UI_AUDIT_DIR")))
                yield return AdventureFlowTests.CapturePartyUiPortrait(SceneComponent<MonsterCodexView>(), "critical-specialization-growth");
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(before));
            yield return FocusAndClick(button);
            var persisted = new WorldSession(WorldPath).Progress;
            Assert.That(persisted.GetAllocation(TraineeId).Critical, Is.EqualTo(spent + 1));
            Assert.That(persisted.GetMonsterStats(trainee).CriticalChance, Is.EqualTo(chance + .01f).Within(.00001f));
            Assert.That(persisted.GetFreeStatPoints(trainee), Is.EqualTo(free - 1));
        }

        [UnityTest]
        public IEnumerator FieldReturnsHomeForSkillsAndTheLastLockedMoveRemainsReadOnlyWithSavedLocation()
        {
            yield return LoadScene(MapPath);
            var screen = SceneComponent<WorldMapScreen>();
            yield return WaitFor(() => screen.CurrentMap != null && screen.IsWorldSelectionOpen && !screen.IsModalOpen,
                "The initial course must initialize before the Atlas accepts input.");
            string worldId = screen.CurrentMap.Id;
            yield return Click(Find<Button>("WorldNode_" + worldId));
            yield return Click(Find<Button>("WorldSelectionExploreButton"));
            yield return WaitFor(()=>screen.IsPlatformerOpen&&!screen.IsSelectingWorld,"The actual world entrance opens the field.");
            var session = AppRoot.Instance.World;
            string arrival = "adventure-presentation/first-visit-" + worldId;
            if (!session.Progress.HasStoryFlag(arrival))
            {
                var intro = Object.FindAnyObjectByType<JourneyIntroductionView>();
                yield return WaitFor(() => intro != null && intro.IsPlaying, "The actual course arrival must open.");
                intro.SendMessage("OnApplicationFocus", true);
                yield return WaitFor(() => intro.CanAdvancePresentation, "The course arrival must accept input.");
                yield return Click(Find<Button>("IntroductionContinueButton"));
                yield return WaitFor(() => session.Progress.HasStoryFlag(arrival), "The arrival must save its completed receipt.");
            }
            string nodeId=session.Progress.GetCurrentNodeId(worldId),profile=File.ReadAllText(ProfilePath);int coins=session.Progress.Coins;
            AssertRetiredTrainingRoutes();
            yield return WaitFor(()=>!screen.IsLoading&&!screen.IsTravelling&&!screen.IsModalOpen&&CourseButton("Pause Button").IsInteractable(),"Pause input is ready after entering the saved course.");
            yield return FocusAndClick(CourseButton("Pause Button"));
            yield return FocusAndClick(CourseButton("Home"));yield return LoadSceneWait(HomePath);
            var home=SceneComponent<HomeScreen>();var collection=home.CollectionView;var trainee=Definition(TraineeId);yield return OpenTrainingWithPointer(collection);
            yield return FocusAndClick(Find<Button>("Monster Allocate Defence"));
            var skill = EligibleUnequippedSkill(session, trainee);
            yield return LearnAndEquip(skill, 0);
            Assert.That(new WorldSession(WorldPath).Progress.GetAllocation(TraineeId).Defence,Is.EqualTo(1));Assert.That(new WorldSession(WorldPath).Progress.GetEquippedSkills(trainee)[0].Id,Is.EqualTo(skill.Id));
            Assert.That(session.Progress.ActiveMonsterId,Is.EqualTo(StarterId));string afterTraining=File.ReadAllText(WorldPath);
            var library=Find<ScrollRect>("Codex Skill Library");Assert.That(library.content.rect.height,Is.GreaterThan(library.viewport.rect.height));
            var progression = session.Progress.GetSkillProgression(trainee);
            EventSystem.current.SetSelectedGameObject(CodexSkill(progression[0].Id).gameObject);yield return null;yield return null;
            yield return PressControllerDown();Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(CodexSkill(progression[1].Id).gameObject));
            for(int i=2;i<progression.Count;i++){yield return Press(Key.DownArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(CodexSkill(progression[i].Id).gameObject));}
            var last = progression.Last();
            var locked = CodexSkill(last.Id);
            int unlockLevel = session.Progress.GetSkillUnlockLevel(trainee, last);
            Assert.That(unlockLevel, Is.GreaterThan(session.Progress.GetMonsterLevel(TraineeId)));
            Assert.That(locked.GetComponent<SkillCardPanel>().GetComponentsInChildren<Text>().Single(t=>t.name=="Skill State").text,Does.Contain("Locked"));
            Bounds visible=RectTransformUtility.CalculateRelativeRectTransformBounds(library.viewport,(RectTransform)locked.transform);
            Assert.That(visible.min.y,Is.GreaterThanOrEqualTo(library.viewport.rect.yMin-1));Assert.That(visible.max.y,Is.LessThanOrEqualTo(library.viewport.rect.yMax+1));
            yield return Press(Key.Enter);Assert.That(Find<Text>("Monster Skill Notice").text,Does.Contain("Unlocks at level " + unlockLevel));Assert.That(session.Progress.GetKnownSkillIds(trainee),Does.Not.Contain(last.Id));
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(afterTraining));
            yield return Press(Key.Escape);
            yield return WaitFor(() => !home.IsCollectionOpen && !collection.IsOpen, "Escape must finish closing the skill details.");
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(TrainingButton(collection).gameObject));
            yield return Click(Find<Button>("ExploreButton"));yield return LoadSceneWait(MapPath);screen=SceneComponent<WorldMapScreen>();
            if (!screen.IsPlatformerOpen)
            {
                yield return Click(Find<Button>("WorldNode_" + worldId));
                yield return Click(Find<Button>("WorldSelectionExploreButton"));
            }
            yield return WaitFor(()=>screen.IsPlatformerOpen&&!screen.IsSelectingWorld&&screen.CurrentMap.Id==worldId,"Return to the saved field.");
            Assert.That(session.Progress.GetCurrentNodeId(worldId),Is.EqualTo(nodeId));Assert.That(session.Progress.Coins,Is.EqualTo(coins));Assert.That(session.Progress.ActiveMonsterId,Is.EqualTo(StarterId));Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(profile));
        }
        private static Button CourseButton(string name) => SceneComponent<PlatformerAdventureView>()
            .GetComponentsInChildren<Button>(true).Single(button => button.name == name);
        private IEnumerator OpenTrainingWithPointer(CompanionCollectionView collection)
        {
            var card=Object.FindObjectsByType<MonsterRestCard>().Single(c=>c.Monster.Id==TraineeId);EventSystem.current.SetSelectedGameObject(card.gameObject);yield return null;yield return null;
            yield return Click(card.DetailsButton);var view=Object.FindAnyObjectByType<MonsterCodexView>();Assert.That(view.IsDetailOpen,Is.True);
            yield return Click(Find<Button>("Monster Growth Tab"));yield return UiAuditRecorder.Capture("training-growth");
        }
        private static Button TrainingButton(CompanionCollectionView collection)=>Object.FindObjectsByType<MonsterRestCard>().Single(c=>c.Monster.Id==TraineeId).DetailsButton;
        private static void AssertRetiredTrainingRoutes()
        {foreach(string name in new[]{"CompanionsButton","FieldCompanionsButton","WorldSelectionCompanionsButton"})Assert.That(Resources.FindObjectsOfTypeAll<Button>().Any(b=>b.gameObject.scene==SceneManager.GetActiveScene()&&b.name==name&&b.isActiveAndEnabled),Is.False,name+" is retired.");}
        private static IEnumerator LoadSceneWait(string path)
        {
            yield return WaitFor(() => SceneManager.GetActiveScene().path == path && !GildedLoadingScreen.IsVisible &&
                EventSystem.current != null && EventSystem.current.currentInputModule != null &&
                Resources.FindObjectsOfTypeAll<CanvasGroup>().Where(group => group.gameObject.scene == SceneManager.GetActiveScene() &&
                    group.isActiveAndEnabled && group.GetComponent<Canvas>() != null).All(group => group.alpha >= .99f),
                "The scene and input must finish transitioning to " + path, SceneLoadTimeoutSeconds);
            yield return null;
            RecoveryTestClock.FreezeSystemClock(AppRoot.Instance?.World);
        }
        private static BattleSkill EligibleUnequippedSkill(WorldSession session, MonsterDefinition monster)
        {
            var equipped = session.Progress.GetEquippedSkills(monster);
            return SkillLearning.Progression(monster).First(skill =>
                session.Progress.GetKnownSkillIds(monster).Contains(skill.Id) && !equipped.Contains(skill));
        }
        private IEnumerator LearnAndEquip(BattleSkill skill, int slot)
        {
            yield return Click(Find<Button>("Monster Skills Tab"));
            yield return UiAuditRecorder.Capture("training-skills");
            yield return FocusAndClick(CodexSkill(skill.Id));
            var equipped=Find<Button>("Codex Equipped Slot " + (slot+1));
            Assert.That(equipped.interactable, Is.True, "Learning must request an explicit equipment slot.");
            yield return UiAuditRecorder.Capture("training-selected-" + skill.Id);
            yield return FocusAndClick(equipped);
            Button confirm = Resources.FindObjectsOfTypeAll<Button>().Single(button => button.name == "Confirm Skill Learning" &&
                button.isActiveAndEnabled && button.gameObject.scene == SceneManager.GetActiveScene());
            yield return FocusAndClick(confirm);
            yield return UiAuditRecorder.Capture("training-equipped-" + skill.Id);
        }
        private IEnumerator FocusAndClick(Button button)
        {
            EventSystem.current.SetSelectedGameObject(button.gameObject);
            yield return null;
            yield return null;
            yield return Click(button);
        }
        private IEnumerator Click(Button button)
        {
            Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True, button.name + " must be ready for native pointer input.");
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            Canvas canvas = button.GetComponentInParent<Canvas>();
            Vector2 point = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, rect.TransformPoint(rect.rect.center));
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = point }); yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = point }.WithButton(MouseButton.Left)); yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = point }); yield return null;
        }
        private IEnumerator Press(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState()); yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key)); yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState()); yield return null;
        }
        private IEnumerator PressControllerDown()
        {
            InputSystem.QueueStateEvent(_gamepad, new GamepadState()); yield return null;
            InputSystem.QueueStateEvent(_gamepad, new GamepadState().WithButton(GamepadButton.DpadDown)); yield return null;
            InputSystem.QueueStateEvent(_gamepad, new GamepadState()); yield return null;
        }
        private static MonsterDefinition Definition(string id) => Resources.FindObjectsOfTypeAll<MonsterDefinition>()
            .First(monster => monster.Id == id && monster.Front != null);
        /// <summary>Authored Codex cards keep their builder names and show the companion's learnset in order.</summary>
        private static Button CodexSkill(string skillId)
        {
            var card = Object.FindObjectsByType<SkillCardPanel>().SingleOrDefault(panel =>
                panel.gameObject.scene == SceneManager.GetActiveScene() && panel.name.StartsWith("CodexSkill_", StringComparison.Ordinal) &&
                panel.Skill?.Id == skillId);
            Assert.That(card, Is.Not.Null, "The Codex Skills tab must show " + skillId + ".");
            return card.GetComponent<Button>();
        }
        private static T Find<T>(string name) where T : Component
        {
            T component = Resources.FindObjectsOfTypeAll<T>().SingleOrDefault(candidate =>
                candidate.gameObject.scene == SceneManager.GetActiveScene() && candidate.name == name);
            Assert.That(component, Is.Not.Null, "The authored scene must expose " + name + "."); return component;
        }
        private static T SceneComponent<T>() where T : Component
        {
            T component = Resources.FindObjectsOfTypeAll<T>().SingleOrDefault(candidate => candidate.gameObject.scene == SceneManager.GetActiveScene());
            Assert.That(component, Is.Not.Null, "The authored scene must own " + typeof(T).Name + "."); return component;
        }
        private static IEnumerator LoadScene(string path)
        {
            Assert.That(Application.CanStreamedLevelBeLoaded(path), Is.True);
            AsyncOperation loading = SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
            Assert.That(loading, Is.Not.Null); yield return loading;
            yield return WaitFor(() => SceneManager.GetActiveScene().path == path && EventSystem.current != null &&
                EventSystem.current.currentInputModule != null && EventSystem.current.currentInputModule.isActiveAndEnabled,
                "The scene and native input module must finish loading.");
            yield return WaitFor(() => Resources.FindObjectsOfTypeAll<CanvasGroup>().Where(group =>
                group.gameObject.scene == SceneManager.GetActiveScene() && group.isActiveAndEnabled && group.GetComponent<Canvas>() != null)
                .All(group => group.alpha >= .99f), "The authored scene entrance must finish before clicking.");
            yield return null;
            RecoveryTestClock.FreezeSystemClock(AppRoot.Instance?.World);
        }
        private static IEnumerator WaitFor(Func<bool> condition, string message, float timeoutSeconds = TimeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(condition(), Is.True, message);
        }
        private static IEnumerator DestroyAppRoots()
        {
            foreach (AppRoot root in Resources.FindObjectsOfTypeAll<AppRoot>().Where(root => root.gameObject.scene.IsValid() && root.gameObject.scene.isLoaded))
                Object.Destroy(root.gameObject);
            yield return null;
        }
        private void DisposeFixture()
        {
            if (_ignoreHostState != null) InputSystem.onEvent -= _ignoreHostState;
            _ignoreHostState = null;
            if (_mouse != null && _mouse.added) InputSystem.RemoveDevice(_mouse); _mouse = null;
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard); _keyboard = null;
            if (_gamepad != null && _gamepad.added) InputSystem.RemoveDevice(_gamepad); _gamepad = null;
            _backgroundInput?.Dispose(); _backgroundInput = null;
            try { _worldFiles?.Dispose(); }
            finally { _worldFiles = null; _profileFiles?.Dispose(); _profileFiles = null; }
        }
        private sealed class BackgroundInputScope : IDisposable
        {
            private readonly InputSettings _settings = InputSystem.settings;
            private readonly InputSettings.BackgroundBehavior _background;
            private readonly InputSettings.EditorInputBehaviorInPlayMode _editorInput;
            public BackgroundInputScope()
            {
                _background = _settings.backgroundBehavior; _editorInput = _settings.editorInputBehaviorInPlayMode;
                _settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                _settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            }
            public void Dispose()
            { _settings.backgroundBehavior = _background; _settings.editorInputBehaviorInPlayMode = _editorInput; }
        }
    }
}
