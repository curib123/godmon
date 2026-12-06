using System;
using UnityEngine;
using System.Collections.Generic;
using System.Collections;
using Aevareth.Adventure;
using UnityEngine.SceneManagement;

namespace Aevareth.UI
{
    public sealed partial class WorldMapScreen
    {
        [Serializable]
        private sealed class CourseScene
        {
            public MapDefinition Map;
#if UNITY_EDITOR
            public string TemplateGuid;
#endif
            [Tooltip("Checkpoints indexed from the course prefab by the Atlas authoring tool.")]
            public string[] TemplateLocations = Array.Empty<string>();
            public string ScenePath;
            [Tooltip("Checkpoints authored as overrides in the saved course scene.")]
            public string[] SceneOnlyLocations = Array.Empty<string>();
            [Min(2), Tooltip("Duration of the first arrival in seconds.")]
            public float ArrivalSeconds = 3f;
            public Vector2 ArrivalCameraOffset = new Vector2(1.1f, .45f);
            public string ArrivalSound;
        }
        [SerializeField] private CourseScene[] _courseScenes = Array.Empty<CourseScene>();
        [SerializeField] private PlatformerAdventureView _verdantCourse;
        private PlatformerAdventureView _activeCourse;
        private readonly Dictionary<string, PlatformerAdventureView> _loadedCourses = new Dictionary<string, PlatformerAdventureView>(StringComparer.Ordinal);
        private readonly HashSet<string> _loadingCourses = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>The active course and the one just left stay loaded, so a step back through a passage is instant.</summary>
        private const int ResidentCourseLimit = 2;
        private readonly List<string> _recentCourses = new List<string>();
        private MapNodeDefinition _passageInTransit;
        private PortalTransitionPresenter _portal;

        internal enum PassageStatus { Ready, Locked, Unavailable, Crossing, StartEndless }

        [SerializeField] private int _platformerCanvasSortingOrder = 100;
        private PlatformerAdventureView _platformerView;
        private Canvas _platformerCanvas;
        private Camera _previousCanvasCamera;
        private bool _previousCameraEnabled;
        private int _previousCanvasSortingOrder;
        private GameObject _previousCanvasBackground;
        private bool _previousCanvasBackgroundActive;
        private bool _resumeCourse;
        private Vector3 _resumeCourseCamera;
        private UnityEngine.Object _platformerDiscoveryOwner;

        public bool IsPlatformerDiscoveryPlaying => _platformerDiscoveryOwner != null;

        internal bool BeginPlatformerDiscovery(UnityEngine.Object source)
        {
            if (source == null || _platformerDiscoveryOwner != null) return false;
            _platformerDiscoveryOwner = source;
            return true;
        }

        internal void EndPlatformerDiscovery(UnityEngine.Object source)
        {
            if (_platformerDiscoveryOwner == source) _platformerDiscoveryOwner = null;
        }

        public bool CanOfferPlatformerCourse => _activeCourse != null && _session != null && _currentMap != null &&
            _activeCourse.SupportsLocation(_currentMap.Id, PlatformerLocationId(_currentMap));

        private string PlatformerLocationId(MapDefinition map, bool campaignCheckpoint = false)
        {
            if (map?.Nodes == null) return null;
            string saved = campaignCheckpoint ? _session?.Progress.GetCampaignCheckpointId(map.Id) :
                _session?.Progress.GetCurrentNodeId(map.Id);
            if (!string.IsNullOrEmpty(saved))
            {
                foreach (var node in map.Nodes) if (node != null && node.Id == saved) return saved;
                return null;
            }
            foreach (var node in map.Nodes) if (node != null && !string.IsNullOrWhiteSpace(node.Id)) return node.Id;
            return null;
        }

        private CourseScene FindCourseScene(MapDefinition map)
        {
            if (map == null || _courseScenes == null) return null;
            foreach (var entry in _courseScenes)
                if (entry?.Map != null && entry.Map.Id == map.Id) return entry;
            return null;
        }

        private IEnumerator LoadPlatformerCourse(MapDefinition map)
        {
            var entry = FindCourseScene(map);
            if (entry == null || string.IsNullOrWhiteSpace(entry.ScenePath)) yield break;
            if (_loadedCourses.TryGetValue(map.Id, out var cached) && cached != null) yield break;
            if (!IsBuildScene(entry.ScenePath)) yield break;
            if (_loadingCourses.Add(map.Id))
            {
                var scene = SceneManager.GetSceneByPath(entry.ScenePath);
                if (scene.IsValid() && scene.isLoaded)
                {
                    StowLoadedCourse(map, scene);
                }
                else
                {
                    StartCourseLoad(map, entry.ScenePath);
                }
            }
            while (_loadingCourses.Contains(map.Id)) yield return null;
        }

