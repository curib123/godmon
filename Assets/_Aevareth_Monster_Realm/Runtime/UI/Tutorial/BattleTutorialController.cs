using System;
using System.Collections;
using System.Collections.Generic;
using Aevareth.Adventure;
using Aevareth.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>
    /// Runs the first-battle, first-capture and contextual item lessons in the Battle scene: dialogue first, then a
    /// blinking arrow on the real control, then the player's own tap. It reads battle state and watches the authored
    /// controls; it never chooses a move, uses an item, changes a turn or awards anything. Each finished step is saved in
    /// the journey profile, so an interrupted lesson resumes at its next step in a later battle.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleTutorialController : MonoBehaviour
    {
        public enum Lesson { None, Battle, Capture, Item, LevelUp }

        // Saved step indices. Never renumber shipped steps.
        public const int BattleIntroduction = 0, BattleSkills = 1, BattleAttackResult = 2, BattleStats = 3, BattleWinning = 4, BattleStepCount = 5;
        public const int CaptureIntroduction = 0, CaptureOpenBag = 1, CaptureChoosePrism = 2, CaptureThrow = 3, CaptureCelebrate = 4, CaptureStepCount = 5;
        public const int LevelUpExplanation = 0, LevelUpStepCount = 1;

        private const float SettleTimeoutSeconds = 45f;
        private static readonly ItemEffect[] ItemPriority =
            { ItemEffect.Revive, ItemEffect.Heal, ItemEffect.Cleanse, ItemEffect.RestoreSkills, ItemEffect.Shield, ItemEffect.Weaken, ItemEffect.Empower };

        [SerializeField] private BattleScreen _battle;
        [SerializeField] private BattleTutorialScript _script;
        [SerializeField] private TutorialDialogueAdapter _dialogue;
        [SerializeField] private TutorialArrowPresenter _arrow;
        [SerializeField] private SaveDialog _skipDialog;
        [SerializeField, Min(0f)] private float _startDelay = .35f;

        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);
        private Coroutine _run;
        private bool _aborted, _skipped, _quiet, _speakingAtResult, _winningExplained;
        private Lesson _lesson;
        private BattleSkill _attackSkill;
        private int _attackDamage, _attackAbsorbed, _itemCheckedTurn = -1;

        public bool IsRunning => _run != null;
        public Lesson CurrentLesson => _lesson;
        /// <summary>True while a lesson explains a finished battle; the capture card's automatic return waits for it.</summary>
        public bool HoldsResult => _speakingAtResult;
        public BattleTutorialScript Script => _script;

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            if (_dialogue != null && _script != null) _dialogue.Configure(_script.Speaker, _script.GuidePortrait, _script.SkipLabel);
            _aborted = _skipped = _quiet = _speakingAtResult = _winningExplained = false;
            _run = StartCoroutine(Run());
        }

        private void OnDisable()
        {
            if (_run != null) StopCoroutine(_run);
            _run = null;
            _aborted = true;
            _speakingAtResult = false;
            _lesson = Lesson.None;
            if (_arrow != null) _arrow.Hide();
            if (_dialogue != null) _dialogue.Hide();
            if (_skipDialog != null && _skipDialog.IsOpen) _skipDialog.Hide();
        }

        // ------------------------------------------------------------------ flow

        private IEnumerator Run()
        {
            yield return null;
            var root = AppRoot.Instance;
            if (_battle == null || _script == null || _dialogue == null || _arrow == null || root == null) { _run = null; yield break; }
            // Wait for the real encounter: initialization, the loading iris and the opening Prism deployment.
            while (!_aborted && (_battle.State == null || GildedLoadingScreen.IsVisible || !_battle.AwaitingPlayerChoice && !_battle.State.IsOver))
            {
                if (_battle.State == null && _battle.ResultPanelVisible) { _run = null; yield break; }
                yield return null;
            }
            if (_startDelay > 0f) yield return new WaitForSecondsRealtime(_startDelay);
            var state = _battle.State;
            var world = _battle.Session;
            var encounter = _battle.MusicEncounter;
            if (_aborted || state == null || world == null || encounter == null) { _run = null; yield break; }

            // Each guide is shown once: a battle or capture lesson an earlier battle left half-way (a defeat or retreat) is retired.
            root.RetireStartedLessons(TutorialLesson.Battle, TutorialLesson.Capture);

            // A capture already saved in the world completes the capture lesson even if its last profile write was lost.
            if (root.SavedProfile.ShouldOfferLesson(TutorialLesson.Capture) && world.HasUsedTutorialCapture)
                root.CompleteLesson(TutorialLesson.Capture, CaptureStepCount);

            if (root.SavedProfile.ShouldOfferLesson(TutorialLesson.Battle) && BattleLessonApplies(encounter, state))
                yield return RunBattleLesson(root, state, world);
            if (!_aborted && !_quiet && !state.IsOver && root.SavedProfile.ShouldOfferLesson(TutorialLesson.Capture) &&
                !root.SavedProfile.ShouldOfferLesson(TutorialLesson.Battle) && world.IsTutorialCaptureTarget(state))
                yield return RunCaptureLesson(root, state, world);
            while (!_aborted && !_quiet && !state.IsOver)
            {
                if (IsPlayerTurn) yield return TryItemLesson(root, state, world);
                yield return null;
            }
            if (!_aborted && !_quiet && state.Victory && root.SavedProfile.ShouldOfferLesson(TutorialLesson.LevelUp))
                yield return FinishLevelUpLesson(root);
            _lesson = Lesson.None;
            _run = null;
        }

        private static bool BattleLessonApplies(EncounterContext encounter, BattleState state)
        {
            var enemy = state.EnemyMonster ?? encounter.Enemy;
            return encounter.Node != null && !encounter.Node.IsRetired && encounter.Node.Trigger != NodeTrigger.Boss && !encounter.Node.RequiresCapture &&
                enemy != null && !enemy.IsRetired;
        }

        // ------------------------------------------------------------------ first battle

        private IEnumerator RunBattleLesson(AppRoot root, BattleState state, WorldSession world)
        {
            _lesson = Lesson.Battle;
            int lastPrompted = -1;
            while (!_aborted && !_skipped && root.SavedProfile.ShouldOfferLesson(TutorialLesson.Battle))
            {
                if (state.IsOver) { yield return FinishBattleLesson(root, state); break; }
                yield return WaitForPlayerTurnOrEnd(state);
                if (_aborted || state.IsOver) continue;
                int step = root.SavedProfile.BattleTutorialStep;
                Bind(state, world);
                if (step == BattleIntroduction)
                {
                    yield return Speak(_script.Introduction, TutorialLesson.Battle);
                    if (Interrupted) break;
                    Advance(root, TutorialLesson.Battle, step);
                }
                else if (step == BattleSkills)
                {
                    int slot = RecommendedAttack(state);
                    if (slot < 0)
                    {
                        // No attack is ready: never invent one. Let the player choose an item or retreat, then look again.
                        yield return Speak(_script.NoReadySkill, TutorialLesson.Battle);
                        if (Interrupted) break;
                        yield return WaitForTurnChange(state);
                        continue;
                    }
                    BindSkill(state, slot);
                    if (lastPrompted != state.TurnNumber)
                    {
                        var lines = new List<string>(_script.Skills);
                        if (state.Skills.Count < 4 && !string.IsNullOrWhiteSpace(_script.OpenSlots)) lines.Add(_script.OpenSlots);
                        lines.AddRange(_script.SkillPrompt);
                        // A repeat prompt (after a non-attack turn) is short.
                        yield return Speak(lastPrompted < 0 ? lines.ToArray() : _script.SkillPrompt, TutorialLesson.Battle);
                        if (Interrupted) break;
                        lastPrompted = state.TurnNumber;
                    }
                    yield return GuideAttack(state);
                    if (_aborted) break;
                    if (_attackSkill != null) Advance(root, TutorialLesson.Battle, step);
                }
                else if (step == BattleAttackResult)
                {
                    if (_attackSkill == null)
                    {
                        // Resumed in a new battle: the explanation needs a real attack from this battle first.
                        yield return GuideAttack(state);
                        if (_aborted || _attackSkill == null) continue;
                        yield return WaitForPlayerTurnOrEnd(state);
                        if (state.IsOver) continue;
                    }
                    var lines = new List<string> { AttackLine(state) };
                    lines.AddRange(_script.Effectiveness);
                    yield return Speak(lines.ToArray(), TutorialLesson.Battle);
                    if (Interrupted) break;
                    Advance(root, TutorialLesson.Battle, step);
                }
                else if (step == BattleStats)
                {
                    yield return Speak(_script.Stats, TutorialLesson.Battle);
                    if (Interrupted) break;
                    Advance(root, TutorialLesson.Battle, step);
                }
                else
                {
                    // Winning: explain once per battle, then keep guiding real attacks until the battle really ends.
                    if (!_winningExplained)
                    {
                        yield return Speak(_script.Winning, TutorialLesson.Battle);
                        if (Interrupted) break;
                        _winningExplained = true;
                    }
                    yield return TryItemLesson(root, state, world);
                    if (_aborted || state.IsOver) continue;
                    yield return GuideAttack(state);
                }
            }
            _lesson = Lesson.None;
        }

        /// <summary>Only a real victory completes the lesson. A defeat or retreat leaves it unfinished and the next battle retires it (each guide is shown once).</summary>
        private IEnumerator FinishBattleLesson(AppRoot root, BattleState state)
        {
            if (state.Captured)
            {
                root.CompleteLesson(TutorialLesson.Battle, BattleStepCount);
                if (root.SavedProfile.ShouldOfferLesson(TutorialLesson.Capture)) yield return CelebrateCapture(root, state);
                yield break;
            }
            yield return WaitForSettledResult();
            if (_aborted || !_battle.ResultCommitted) yield break;
            if (state.Victory)
            {
                var lines = new List<string>();
                int step = root.SavedProfile.BattleTutorialStep;
                if (step <= BattleAttackResult && _attackSkill != null) lines.Add(AttackLine(state));
                Set("coins", _battle.CoinsEarnedThisBattle.ToString());
                Set("experience", _battle.ExperienceEarnedThisBattle.ToString());
                string reward = _battle.CoinsEarnedThisBattle > 0 ? _script.RewardsWithCoins : _script.RewardsWithoutCoins;
                if (!string.IsNullOrWhiteSpace(reward)) lines.Add(reward);
                lines.AddRange(_script.RewardsExplained);
                // Persist before speaking: the victory is already saved, so the lesson is finished either way.
                root.CompleteLesson(TutorialLesson.Battle, BattleStepCount);
                AevarethUiRuntime.PlayCue("sfx_tutorial_complete");
                _speakingAtResult = true;
                yield return Speak(lines.ToArray(), null);
                _speakingAtResult = false;
            }
            else if (state.PlayerHp <= 0 && _script.NotWon.Length > 0)
            {
                _speakingAtResult = true;
                yield return Speak(_script.NotWon, null);
                _speakingAtResult = false;
            }
        }

        private IEnumerator FinishLevelUpLesson(AppRoot root)
        {
            yield return WaitForSettledResult();
            if (_aborted || !_battle.ResultCommitted) yield break;
            MonsterProgressionRecord record = FindPresentedProgression();
            if (record == null) yield break;

            _lesson = Lesson.LevelUp;
            Set("companion", record.GetFormName(record.FinalStage));
            Set("level", record.FinalLevel.ToString());
            Set("statpoints", record.PointsEarned.ToString());
            MonsterStats before = record.BeforeStats, after = record.AfterStats;
            Set("stats", "HP +" + Math.Max(0, after.MaxHp - before.MaxHp) + " · Offense +" + Math.Max(0, after.Offence - before.Offence) +
                " · Defense +" + Math.Max(0, after.Defence - before.Defence) + " · Critical +" +
                ((after.CriticalChance - before.CriticalChance) * 100f).ToString("0.#") + "%");
            var lines = Resolve(_script.LevelUpExplanation);
            if (lines.Length > 0 && _battle.ResultCompanion?.Id == record.MonsterId &&
                root.World.Progress.GetFreeStatPoints(_battle.ResultCompanion) > 0)
            {
                root.CompleteLesson(TutorialLesson.LevelUp, LevelUpStepCount);
                _battle.ShowTrainingTip(string.Join("\n", lines));
                yield return GuideResultAllocation(record.MonsterId);
            }
            _lesson = Lesson.None;
        }

        private IEnumerator GuideResultAllocation(string monsterId)
        {
            var monster = _battle.ResultCompanion;
            var target = Rect(_battle.ResultOffenceButton);
            var world = _battle.Session;
            if (monster == null || monster.Id != monsterId || target == null || world == null) yield break;
            int points = world.Progress.GetFreeStatPoints(monster);
            if (points <= 0) yield break;
            _arrow.transform.SetAsLastSibling();
            _arrow.Show(target, preferFromLeft: true);
            while (!_aborted && !_battle.IsLoadingScene && _battle.ResultPanelVisible &&
                Rect(_battle.ResultOffenceButton) != null && world.Progress.GetFreeStatPoints(monster) == points)
                yield return null;
            _arrow.Hide();
        }

        private MonsterProgressionRecord FindPresentedProgression()
        {
            var records = _battle != null && _battle.Session != null ? _battle.Session.LastBattleProgression : null;
            if (records == null || records.Count == 0) return null;
            string id = _battle.ResultCompanion != null ? _battle.ResultCompanion.Id : null;
            MonsterProgressionRecord first = null;
            foreach (MonsterProgressionRecord record in records)
            {
                if (record == null || record.Levels.Count == 0) continue;
                if (record.MonsterId == id) return record;
                first ??= record;
            }
            return first;
        }

        private IEnumerator GuideAttack(BattleState state)
        {
            int turn = state.TurnNumber;
            _attackSkill = null;
            yield return PointAt(() => _battle.AwaitingPlayerChoice ? SkillRect(state, RecommendedAttack(state)) : null,
                () => state.TurnNumber != turn || state.IsOver, float.PositiveInfinity, false);
            if (state.TurnNumber == turn) yield break;
            // The command is resolved before its animation; remember the player's half of this turn.
            var skill = state.LastPlayerSkill;
            if (skill != null && skill.DealsDamage)
            {
                _attackSkill = skill;
                _attackDamage = state.LastPlayerDamage;
                _attackAbsorbed = state.LastPlayerShieldAbsorbed;
            }
        }

        private string AttackLine(BattleState state)
        {
            if (_attackSkill == null) return string.Empty;
            Set("skill", _attackSkill.DisplayName);
            Set("damage", _attackDamage.ToString());
            Set("element", Elements.DisplayName(_attackSkill.Element));
            Set("enemyelement", Elements.DisplayName(state.EnemyElement));
            if (_attackDamage <= 0 && _attackAbsorbed > 0) return _script.AttackBlocked;
            int effectiveness = Elements.EffectivenessPercent(_attackSkill.Element, state.EnemyElement);
            return effectiveness > 100 ? _script.AttackEffective : effectiveness < 100 ? _script.AttackResisted : _script.AttackNeutral;
        }

        /// <summary>The usable damaging skill with the strongest real preview against the current opponent.</summary>
        public static int RecommendedAttack(BattleState state)
        {
            if (state == null || state.IsOver) return -1;
            int best = -1, bestDamage = -1;
            for (int i = 0; i < state.Skills.Count; i++)
            {
                if (!state.CanUseSkill(i) || !state.Skills[i].DealsDamage) continue;
                int damage = state.PreviewSkillDamage(i);
                if (damage > bestDamage) { best = i; bestDamage = damage; }
            }
            return best;
        }

        private RectTransform SkillRect(BattleState state, int slot)
        {
            var panel = _battle.SkillPanel;
            var button = panel != null ? panel.MoveButton(slot) : null;
            return button != null && button.isActiveAndEnabled && button.IsInteractable() ? (RectTransform)button.transform : null;
        }

        // ------------------------------------------------------------------ first capture

        private IEnumerator RunCaptureLesson(AppRoot root, BattleState state, WorldSession world)
        {
            _lesson = Lesson.Capture;
            bool explainedBag = false, explainedPrism = false, explainedFailure = false;
            while (!_aborted && !_skipped && root.SavedProfile.ShouldOfferLesson(TutorialLesson.Capture))
            {
                if (state.IsOver)
                {
                    if (state.Captured) yield return CelebrateCapture(root, state);
                    break;
                }
                yield return WaitForPlayerTurnOrEnd(state);
                if (_aborted || state.IsOver) continue;
                Bind(state, world);
                int step = root.SavedProfile.CaptureTutorialStep;
                var items = _battle.ItemView;
                var prism = BestPrism(state, world);
                if (step == CaptureIntroduction)
                {
                    yield return Speak(_script.CaptureIntroduction, TutorialLesson.Capture);
                    if (Interrupted) break;
                    Advance(root, TutorialLesson.Capture, step);
                    continue;
                }
                if (prism == null)
                {
                    // Nothing to throw: say where Prisms come from and leave the lesson owed for a later wild battle.
                    yield return Speak(_script.CaptureNoPrism, TutorialLesson.Capture);
                    break;
                }
                Set("prism", prism.DisplayName);
                if (items == null) break;
                if (!items.IsOpen)
                {
                    if (!explainedBag) { yield return Speak(_script.CaptureOpenBag, TutorialLesson.Capture); if (Interrupted) break; explainedBag = true; }
                    int turn = state.TurnNumber;
                    yield return PointAt(() => _battle.AwaitingPlayerChoice ? Rect(_battle.ItemLauncher) : null,
                        () => items.IsOpen || state.TurnNumber != turn || state.IsOver, _script.FallbackSeconds);
                    if (items.IsOpen && step == CaptureOpenBag) Advance(root, TutorialLesson.Capture, step);
                    continue;
                }
                if (step == CaptureOpenBag) { Advance(root, TutorialLesson.Capture, step); continue; }
                var selected = items.SelectedItem;
                if (selected == null || !selected.IsPrism)
                {
                    if (!explainedPrism) { yield return Speak(_script.CaptureChoosePrism, TutorialLesson.Capture); if (Interrupted) break; explainedPrism = true; }
                    items.Reveal(items.RowFor(prism.Id));
                    yield return PointAt(() => items.IsOpen ? Rect(items.RowFor(prism.Id)) : null,
                        () => !items.IsOpen || items.SelectedItem != null && items.SelectedItem.IsPrism || state.IsOver, _script.FallbackSeconds);
                    continue;
                }
                if (step == CaptureChoosePrism) Advance(root, TutorialLesson.Capture, step);
                Set("prism", selected.DisplayName);
                Set("chance", Mathf.RoundToInt((float)world.PrismCaptureChance(state, selected) * 100f).ToString());
                yield return Speak(_script.CaptureThrow, TutorialLesson.Capture);
                if (Interrupted) break;
                int before = state.TurnNumber;
                int beforePrisms = world.Progress.GetItemCount(selected.Id);
                yield return PointAt(() => items.IsOpen ? Rect(items.UseButton) : null,
                    () => !items.IsOpen || state.TurnNumber != before || state.IsOver, _script.FallbackSeconds);
                // Persist the throw as soon as the capture is committed, before its long presentation.
                if (state.Captured && root.SavedProfile.CaptureTutorialStep <= CaptureThrow)
                    while (root.SavedProfile.CaptureTutorialStep < CaptureCelebrate &&
                           root.AdvanceLesson(TutorialLesson.Capture, root.SavedProfile.CaptureTutorialStep)) { }
                if (!explainedFailure && !state.IsOver && world.Progress.GetItemCount(selected.Id) < beforePrisms)
                {
                    yield return WaitForPlayerTurnOrEnd(state);
                    if (Interrupted || state.IsOver) break;
                    yield return Speak(_script.CaptureFailure, TutorialLesson.Capture);
                    if (Interrupted) break;
                    explainedFailure = true;
                }
            }
            _lesson = Lesson.None;
        }

        private IEnumerator CelebrateCapture(AppRoot root, BattleState state)
        {
            float waited = 0f;
            while (!_aborted && !_battle.CaptureResultVisible && waited < SettleTimeoutSeconds)
            {
                if (_battle.IsLoadingScene) yield break;
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            if (_aborted) yield break;
            Set("enemy", state.EnemyMonster != null ? state.EnemyMonster.GetFormName(state.EnemyStage) : "your new companion");
            root.CompleteLesson(TutorialLesson.Capture, CaptureStepCount);
            AevarethUiRuntime.PlayCue("sfx_tutorial_complete");
            if (!_battle.CaptureResultVisible) yield break;
            _speakingAtResult = true;
            yield return Speak(_script.CaptureSuccess, null);
            _speakingAtResult = false;
        }

        /// <summary>A Prism the player owns: the opponent's own element first, otherwise any legal one.</summary>
        private ItemDefinition BestPrism(BattleState state, WorldSession world)
        {
            var catalog = CommerceCatalog.Load();
            if (catalog == null) return null;
            var matching = catalog.PrismFor(state.EnemyElement);
            if (Usable(matching, world)) return matching;
            foreach (var item in catalog.Items) if (item != null && item.IsPrism && Usable(item, world)) return item;
            return null;
        }

        private bool Usable(ItemDefinition item, WorldSession world) =>
            item != null && world.Progress.GetItemCount(item.Id) > 0 && string.IsNullOrEmpty(_battle.ItemUseError(item));

        // ------------------------------------------------------------------ item lessons

        private IEnumerator TryItemLesson(AppRoot root, BattleState state, WorldSession world)
        {
            if (_quiet || state.IsOver || !_battle.AwaitingPlayerChoice || !root.SavedProfile.ItemTutorialsOffered) yield break;
            // Situations change only with turns: look once per turn.
            if (state.TurnNumber == _itemCheckedTurn) yield break;
            _itemCheckedTurn = state.TurnNumber;
            BattleItemLesson lesson = null;
            ItemDefinition item = null;
            foreach (var effect in ItemPriority)
            {
                var candidate = _script.LessonFor(effect);
                if (candidate == null || !root.SavedProfile.ShouldOfferItemTutorial(candidate.Bit) || !Applies(effect, state)) continue;
                item = OwnedItem(effect, world);
                if (item == null) continue;
                lesson = candidate;
                break;
            }
            if (lesson == null) yield break;
            var previous = _lesson;
            _lesson = Lesson.Item;
            Bind(state, world);
            Set("item", item.DisplayName);
            // Saved as soon as it is shown: an item lesson is offered once, whether or not the item is used.
            root.MarkItemTutorialSeen(lesson.Bit);
            yield return Speak(lesson.Lines, null);
            if (!Interrupted)
            {
                var items = _battle.ItemView;
                int turn = state.TurnNumber;
                if (items != null && !items.IsOpen)
                    yield return PointAt(() => _battle.AwaitingPlayerChoice ? Rect(_battle.ItemLauncher) : null,
                        () => items.IsOpen || state.TurnNumber != turn || state.IsOver, _script.FallbackSeconds);
                if (items != null && items.IsOpen && state.TurnNumber == turn)
                {
                    items.Reveal(items.RowFor(item.Id));
                    yield return PointAt(() => items.IsOpen ? Rect(items.RowFor(item.Id)) : null,
                        () => !items.IsOpen || items.SelectedItem == item || state.TurnNumber != turn, _script.FallbackSeconds);
                    if (items.IsOpen && state.TurnNumber == turn) yield return Speak(lesson.Limitations, null);
                }
            }
            _lesson = previous;
        }

        private bool Applies(ItemEffect effect, BattleState state)
        {
            var encounter = _battle.MusicEncounter;
            bool tough = encounter != null && encounter.IsTrainer;
            switch (effect)
            {
                case ItemEffect.Heal: return state.PlayerHp > 0 && (long)state.PlayerHp * 2 < state.PlayerMaxHp;
                case ItemEffect.Revive:
                    if (state.PlayerPartyCount < 2) return false;
                    for (int i = 0; i < state.PlayerPartyCount; i++) if (state.GetPartyMember(i).IsDefeated) return true;
                    return false;
                case ItemEffect.RestoreSkills:
                    for (int i = 0; i < state.Skills.Count; i++) if (state.GetSkillUses(i) == 0) return true;
                    return false;
                case ItemEffect.Cleanse:
                    return Has(state, false, StatusKind.Poison) || Has(state, false, StatusKind.Weaken) || Has(state, false, StatusKind.Sunder);
                case ItemEffect.Shield: return state.PlayerShield == 0 && (long)state.PlayerHp * 10 < (long)state.PlayerMaxHp * 6;
                case ItemEffect.Weaken:
                    return tough && !Has(state, true, StatusKind.Weaken) && !Has(state, true, StatusKind.Poison) && !Has(state, true, StatusKind.Sunder);
                case ItemEffect.Empower:
                    return tough && !Has(state, false, StatusKind.Empower) && !Has(state, false, StatusKind.Guard) && !Has(state, false, StatusKind.Focus);
                default: return false;
            }
        }

        private static bool Has(BattleState state, bool enemy, StatusKind status) =>
            state.GetStatusTurns(enemy, status) > 0 || state.GetStatusHits(enemy, status) > 0;

        private ItemDefinition OwnedItem(ItemEffect effect, WorldSession world)
        {
            var catalog = CommerceCatalog.Load();
            if (catalog == null) return null;
            foreach (var item in catalog.Items)
                if (item != null && !item.IsPrism && item.Effect == effect && Usable(item, world)) return item;
            return null;
        }

        // ------------------------------------------------------------------ dialogue and skip

        private bool Interrupted => _aborted || _skipped;
        private bool Stable => !GildedLoadingScreen.IsVisible && _battle != null && !_battle.IsLoadingScene &&
            _dialogue != null && _dialogue.IsAvailable && (_skipDialog == null || !_skipDialog.IsOpen);
        private bool IsPlayerTurn => Stable && _battle.AwaitingPlayerChoice;
        /// <summary>The player is choosing: the battle awaits a command, or its item drawer is open for one.</summary>
        private bool PlayerChoosing => Stable && (_battle.AwaitingPlayerChoice || _battle.ItemMenuOpen);

        /// <param name="skippable">The saved lesson a Skip ends, or null for a one-time explanation that simply closes.</param>
        private IEnumerator Speak(string[] pages, TutorialLesson? skippable)
        {
            pages = Resolve(pages);
            if (pages.Length == 0) yield break;
            while (!_aborted)
            {
                while (!_aborted && !_dialogue.IsAvailable) yield return null;
                bool done = false, skip = false;
                if (_arrow != null) _arrow.Hide();
                if (!_dialogue.Show(pages, PlayerName(), StarterName(), () => done = true, () => skip = true)) yield break;
                while (!done && !skip && !_aborted && _dialogue.IsOpen) yield return null;
                if (_aborted || done) yield break;
                if (!skip) { yield return null; continue; }   // closed externally: present the lines again
                _dialogue.Hide();
                yield return ConfirmSkip(skippable);
                if (_skipped || _quiet) yield break;
            }
        }

        private IEnumerator ConfirmSkip(TutorialLesson? lesson)
        {
            int answer = 0;   // 1 = yes, 2 = no
            if (_skipDialog == null) answer = 1;
            else
            {
                _skipDialog.Show(_script.SkipTitle, _script.SkipBody, _script.SkipYes, () => answer = 1, null, null, _script.SkipNo, () => answer = 2);
                while (answer == 0 && _skipDialog.IsOpen && !_aborted) yield return null;
            }
            if (answer != 1) yield break;
            // Persist only after confirmation. No further lessons interrupt the rest of this battle.
            var root = AppRoot.Instance;
            if (lesson.HasValue && root != null) root.SkipLesson(lesson.Value);
            _skipped = lesson.HasValue;
            _quiet = true;
            if (_arrow != null) _arrow.Hide();
        }

        private void Advance(AppRoot root, TutorialLesson lesson, int step)
        {
            AevarethUiRuntime.PlayCue("sfx_tutorial_step");
            if (!root.AdvanceLesson(lesson, step)) Debug.LogWarning("Battle lesson progress could not be saved; it will resume from the previous step.", this);
        }

        // ------------------------------------------------------------------ waiting and pointing

        private IEnumerator WaitForPlayerTurnOrEnd(BattleState state)
        {
            while (!_aborted && !state.IsOver && !PlayerChoosing) yield return null;
        }

        private IEnumerator WaitForTurnChange(BattleState state)
        {
            int turn = state.TurnNumber;
            while (!_aborted && !state.IsOver && state.TurnNumber == turn) yield return null;
        }

        private IEnumerator WaitForSettledResult()
        {
            float waited = 0f;
            while (!_aborted && waited < SettleTimeoutSeconds &&
                   (!_battle.ResultPanelVisible || _battle.ProgressionPlaying || _battle.IsPresentingAction || !_dialogue.IsAvailable))
            {
                if (_battle.IsLoadingScene) { _aborted = true; yield break; }
                // Skill unlock cards wait for the player's Continue, so the lesson waits for them without a deadline.
                if (!_battle.ProgressionPlaying) waited += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        /// <summary>Shows the arrow on the live target until the real outcome happens; a target that stays unavailable gives up safely.</summary>
        private IEnumerator PointAt(Func<RectTransform> target, Func<bool> done, float fallbackSeconds, bool cue = true)
        {
            float missing = 0f;
            while (!_aborted && !done())
            {
                RectTransform rect = Stable ? target() : null;
                if (rect != null && rect.gameObject.activeInHierarchy) { missing = 0f; _arrow.Show(rect); }
                else
                {
                    if (_arrow.IsShowing) _arrow.Hide();
                    if (PlayerChoosing)
                    {
                        missing += Time.unscaledDeltaTime;
                        if (missing >= fallbackSeconds) break;
                    }
                }
                yield return null;
            }
            if (_arrow != null) _arrow.Hide();
            if (cue && !_aborted && done()) AevarethUiRuntime.PlayCue("sfx_tutorial_target");
        }

        private static RectTransform Rect(Button button) =>
            button != null && button.isActiveAndEnabled && button.IsInteractable() ? (RectTransform)button.transform : null;

        // ------------------------------------------------------------------ wording

        private void Bind(BattleState state, WorldSession world)
        {
            var player = state.PlayerMonster;
            var enemy = state.EnemyMonster;
            Set("companion", player != null ? player.GetFormName(state.PlayerStage) : "your companion");
            Set("enemy", enemy != null ? enemy.GetFormName(state.EnemyStage) : "the wild monster");
            Set("hp", state.PlayerMaxHp.ToString());
            Set("offence", state.PlayerAttack.ToString());
            Set("defence", state.PlayerDefence.ToString());
            Set("critical", Mathf.RoundToInt(state.PlayerCriticalChance * 100f).ToString());
            Set("enemyelement", Elements.DisplayName(state.EnemyElement));
        }

        private void BindSkill(BattleState state, int slot)
        {
            var skill = state.Skills[slot];
            Set("skill", skill.DisplayName);
            Set("uses", state.GetSkillUses(slot).ToString());
            Set("element", Elements.DisplayName(skill.Element));
        }

        private void Set(string key, string value) => _values[key] = value ?? string.Empty;

        private string[] Resolve(string[] pages)
        {
            if (pages == null) return Array.Empty<string>();
            var resolved = new List<string>(pages.Length);
            foreach (string page in pages)
            {
                if (string.IsNullOrWhiteSpace(page)) continue;
                string text = page;
                foreach (var pair in _values) text = text.Replace("{" + pair.Key + "}", pair.Value);
                resolved.Add(text);
            }
            return resolved.ToArray();
        }

        private static string PlayerName()
        {
            var root = AppRoot.Instance;
            return root != null && !string.IsNullOrEmpty(root.SavedProfile.CharacterName) ? root.SavedProfile.CharacterName : "Wayfarer";
        }

        private string StarterName()
        {
            var monster = _battle != null ? _battle.PresentedPlayerMonster : null;
            return monster != null && !string.IsNullOrWhiteSpace(monster.DisplayName) ? monster.DisplayName : "your companion";
        }
    }
}
