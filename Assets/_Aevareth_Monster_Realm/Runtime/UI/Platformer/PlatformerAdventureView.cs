using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Serialization;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Aevareth.UI
{
    /// <summary>Binds an authored platformer course to the existing adventure screen.</summary>
    public sealed class PlatformerAdventureView : MonoBehaviour
    {
        [SerializeField] private WorldMapScreen _owner;
        [SerializeField] private PlatformerTouchControls _controls;
        [SerializeField] private PlatformerCamera _camera;
        [SerializeField] private PlatformerStoryPoint[] _storyPoints = Array.Empty<PlatformerStoryPoint>();
        [SerializeField] private string _placeholderWorldId, _placeholderEntryId;
        [Tooltip("Regular arrival starts at the nearby checkpoint; passage arrivals still use their authored boundary entry.")]
        [SerializeField] private bool _arrivalAtCheckpoint;
        [FormerlySerializedAs("_locationsButton"), SerializeField] private Button _homeButton;
        [SerializeField] private Button _worldsButton, _journalButton;
        [SerializeField] private Button _pauseButton, _pauseBackdropButton, _codexButton;
        [SerializeField] private GameObject _pauseRoot;
        [SerializeField] private PlatformerObjectivePanel _objectivePanel;
        [SerializeField] private PlatformerQuestGuide _questGuide;
        [SerializeField] private FirstWorldTutorialView _movementTutorial;
        [Header("Course pacing (applied by the explicit course layout tool)")]
        [Min(0), Tooltip("Horizontal course width in world units. Zero uses the campaign curve.")]
        public float CourseWidth;
        [Min(0), Tooltip("Travel budget from arrival through the celebration and exit, in world units. Zero uses the campaign curve.")]
        public float StoryWalkBudget;
        private bool _paused;
        private float _previousTimeScale;
        private PlatformerStoryProp[] _props = Array.Empty<PlatformerStoryProp>();

        public Camera CourseCamera => _camera != null ? _camera.GetComponent<Camera>() : null;
        public bool IsPauseOpen => _paused;

        private void OnEnable()
        {
            Bind(_owner);
            if (_homeButton != null) _homeButton.onClick.AddListener(OpenHome);
            if (_worldsButton != null) _worldsButton.onClick.AddListener(OpenWorlds);
            if (_journalButton != null) _journalButton.onClick.AddListener(OpenJournal);
            if (_pauseButton != null) _pauseButton.onClick.AddListener(OpenPause);
            if (_pauseBackdropButton != null) _pauseBackdropButton.onClick.AddListener(ClosePause);
            if (_codexButton != null) _codexButton.onClick.AddListener(OpenCodex);
        }

        internal void Activate(WorldMapScreen owner)
        {
            _owner = owner;
            gameObject.SetActive(true);
        }

        public void Bind(WorldMapScreen owner)
        {
            if (_owner != null && _owner != owner) _owner.UnregisterPlatformerView(this);
            _owner = owner;
            GetComponent<PlatformerStoryPresentation>()?.BindOwner(owner);
            if (isActiveAndEnabled && owner != null) owner.RegisterPlatformerView(this);
            if (_controls != null) _controls.BindOwner(owner);
            if (_objectivePanel != null) _objectivePanel.Bind(owner);
            if (_questGuide != null) _questGuide.Bind(owner, this);
            _movementTutorial?.BindMovement(owner, _controls);
            _props = GetComponentsInChildren<PlatformerStoryProp>(true);
            foreach (var prop in _props)
                if (prop != null) prop.BindOwner(owner);
            if (_storyPoints == null) return;
            foreach (var point in _storyPoints)
                if (point != null) point.BindOwner(owner);
        }

        private void OnDisable()
        {
            ClosePause();
            if (_homeButton != null) _homeButton.onClick.RemoveListener(OpenHome);
            if (_worldsButton != null) _worldsButton.onClick.RemoveListener(OpenWorlds);
            if (_journalButton != null) _journalButton.onClick.RemoveListener(OpenJournal);
            if (_pauseButton != null) _pauseButton.onClick.RemoveListener(OpenPause);
            if (_pauseBackdropButton != null) _pauseBackdropButton.onClick.RemoveListener(ClosePause);
            if (_codexButton != null) _codexButton.onClick.RemoveListener(OpenCodex);
            if (_owner != null) _owner.UnregisterPlatformerView(this);
        }

        private void Update()
        {
            if (_paused && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                ClosePause();
            ClearShownStoryChanges();
        }

        // A change finished in this session is shown once. When no dialogue is open and every prop has reached its saved look,
        // the session forgets it, so a later visit never replays it.
        private void ClearShownStoryChanges()
        {
            if (_owner == null || !_owner.HasAnyPendingStoryChange || _owner.IsModalOpen) return;
            foreach (var prop in _props)
                if (prop != null && prop.isActiveAndEnabled && !prop.IsSettled) return;
            _owner.ClearPendingStoryChanges();
        }

        private void OpenPause()
        {
            if (_paused || _pauseRoot == null || _owner == null || _owner.IsLoading ||
                _owner.IsTravelling || _owner.IsModalOpen) return;
            _controls?.CancelHeldInput();
            _previousTimeScale = Time.timeScale;
            _paused = true;
            Time.timeScale = 0f;
            _pauseRoot.SetActive(true);
            if (EventSystem.current != null && _homeButton != null)
                EventSystem.current.SetSelectedGameObject(_homeButton.gameObject);
        }

        private void ClosePause()
        {
            if (!_paused) return;
            _paused = false;
            Time.timeScale = _previousTimeScale;
            if (_pauseRoot != null) _pauseRoot.SetActive(false);
            if (isActiveAndEnabled) RestoreFocus();
        }

        private void OpenHome() { ClosePause(); _owner?.GoHome(); }
        private void OpenWorlds() { ClosePause(); _owner?.ShowWorldMap(); }
        private void OpenCodex() { ClosePause(); _owner?.OpenCodex(); }
        private void OpenJournal() => _owner?.ShowMapDetails();
        public void RefreshObjective()
        {
            _objectivePanel?.Refresh();
            _questGuide?.RefreshTarget();
        }

        public void RestoreFocus()
        {
            var button = _pauseButton != null ? _pauseButton : _worldsButton;
            if (EventSystem.current != null && button != null)
                EventSystem.current.SetSelectedGameObject(button.gameObject);
        }

        public bool SupportsLocation(string worldId, string locationId)
        {
            if (!string.IsNullOrWhiteSpace(_placeholderWorldId) && worldId == _placeholderWorldId && locationId == _placeholderEntryId)
                return true;
            if (_storyPoints == null) return false;
            foreach (var point in _storyPoints)
                if (point != null && point.Matches(worldId, locationId)) return true;
            return false;
        }

        public bool CanRestoreLocation(string worldId, string locationId)
        {
            if (_storyPoints == null) return false;
            foreach (var point in _storyPoints)
                if (point != null && point.Matches(worldId, locationId)) return point.HasCheckpoint;
            return false;
        }

        internal bool TryGetStoryPointFocus(string worldId, string locationId, out Vector3 position)
        {
            position = default;
            if (_storyPoints == null) return false;
            foreach (var point in _storyPoints)
                if (point != null && point.Matches(worldId, locationId)) { position = point.FocusPosition; return true; }
            return false;
        }

        internal bool TryGetPlayerPosition(out Vector2 position)
        {
            var body = _controls != null ? _controls.PlayerBody : null;
            position = body != null ? body.position : default;
            return body != null;
        }

        internal void RestoreBattlePosition(Vector2 position)
        {
            var body = _controls != null ? _controls.PlayerBody : null;
            if (body == null) return;
            _controls.CancelHeldInput();
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.transform.position = new Vector3(position.x, position.y, body.transform.position.z);
            body.position = position;
            // The presenter gates actor colliders by distance. Refresh them before checking return overlaps.
            GetComponent<PlatformerStoryPresentation>()?.Refresh();
            Physics2D.SyncTransforms();
            if (_owner != null && _storyPoints != null && _owner.TryGetPlatformerLocation(out string worldId, out string locationId))
                foreach (var point in _storyPoints)
                    if (point != null && point.Matches(worldId, locationId)) point.SuppressReturnUntilExit(body);
            if (_camera != null) _camera.SnapToTarget();
            foreach (var parallax in GetComponentsInChildren<PlatformerParallax>()) parallax.ApplyCameraMotion();
        }

        public bool TryRestoreSavedLocation() => TryRestoreSavedLocation(false);

        internal bool TryRestoreSavedLocation(bool suppressArrivalInteraction)
        {
            if (_owner == null || _storyPoints == null ||
                !_owner.TryGetPlatformerLocation(out string worldId, out string locationId)) return false;
            if (!string.IsNullOrWhiteSpace(_placeholderWorldId) && worldId == _placeholderWorldId && locationId == _placeholderEntryId)
                return true;
            foreach (var point in _storyPoints)
            {
                if (point == null || !point.Matches(worldId, locationId)) continue;
                _controls?.CancelHeldInput();
                bool checkpointArrival = !suppressArrivalInteraction && locationId == "arrival" &&
                    (_arrivalAtCheckpoint || _owner.PlatformerProgress?.HasCompleted(worldId, locationId) == true);
                if (!(checkpointArrival ? point.RestoreCheckpoint() : point.RestoreEntry())) return false;
                Physics2D.SyncTransforms();
                if (suppressArrivalInteraction) point.SuppressReturnUntilExit(_controls != null ? _controls.PlayerBody : null);
                if (_camera != null) _camera.SnapToTarget();
                foreach (var parallax in GetComponentsInChildren<PlatformerParallax>()) parallax.ApplyCameraMotion();
                return true;
            }
            return false;
        }
    }
}