        private void StartCourseLoad(MapDefinition map, string scenePath)
        {
            AsyncOperation operation = null;
#if AEVARETH_ADVENTURE_PROFILE
            double loadStarted = Core.AdventurePlaytestProfile.Now;
#endif
            try { operation = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Additive); }
            catch (Exception exception) { Debug.LogWarning("Could not load the platformer course: " + exception.Message); }
            if (operation == null)
            {
                _loadingCourses.Remove(map.Id);
                return;
            }
            // Unity cannot cancel an additive load. Stow or unload its result even if travel was interrupted.
            operation.completed += _ =>
            {
#if AEVARETH_ADVENTURE_PROFILE
                Core.AdventurePlaytestProfile.Record("course-load", scenePath, loadStarted);
#endif
                StowLoadedCourse(map, SceneManager.GetSceneByPath(scenePath));
            };
        }

        private void StowLoadedCourse(MapDefinition map, Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                _loadingCourses.Remove(map.Id);
                return;
            }
            try
            {
                if (this == null || !gameObject.scene.IsValid() || !gameObject.scene.isLoaded) return;
                PlatformerAdventureView course = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    var candidate = root.GetComponent<PlatformerAdventureView>();
                    if (candidate == null) continue;
                    if (course != null) return;
                    course = candidate;
                }

