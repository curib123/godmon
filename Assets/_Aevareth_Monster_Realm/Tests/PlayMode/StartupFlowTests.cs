using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Aevareth.Core;
using Aevareth.Adventure;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class StartupFlowTests
    {
        private readonly List<InputDevice> _extraDevices=new List<InputDevice>();
        private Action<InputEventPtr,InputDevice> _ignoreHostState;

        [UnityTest] public IEnumerator ReopeningBootstrapRetainsTheSinglePersistentAppRoot()
        {yield return Launch();var root=AppRoot.Instance;yield return Launch();Assert.That(AppRoot.Instance,Is.SameAs(root));Assert.That(Object.FindObjectsByType<AppRoot>().Length,Is.EqualTo(1));}

        [UnityTest] public IEnumerator CloningAppRootDestroysTheDuplicate()
        {yield return Launch();var original=AppRoot.Instance;Object.Instantiate(original);yield return null;Assert.That(Object.FindObjectsByType<AppRoot>().Length,Is.EqualTo(1));Assert.That(AppRoot.Instance,Is.SameAs(original));}

        [UnityTest] public IEnumerator NativePointerSavesCharacterBeforeTheStarterAndLocksIdentity()
        {
            yield return Launch();var root=AppRoot.Instance;yield return SaveCharacter();
            Assert.That(root,Is.SameAs(AppRoot.Instance));var saved=new JourneyProfileStore(ProfilePath).Load();Assert.That(saved.CharacterId,Is.EqualTo("wayfarer"));Assert.That(saved.StarterId,Is.Empty);Assert.That(saved.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.StarterSelection));
            Assert.Throws<InvalidOperationException>(()=>root.SelectCharacter("wanderer"));
        }

        [UnityTest] public IEnumerator KeyboardNavigationAndSubmitSaveTheChosenAdventurer()
        {
            yield return Launch();yield return Press(Key.RightArrow);yield return Press(Key.Enter);
            Assert.That(Object.FindAnyObjectByType<ChoiceSelectionScreen>().SelectedId,Is.EqualTo("wayfarer"));SetDetails();
            EventSystem.current.SetSelectedGameObject(FindButton("ConfirmSelectionButton").gameObject);yield return Press(Key.Enter);yield return WaitScene(JourneyStartup.StarterScene);
            Assert.That(AppRoot.Instance.SavedProfile.CharacterId,Is.EqualTo("wayfarer"));
        }

        [UnityTest] public IEnumerator GamepadNavigationAndSubmitSaveTheChosenAdventurer()
        {
            var pad=InputSystem.AddDevice<Gamepad>();_extraDevices.Add(pad);yield return Launch();yield return PressPad(pad,GamepadButton.DpadRight);yield return PressPad(pad,GamepadButton.South);
            Assert.That(Object.FindAnyObjectByType<ChoiceSelectionScreen>().SelectedId,Is.EqualTo("wayfarer"));SetDetails();EventSystem.current.SetSelectedGameObject(FindButton("ConfirmSelectionButton").gameObject);
            yield return PressPad(pad,GamepadButton.South);yield return WaitScene(JourneyStartup.StarterScene);Assert.That(AppRoot.Instance.SavedProfile.HasCharacterDetails,Is.True);
        }

        [UnityTest] public IEnumerator NativeTouchConfirmSavesCharacterExactlyOnce()
        {
            var touch=InputSystem.AddDevice<Touchscreen>();_extraDevices.Add(touch);yield return Launch();SetDetails();var button=FindButton("ConfirmSelectionButton");Vector2 point=Point(button);
            InputSystem.QueueStateEvent(touch,new TouchState{touchId=1,phase=UnityEngine.InputSystem.TouchPhase.Began,position=point});yield return null;
            InputSystem.QueueStateEvent(touch,new TouchState{touchId=1,phase=UnityEngine.InputSystem.TouchPhase.Ended,position=point});yield return null;
            yield return WaitScene(JourneyStartup.StarterScene);Assert.That(new JourneyProfileStore(ProfilePath).Load().OnboardingStage,Is.EqualTo(JourneyOnboardingStage.StarterSelection));
        }

        [UnityTest] public IEnumerator ReenabledUiInputRetainsTheStationaryPointer()
        {
            yield return Launch();var button=FindButton("CharacterChoice_wayfarer");Vector2 point=Point(button);InputSystem.QueueStateEvent(_mouse,new MouseState{position=point});yield return null;
            var input=Object.FindAnyObjectByType<InputSystemUIInputModule>();input.enabled=false;yield return null;input.enabled=true;yield return null;
            yield return Click(button);Assert.That(Object.FindAnyObjectByType<ChoiceSelectionScreen>().SelectedId,Is.EqualTo("wayfarer"));
        }

        [UnityTest] public IEnumerator InvalidCharacterDetailsDoNotNavigateOrCreateASave()
        {
            yield return Launch();foreach(var age in new[]{"","0","121","abc"})
            {Field("CharacterNameInput").text="Aelia";Field("CharacterAgeInput").text=age;yield return Click(FindButton("ConfirmSelectionButton"));Assert.That(SceneManager.GetActiveScene().path,Is.EqualTo(JourneyStartup.CharacterScene));Assert.That(File.Exists(ProfilePath),Is.False);}
            Field("CharacterNameInput").text="";Field("CharacterAgeInput").text="21";yield return Click(FindButton("ConfirmSelectionButton"));Assert.That(File.Exists(ProfilePath),Is.False);
        }

        [UnityTest] public IEnumerator NativeTypingPersistsDetailsBeforeStarterSelection()
        {
            yield return Launch();yield return Type(Field("CharacterNameInput"),"Aelia");yield return Type(Field("CharacterAgeInput"),"21");yield return Click(FindButton("ConfirmSelectionButton"));yield return WaitScene(JourneyStartup.StarterScene);
            var saved=new JourneyProfileStore(ProfilePath).Load();Assert.That(saved.CharacterName,Is.EqualTo("Aelia"));Assert.That(saved.CharacterAge,Is.EqualTo(21));Assert.That(saved.StarterId,Is.Empty);
        }

        [UnityTest] public IEnumerator BackAndTitleContinueNeverReopenCompletedCharacterSelection()
        {
            yield return Launch();yield return SaveCharacter();yield return ChooseStarter("aquafin");Assert.That(FindButton("BackButton").gameObject.activeInHierarchy,Is.False);Object.FindAnyObjectByType<ChoiceSelectionScreen>().GoBack();yield return null;Assert.That(SceneManager.GetActiveScene().path,Is.EqualTo(JourneyStartup.StarterScene));yield return LoadSceneReady(JourneyStartup.TitleScene);
            yield return ContinueFromTitle();yield return WaitScene(JourneyStartup.StarterScene);Assert.That(AppRoot.Instance.SavedProfile.CharacterId,Is.EqualTo("wayfarer"));Assert.That(AppRoot.Instance.SavedProfile.StarterId,Is.Empty);
            yield return DestroyRoots();yield return Launch();Assert.That(SceneManager.GetActiveScene().path,Is.EqualTo(JourneyStartup.StarterScene));Assert.That(AppRoot.Instance.SavedProfile.StarterId,Is.Empty,"An unconfirmed carousel draft must not become a saved starter.");
        }

        [UnityTest] public IEnumerator DoubleConfirmCannotSaveOrTransitionTwice()
        {
            yield return Launch();SetDetails();var previousBackups=Directory.GetFiles(Path.GetDirectoryName(ProfilePath),"journey-profile.json.backup-*");
            var screen=Object.FindAnyObjectByType<ChoiceSelectionScreen>();screen.ConfirmSelection();screen.ConfirmSelection();yield return WaitScene(JourneyStartup.StarterScene);
            Assert.That(Directory.GetFiles(Path.GetDirectoryName(ProfilePath),"journey-profile.json.backup-*"),Is.EquivalentTo(previousBackups),"A repeated confirm must not create another save; pre-existing recovery backups are preserved.");Assert.That(Object.FindObjectsByType<AppRoot>().Length,Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator StarterSaveIsPermanentAndOwnershipIsDeduplicatedAcrossRestart()
        {
            File.WriteAllText(WorldPath,"{\"version\":11,\"capturedMonsterIds\":[\"aquafin\",\"aquafin\"]}");yield return Launch();yield return SaveCharacter();yield return SaveStarter();
            Assert.Throws<InvalidOperationException>(()=>AppRoot.Instance.SelectStarter("flampio"));var catalog=Resources.FindObjectsOfTypeAll<MonsterDefinition>().Where(m=>!string.IsNullOrEmpty(m.Id)).GroupBy(m=>m.Id).Select(g=>g.First()).ToArray();
            Assert.That(AppRoot.Instance.World.GetOwnedMonsters("aquafin",catalog).Count(m=>m.Id=="aquafin"),Is.EqualTo(1));
            yield return DestroyRoots();yield return Launch();Assert.That(AppRoot.Instance.SavedProfile.StarterId,Is.EqualTo("aquafin"));Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.Introduction));Assert.That(Object.FindAnyObjectByType<ChoiceSelectionScreen>(),Is.Null);
        }

        [UnityTest] public IEnumerator LegacyPartialIdentityRepairsOnlyDetailsWithoutChangingTheSavedCharacter()
        {
            File.WriteAllText(ProfilePath,"{\"version\":1,\"characterId\":\"wayfarer\",\"starterId\":\"\"}");yield return Launch();Assert.That(FindButton("CharacterChoice_wanderer").IsInteractable(),Is.False);SetDetails();yield return Click(FindButton("ConfirmSelectionButton"));yield return WaitScene(JourneyStartup.StarterScene);Assert.That(AppRoot.Instance.SavedProfile.CharacterId,Is.EqualTo("wayfarer"));
        }

        [UnityTest] public IEnumerator AvatarOpensReadOnlySavedProfileInsteadOfRepeatingSelection()
        {
            SaveFixture(JourneyOnboardingStage.Complete);yield return LoadSceneReady("Assets/_Aevareth_Monster_Realm/Scenes/Home/Home.unity");var saved=File.ReadAllText(ProfilePath);
            yield return Click(Object.FindAnyObjectByType<CelestialHeader>().GetComponentsInChildren<RawImage>().Single().GetComponentInParent<Button>());Assert.That(Object.FindAnyObjectByType<CommerceHost>().IsOpen,Is.True);Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(saved));Assert.That(Object.FindAnyObjectByType<ChoiceSelectionScreen>(),Is.Null);
        }

        [UnityTest] public IEnumerator ReturnToTitleAndContinueResumeTheSavedAdventureWithoutSelections()
        {
            SaveFixture(JourneyOnboardingStage.Complete);File.WriteAllText(WorldPath,"{\"version\":11,\"currentMapId\":\"verdant-reach\",\"currentNodes\":[{\"mapId\":\"verdant-reach\",\"nodeId\":\"keeper\"}],\"coins\":137}");
            yield return LoadSceneReady("Assets/_Aevareth_Monster_Realm/Scenes/Home/Home.unity");
            yield return WaitFor(()=>EventSystem.current?.currentInputModule?.isActiveAndEnabled==true&&
                Resources.FindObjectsOfTypeAll<CanvasGroup>().Where(group=>group.gameObject.scene==SceneManager.GetActiveScene()&&
                    group.isActiveAndEnabled&&group.GetComponent<Canvas>()!=null).All(group=>group.alpha>=.99f),
                "Home's entrance and native UI input must be ready before opening Settings.");
            yield return Click(Resources.FindObjectsOfTypeAll<Button>().Single(b=>b.name=="PresentationSettingsButton"&&b.gameObject.activeInHierarchy&&b.interactable));
            var commerce=Object.FindAnyObjectByType<CommerceHost>();
            yield return WaitFor(()=>commerce.IsOpen,"The visible Home settings action must open its authored modal.");
            yield return Click(commerce.GetComponentsInChildren<Button>().Single(b=>b.name=="Title Screen"&&b.isActiveAndEnabled&&b.IsInteractable()));
            yield return WaitScene(JourneyStartup.TitleScene);
            yield return ContinueFromTitle();yield return WaitScene("Assets/_Aevareth_Monster_Realm/Scenes/Home/Home.unity");
            Assert.That(Object.FindAnyObjectByType<HomeScreen>(),Is.Not.Null);Assert.That(AppRoot.Instance.World.Progress.Coins,Is.EqualTo(137));
            Assert.That(AppRoot.Instance.World.Progress.GetCurrentNodeId("verdant-reach"),Is.EqualTo("keeper"));Assert.That(Object.FindAnyObjectByType<JourneyIntroductionView>(),Is.Null);
        }

        [UnityTest] public IEnumerator FailedCharacterSaveCannotAdvanceTheCheckpoint()
        {
            yield return Launch();SetDetails();using(var blocked=BlockProfileWrites()){ExpectSaveError();yield return Click(FindButton("ConfirmSelectionButton"));Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.CharacterSelection));Assert.That(File.Exists(ProfilePath),Is.False);}
            yield return DestroyRoots();yield return Launch();Assert.That(SceneManager.GetActiveScene().path,Is.EqualTo(JourneyStartup.CharacterScene));
        }

        [UnityTest] public IEnumerator FailedStarterSavePreservesTheSavedCharacterAndAllowsRetry()
        {
            yield return Launch();yield return SaveCharacter();string previous=File.ReadAllText(ProfilePath);
            using(var blocked=BlockProfileWrites()){yield return ChooseStarter("aquafin");ExpectSaveError();yield return Click(FindButton("ConfirmSelectionButton"));Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.StarterSelection));Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(previous));}
            yield return Click(FindButton("ConfirmSelectionButton"));yield return WaitScene(JourneyStartup.WorldScene);Assert.That(AppRoot.Instance.SavedProfile.StarterId,Is.EqualTo("aquafin"));
        }

        [UnityTest] public IEnumerator UnsupportedSaveIsPreservedAndCannotBeOverwrittenByContinue()
        {
            const string json="{\"version\":999,\"characterId\":\"future-hero\"}";File.WriteAllText(ProfilePath,json);yield return Launch();Assert.That(SceneManager.GetActiveScene().path,Is.EqualTo(JourneyStartup.TitleScene));
            yield return ContinueFromTitle();Assert.That(SceneManager.GetActiveScene().path,Is.EqualTo(JourneyStartup.TitleScene));Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(json));
        }

        [UnityTest] public IEnumerator OpeningAutomaticallyEntersVerdantWhenTheLastShotFinishes()
        {
            SaveFixture(JourneyOnboardingStage.Introduction);
            yield return Launch();
            yield return WaitFor(() => Object.FindAnyObjectByType<JourneyIntroductionView>()?.IsPlaying == true, "The saved starter begins the opening.");
            var intro = Object.FindAnyObjectByType<JourneyIntroductionView>();
            intro.SendMessage("OnApplicationFocus", true);
            Assert.That(intro.TotalDurationSeconds, Is.EqualTo(20));
            Assert.That(FindButton("IntroductionContinueButton").interactable, Is.True);
            yield return WaitFor(() => AppRoot.Instance.SavedProfile.OnboardingStage == JourneyOnboardingStage.Complete,
                "The full opening must release into gameplay.", 30);
            Assert.That(Object.FindAnyObjectByType<WorldMapScreen>().IsPlatformerOpen, Is.True);
            Assert.That(AppRoot.Instance.World.Progress.CurrentMapId, Is.EqualTo("verdant-reach"));
        }

        [UnityTest] public IEnumerator IntroductionContinueEntersTutorialImmediatelyWithoutChangingTheFirstBond()
        {
            SaveFixture(JourneyOnboardingStage.Introduction);yield return Launch();
            yield return WaitFor(()=>Object.FindAnyObjectByType<JourneyIntroductionView>()?.IsPlaying==true,"The prologue must open.");
            var intro=Object.FindAnyObjectByType<JourneyIntroductionView>();intro.SendMessage("OnApplicationFocus",true);
            string first=AppRoot.Instance.SavedProfile.StarterId;
            yield return Click(FindButton("IntroductionContinueButton"));yield return WaitTutorial();
            Assert.That(AppRoot.Instance.SavedProfile.StarterId,Is.EqualTo(first));
            Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.Complete));
        }

        [UnityTest] public IEnumerator IntroductionPauseKeepsItsCheckpointUntilResumeAndContinue()
        {
            SaveFixture(JourneyOnboardingStage.Introduction);yield return Launch();
            yield return WaitFor(()=>Object.FindAnyObjectByType<JourneyIntroductionView>()?.IsPlaying==true,"The prologue must open.");
            var intro=Object.FindAnyObjectByType<JourneyIntroductionView>();intro.SendMessage("OnApplicationFocus",true);intro.SendMessage("OnApplicationPause",true);
            float elapsed=intro.PlaybackSeconds;yield return new WaitForSecondsRealtime(.2f);intro.Continue();
            Assert.That(intro.PlaybackSeconds,Is.EqualTo(elapsed));Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.Introduction));
            intro.SendMessage("OnApplicationPause",false);intro.SendMessage("OnApplicationFocus",true);
            yield return Click(FindButton("IntroductionContinueButton"));yield return WaitTutorial();
            Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.Complete));
        }

        [UnityTest] public IEnumerator RestartDuringIntroductionReplaysOnlyTheUnfinishedIntroduction()
        {
            SaveFixture(JourneyOnboardingStage.Introduction);yield return Launch();yield return new WaitForSecondsRealtime(.5f);Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.Introduction));
            yield return DestroyRoots();yield return Launch();var intro=Object.FindAnyObjectByType<JourneyIntroductionView>();Assert.That(intro,Is.Not.Null);Assert.That(intro.PlaybackSeconds,Is.LessThan(2));Assert.That(Object.FindAnyObjectByType<ChoiceSelectionScreen>(),Is.Null);
        }

        [UnityTest] public IEnumerator LegacyTutorialCheckpointOpensVerdantWithoutReplayingTheOpening()
        {
            SaveFixture(JourneyOnboardingStage.Tutorial, 2);
            yield return Launch();
            yield return WaitTutorial();
            Assert.That(AppRoot.Instance.SavedProfile.ShouldOfferHomeTutorial, Is.True);
            string saved = File.ReadAllText(ProfilePath);
            yield return DestroyRoots();
            yield return Launch();
            Assert.That(Object.FindAnyObjectByType<JourneyIntroductionView>(), Is.Null);
            Assert.That(Object.FindAnyObjectByType<HomeScreen>(), Is.Not.Null);
            Assert.That(File.ReadAllText(ProfilePath), Is.EqualTo(saved));
        }

        [UnityTest] public IEnumerator FailedIntroductionCompletionSaveRetainsTheStoryCheckpointAndCanRetry()
        {
            SaveFixture(JourneyOnboardingStage.Introduction);yield return Launch();var intro=Object.FindAnyObjectByType<JourneyIntroductionView>();string previous=File.ReadAllText(ProfilePath);
            using(var blocked=BlockProfileWrites()){intro.SendMessage("OnApplicationFocus",true);ExpectSaveError();yield return Click(FindButton("IntroductionContinueButton"));Assert.That(intro.HasFinished,Is.True);Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.Introduction));Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(previous));}
            yield return Click(FindButton("Retry Journey Save"));yield return WaitTutorial();Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.Complete));
        }

        [UnityTest] public IEnumerator ReducedMotionUsesTheSameStationaryPrologueAndCanContinue()
        {
            bool previous=AevarethUiPreferences.ReducedMotion;AevarethUiPreferences.ReducedMotion=true;
            try{SaveFixture(JourneyOnboardingStage.Introduction);yield return Launch();var intro=Object.FindAnyObjectByType<JourneyIntroductionView>();intro.SendMessage("OnApplicationFocus",true);Assert.That(FindText("Shot Title").text,Is.EqualTo("GodMon"));yield return Click(FindButton("IntroductionContinueButton"));yield return WaitTutorial();}
            finally{AevarethUiPreferences.ReducedMotion=previous;}
        }

        [UnityTest] public IEnumerator StarterIsDurableBeforeLoadingAndRestartResumesOnlyIntroduction()
        {
            yield return Launch();yield return SaveCharacter();yield return ChooseStarter("aquafin");
            Object.FindAnyObjectByType<ChoiceSelectionScreen>().ConfirmSelection();
            // No frame has advanced: the async scene load has only just started.
            Assert.That(GildedLoadingScreen.IsVisible,Is.True);
            string committedBeforeLoading=File.ReadAllText(ProfilePath);var saved=new JourneyProfileStore(ProfilePath).Load();
            Assert.That(saved.CharacterId,Is.EqualTo("wayfarer"));Assert.That(saved.StarterId,Is.EqualTo("aquafin"));Assert.That(saved.OnboardingStage,Is.EqualTo(JourneyOnboardingStage.Introduction));
            // Settle Unity's in-process operation before reconstructing the app from that exact disk checkpoint.
            yield return WaitScene(JourneyStartup.WorldScene);Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(committedBeforeLoading));
            yield return DestroyRoots();yield return Launch();
            Assert.That(Object.FindAnyObjectByType<ChoiceSelectionScreen>(),Is.Null);Assert.That(Object.FindAnyObjectByType<JourneyIntroductionView>()?.IsPlaying,Is.True);
            Assert.That(AppRoot.Instance.SavedProfile.StarterId,Is.EqualTo("aquafin"));Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(committedBeforeLoading));
        }

        [UnityTest] public IEnumerator LeafkitSelectionReachesTutorial() => StarterReachesTutorial("leafkit");
        [UnityTest] public IEnumerator AquafinSelectionReachesTutorial() => StarterReachesTutorial("aquafin");
        [UnityTest] public IEnumerator FlampioSelectionReachesTutorial() => StarterReachesTutorial("flampio");

        private IEnumerator StarterReachesTutorial(string id)
        {
            yield return Launch(); yield return SaveCharacter(); yield return ChooseStarter(id);
            Object.FindAnyObjectByType<ChoiceSelectionScreen>().ConfirmSelection();
            var saved = new JourneyProfileStore(ProfilePath).Load();
            Assert.That(saved.StarterId, Is.EqualTo(id));
            Assert.That(saved.OnboardingStage, Is.EqualTo(JourneyOnboardingStage.Introduction));
            yield return WaitFor(() => SceneManager.GetActiveScene().path == JourneyStartup.WorldScene && !GildedLoadingScreen.IsVisible,
                "The selected starter must load the world scene.", 300);
            yield return WaitFor(() => Object.FindAnyObjectByType<JourneyIntroductionView>()?.IsPlaying == true,
                "The selected starter must enter the introduction.");
            var intro = Object.FindAnyObjectByType<JourneyIntroductionView>();
            intro.SendMessage("OnApplicationFocus", true);
            yield return Click(FindButton("IntroductionContinueButton"));
            yield return WaitTutorial();
            Assert.That(AppRoot.Instance.SavedProfile.StarterId, Is.EqualTo(id));
            Assert.That(AppRoot.Instance.World.Progress.GetMonsterLevel(id), Is.EqualTo(5));
            Assert.That(AppRoot.Instance.SavedProfile.OnboardingStage, Is.EqualTo(JourneyOnboardingStage.Complete));
            Assert.That(Object.FindAnyObjectByType<WorldMapScreen>().IsPlatformerOpen, Is.True);
        }

        [UnityTest] public IEnumerator LoadingProgressIsAnimatedMonotonicAndCompletesTheExistingAsyncLoad()
        {
            yield return LoadSceneReady(JourneyStartup.TitleScene);FindButton("BeginJourneyButton").onClick.Invoke();var overlay=Object.FindAnyObjectByType<GildedLoadingScreen>();Assert.That(overlay,Is.Not.Null);float last=0;bool sampledPartial=false;float deadline=Time.realtimeSinceStartup+30;
            while(GildedLoadingScreen.IsVisible&&Time.realtimeSinceStartup<deadline){if(overlay!=null){float progress=overlay.DisplayedProgress;Assert.That(progress,Is.GreaterThanOrEqualTo(last));if(progress>0&&progress<1)sampledPartial=true;last=progress;}yield return null;}
            Assert.That(sampledPartial,Is.True);Assert.That(GildedLoadingScreen.IsVisible,Is.False);Assert.That(SceneManager.GetActiveScene().path,Is.EqualTo(JourneyStartup.CharacterScene));
        }

        private static Button FindButton(string name)=>Resources.FindObjectsOfTypeAll<Button>().Single(b=>b.gameObject.scene.IsValid()&&b.name==name);
        private static Text FindText(string name)=>Resources.FindObjectsOfTypeAll<Text>().Single(b=>b.gameObject.scene.IsValid()&&b.name==name);
        private static InputField Field(string name)=>Resources.FindObjectsOfTypeAll<InputField>().Single(f=>f.gameObject.scene.IsValid()&&f.name==name);
        private static void SetDetails(){Field("CharacterNameInput").text="Aelia";Field("CharacterAgeInput").text="21";}
        private static Vector2 Point(Button button){Canvas.ForceUpdateCanvases();var rect=(RectTransform)button.transform;return RectTransformUtility.WorldToScreenPoint(button.GetComponentInParent<Canvas>().worldCamera,rect.TransformPoint(rect.rect.center));}
        private IEnumerator ChooseStarter(string id)
        {
            var button=FindButton("StarterChoice_"+id);
            var carousel=Object.FindAnyObjectByType<CompanionCarousel>();
            Assert.That(carousel,Is.Not.Null,"Starter choice must use the visible carousel.");
            var scroll=carousel.GetComponent<ScrollRect>();
            EventSystem.current.SetSelectedGameObject(button.gameObject);
            yield return WaitFor(()=>
            {
                Canvas.ForceUpdateCanvases();
                var point=Point(button);var viewport=scroll.viewport!=null?scroll.viewport:(RectTransform)scroll.transform;
                Vector2 local;
                return RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport,point,button.GetComponentInParent<Canvas>().worldCamera,out local)&&
                    viewport.rect.Contains(local)&&Mathf.Abs(local.x-viewport.rect.center.x)<viewport.rect.width*.08f;
            },"Keyboard focus must center the selected starter before the real pointer click.");
            yield return Click(button);
            Assert.That(Object.FindAnyObjectByType<ChoiceSelectionScreen>().SelectedId,Is.EqualTo(id));
            Assert.That(AppRoot.Instance.SavedProfile.StarterId,Is.Empty,"Choosing a card changes only the unconfirmed draft.");
        }
        private IEnumerator SaveCharacter(){yield return Click(FindButton("CharacterChoice_wayfarer"));SetDetails();yield return Click(FindButton("ConfirmSelectionButton"));yield return WaitScene(JourneyStartup.StarterScene);}
        private IEnumerator SaveStarter(){yield return ChooseStarter("aquafin");yield return Click(FindButton("ConfirmSelectionButton"));yield return WaitScene(JourneyStartup.WorldScene);yield return WaitFor(()=>Object.FindAnyObjectByType<JourneyIntroductionView>()!=null,"Starter save must enter its introduction.");}
        private static void SaveFixture(JourneyOnboardingStage stage,int page=0)=>new JourneyProfileStore(ProfilePath).Save(new JourneyProfile("wayfarer","aquafin","Aelia",21,stage,page));
        private static IEnumerator WaitScene(string path){yield return WaitFor(()=>SceneManager.GetActiveScene().path==path&&!GildedLoadingScreen.IsVisible,"Expected ready scene "+path);yield return null;}
        private static IEnumerator LoadSceneReady(string path){yield return SceneManager.LoadSceneAsync(path);yield return WaitScene(path);}
        private static IEnumerator WaitTutorial()
        {
            yield return WaitFor(() =>
            {
                var map = Object.FindAnyObjectByType<WorldMapScreen>();
                return AppRoot.Instance.SavedProfile.OnboardingStage == JourneyOnboardingStage.Complete &&
                    map != null && map.IsPlatformerOpen && !GildedLoadingScreen.IsVisible &&
                    (!map.IsModalOpen || Object.FindAnyObjectByType<JourneyIntroductionView>()?.IsPlaying == true);
            }, "The first world must reach its arrival card or gameplay.");
            var arrival = Object.FindAnyObjectByType<JourneyIntroductionView>();
            if (arrival != null && arrival.IsPlaying)
            {
                arrival.SendMessage("OnApplicationFocus", true);
                arrival.Continue();
            }
            yield return WaitFor(() => !Object.FindAnyObjectByType<WorldMapScreen>().IsModalOpen, "The first field accepts gameplay input.");
        }
        private IEnumerator Press(Key key){InputSystem.QueueStateEvent(_keyboard,new KeyboardState());yield return null;InputSystem.QueueStateEvent(_keyboard,new KeyboardState(key));yield return null;InputSystem.QueueStateEvent(_keyboard,new KeyboardState());yield return null;}
        private static IEnumerator PressPad(Gamepad pad,GamepadButton button){InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));yield return null;InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;}
        private IEnumerator Type(InputField input,string text){var rect=(RectTransform)input.transform;Canvas.ForceUpdateCanvases();var point=RectTransformUtility.WorldToScreenPoint(input.GetComponentInParent<Canvas>().worldCamera,rect.TransformPoint(rect.rect.center));InputSystem.QueueStateEvent(_mouse,new MouseState{position=point}.WithButton(MouseButton.Left));yield return null;InputSystem.QueueStateEvent(_mouse,new MouseState{position=point});yield return null;yield return WaitFor(()=>input.isFocused,"Native click should focus the input.");foreach(char c in text){input.ProcessEvent(new Event{type=EventType.KeyDown,character=c});yield return null;}Assert.That(input.text,Is.EqualTo(text));}
        private static void ExpectSaveError()=>LogAssert.Expect(LogType.Error,new Regex("The journey profile could not be saved:"));
        private static IDisposable BlockProfileWrites()=>new BlockedProfileStore(AppRoot.Instance);
        private sealed class BlockedProfileStore:IDisposable
        {
            private readonly AppRoot _root;private readonly object _previous;private readonly string _directory,_blocked;private static readonly FieldInfo Field=typeof(AppRoot).GetField("_profileStore",BindingFlags.Instance|BindingFlags.NonPublic);
            public BlockedProfileStore(AppRoot root){_root=root;_previous=Field.GetValue(root);_directory=Path.Combine(Path.GetTempPath(),"aevareth-blocked-profile-"+Guid.NewGuid().ToString("N"));_blocked=Path.Combine(_directory,"blocked.json");Directory.CreateDirectory(_blocked);Field.SetValue(root,new JourneyProfileStore(_blocked));}
            public void Dispose(){if(_root!=null)Field.SetValue(_root,_previous);Directory.Delete(_blocked);Directory.Delete(_directory);}
        }
    }
}
