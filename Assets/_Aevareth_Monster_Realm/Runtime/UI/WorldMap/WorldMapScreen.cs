using System;
using System.Collections;
using System.Collections.Generic;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.Core.Advertising;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Aevareth.UI
{
    /// <summary>Presents editable regions and dispatches their saved location and encounter actions.</summary>
    public sealed partial class WorldMapScreen : MonoBehaviour
    {
        [SerializeField] private MapDefinition[] _maps = Array.Empty<MapDefinition>();
        [SerializeField] private WorldSelectionView _worldSelection;
        [SerializeField] private CompanionCollectionView _collectionView;
        [SerializeField] private MonsterDefinition[] _monsterCatalog = Array.Empty<MonsterDefinition>();
        [SerializeField] private Sprite _wandererSprite;
        [SerializeField] private Sprite _wayfarerSprite;
        [SerializeField] private StoryDialogueView _storyDialogue;
        [SerializeField] private ProgressionSequenceController _progression;
        [SerializeField] private string _battleScenePath =
            "Assets/_Aevareth_Monster_Realm/Scenes/Battle/Battle.unity";
        [SerializeField] private string _homeScenePath =
            "Assets/_Aevareth_Monster_Realm/Scenes/Home/Home.unity";

        private WorldSession _session;
        private RealmAdventureCatalog _realmCatalog;
        private MapDefinition _currentMap;
        private MapNodeDefinition _pendingNode;
        private int _mapIndex;
        private bool _isLoading;
        private readonly Dictionary<string, int> _encounterSeeds = new Dictionary<string, int>();
        private Coroutine _worldTravelRoutine;
        private Vector2 _worldTravelOrigin;
        private Coroutine _encounterRoutine;
        private Coroutine _trainerDialogueRoutine;
        private EncounterContext _introducedTrainer;
        private string _guidedDestinationId;
        private MapDefinition _guidedMap;
        private string _guidedCampaignObjectiveId;
        private bool _battleRecoveryRequired;
        private int _lastNodeCommandFrame = -1;
        private bool _courseSetupPending;
        private sealed class PlatformerNotice
        {
            public DialogueLine Line;
            public Sprite[] Icons;
            public string[] Labels;
        }
        private readonly Queue<PlatformerNotice> _platformerNotices = new Queue<PlatformerNotice>();
        private Coroutine _platformerNoticeRoutine;

        public MapDefinition CurrentMap => _currentMap;
        public string PlatformerObjective => _session?.GetQuestObjective();
        public MapNodeDefinition PendingNode => _pendingNode;
        public bool IsModalOpen => (_progression != null && _progression.IsPlaying) || IsPlatformerDiscoveryPlaying || (_platformerView != null && _platformerView.IsPauseOpen) || (_storyDialogue != null && _storyDialogue.CoversInput) || (TryGetComponent<RealmAdventureHost>(out var realm)&&realm.CoversInput) || IsFirstJourneyBlocking || IsGildedModalOpen || IsWorldUnlockOpen || Time.frameCount==_unlockReturnFrame ||
            (_collectionView != null && _collectionView.IsOpen);
        public bool IsWorldSelectionOpen => _worldSelection != null && _worldSelection.IsOpen;
        public bool IsSelectingWorld => _worldTravelRoutine != null;
        public bool IsLoading => _isLoading;
        public bool IsTravelling => IsSelectingWorld || (_session != null && _session.IsTravelling);
        public bool IsPlatformerOpen => _platformerView != null && _platformerView.gameObject.activeInHierarchy;
        public Vector2 PlayerMapPosition => _worldSelection != null ? _worldSelection.AvatarPosition : Vector2.zero;
        public RectTransform PlayerAvatar => _worldSelection != null ? _worldSelection.Avatar : null;

        private void Awake()
        {
            if (!Application.isPlaying) return;
            _courseSetupPending = true;
            GildedLoadingScreen.BeginSceneSetup();
        }

        private void FinishCourseSetup()
        {
            if (!_courseSetupPending) return;
            _courseSetupPending = false;
            GildedLoadingScreen.EndSceneSetup();
        }

        private void OnEnable()
        {
            _isLoading = false;
            ResumePlatformerCourse();
            SetTravelControls(true);
            if (_session?.Encounter != null && (_storyDialogue == null || !_storyDialogue.IsOpen) && _encounterRoutine == null)
            {
                _pendingNode = _session.Encounter.Node;
                ShowEncounter();
            }
            TryPresentPendingWorldUnlock();
            if (_session != null && IsWorldSelectionOpen) _worldSelection.RestoreFocus();
            else if (IsPlatformerOpen && !IsModalOpen) _platformerView.RestoreFocus();
        }

        private void Start()
        {
            StartCoroutine(InitializeAfterCourseLoads());
        }

        private IEnumerator InitializeAfterCourseLoads()
        {
            try
            {
                var root = AppRoot.Instance != null ? AppRoot.Instance : new GameObject("AppRoot").AddComponent<AppRoot>();
                var initial = _maps != null && _maps.Length > 0 ? _maps[0] : null;
                if (root.SavedProfile.OnboardingStage >= JourneyOnboardingStage.Complete && _maps != null)
                    foreach (var map in _maps)
                        if (map != null && map.Id == root.World.Progress.CurrentMapId && FindCourseScene(map) != null)
                        { initial = map; break; }
                if (initial != null && FindCourseScene(initial) != null)
                {
                    yield return LoadPlatformerCourse(initial);
                    _loadedCourses.TryGetValue(initial.Id, out _activeCourse);
                }
                else _activeCourse = _verdantCourse;
                InitializeWorldMap();
                if (_activeCourse == null)
                    ShowFeedback("The first walking route could not be loaded. Your progress is preserved.");
            }
            finally { FinishCourseSetup(); }
        }

        private void InitializeWorldMap()
        {
            AppRoot root = AppRoot.Instance != null ? AppRoot.Instance : new GameObject("AppRoot").AddComponent<AppRoot>();
            if(!string.IsNullOrEmpty(root.ProfileLoadError)){ShowFeedback(root.ProfileLoadError);return;}
            if(root.SavedProfile.OnboardingStage<JourneyOnboardingStage.Introduction)
            {GildedLoadingScreen.LoadSceneAsync(JourneyStartup.SceneFor(root.SavedProfile));return;}
            _session = root.World;
            if (!_session.TryClearRemovedRosterBattle(root.Profile.StarterId, _monsterCatalog))
            { ShowFeedback(_session.LastError); return; }
            if (root.SavedProfile.OnboardingStage >= JourneyOnboardingStage.Complete && _session.HasPendingBattle)
            {
                SetTravelControls(false);
                if (!_session.TryResumeItemBattle(_maps, _monsterCatalog, root.Profile.StarterId))
                { ShowFeedback(_session.LastError); return; }
                try
                {
                    _isLoading = true;
                    if (GildedLoadingScreen.LoadSceneAsync(_battleScenePath, LoadSceneMode.Single) == null)
                        throw new InvalidOperationException("The pending battle could not reopen.");
                    _session.RequestPlatformerReturn();
                }
                catch (Exception exception)
                { _isLoading = false; ShowFeedback("Your battle remains saved. Restart to retry. " + exception.Message); }
                return;
            }
            var adventureCatalog=RealmAdventureCatalog.Load();_realmCatalog=adventureCatalog;var commerceCatalog=CommerceCatalog.Load();
            if (_maps == null || _maps.Length == 0)
            {
                ShowFeedback("No regions are configured. Return Home to continue.");
                return;
            }
            // Establish the existing recovery owner before first-world writes can fail.
            // It retries initialization before playing any unfinished onboarding stage.
            if(root.SavedProfile.OnboardingStage<JourneyOnboardingStage.Complete)
            {
                _mapIndex=0;
                for(int i=0;i<_maps.Length;i++)if(_maps[i]!=null&&_maps[i].Id==_session.Progress.CurrentMapId)_mapIndex=i;
                _currentMap=_maps[_mapIndex];_firstJourney=FirstJourneyFlow.Create(this,root);
                if(_firstJourney==null)ShowFeedback("The introduction is unavailable. Restart after restoring its presentation resource; your choices remain saved.");
                return;
            }
            if(adventureCatalog==null||commerceCatalog==null||!_session.TryInitializeAdventure(adventureCatalog,commerceCatalog,root.Profile.StarterId,_monsterCatalog,_maps))
            {
                SetTravelControls(false);
                ShowFeedback(!string.IsNullOrEmpty(_session.LastError)?_session.LastError:"The adventure catalog is unavailable. Your save is preserved.");
                _firstJourney=FirstJourneyFlow.CreateWorldRecovery(this,root,InitializeWorldMap);
                return;
            }
            _session.TryUpdateRecovery(root.Profile.StarterId, _monsterCatalog);
            if (!_session.EnsureStarterLevel(root.Profile.StarterId, _monsterCatalog) ||
                !_session.InitializeCompanionSkills(root.Profile.StarterId, _monsterCatalog))
            {
                ShowFeedback(_session.LastError);
                return;
            }
            _session.EnsurePlayableWorld(_maps);
            _mapIndex = 0;
            for (int i = 0; i < _maps.Length; i++)
                if (_maps[i] != null && _maps[i].Id == _session.Progress.CurrentMapId) _mapIndex = i;
            if (_session.Encounter != null && _session.Encounter.Map != null)
            {
                _currentMap = _session.Encounter.Map;
                RefreshPresentation();
                _session.ConsumePlatformerReturnIntent();
                OpenExploration(true);
                _pendingNode = _session.Encounter.Node;
                ShowEncounter();
            }
            else
            {
                _currentMap = _maps[_mapIndex];
                RefreshPresentation();
                bool returnToPlatformer = _session.ConsumePlatformerReturnIntent();
                if (_session.ConsumeExplorationReturnIntent())
                {
                    OpenExploration(returnToPlatformer);
                }
                else if (_worldSelection != null) OpenWorldSelection();
                else OpenExploration();
            }
            TryPresentPendingWorldUnlock();
        }

        private void OnDisable()
        {
            CancelRealmCinematic();
            _progression?.Hide();
            _platformerDiscoveryOwner = null;
            FinishCourseSetup();
            SuspendPlatformerCourse();
            _storyDialogue?.Close();
            if (_platformerNoticeRoutine != null) StopCoroutine(_platformerNoticeRoutine);
            _platformerNoticeRoutine = null;
            _platformerNotices.Clear();
            if (_trainerDialogueRoutine != null) StopCoroutine(_trainerDialogueRoutine);
            _trainerDialogueRoutine = null;
            _introducedTrainer = null;
            if(_encounterRoutine!=null)StopCoroutine(_encounterRoutine);
            _encounterRoutine=null;
            if(_worldUnlock!=null) _worldUnlock.Interrupt();
            RestoreUnlockTime();
            CancelWorldSelectionTravel();
            if (_collectionView != null) _collectionView.Close();
            if (_gildedCodex != null) _gildedCodex.Close();
            if (_session != null && _session.IsTravelling) _session.CancelTravel();
        }

        private void OnDestroy() { FinishCourseSetup(); ClosePlatformerCourse(); if (_portal != null) _portal.Dismiss(); }

        private void LateUpdate()
        {
            TryPresentAdventureGuide();
            if (_progression == null || _progression.IsPlaying) return;
            if (_progression.gameObject.activeSelf)
            {
                _progression.Hide();
                SetTravelControls(true);
                RestoreMapFocus();
                RefreshPresentation();
                if (!IsPlatformerOpen) TryPresentPendingWorldUnlock();
                _gildedReturnFrame = Time.frameCount;
                return;
            }
            if (_session == null || !_session.HasPendingProgression || _session.HasPendingBattle || _session.Encounter != null ||
                _isLoading || IsTravelling || GildedLoadingScreen.IsVisible || IsModalOpen) return;
            _progression.transform.SetAsLastSibling();
            _progression.Present(_session.GetPendingProgression(_monsterCatalog), true, _session,
                AppRoot.Instance?.Profile.StarterId, _monsterCatalog);
            if (_progression.IsPlaying) SetTravelControls(false);
        }

        public bool IsNodeUnlocked(MapNodeDefinition node) => node != null && IsUnlocked(node);

        /// <summary>Sets the map for an explicit Editor dialogue preview without entering gameplay.</summary>
        public void PreviewMap(MapDefinition map)
        {
            if (Application.isPlaying || map == null) return;
            _storyDialogue?.Close();
            ClosePlatformerCourse();
            _worldSelection?.Close();
            _currentMap = map;
            _mapIndex = _maps != null ? Array.IndexOf(_maps, map) : 0;
            RefreshPresentation();
        }

        private void OpenExploration(bool returningFromBattle = false)
        {
            if (_currentMap == null) return;
            if (!CanEnterPlatformerWorld(_currentMap))
            {
                OpenWorldSelection();
                ShowFeedback("This platform adventure is not available yet. Your saved progress is preserved.");
                return;
            }
            if (_loadedCourses.TryGetValue(_currentMap.Id, out var course) && course != null) _activeCourse = course;
            else if (_verdantCourse != null && _verdantCourse.SupportsLocation(_currentMap.Id, PlatformerLocationId(_currentMap)))
                _activeCourse = _verdantCourse;
            else
            {
                if (_worldTravelRoutine == null) _worldTravelRoutine = StartCoroutine(LoadAndOpenExploration(_currentMap, returningFromBattle));
                return;
            }
            OpenPlatformerCourse(returningFromBattle);
        }

        private IEnumerator LoadAndOpenExploration(MapDefinition map, bool returningFromBattle)
        {
            yield return LoadPlatformerCourse(map);
            _worldTravelRoutine = null;
            if (map != _currentMap || !_loadedCourses.TryGetValue(map.Id, out _activeCourse) || _activeCourse == null)
            {
                OpenWorldSelection();
                ShowFeedback("This platform adventure could not load. Your saved progress is preserved.");
                yield break;
            }
            OpenPlatformerCourse(returningFromBattle);
        }

        public void ShowWorldMap()
        {
            if (_isLoading || IsTravelling || IsSelectingWorld || IsModalOpen) return;
            if (IsWorldSelectionOpen && _worldSelection.TryFocusAtlasCurrent()) return;
            OpenWorldSelection();
        }

        /// <summary>The navigation destination is the saved location, independent of world inspection.</summary>
        public void ResumeExploration()
        {
            if (_isLoading || IsTravelling || IsModalOpen || _session == null || _maps.Length == 0) return;
            MapDefinition destination = _maps[0];
            foreach (MapDefinition map in _maps)
                if (map != null && map.Id == _session.Progress.CurrentMapId) { destination = map; break; }
            if (IsWorldSelectionOpen) { SelectWorld(destination.Id); return; }
            _currentMap = destination;
            _mapIndex = Array.IndexOf(_maps, destination);
            RefreshPresentation();
            OpenExploration();
        }

        public int GetEncounterSeed(string nodeId)
        {
            string key = (_currentMap != null ? _currentMap.Id : string.Empty) + "/" + nodeId;
            if (!_encounterSeeds.TryGetValue(key, out int seed))
            {
                seed = UnityEngine.Random.Range(0, int.MaxValue);
                _encounterSeeds.Add(key, seed);
            }
            return seed;
        }

        public void RestoreMapFocus()
        {
            if (!Application.isPlaying || EventSystem.current == null) return;
            if (IsWorldSelectionOpen) _worldSelection.RestoreFocus();
            else _platformerView?.RestoreFocus();
        }

        public void OpenCompanions()
        {
            if (_isLoading || IsTravelling || IsModalOpen || _collectionView == null || _session == null) return;
            bool returnAtlas=IsWorldSelectionOpen;
            MapDefinition inspected=returnAtlas ? _worldSelection.InspectedMap : null;
            Vector2 atlasCamera=returnAtlas ? _worldSelection.Scroll.content.anchoredPosition : Vector2.zero;
            SetTravelControls(false);
            string starter = AppRoot.Instance != null ? AppRoot.Instance.Profile.StarterId : string.Empty;
            _collectionView.Open(_session, starter, _monsterCatalog, RefreshPresentation, () =>
            {
                SetTravelControls(true);
                if(returnAtlas && _worldSelection!=null)
                {
                    _worldSelection.Inspect(inspected);
                    _worldSelection.RestoreFocus(inspected);
                    _worldSelection.RestoreCamera(atlasCamera);
                }
                else RestoreMapFocus();
            }, (monsterId, closed) =>
                _gildedCodex != null && !_isLoading && !IsTravelling &&
                _gildedCodex.OpenDetail(_session, starter, monsterId, closed));
        }

        public void ShowMapDetails()
        {
            if(_isLoading||IsTravelling||IsModalOpen)return;
            GetComponent<RealmAdventureHost>()?.OpenJournal();
        }
        public void RealmModalChanged(bool open)
        {
            if(open){CaptureRealmAtlasModalState();SetTravelControls(false);}
            else{_gildedReturnFrame=Time.frameCount;SetTravelControls(true);if(!RestoreRealmAtlasModalState())RestoreMapFocus();}
        }
        public void RefreshAdventurePresentation()=>RefreshPresentation();
        public void BeginAdventureBattle()
        {
            _gildedReturnFrame=-1;
            if(_session?.Encounter!=null)Navigate(_battleScenePath);
        }

        private Sprite CharacterSprite()
        {
            bool wayfarer = Application.isPlaying && AppRoot.Instance != null &&
                AppRoot.Instance.Profile.CharacterId == "wayfarer";
            return wayfarer ? _wayfarerSprite : _wandererSprite;
        }

        public void OpenWorldSelection()
        {
            if (_isLoading || IsTravelling || IsModalOpen || _worldSelection == null) return;
            ClosePlatformerCourse();
            _guidedDestinationId=null;_guidedMap=null;
            MapDefinition inspected = _mapIndex >= 0 && _mapIndex < _maps.Length ? _maps[_mapIndex] : _currentMap;
            _worldSelection.Open(this, _session, _currentMap, inspected, CharacterSprite());
            _worldSelection.RestoreFocus();
        }

        /// <summary>Hover and keyboard inspection never select a saved region.</summary>
        public void PreviewWorldSelection(MapDefinition inspected, bool revealMonsters = false)
        {
            if (Application.isPlaying || _worldSelection == null || IsTravelling) return;
            _storyDialogue?.Close();
            _pendingNode = null;
            _session = null;
            _currentMap = _maps != null && _maps.Length > 0 ? _maps[0] : inspected;
            _mapIndex = _maps != null ? Mathf.Max(0, Array.IndexOf(_maps, inspected)) : 0;
            _worldSelection.Open(this, null, _currentMap, inspected, CharacterSprite(), revealMonsters);
        }

        private MapDefinition FindWorld(string id)
        {
            if (_maps == null || string.IsNullOrWhiteSpace(id)) return null;
            foreach (var map in _maps)
                if (map != null && map.Id == id) return map;
            return null;
        }

        public bool SelectWorld(string id) => StartAtlasTravel(id, false);

        internal bool ReturnToCampaignFromAtlas() => StartAtlasTravel(_session?.PostgameCampaignReturnWorldId, true);

        private string GetWorldTravelBlockedReason()
        {
            string reason = _session.GetCrossWorldTravelBlockedReason();
            if (reason.Length > 0) return reason;
            return AdvertisingService.Instance != null && AdvertisingService.Instance.PendingReward
                ? "Wait for the pending reward to finish saving." : string.Empty;
        }

        internal bool CanReturnToCampaignFromAtlas()
        {
            if (_session?.IsPostgameAdventureActive != true) return false;
            var destination = FindWorld(_session.PostgameCampaignReturnWorldId);
            return destination != null && _session.IsWorldUnlocked(destination) &&
                CanEnterPlatformerWorldAt(destination, AtlasDestinationCheckpoint(destination, true));
        }

        internal bool CanSelectWorldFromAtlas(MapDefinition destination) => destination != null &&
            CanEnterPlatformerWorldAt(destination, AtlasDestinationCheckpoint(destination, false));

        private string AtlasDestinationCheckpoint(MapDefinition map, bool returnToCampaign)
        {
            if (!returnToCampaign && map?.IsEndless == true && _session?.IsPostgameAdventureAvailable == true &&
                !_session.IsPostgameAdventureActive)
                return _session.GetPostgameEntryCheckpointId(map);
            return PlatformerLocationId(map, campaignCheckpoint: returnToCampaign);
        }

        private bool StartAtlasTravel(string id, bool returnToCampaign)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || _isLoading || IsTravelling || IsModalOpen ||
                _session == null || _worldSelection == null || !IsWorldSelectionOpen) return false;
            string reason = GetWorldTravelBlockedReason();
            if (reason.Length > 0)
            {
                ShowFeedback(reason);
                return false;
            }
            var destination = FindWorld(id);
            if (destination == null) { ShowFeedback("This world is unavailable."); return false; }
            if (!returnToCampaign) _worldSelection.Inspect(destination);
            if (!_session.IsWorldUnlocked(destination))
            {
                ShowFeedback(_session.GetWorldLockedReason(destination));
                return false;
            }
            if (returnToCampaign ? !CanReturnToCampaignFromAtlas() : !CanSelectWorldFromAtlas(destination))
            {
                ShowFeedback("This platform adventure is not available yet. Your saved progress is preserved.");
                return false;
            }
            _worldTravelOrigin = _worldSelection.AvatarPosition;
            _worldTravelRoutine = StartCoroutine(TravelToWorld(destination, returnToCampaign));
            return true;
        }

        internal void CancelWorldSelectionTravel()
        {
            if (_worldTravelRoutine == null) return;
            StopCoroutine(_worldTravelRoutine);
            _worldTravelRoutine = null;
            bool wasPassage = _passageInTransit != null;
            _passageInTransit = null;
            if (_portal != null) { _portal.Dismiss(); _portal = null; }
            if (!wasPassage && _worldSelection != null)
            {
                _worldSelection.SetAvatarPosition(_worldTravelOrigin);
                _worldSelection.SetWalking(false);
                _worldSelection.SetFade(0f);
                _worldSelection.SetInteraction(true);
            }
            SetTravelControls(true);
        }

        private IEnumerator TravelToWorld(MapDefinition destination, bool returnToCampaign)
        {
            SetTravelControls(false);
            _worldSelection.SetWalking(true);
            ShowFeedback("Travelling to " + destination.DisplayName + "...");
            Vector2[] path = _worldSelection.TravelPath(destination);
            float duration = Mathf.Clamp(MapRoutePath.EstimateLength(path) / 390f, 0.7f, 2.3f);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                _worldSelection.SetAvatarPosition(MapRoutePath.Evaluate(path,
                    Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration))));
                yield return null;
            }
            _worldSelection.SetWalking(false);
            // Commit only after every interruptible part of the arrival animation has finished.
            elapsed = 0f;
            while (elapsed < 0.35f)
            {
                elapsed += Time.unscaledDeltaTime;
                _worldSelection.SetFade(elapsed / 0.35f);
                yield return null;
            }
            yield return LoadPlatformerCourse(destination);
            string savedLocation = AtlasDestinationCheckpoint(destination, returnToCampaign);
            string error = GetWorldTravelBlockedReason();
            bool ready = !_isLoading && !IsModalOpen && IsWorldSelectionOpen && error.Length == 0 &&
                TryGetReadyCourse(destination, savedLocation, out _) && GetComponent<Canvas>() != null;
            if (!ready)
            {
                _worldTravelRoutine = null;
                _worldSelection.SetFade(0f);
                _worldSelection.SetAvatarPosition(_worldTravelOrigin);
                SetTravelControls(true);
                ShowFeedback(error.Length == 0 ? "This platform adventure could not load. Your saved progress is preserved." : error);
                _worldSelection.RestoreFocus(destination);
                yield break;
            }
            bool committed = false;
            try
            {
                committed = returnToCampaign ? _session.TryLeavePostgameAdventure(destination) : _session.TryEnterWorld(destination);
                error = _session.LastError;
            }
            catch (Exception exception) { error = "This world could not open: " + exception.Message; }
            _worldTravelRoutine = null;
            _worldSelection.SetFade(0f);
            SetTravelControls(true);
            if (!committed)
            {
                _worldSelection.SetAvatarPosition(_worldTravelOrigin);
                ShowFeedback(string.IsNullOrWhiteSpace(error) ? "Your journey could not be saved. Please try again." : error);
                _worldSelection.RestoreFocus(destination);
                yield break;
            }
            _currentMap = destination;
            _mapIndex = Array.IndexOf(_maps, destination);
            RefreshPresentation();
            OpenExploration(true);
        }

        public void GuideTo(string nodeId)
        {
            var destination = FindNode(nodeId);
            if (_isLoading || IsTravelling || _session == null || destination == null ||
                !_session.IsNodeVisible(_currentMap, destination) || !_session.IsUnlocked(_currentMap, destination)) return;
            if (_activeCourse == null || !_activeCourse.SupportsLocation(_currentMap.Id, nodeId))
            {
                ShowFeedback("This part of the adventure is not available yet. Your saved progress is preserved.");
                return;
            }
            if (!IsPlatformerOpen) OpenExploration();
            _guidedMap = _currentMap;
            _guidedDestinationId = nodeId;
            _guidedCampaignObjectiveId = _session.TryGetCampaignRouteChoice(_currentMap, out string objectiveId,
                out string hunt, out string cache) && (nodeId == hunt || nodeId == cache) ? objectiveId : null;
            _platformerView?.RefreshObjective();
        }

        private void DispatchNode(MapNodeDefinition node,bool arrived=false)
        {
            try
            {
                bool selected=TrackedPlatformerDestination()?.Id==node.Id;
                var activity=_session.GetAdventureActivity(_currentMap,node);
                if(arrived&&!selected&&activity?.Kind!=AdventureKind.Camp&&!ExplorationGuidance.HasUnfinishedInteraction(_session,_currentMap,node))
                {RefreshPresentation();return;}
                if(selected)_guidedDestinationId=null;
                // A battle step of the main story is an ordinary trainer, wild or Guardian encounter; winning it finishes the step.
                if(activity!=null&&activity.Kind!=AdventureKind.Challenge)
                {
                    var host=GetComponent<RealmAdventureHost>();
                    if(host!=null&&host.OpenActivity(activity))return;
                    const string error = "This activity could not open. Please try again.";
                    ShowFeedback(error); return;
                }
                NodeVisitResult result = _session.VisitNode(_currentMap, node.Id, GetEncounterSeed(node.Id));
                switch (result)
                {
                    case NodeVisitResult.Locked:
                        AevarethUiRuntime.PlayCue("sfx_world_blocked_path");
                        ShowFeedback(_session.LastError);
                        break;
                    case NodeVisitResult.Empty:
                        RefreshPresentation();
                        // A plain waypoint saves quietly and walking goes on. Only a real problem is worth a notice.
                        if (!string.IsNullOrEmpty(_session.LastError)) ShowFeedback(_session.LastError);
                        break;
                    case NodeVisitResult.Dialogue:
                        AevarethUiRuntime.PlayCue("sfx_world_npc_dialogue_open");
                        _pendingNode = node;
                        ShowDialogue();
                        break;
                    case NodeVisitResult.Battle:
                        _pendingNode = node;
                        ShowEncounter();
                        break;
                }
            }
            catch (Exception exception)
            {
                ShowFeedback("This location could not open: " + exception.Message);
            }
        }

        private bool CompleteStoryDialogue()
        {
            if (_isLoading || IsTravelling || _session == null || _pendingNode == null || _pendingNode.Trigger != NodeTrigger.Npc) return false;
            bool saveAcknowledgement = !_pendingNode.StandaloneGameplay || _pendingNode.IsStory && !_pendingNode.AllowReplay;
            if (saveAcknowledgement && !_session.CompleteNode(_currentMap, _pendingNode))
            {
                _storyDialogue.ShowError(_session.LastError);
                return false;
            }
            AevarethUiRuntime.PlayCue("sfx_world_dialogue_advance");
            CloseModal();
            RefreshPresentation();
            RestoreMapFocus();
            // The conversation ending is its own feedback; no second "saved" notice follows it.
            return true;
        }

        public void BeginBattle()
        {
            if (_isLoading || IsTravelling || _session == null || _session.Encounter == null) return;
            if (!HasBattleReadyParty)
            {
                ShowBattleRecovery(_session.Encounter);
                return;
            }
            Navigate(_battleScenePath);
        }

        public void MaybeLater()
        {
            if (IsPlatformerDiscoveryPlaying) return;
            if (_storyDialogue != null && _storyDialogue.CoversInput) return;
            if (_isLoading || IsTravelling || IsFirstJourneyBlocking&&!_battleRecoveryRequired || _encounterRoutine!=null) return;
            if (_session != null && _session.Encounter != null) _session.CancelEncounter();
            CloseModal();
        }

        public void GoHome()
        {
            if (IsPlatformerDiscoveryPlaying) return;
            if (_storyDialogue != null && _storyDialogue.CoversInput) return;
            if (_isLoading || IsTravelling || IsFirstJourneyBlocking&&!_battleRecoveryRequired || _encounterRoutine!=null || (TryGetComponent<RealmAdventureHost>(out var realm)&&realm.CoversInput)) return;
            bool recovery = _battleRecoveryRequired;
            MaybeLater();
            AdvertisingService.Instance?.QueueHomeTransition();
            Navigate(_homeScenePath, recovery);
        }

        private void Navigate(string path, bool recovery = false)
        {
            if (IsFirstJourneyBlocking && !recovery || (_progression != null && _progression.IsPlaying)) return;
            if (string.IsNullOrWhiteSpace(path) || !Application.CanStreamedLevelBeLoaded(path))
            {
                ShowModalError("This screen is unavailable. Please try again.");
                return;
            }
            bool returnToPlatformer = path == _battleScenePath && _platformerView != null;
            _session?.ClearBattleReturnPosition();
            if (returnToPlatformer && _session != null && TryGetPlatformerLocation(out string worldId, out string locationId) &&
                _platformerView.TryGetPlayerPosition(out Vector2 position))
                _session.RememberBattleReturnPosition(worldId, locationId, position);
            _isLoading = true;
            SetTravelControls(false);
            try
            {
                bool wildBattle = path == _battleScenePath && _session?.Encounter != null &&
                    !_session.Encounter.IsTrainer && _session.Encounter.Node != null &&
                    _session.Encounter.Node.Trigger == NodeTrigger.Wild && _session.Encounter.Enemy != null;
                var operation = wildBattle
                    ? GildedLoadingScreen.LoadBattleIrisAsync(path, _session.Encounter.Enemy.Element, LoadSceneMode.Single)
                    : GildedLoadingScreen.LoadSceneAsync(path, LoadSceneMode.Single);
                if (operation == null) throw new InvalidOperationException("Unity did not start loading the scene.");
                if (returnToPlatformer) _session.RequestPlatformerReturn();
            }
            catch (Exception exception)
            {
                _session?.ClearBattleReturnPosition();
                _isLoading = false;
                SetTravelControls(true);
                ShowModalError("The journey could not continue: " + exception.Message);
            }
        }

        private void RefreshPresentation()
        {
            if (_currentMap == null) return;
            _platformerView?.RefreshObjective();
            var frame = GetComponent<PortraitFrame>();
            if (frame != null) frame.ApplyLayout();
            if (IsPlatformerOpen) TryPresentPendingWorldUnlock();
        }

        private void SetTravelControls(bool enabled)
        {
            if (_worldSelection != null) _worldSelection.SetInteraction(enabled);
        }

        private bool IsUnlocked(MapNodeDefinition node)
        {
            if (_session != null) return _session.IsUnlocked(_currentMap, node);
            return (node.PrerequisiteNodeIds == null || node.PrerequisiteNodeIds.Length == 0) &&
                string.IsNullOrWhiteSpace(node.RequiredStoryFlag);
        }

        private MapNodeDefinition FindNode(string id)
        {
            if (_currentMap.Nodes != null)
                foreach (MapNodeDefinition node in _currentMap.Nodes)
                    if (node != null && node.Id == id) return node;
            return null;
        }

        private void ShowDialogue()
        {
            string dialogue = _session.GetNodeDialogue(_currentMap, _pendingNode);
            string player = AppRoot.Instance != null ? AppRoot.Instance.Profile.CharacterName : "Traveler";
            if (string.IsNullOrWhiteSpace(player)) player = "Traveler";
            if (_storyDialogue == null) { ShowFeedback("The dialogue presentation is unavailable. Your progress is preserved."); return; }
            string phase = _session.GetActiveStoryPhase(_currentMap, _pendingNode)?.Id ?? "base";
            string key = _session.IsPostgameAdventureActive && _pendingNode.Id == "gameplay-guide-001"
                ? "godmon/guide/endless-trail"
                : "node/" + _currentMap.Id + "/" + _pendingNode.Id + "/" + phase;
            _storyDialogue.Open(_storyDialogue.Resolve(key,
                _pendingNode.Speaker, _pendingNode.Portrait, string.IsNullOrWhiteSpace(dialogue)
                    ? "{player}, a fellow traveler shares a moment with you." : dialogue), CompleteStoryDialogue, player, cancelled: CancelStoryDialogue);
        }

        private void CancelStoryDialogue() { CloseModal(); RefreshPresentation(); }

        private void ShowEncounter()
        {
            EncounterContext encounter = _session != null ? _session.Encounter : null;
            if (encounter == null) return;
            if (!HasBattleReadyParty) { ShowBattleRecovery(encounter); return; }
            if (!string.IsNullOrEmpty(encounter.ScenarioOccurrenceId))
            {
                ShowScenarioEncounter(encounter);
                return;
            }
            bool postgame = _session.IsPostgameAdventureActive && _session.IsEndlessGameplayLocation(encounter.Map, encounter.Node);
            if (encounter.Node.Trigger == NodeTrigger.Wild && !encounter.IsTrainer)
            {
                if (_storyDialogue == null)
                {
                    ShowFeedback("The encounter dialogue is unavailable. Your progress is preserved.");
                    return;
                }
                if (_storyDialogue.IsOpen) return;
                _battleRecoveryRequired = false;
                string name = encounter.Enemy.GetFormName(encounter.Stage);
                string starter = AppRoot.Instance != null ? AppRoot.Instance.Profile.StarterId : null;
                bool ownedDivine = _session.IsPostgameAdventureActive && encounter.Enemy.Kind == MonsterKind.Divine &&
                    _session.Progress.HasAcquiredScenarioMonster(encounter.Enemy.Id, starter);
                var balance = GameBalance.Current;
                bool verdantSideFight = !postgame && encounter.Enemy.Kind == MonsterKind.Wild &&
                    encounter.Map.Id == balance.OpeningEnemyMapId && encounter.Node.Id != balance.OpeningEnemyNodeId &&
                    !_session.Progress.HasGameplayEncounterVictory(encounter.Map.Id, encounter.Map.GuardianChallengeNodeId);
                string introduction = encounter.Enemy.Kind == MonsterKind.Divine
                    ? "Level " + encounter.Level + (ownedDivine ? "\nA Divine rematch." : "\nA hidden Divine. Weaken it, then use a Prism.")
                    : "A wild " + name + " appeared! Level " + encounter.Level + ". " +
                      Elements.DisplayName(encounter.Enemy.Element) + " type." + FirstBattleGuidance();
                if (verdantSideFight)
                    introduction += "\nOptional fight. The trail chest has supplies.";
                string readiness = WildBattleReadiness(encounter, starter);
                if (!string.IsNullOrEmpty(readiness)) introduction += "\n" + readiness;
                var wildConversation = new List<DialogueLine> { new DialogueLine { Speaker = name,
                    Portrait = encounter.Enemy.GetFrontForStage(encounter.Stage),
                    Text = introduction } };
                string guide = AdventureGuideFor(encounter, false, postgame,
                    encounter.Enemy.Kind == MonsterKind.Divine && encounter.Node.RequiresCapture && !ownedDivine);
                OpenEncounterConversation(encounter, wildConversation, "Traveler", guide);
                if (verdantSideFight && guide == null)
                    _storyDialogue.ShowSkipAction("Walk away", () =>
                    {
                        _storyDialogue.Close();
                        CancelEncounterDialogue(encounter);
                    });
                _session.RecordEncounterSeen();
                return;
            }
            if (encounter.Node.Trigger == NodeTrigger.Trainer && encounter.Node.Portrait != null &&
                !string.IsNullOrWhiteSpace(encounter.Node.Dialogue) && _storyDialogue != null)
            {
                if (_introducedTrainer == encounter && _storyDialogue.IsOpen) return;
                if (_introducedTrainer != encounter)
                {
                    _introducedTrainer = encounter;
                    string player = AppRoot.Instance != null ? AppRoot.Instance.Profile.CharacterName : "Traveler";
                    var lines = _storyDialogue.Resolve("node/" + encounter.Map.Id + "/" + encounter.Node.Id + "/base",
                        encounter.Node.Speaker, encounter.Node.Portrait, encounter.Node.Dialogue);
                    _storyDialogue.Open(lines, () => FinishTrainerDialogue(encounter), player,
                        cancelled: () => CancelTrainerDialogue(encounter));
                    return;
                }
            }
            bool boss = encounter.Node.Trigger == NodeTrigger.Boss;
            bool campaignBoss = _session.IsCampaignBossEncounter(encounter.Map, encounter.Node);
            if (_storyDialogue == null) { ShowFeedback("The encounter dialogue is unavailable. Your progress is preserved."); return; }
            if (_storyDialogue.IsOpen) return;
            _battleRecoveryRequired = false;
            string preparation = campaignBoss ? "Defeat the world boss and finish your main objectives to unlock the next world." :
                boss && postgame && encounter.Map.IsEndless ? "Defeat the Champion to open the convergence gate." :
                boss ? "Prepare for a boss battle." : string.Empty;
            string challenge = postgame ? _session.GetEndlessChallengeDescription(encounter.Map, encounter.Node) : string.Empty;
            if (!string.IsNullOrEmpty(challenge)) preparation = boss ? preparation + "\n" + challenge : challenge;
            int teamSize = _session.EncounterTeamCount(encounter);
            string element = Elements.DisplayName(encounter.Enemy.Element);
            string teamLine = teamSize > 1 ? "Lead " + element + " · " + teamSize + " opponents" : element;
            var card = new DialogueLine {
                Speaker = boss ? encounter.Node.Title : postgame ? PostgameTrainerTitle(encounter.Node.PostgameRole) : "A trainer awaits",
                Portrait = encounter.Enemy.GetFrontForStage(encounter.Stage),
                Text = encounter.Enemy.GetFormName(encounter.Stage) + "  /  LEVEL " + encounter.Level + "\n" + teamLine +
                    (string.IsNullOrEmpty(preparation) ? string.Empty : "\n" + preparation) + FirstBattleGuidance() };
            // A Guardian speaks first when its story step is the active one; its words and the battle prompt are one conversation.
            var conversation = new List<DialogueLine>();
            if (boss && _session.ExplorationContent && !encounter.Node.StandaloneGameplay) conversation.AddRange(GuardianWords(encounter));
            if (campaignBoss && !_session.IsWorldCompleted(encounter.Map) &&
                !_session.Progress.HasGameplayEncounterVictory(encounter.Map.Id, encounter.Node.Id))
                conversation.AddRange(_storyDialogue.Resolve("godmon/chapter/" + encounter.Map.Id,
                    card.Speaker, card.Portrait, "The path to the next world runs through this challenge."));
            conversation.Add(card);
            string guardianPlayer = AppRoot.Instance != null ? AppRoot.Instance.Profile.CharacterName : "Traveler";
            if (string.IsNullOrWhiteSpace(guardianPlayer)) guardianPlayer = "Traveler";
            OpenEncounterConversation(encounter, conversation, guardianPlayer,
                AdventureGuideFor(encounter, campaignBoss, postgame, false));
            _session.RecordEncounterSeen();
        }

        private string WildBattleReadiness(EncounterContext encounter, string starter)
        {
            var lead = _session.GetBattleReadyMonster(starter, _monsterCatalog);
            if (lead == null) return string.Empty;
            var progress = _session.Progress;
            if (progress.GetMonsterHp(lead) * 2L <= progress.GetMonsterStats(lead).MaxHp)
                return "Your lead is low on HP. Heal before fighting.";

            bool hasAttack = false;
            foreach (var skill in progress.GetEquippedSkills(lead))
            {
                if (skill == null || !skill.DealsDamage || progress.GetSkillUses(lead.Id, skill) == 0) continue;
                if (Elements.EffectivenessPercent(skill.Element, encounter.Enemy.Element) >= 100) return string.Empty;
                hasAttack = true;
            }
            return hasAttack ? "This wild resists your lead's ready attacks." : string.Empty;
        }

        private static string PostgameTrainerTitle(PostgameTrainerRole role) => role switch
        {
            PostgameTrainerRole.Elite => "Elite Trainer",
            PostgameTrainerRole.ElementalSpecialist => "Elemental Specialist",
            PostgameTrainerRole.DivineChallenger => "Divine Challenger",
            _ => "Trainer"
        };

        private void ShowScenarioEncounter(EncounterContext encounter)
        {
            if (_storyDialogue == null) { ShowFeedback("The encounter dialogue is unavailable. Your progress is preserved."); return; }
            if (_storyDialogue.IsOpen) return;
            _battleRecoveryRequired = false;
            var definition = _session.ScenarioCatalog.FindScenarioEncounter(encounter.Node.ScenarioEncounterId);
            var step = definition != null ? _session.GetActiveScenarioNode(definition.QuestId) : null;
            if (step != null && (step.Kind != ScenarioNodeKind.Encounter || step.EncounterId != definition.Id)) step = null;
            var conversation = new List<DialogueLine>();
            string enemyName = encounter.Enemy.GetFormName(encounter.Stage);
            if (step != null && (!string.IsNullOrWhiteSpace(step.Prompt) || !string.IsNullOrWhiteSpace(step.DialogueKey)))
                conversation.AddRange(_storyDialogue.Resolve(step.DialogueKey,
                    string.IsNullOrWhiteSpace(step.Speaker) ? enemyName : step.Speaker, null,
                    string.IsNullOrWhiteSpace(step.Prompt) ? step.Objective : step.Prompt));
            string introduction = enemyName + "  /  LEVEL " + encounter.Level + "\n" +
                (encounter.IsTrainer ? "Prepare for this challenge." : "Prepare for battle.");
            if (!encounter.IsTrainer && definition?.RespawnPolicy == ScenarioEncounterRespawnPolicy.RetryUntilCaptured)
                introduction += "\nIf it faints, return to this encounter to try again.";
            conversation.Add(new DialogueLine { Speaker = enemyName, Portrait = encounter.Enemy.GetFrontForStage(encounter.Stage),
                Text = introduction });
            string player = AppRoot.Instance != null ? AppRoot.Instance.Profile.CharacterName : "Traveler";
            if (string.IsNullOrWhiteSpace(player)) player = "Traveler";
            bool divineCaptureOpportunity = !encounter.IsTrainer && encounter.Enemy.Kind == MonsterKind.Divine &&
                (encounter.Node.RequiresCapture || !string.IsNullOrEmpty(definition?.CaptureOpportunityId));
            OpenEncounterConversation(encounter, conversation, player,
                AdventureGuideFor(encounter, false, false, divineCaptureOpportunity));
            _session.RecordEncounterSeen();
        }

        /// <summary>
        /// The Guardian's own authored words for the story step that is active at its place (a plea for help, a warning). They are shown
        /// with the Guardian's own picture unless the conversation names a portrait, and only while that step is unfinished, so a repeat
        /// fight for the Guardian's reward goes straight to the battle prompt.
        /// </summary>
        private DialogueLine[] GuardianWords(EncounterContext encounter)
        {
            var node = encounter.Node;
            if (string.IsNullOrWhiteSpace(node.Dialogue) || string.IsNullOrWhiteSpace(node.Speaker) ||
                _session.GetAdventureActivity(encounter.Map, node) == null) return Array.Empty<DialogueLine>();
            var front = encounter.Enemy.GetFrontForStage(encounter.Stage);
            var authored = _storyDialogue.Resolve("node/" + encounter.Map.Id + "/" + node.Id + "/base", node.Speaker, node.Portrait, node.Dialogue);
            var words = new DialogueLine[authored.Length];
            for (int i = 0; i < authored.Length; i++)
                words[i] = new DialogueLine { Speaker = authored[i].Speaker, Expression = authored[i].Expression, Text = authored[i].Text,
                    Portrait = authored[i].Portrait != null ? authored[i].Portrait : front };
            return words;
        }

        private bool FinishEncounterDialogue(EncounterContext encounter)
        {
            if (!isActiveAndEnabled || _session?.Encounter != encounter) return true;
            if (!HasBattleReadyParty)
            {
                ShowBattleRecovery(encounter);
                return false;
            }
            if (string.IsNullOrWhiteSpace(_battleScenePath) || !Application.CanStreamedLevelBeLoaded(_battleScenePath))
            {
                _storyDialogue.ShowError("The battle is unavailable. Tap to retry.");
                return false;
            }
            if (_isLoading || IsTravelling || IsFirstJourneyBlocking)
            {
                _storyDialogue.ShowError("The battle could not start yet. Tap to retry.");
                return false;
            }
            BeginBattle();
            return _isLoading;
        }

        private bool HasBattleReadyParty
        {
            get
            {
                var root = AppRoot.Instance;
                var active = root == null ? null : _session?.GetBattleReadyMonster(root.Profile.StarterId, _monsterCatalog);
                return active != null && _session.CanBattleWith(active.Id, root.Profile.StarterId, _monsterCatalog);
            }
        }
        private void ShowBattleRecovery(EncounterContext encounter)
        {
            if (_battleRecoveryRequired && _storyDialogue != null && _storyDialogue.IsOpen) return;
            _battleRecoveryRequired = true;
            if (_storyDialogue == null) { ShowFeedback("Recover HP and skills at Home before battle."); return; }
            _storyDialogue.Open(new[] { new DialogueLine { Speaker = "Recovery",
                Text = "No battle-ready companions. Recovery is free." } },
                () => FinishEncounterRecovery(encounter), cancelled: () => CancelEncounterDialogue(encounter));
            _storyDialogue.ShowInvestigationActions("Recovery", "Stay", choice =>
            {
                if (choice == 0) { if (FinishEncounterRecovery(encounter)) _storyDialogue.Close(); }
                else { _storyDialogue.Close(); CancelEncounterDialogue(encounter); }
            });
        }

        private bool FinishEncounterRecovery(EncounterContext encounter)
        {
            if (!isActiveAndEnabled || _session?.Encounter != encounter) return true;
            if (string.IsNullOrWhiteSpace(_homeScenePath) || !Application.CanStreamedLevelBeLoaded(_homeScenePath))
            {
                _storyDialogue.ShowError("Home is unavailable. Tap to retry.");
                return false;
            }
            HomeScreen.RequestRecoveryOnArrival();
            if (_encounterRoutine == null) _encounterRoutine = StartCoroutine(ReturnHomeAfterEncounterDialogue(encounter));
            return true;
        }

        private void CancelEncounterDialogue(EncounterContext encounter)
        {
            if (_session?.Encounter == encounter) _session.CancelEncounter();
            CloseModal();
            RefreshPresentation();
        }

        private bool FinishTrainerDialogue(EncounterContext encounter)
        {
            if (_session?.Encounter == encounter && isActiveAndEnabled)
                _trainerDialogueRoutine = StartCoroutine(OpenEncounterAfterDialogue(encounter));
            return true;
        }

        private IEnumerator OpenEncounterAfterDialogue(EncounterContext encounter)
        {
            yield return null;
            _trainerDialogueRoutine = null;
            if (isActiveAndEnabled && _session?.Encounter == encounter) ShowEncounter();
        }

        private void CancelTrainerDialogue(EncounterContext encounter)
        {
            if (_session?.Encounter == encounter) _session.CancelEncounter();
            _introducedTrainer = null;
            CloseModal();
            RefreshPresentation();
        }

        private IEnumerator ReturnHomeAfterEncounterDialogue(EncounterContext encounter)
        {
            yield return null;
            _encounterRoutine = null;
            if (isActiveAndEnabled && _session?.Encounter == encounter && !_isLoading) GoHome();
        }

        private string FirstBattleGuidance()
        {
            if (AppRoot.Instance?.SavedProfile.ShouldOfferLesson(TutorialLesson.Battle) == true) return string.Empty;
            foreach(var map in _maps)
                if(map?.Nodes!=null)foreach(var node in map.Nodes)
                    if(node!=null&&(node.Trigger==NodeTrigger.Wild||node.Trigger==NodeTrigger.Trainer||node.Trigger==NodeTrigger.Boss)&&
                        (_session.Progress.HasGameplayEncounterVictory(map.Id,node.Id) ||
                         _session.Progress.HasCompleted(map.Id,node.Id)))return string.Empty;
            return "\nChoose an equipped skill. Prisms use one item and your turn.";
        }

        private void CloseModal()
        {
            bool wasOpen = IsModalOpen;
            _battleRecoveryRequired=false;
            _pendingNode = null;
            if (wasOpen && Application.isPlaying && EventSystem.current != null) RestoreMapFocus();
        }

        private void ShowFeedback(string text)
        {
            if (IsWorldSelectionOpen) _worldSelection.ShowFeedback(text);
            if (!IsPlatformerOpen || _storyDialogue == null || string.IsNullOrWhiteSpace(text)) return;
            if (_storyDialogue.IsOpen && _session != null && text == _session.LastError)
            {
                _storyDialogue.ShowError(text);
                return;
            }
            QueuePlatformerNotice("Journey", text);
        }

        internal void QueuePlatformerNotice(string speaker, string text)
            => EnqueuePlatformerNotice(new PlatformerNotice { Line = new DialogueLine { Speaker = speaker, Text = text } });

        private void QueuePlatformerRewardNotice(string speaker, string text, Sprite[] icons, string[] labels)
            => EnqueuePlatformerNotice(new PlatformerNotice { Line = new DialogueLine { Speaker = speaker, Text = text }, Icons = icons, Labels = labels });

        private void EnqueuePlatformerNotice(PlatformerNotice notice)
        {
            if (!IsPlatformerOpen || _storyDialogue == null || string.IsNullOrWhiteSpace(notice.Line.Text)) return;
            _platformerNotices.Enqueue(notice);
            if (_platformerNoticeRoutine == null && isActiveAndEnabled)
                _platformerNoticeRoutine = StartCoroutine(PresentPlatformerNotices());
        }

        private IEnumerator PresentPlatformerNotices()
        {
            while (_platformerNotices.Count > 0)
            {
                while (!IsPlatformerOpen || _storyDialogue == null || IsModalOpen || _trainerDialogueRoutine != null || _isLoading || IsTravelling)
                    yield return null;
                var notice = _platformerNotices.Dequeue();
                if (notice.Icons != null && notice.Icons.Length > 0)
                    _storyDialogue.OpenRewards(notice.Line.Speaker, notice.Line.Text, notice.Icons, notice.Labels);
                else _storyDialogue.Open(new[] { notice.Line }, null);
                yield return null;
            }
            _platformerNoticeRoutine = null;
        }

        public void PreviewDialogue(MapNodeDefinition node)
        {
            if (Application.isPlaying || node == null) return;
            _pendingNode = node;
            if (_storyDialogue != null)
                _storyDialogue.Open(_storyDialogue.Resolve("node/" + _currentMap.Id + "/" + node.Id + "/base", node.Speaker, node.Portrait, node.Dialogue), null);
        }

        private void ShowModalError(string text)
        {
            if (_storyDialogue != null && _storyDialogue.IsOpen) { _storyDialogue.ShowError(text); return; }
            ShowFeedback(text);
        }
    }
}
