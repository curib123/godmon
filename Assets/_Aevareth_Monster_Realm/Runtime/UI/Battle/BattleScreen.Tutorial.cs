using System;
using Aevareth.Adventure;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>
    /// Read-only battle state for the authored battle lessons. Lessons observe these values and the real controls;
    /// they never issue commands, change turns or award anything.
    /// </summary>
    public sealed partial class BattleScreen
    {
        [Header("Battle lessons")]
        [Tooltip("Optional authored lesson owner. While it is explaining a result, the capture card waits before returning to the map.")]
        [SerializeField] private BattleTutorialController _tutorial;

        /// <summary>The player may choose a move, an item or a retreat now (no animation, menu or modal is in progress).</summary>
        public bool AwaitingPlayerChoice => CanAct();
        /// <summary>A committed action is still being presented.</summary>
        public bool IsPresentingAction => _busy;
        /// <summary>The battle item drawer is open for the player's choice (no action is being presented).</summary>
        public bool ItemMenuOpen => _itemMenuOpen && !_busy && !_loading && _battle != null && !_battle.IsOver;
        public bool IsLoadingScene => _loading;
        public bool ResultPanelVisible => _resultPanel != null && _resultPanel.activeInHierarchy;
        public bool ProgressionPlaying => _progressionController != null && _progressionController.IsPlaying;
        public bool CaptureResultVisible => _captureResultCard != null && _captureResultCard.activeInHierarchy;
        /// <summary>The committed result was saved (victory, capture, defeat or retreat).</summary>
        public bool ResultCommitted => _resolved && !_saveFailed;
        public WorldSession Session => _world;
        public MonsterDefinition PresentedPlayerMonster => _battle != null && _battle.PlayerMonster != null ? _battle.PlayerMonster : _playerMonster;
        internal MonsterDefinition ResultCompanion => _resultDisplayedMonster ?? _playerMonster;
        internal Button ResultOffenceButton => _resultStatButtons.Length > 0 ? _resultStatButtons[(int)MonsterStat.Offence] : null;
        internal void ShowTrainingTip(string text) => SetResultNotice(text);
        public int CoinsEarnedThisBattle => _world != null && _resolved ? Math.Max(0, _world.Progress.Coins - _coinsBeforeBattle) : 0;
        public int ExperienceEarnedThisBattle =>
            _resolved && _battle?.Victory == true && PresentedPlayerMonster != null
                ? FindBattleProgression(PresentedPlayerMonster.Id)?.EarnedExperience ?? 0
                : 0;
        public Button ItemLauncher => _itemButton;
        public Button ReturnButton => _returnButton;
        public BattleSkillPanel SkillPanel => _skillPanel;
        public BattleItemView ItemView => GetComponent<BattleItemView>();
        public RectTransform PlayerHealthRect => _playerHealthPanel != null ? (RectTransform)_playerHealthPanel.transform : null;
        public RectTransform EnemyHealthRect => _enemyHealthPanel != null ? (RectTransform)_enemyHealthPanel.transform : null;

        private bool TutorialHoldsResult => _tutorial != null && _tutorial.isActiveAndEnabled && _tutorial.HoldsResult;
    }
}