                if (course == null || course.CourseCamera == null) return;
                course.gameObject.SetActive(false);
                SceneManager.MoveGameObjectToScene(course.gameObject, gameObject.scene);
                _loadedCourses[map.Id] = course;
                if (_maps != null && _maps.Length > 0 && _maps[0] != null && map.Id == _maps[0].Id) _verdantCourse = course;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Could not prepare the platformer course: " + exception.Message);
            }
            finally
            {
                var unload = SceneManager.UnloadSceneAsync(scene);
                if (unload == null) _loadingCourses.Remove(map.Id);
                else unload.completed += _ => _loadingCourses.Remove(map.Id);
            }
        }

        private bool TryGetReadyCourse(MapDefinition map, string location, out PlatformerAdventureView course)
        {
            if (!_loadedCourses.TryGetValue(map.Id, out course) || course == null) course = _verdantCourse;
            return course != null && course.CourseCamera != null && !string.IsNullOrEmpty(location) &&
                course.CanRestoreLocation(map.Id, location);
        }

        // The current build list, as BootstrapController reads it. CanStreamedLevelBeLoaded can lag newly added
        // course scenes inside the Editor; in a player every listed scene is built.
        private static bool IsBuildScene(string path) => SceneUtility.GetBuildIndexByScenePath(path) >= 0;

        public bool CanEnterPlatformerWorld(MapDefinition map) =>
            map != null && CanEnterPlatformerWorldAt(map, PlatformerLocationId(map));

        private bool CanEnterPlatformerWorldAt(MapDefinition map, string location)
        {
            if (string.IsNullOrEmpty(location)) return false;
            if (TryGetReadyCourse(map, location, out _)) return true;
            if (_loadedCourses.TryGetValue(map.Id, out var loaded) && loaded != null) return false;
            var entry = FindCourseScene(map);
            return entry != null &&
                   !string.IsNullOrWhiteSpace(entry.ScenePath) && IsBuildScene(entry.ScenePath) &&
                   (entry.TemplateLocations != null && Array.IndexOf(entry.TemplateLocations, location) >= 0 ||
                    entry.SceneOnlyLocations != null && Array.IndexOf(entry.SceneOnlyLocations, location) >= 0);
        }

        private bool CanEnterThroughPassage(MapDefinition destination, string arrival)
        {
            string remembered = _session.Progress.GetCurrentNodeId(destination.Id);
            return CanEnterPlatformerWorldAt(destination, arrival) &&
                (string.IsNullOrEmpty(remembered) || remembered == arrival || CanEnterPlatformerWorldAt(destination, remembered));
        }

        private MapDefinition PassageDestination(MapNodeDefinition node) =>
            node != null && node.Trigger == NodeTrigger.Portal ? FindWorld(node.TargetWorldId) : null;

        internal bool TryDescribePlatformerPassage(string worldId, string locationId, out string title, out PassageStatus status)
        {
            title = string.Empty;
            status = PassageStatus.Unavailable;
            if (_session == null || _currentMap == null || _currentMap.Id != worldId) return false;
            var node = FindNode(locationId);
            if (node == null || node.Trigger != NodeTrigger.Portal) return false;
            var destination = PassageDestination(node);
            bool convergence = destination == _currentMap && _currentMap.IsEndless && node.Id == "convergence-gate";
            title = convergence ? "Convergence " + ((long)(_session.Progress.Endless?.Depth ?? 0) + 1) :
                destination != null ? "To " + destination.DisplayName :
                string.IsNullOrWhiteSpace(node.Title) ? "Passage" : node.Title;
            if (destination == null) return true;
            if (_passageInTransit == node) status = PassageStatus.Crossing;
            else if (_session.TryGetPortalArrival(_currentMap, node, destination, true, out var arrival, out _))
            {
                if (CanEnterThroughPassage(destination, arrival.Id))
                    status = destination.IsEndless && _session.IsPostgameAdventureAvailable && !_session.IsPostgameAdventureActive
                        ? PassageStatus.StartEndless : PassageStatus.Ready;
            }
            else if (convergence && !_session.ConvergenceBossResolved(_currentMap) || !_session.IsWorldUnlocked(destination) ||
                !_session.Progress.HasCompleted(worldId, locationId) && !_session.CanReachPlatformerLocation(_currentMap, node, out _))
                status = PassageStatus.Locked;
            return true;
        }

        internal bool TryUsePlatformerPassage(string worldId, string locationId)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || !IsPlatformerOpen || !CanProcessPlatformerStory ||
                _currentMap.Id != worldId) return false;
            string blocked = GetWorldTravelBlockedReason();
            if (blocked.Length > 0)
            {
                ShowFeedback(blocked);
                return false;
            }
            var node = FindNode(locationId);
            var destination = PassageDestination(node);
            if (destination == null)
            {
                ShowFeedback("The destination of this passage is unavailable.");
                return false;
            }
            if (!_session.TryGetPortalArrival(_currentMap, node, destination, true, out var arrival, out string error))
            {
                AevarethUiRuntime.PlayCue("sfx_world_blocked_path");
                ShowFeedback(error);
                return false;
            }
            if (!CanEnterThroughPassage(destination, arrival.Id))
            {
                ShowFeedback(destination.DisplayName + " does not have an available landing for this passage.");
                return false;
            }
            _lastNodeCommandFrame = Time.frameCount;
            _passageInTransit = node;
            BeginPortalTransition(node, destination);
            _worldTravelRoutine = StartCoroutine(TravelThroughPassage(_currentMap, node, destination));
            return true;
        }

        // The vortex blooms from the portal the player touched; the sound is the existing world portal cue.
        private void BeginPortalTransition(MapNodeDefinition node, MapDefinition destination)
        {
            var camera = _activeCourse != null ? _activeCourse.CourseCamera : null;
            Vector2 screen = camera != null && _activeCourse.TryGetStoryPointFocus(_currentMap.Id, node.Id, out Vector3 world)
                ? (Vector2)camera.WorldToScreenPoint(world) : new Vector2(Screen.width, Screen.height) * .5f;
            _portal = PortalTransitionPresenter.Begin(destination.Element, screen);
            AevarethUiRuntime.PlayCue("sfx_world_portal");
        }

        // Reveals the destination from where the player lands, or recedes where the portal was if the journey did not continue.
        private void EndPortalTransition(bool reveal)
        {
            var portal = _portal;
            _portal = null;
            if (portal == null) return;
            var camera = _activeCourse != null ? _activeCourse.CourseCamera : null;
            if (!reveal) portal.Cancel();
            else if (camera != null && _activeCourse.TryGetPlayerPosition(out Vector2 player)) portal.Open(camera.WorldToScreenPoint(player));
            else portal.Open(new Vector2(Screen.width, Screen.height) * .5f);
        }

        private IEnumerator TravelThroughPassage(MapDefinition source, MapNodeDefinition node, MapDefinition destination)
        {
            yield return null;
            yield return LoadPlatformerCourse(destination);
            // The old course stays until the vortex fully covers it, so the swap below is never seen.
            while (_portal != null && !_portal.IsCovered) yield return null;
            _passageInTransit = null;
            _worldTravelRoutine = null;
            if (source != _currentMap || !IsPlatformerOpen || IsModalOpen || _isLoading) { EndPortalTransition(false); yield break; }
            string blocked = GetWorldTravelBlockedReason();
            if (blocked.Length > 0)
            {
                EndPortalTransition(false);
                ShowFeedback(blocked);
                yield break;
            }
            if (!_session.TryGetPortalArrival(source, node, destination, true, out var arrival, out string error))
            {
                EndPortalTransition(false);
                ShowFeedback(error);
                yield break;
            }
            if (!TryGetReadyCourse(destination, arrival.Id, out var course) ||
                !CanEnterThroughPassage(destination, arrival.Id) || GetComponent<Canvas>() == null)
            {
                EndPortalTransition(false);
                ShowFeedback(destination.DisplayName + " could not restore its landing. Your journey is still here.");
                yield break;
            }
            if (!_session.TryUsePortal(source, node, destination, true))
            {
                EndPortalTransition(false);
                ShowFeedback(_session.LastError);
                yield break;
            }
#if AEVARETH_ADVENTURE_PROFILE
            Core.AdventurePlaytestProfile.Record("passage", node.Id, 0, _session.Progress);
#endif
            ClosePlatformerCourse();
            _currentMap = destination;
            _mapIndex = Array.IndexOf(_maps, destination);
            _activeCourse = course;
            _pendingNode = null;
            _guidedDestinationId = null;
            _guidedMap = null;
            _encounterSeeds.Clear();
            OpenPlatformerCourse(false, passageArrival: true);
            RefreshPresentation();
            RestoreMapFocus();
            EndPortalTransition(true);
        }

        public void OpenPlatformerCourse()
        {
            if (IsModalOpen) return;
            OpenExploration();
        }

        private void OpenPlatformerCourse(bool returningFromBattle, bool passageArrival = false)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || _isLoading || IsTravelling ||
                !CanOfferPlatformerCourse || _activeCourse.gameObject.activeSelf) return;
            var canvas = GetComponent<Canvas>();
            var camera = _activeCourse.CourseCamera;
            if (canvas == null || camera == null) { ShowFeedback("The walking route is unavailable."); return; }
            if (!passageArrival && !PrepareExplorationEntry(returningFromBattle)) { ShowFeedback(_session.LastError); return; }
            ActivatePlatformerCourse(canvas, camera);
            if (_activeCourse.TryRestoreSavedLocation(passageArrival))
            {
#if AEVARETH_ADVENTURE_PROFILE
                var progress = _session.Progress;
                Core.AdventurePlaytestProfile.Record("course", progress.GetCurrentNodeId(_currentMap.Id), 0, progress);
#endif
                if (returningFromBattle && TryGetPlatformerLocation(out string worldId, out string locationId) &&
                    _session.TryConsumeBattleReturnPosition(worldId, locationId, out Vector2 position))
                    _activeCourse.RestoreBattlePosition(position);
                TryPlayRealmArrival();
                return;
            }
            ClosePlatformerCourse();
            OpenWorldSelection();
            ShowFeedback("The walking route could not restore your location.");
        }

        private void ActivatePlatformerCourse(Canvas canvas, Camera camera)
        {
            _platformerCanvas = canvas;
            _previousCanvasCamera = canvas.worldCamera;
            _previousCameraEnabled = _previousCanvasCamera != null && _previousCanvasCamera.enabled;
            _previousCanvasSortingOrder = canvas.sortingOrder;
            var frame = canvas.GetComponent<PortraitFrame>();
            _previousCanvasBackground = frame != null && frame.Background != null ? frame.Background.gameObject : null;
            _previousCanvasBackgroundActive = _previousCanvasBackground != null && _previousCanvasBackground.activeSelf;
            if (_previousCanvasBackground != null) _previousCanvasBackground.SetActive(false);
            _worldSelection?.Close();
            if (_previousCanvasCamera != null && _previousCanvasCamera != camera) _previousCanvasCamera.enabled = false;
            canvas.worldCamera = camera;
            canvas.sortingOrder = Mathf.Max(canvas.sortingOrder, _platformerCanvasSortingOrder);
            _activeCourse.Activate(this);
            TrimLoadedCourses();
        }

        /// <summary>
        /// Every visited course stays in memory otherwise, so a long journey across many worlds would hold them all. Keeps the active
        /// course, the one just left and the destination of a passage in progress; destroys the rest and releases their assets.
        /// </summary>
        private void TrimLoadedCourses()
        {
            if (_currentMap == null) return;
            _recentCourses.Remove(_currentMap.Id);
            _recentCourses.Insert(0, _currentMap.Id);
            if (_recentCourses.Count > ResidentCourseLimit) _recentCourses.RemoveRange(ResidentCourseLimit, _recentCourses.Count - ResidentCourseLimit);
            string arriving = _passageInTransit != null ? PassageDestination(_passageInTransit)?.Id : null;
            bool released = false;
            foreach (string id in new List<string>(_loadedCourses.Keys))
            {
                if (id == arriving || _recentCourses.Contains(id)) continue;
                var course = _loadedCourses[id];
                _loadedCourses.Remove(id);
                if (course == null) continue;
                if (course == _verdantCourse) _verdantCourse = null;
                if (Application.isPlaying) Destroy(course.gameObject); else DestroyImmediate(course.gameObject);
                released = true;
            }
            if (released && Application.isPlaying) Resources.UnloadUnusedAssets();
        }

        private void SuspendPlatformerCourse()
        {
            // Only a course that really has a camera can be resumed; a bare owner (a test double, a closing scene) just closes.
            _resumeCourse = IsPlatformerOpen && _activeCourse != null && _activeCourse.CourseCamera != null;
            if (_resumeCourse) _resumeCourseCamera = _activeCourse.CourseCamera.transform.position;
            ClosePlatformerCourse();
        }

        private void ResumePlatformerCourse()
        {
            if (!_resumeCourse) return;
            _resumeCourse = false;
            var canvas = GetComponent<Canvas>();
            var camera = _activeCourse != null ? _activeCourse.CourseCamera : null;
            if (canvas == null || camera == null) return;
            ActivatePlatformerCourse(canvas, camera);
            camera.transform.position = _resumeCourseCamera;
            foreach (var parallax in _activeCourse.GetComponentsInChildren<PlatformerParallax>()) parallax.RebaseCamera();
        }

        private void ClosePlatformerCourse()
        {
            if (_activeCourse != null && _activeCourse.gameObject.activeSelf) _activeCourse.gameObject.SetActive(false);
            if (_platformerCanvas != null)
            {
                _platformerCanvas.worldCamera = _previousCanvasCamera;
                _platformerCanvas.sortingOrder = _previousCanvasSortingOrder;
                if (_previousCanvasBackground != null) _previousCanvasBackground.SetActive(_previousCanvasBackgroundActive);
            }
            if (_previousCanvasCamera != null) _previousCanvasCamera.enabled = _previousCameraEnabled;
            _platformerCanvas = null;
            _previousCanvasCamera = null;
            _previousCanvasBackground = null;
        }

        internal void RegisterPlatformerView(PlatformerAdventureView view) => _platformerView = view;
        internal void UnregisterPlatformerView(PlatformerAdventureView view)
        {
            if (_platformerView == view) _platformerView = null;
        }

        private bool PrepareExplorationEntry(bool returningFromBattle) =>
            _session != null && _currentMap != null && (returningFromBattle || _session.TryEnterWorld(_currentMap));

        public bool CanProcessPlatformerStory => _session != null && _currentMap != null && !_isLoading &&
            !IsTravelling && !IsModalOpen && (!Application.isPlaying || _lastNodeCommandFrame != Time.frameCount);

        public WorldProgress PlatformerProgress => _session?.Progress;
        internal bool PlatformerScenariosEnabled => _session != null && _session.ScenariosEnabled;
        internal int PlatformerScenarioCatalogRevision => _session?.ScenarioCatalog?.Revision ?? -1;
        internal long NextPlatformerEncounterRespawnUtcTicks => _session?.NextEncounterRespawnUtcTicks(_currentMap) ?? 0;
        internal bool IsPlatformerEncounterRespawnDue(long deadline) =>
            _session != null && _session.HasEncounterRespawnDeadlineElapsed(deadline);

        /// <summary>
        /// Read-only location shared by the course arrow and quest marker. An explicitly tracked location takes priority.
        /// </summary>
        public bool TryGetPlatformerGuideLocation(out string worldId, out string locationId)
        {
            worldId = _currentMap != null ? _currentMap.Id : null;
            locationId = null;
            if (_session == null || _currentMap == null) return false;
            var target = TrackedPlatformerDestination() ?? _session.EndlessObjectiveDestination(_currentMap) ??
                ExplorationGuidance.Destination(_session, _currentMap);
            if (target == null || string.IsNullOrEmpty(target.Id)) return false;
            locationId = target.Id;
            return true;
        }

        private MapNodeDefinition TrackedPlatformerDestination()
        {
            if (_guidedMap != _currentMap || string.IsNullOrEmpty(_guidedDestinationId)) return null;
            if (_guidedCampaignObjectiveId != null && _session.Progress.HasGameplayObjective(_currentMap.Id, _guidedCampaignObjectiveId))
                return null;
            var node = FindNode(_guidedDestinationId);
            return node != null && _session.IsNodeVisible(_currentMap, node) && _session.IsUnlocked(_currentMap, node) &&
                _session.HasNodeEvent(_currentMap, node) ? node : null;
        }

        internal void CollectLocalOffers(PlatformerStoryPoint[] points,
            List<(PlatformerStoryPoint Point, string Location)> offers)
        {
            var catalog = _session?.AdventureCatalog;
            if (catalog == null || _currentMap == null) return;
            foreach (var quest in catalog.Quests)
            {
                if (!_session.CanOfferLocalJob(quest)) continue;
                string nodeId = _session.NextLocalJobNode(quest);
                foreach (var point in points)
                {
                    if (point == null || !point.Matches(_currentMap.Id, nodeId)) continue;
                    offers.Add((point, nodeId));
                    break;
                }
            }
        }

        /// <summary>Whether a main-story step finished in this session still has its visible change to show.</summary>
        public bool HasPendingStoryChange(string beatId) => _session != null && _session.HasPendingStoryChange(beatId);
        public bool HasAnyPendingStoryChange => _session != null && _session.HasAnyPendingStoryChange;
        /// <summary>Marks every session change as shown. Only the course view calls this, once all its props have settled.</summary>
        public void ClearPendingStoryChanges() => _session?.ClearPendingStoryChanges();
        /// <summary>True once the saved story has finished the step, whether just now or in an earlier session.</summary>
        public bool IsStoryStepComplete(string beatId) => _session != null && _session.IsAdventureComplete(beatId);

        internal ScenarioSpawnDefinition GetPlatformerSpawnDefinition(string spawnId) =>
            _session?.GetScenarioSpawnDefinition(spawnId);

        public bool TryGetPlatformerActorState(string worldId, string locationId, string spawnId,
            out bool visible, out bool triggerNeeded)
        {
            if (string.IsNullOrEmpty(spawnId))
                return TryGetPlatformerActorState(worldId, locationId, out visible, out triggerNeeded);
            visible = triggerNeeded = false;
            var spawn = GetPlatformerSpawnDefinition(spawnId);
            if (_session == null || _currentMap == null || _currentMap.Id != worldId || spawn == null ||
                spawn.WorldId != worldId || spawn.LocationId != locationId) return false;
            return _session.TryGetScenarioSpawnState(worldId, spawnId, out visible, out triggerNeeded);
        }

        public bool TryGetPlatformerActorState(string worldId, string locationId, out bool visible, out bool triggerNeeded)
        {
            visible = triggerNeeded = false;
            if (_session == null || _currentMap == null || _currentMap.Id != worldId) return false;
            var node = FindNode(locationId);
            if (node == null) return false;
            if (node.IsRetired) return true;
            if (_currentMap.IsEndless && node.EndlessGameplay)
            {
                triggerNeeded = _session.HasNodeEvent(_currentMap, node) && _session.IsUnlocked(_currentMap, node);
                visible = triggerNeeded || node.Trigger == NodeTrigger.Treasure &&
                    WorldSession.IsGameplayLocationCompleted(_session.Progress, _currentMap, node);
                return true;
            }
            var activity = _session.GetAdventureActivity(_currentMap, node);
            bool camp = activity?.Kind == AdventureKind.Camp;
            bool treasure = node.Trigger == NodeTrigger.Treasure;
            // A passage keeps its artwork and tap target across story locks and return visits.
            bool passage = node.Trigger == NodeTrigger.Portal;
            bool standalone = _session.IsStandaloneGameplayNode(_currentMap, node);
            if ((_session.ScenariosEnabled || !_session.ExplorationContent) && !standalone)
            {
                // Legacy actors stay dormant when only their retained location is present.
                visible = triggerNeeded = passage;
                return true;
            }
            bool available = _session.Progress.HasCompleted(worldId, node.Id) || _session.IsUnlocked(_currentMap, node);
            bool unfinished = ExplorationGuidance.HasUnfinishedInteraction(_session, _currentMap, node);
            visible = passage || available && (treasure || camp || (node.Trigger == NodeTrigger.Wild
                ? _session.HasNodeEvent(_currentMap, node)
                : unfinished));
            triggerNeeded = node.RespawnPolicy != WildRespawnPolicy.Legacy ? visible :
                node.Trigger == NodeTrigger.Wild ? visible || node.AllowReplay && !node.RequiresCapture :
                camp || passage || !_session.Progress.HasCompleted(worldId, node.Id) || (treasure ? unfinished : visible);
            // Offers can be accepted again after abandonment. A hidden giver never intercepts travel to a different job.
            if (activity != null && !string.IsNullOrEmpty(activity.QuestId))
            {
                var job = _session.AdventureCatalog.FindQuest(activity.QuestId);
                if (job != null && job.OfferActivityId == activity.Id) triggerNeeded = visible;
            }
            return true;
        }

        /// <summary>
        /// Identifies creatures so a story step can retain its residents without retaining resolved wildlife.
        /// </summary>
        public bool IsPlatformerCreatureLocation(string worldId, string locationId) =>
            _currentMap != null && _currentMap.Id == worldId && FindNode(locationId)?.Trigger == NodeTrigger.Wild;

        internal bool HasPlatformerPracticeReserve(string worldId, string locationId)
        {
            if (_session == null || _currentMap == null || _currentMap.Id != worldId) return false;
            var node = FindNode(locationId);
            return node != null && node.PracticeReserve && node.RespawnPolicy == WildRespawnPolicy.Legacy &&
                (!_session.ScenariosEnabled && _session.ExplorationContent || _session.IsStandaloneGameplayNode(_currentMap, node));
        }

        /// <summary>Uses the same saved wild individual as battle entry without changing encounter state.</summary>
        public bool TryGetPlatformerMonsterPresentation(string worldId, string locationId,
            out MonsterDefinition monster, out int level, out int stage)
        {
            monster = null;
            level = stage = 0;
            if (_session == null || _currentMap == null || _currentMap.Id != worldId) return false;
            var node = FindNode(locationId);
            return _session.TryGetWildEncounterPreview(_currentMap, node, out monster, out level, out stage) ||
                _session.TryGetEndlessTrainerPreview(_currentMap, node, out monster, out level, out stage);
        }

        public bool TryGetPlatformerLocation(out string worldId, out string locationId)
        {
            worldId = _currentMap != null ? _currentMap.Id : null;
            locationId = _session != null && _currentMap != null ? _session.GetCurrentNode(_currentMap)?.Id : null;
            return !string.IsNullOrEmpty(worldId) && !string.IsNullOrEmpty(locationId);
        }

        public bool IsPlatformerTreasureCollected(string worldId, string locationId)
        {
            if (_session == null || _currentMap == null || _currentMap.Id != worldId) return false;
            var node = FindNode(locationId);
            return node?.Trigger == NodeTrigger.Treasure && TreasureUnavailable(node);
        }

        private bool TreasureUnavailable(MapNodeDefinition node) => _session.IsEndlessGameplayLocation(_currentMap, node)
            ? !_session.HasNodeEvent(_currentMap, node)
            : WorldSession.IsGameplayLocationCompleted(_session.Progress, _currentMap, node);

        /// <summary>Opens the existing treasure event and reports only rewards committed by its save transaction.</summary>
        public bool TryCollectPlatformerTreasure(string locationId, out bool collected, out string title, out string rewards)
            => TryCollectPlatformerTreasureIcons(locationId, out collected, out title, out rewards, out _, out _);

        internal bool TryCollectPlatformerTreasureIcons(string locationId, out bool collected, out string title,
            out string rewards, out Sprite[] icons, out string[] labels)
        {
            collected = false;
            title = rewards = string.Empty;
            icons = Array.Empty<Sprite>(); labels = Array.Empty<string>();
            if (!CanProcessPlatformerStory) return false;
            var node = FindNode(locationId);
            if (node == null || node.Trigger != NodeTrigger.Treasure) return false;
            var before = _session.Progress;
            bool wasComplete = TreasureUnavailable(node);
            int coins = before.Coins;
            var companion = _session.TrailCacheCompanion(_currentMap, node);
            if (!TryEnterPlatformerLocation(locationId) || !WorldSession.IsGameplayLocationCompleted(_session.Progress, _currentMap, node))
                return false;
            title = node.Title;
            collected = !wasComplete;
            if (!collected) return true;
            var after = _session.Progress;
            if (companion != null)
            {
                string prism = ItemIds.Prism(companion.Element);
                if (after.GetItemCount(prism) > before.GetItemCount(prism))
                    title = companion.GetFormName(before.GetMonsterStage(companion)) + "'s Find";
            }
            var catalog = CommerceCatalog.Load();
            var lines = new List<string>();
            var rewardIcons = new List<Sprite>(3);
            var rewardLabels = new List<string>(3);
            int coinDelta = Math.Max(0, after.Coins - coins);
            if (coinDelta > 0)
            {
                lines.Add("+" + coinDelta + " coins");
                rewardIcons.Add(CommerceUiTheme.Load()?.Coin); rewardLabels.Add("+" + coinDelta + "\nCoins");
            }
            // The saved inventory delta is authoritative even when a random roll overflows into coins.
            foreach (var inventory in after.Inventory)
            {
                int count = Math.Max(0, inventory.Value - before.GetItemCount(inventory.Key));
                if (count <= 0) continue;
                var item = catalog?.FindItem(inventory.Key);
                string name = item?.DisplayName ?? inventory.Key;
                lines.Add(name + " \u00d7" + count);
                rewardIcons.Add(item?.Icon); rewardLabels.Add("\u00d7" + count + "\n" + name);
            }
            icons = rewardIcons.ToArray(); labels = rewardLabels.ToArray();
            rewards = lines.Count > 0 ? string.Join("\n", lines) : "Treasure collected.";
            return true;
        }

        internal void ShowPlatformerTreasureDialogue(string title, string rewards, Sprite[] icons, string[] labels)
        {
            QueuePlatformerRewardNotice(title, rewards, icons, labels);
        }

        /// <summary>Commits a reached platformer location and dispatches its existing adventure interaction.</summary>
        public bool TryEnterPlatformerLocation(string locationId) => TryEnterPlatformerLocation(locationId, null);

        public bool TryEnterPlatformerLocation(string locationId, string alternativeLocationId) =>
            TryEnterPlatformerLocation(locationId, alternativeLocationId, out _);

        public bool TryEnterPlatformerLocation(string locationId, string alternativeLocationId, out bool interaction) =>
            TryEnterPlatformerLocation(locationId, alternativeLocationId, out interaction, out _);

        /// <summary>
        /// A location that story state keeps closed (a later step, an earlier unfinished one, a locked world) is simply inert:
        /// <paramref name="closed"/> is set, nothing opens, nothing is said and the player is never moved. Exploring stays free.
        /// </summary>
        public bool TryEnterPlatformerLocation(string locationId, string alternativeLocationId, out bool interaction, out bool closed)
            => EnterPlatformerLocation(locationId, alternativeLocationId, false, out interaction, out closed);

        internal bool TryPracticePlatformerReserve(string locationId)
        {
            if (!CanProcessPlatformerStory || _session.Encounter != null || !HasPlatformerPracticeReserve(_currentMap.Id, locationId) ||
                !_session.Progress.HasCompleted(_currentMap.Id, locationId)) return false;
            _encounterSeeds.Remove(_currentMap.Id + "/" + locationId);
            return EnterPlatformerLocation(locationId, null, true, out bool interaction, out _) && interaction;
        }

        private bool EnterPlatformerLocation(string locationId, string alternativeLocationId, bool practice, out bool interaction, out bool closed)
        {
            interaction = closed = false;
            if (!CanProcessPlatformerStory) return false;
            var node = FindNode(locationId);
            if (node == null) { ShowFeedback("This location is unavailable."); return false; }
            if (node.Trigger == NodeTrigger.Portal) { closed = true; return false; }
            if (!practice && node.PracticeReserve && node.RespawnPolicy == WildRespawnPolicy.Legacy &&
                _session.Progress.HasCompleted(_currentMap.Id, node.Id) &&
                HasPlatformerPracticeReserve(_currentMap.Id, node.Id)) return true;
            try
            {
                var previous = _session.GetCurrentNode(_currentMap);
                var alternative = string.IsNullOrWhiteSpace(alternativeLocationId) ? null : FindNode(alternativeLocationId);
                if (alternative != null && alternative.Trigger != NodeTrigger.Portal && (previous == alternative ||
                    !_session.CanReachPlatformerLocation(_currentMap, node, out _)) &&
                    _session.CanReachPlatformerLocation(_currentMap, alternative, out _)) node = alternative;
                if (!_session.CanReachPlatformerLocation(_currentMap, node, out _))
                {
                    closed = true;
                    return false;
                }
                bool arrived = previous != node;
                // A legacy checkpoint may point to a Guide without the discovery receipt that opens its objective.
                bool needsNpcDiscovery = node.Trigger == NodeTrigger.Npc && node.StandaloneGameplay &&
                    !_session.Progress.HasGameplayDiscovery(_currentMap.Id, node.Id);
                if (arrived || needsNpcDiscovery)
                {
                    if (!_session.TryBeginPlatformerTravel(_currentMap, node.Id) || !_session.ArriveAtNode())
                    {
                        ShowFeedback(_session.LastError);
                        return false;
                    }
                    if (arrived && previous != null) _encounterSeeds.Remove(_currentMap.Id + "/" + previous.Id);
                    RefreshPresentation();
                }
                if (Application.isPlaying) _lastNodeCommandFrame = Time.frameCount;
                if (node.Trigger == NodeTrigger.None && node.Id == _currentMap.CampaignCompletionNodeId &&
                    !_session.ScenariosEnabled && !_session.Progress.HasCompleted(_currentMap.Id, node.Id))
                {
                    if (!_session.CompleteNode(_currentMap, node))
                    {
                        ShowFeedback(_session.LastError);
                        return false;
                    }
                    RefreshPresentation();
                }
                var activity = _session.GetAdventureActivity(_currentMap, node);
                bool wildEncounter = node.Trigger == NodeTrigger.Wild && _session.HasNodeEvent(_currentMap, node);
                if (activity?.Kind == AdventureKind.Camp || wildEncounter ||
                    ExplorationGuidance.HasUnfinishedInteraction(_session, _currentMap, node))
                {
                    DispatchNode(node, arrived && !wildEncounter);
                    interaction = node.Trigger != NodeTrigger.None || activity != null;
                }
                return true;
            }
            catch (Exception exception)
            {
                ShowFeedback("This location could not open: " + exception.Message);
                return false;
            }
        }
    }
}
