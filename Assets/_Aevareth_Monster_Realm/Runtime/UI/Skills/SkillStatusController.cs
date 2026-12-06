using Aevareth.Adventure;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>Reusable status views driven by confirmed combat and presentation boundaries.</summary>
    [DisallowMultipleComponent]
    public sealed class SkillStatusController : MonoBehaviour
    {
        private const int ConditionSlot = (int)StatusKind.Sunder + 1;
        private const int SlotsPerFighter = ConditionSlot + 1;
        [SerializeField] private RectTransform _statusRoot;
        [Tooltip("Multiplier for the buff, debuff and shield sprites. Effects are kept inside the screen's width.")]
        [SerializeField, Range(1f, 4f)] private float _effectScale = 3f;
        [Tooltip("HUD panels that effects must not cover, such as the two health panels. Effects shrink to fit beneath them.")]
        [SerializeField] private RectTransform[] _keepClear = System.Array.Empty<RectTransform>();
        private readonly Vector3[] _corners = new Vector3[4];
        private const float EdgeMargin = 10f, KeepClearMargin = 6f;

        /// <summary>The lowest local-space bottom edge of a keep-clear panel that sits above this view's monster, or infinity.</summary>
        private float KeepClearTop(SkillStatusPresentation view, float visibleTop)
        {
            float top = float.PositiveInfinity, reach = _effectScale * 180f;
            for (int i = 0; i < _keepClear.Length; i++)
            {
                var area = _keepClear[i];
                if (area == null || !area.gameObject.activeInHierarchy) continue;
                area.GetWorldCorners(_corners);
                float left = float.PositiveInfinity, right = float.NegativeInfinity, bottom = float.PositiveInfinity;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 local = view.rectTransform.InverseTransformPoint(_corners[c]);
                    left = Mathf.Min(left, local.x); right = Mathf.Max(right, local.x); bottom = Mathf.Min(bottom, local.y);
                }
                if (bottom <= visibleTop || right < -reach || left > reach) continue; // below the monster, or beside the effect
                top = Mathf.Min(top, bottom - KeepClearMargin);
            }
            return top;
        }
        private readonly SkillStatusPresentation[] _views = new SkillStatusPresentation[2 * SlotsPerFighter];
        private readonly SkillStatusPresentation[] _templates = new SkillStatusPresentation[2 * SlotsPerFighter];
        private BattleSkillPresentationCatalog _catalog;
        private Image _player, _enemy;
        private BattleStageLayout _layout;
        private BattleState _battle;
        private int _observedPlayer = -1, _observedEnemy = -1;
        public int ActiveCount
        {
            get { int count = 0; for (int i = 0; i < _views.Length; i++) if (_views[i] != null && _views[i].gameObject.activeSelf && _views[i].HasStatus) count++; return count; }
        }
        private BattleStatusIndicatorRow _playerIndicators, _enemyIndicators;

        internal void RefreshIndicators(float time, bool reducedMotion, bool reducedFlash)
        {
            RefreshIndicatorRow(_playerIndicators, false, time, reducedMotion, reducedFlash);
            RefreshIndicatorRow(_enemyIndicators, true, time, reducedMotion, reducedFlash);
        }

        private void RefreshIndicatorRow(BattleStatusIndicatorRow row, bool enemy, float time, bool reducedMotion, bool reducedFlash)
        {
            if (row == null) return;
            var buff = Find(enemy, StatusKind.Empower) ?? Find(enemy, StatusKind.Guard) ?? Find(enemy, StatusKind.Focus);
            var debuff = Find(enemy, StatusKind.Weaken) ?? Find(enemy, StatusKind.Poison) ??
                Find(enemy, StatusKind.Sunder) ?? FindCondition(enemy);
            BindIndicators(row.Buff, buff);
            BindIndicators(row.Debuff, debuff);
            BindIndicators(row.Shield, Find(enemy, StatusKind.None));
            row.Sample(time, reducedMotion, reducedFlash);
        }

        private static void BindIndicators(SkillBuffHitIndicators indicators, SkillStatusPresentation status)
        {
            if (indicators == null) return;
            if (status != null && !status.IsShield)
                indicators.SetStat(status.StatEffect);
            else
            {
                indicators.SetDesign(status != null ? status.IndicatorDesign : null);
                indicators.SetShieldSprite(status?.Aura?.FrontRibbon?.Style?.IndicatorSprite);
            }
            if (status != null) status.Indicators = indicators;
            indicators.SetCount(status != null ? status.RemainingHits + status.RemainingTurns : 0);
        }

        public int PooledCount
        {
            get { int count = 0; for (int i = 0; i < _views.Length; i++) if (_views[i] != null) count++; return count; }
        }

        public void Configure(BattleSkillPresentationCatalog catalog, Image player, Image enemy, BattleStageLayout layout = null,
            BattleStatusIndicatorRow playerIndicators = null, BattleStatusIndicatorRow enemyIndicators = null)
        {
            _catalog = catalog; _player = player; _enemy = enemy; _layout = layout;
            _playerIndicators = playerIndicators; _enemyIndicators = enemyIndicators;
        }

        public SkillStatusPresentation Find(bool enemy, StatusKind status)
        {
            if ((int)status < 0 || (int)status >= ConditionSlot) return null;
            return FindSlot(enemy, (int)status);
        }

        public SkillStatusPresentation FindCondition(bool enemy) => FindSlot(enemy, ConditionSlot);

        private SkillStatusPresentation FindSlot(bool enemy, int slot)
        {
            int index = (enemy ? SlotsPerFighter : 0) + slot;
            var view = _views[index]; return view != null && view.gameObject.activeSelf && view.HasStatus ? view : null;
        }

        public void Synchronize(BattleState battle)
        {
            if (_battle != battle)
            {
                Clear(); _battle = battle;
                _observedPlayer = _observedEnemy = -1;
            }
            if (battle == null || battle.IsOver || !isActiveAndEnabled) { Clear(); return; }
            if (_observedPlayer != battle.ActivePlayerIndex)
            { ClearFighter(false); _observedPlayer = battle.ActivePlayerIndex; }
            if (_observedEnemy != battle.ActiveEnemyIndex)
            { ClearFighter(true); _observedEnemy = battle.ActiveEnemyIndex; }
            SynchronizeFighter(battle, false, _player);
            SynchronizeFighter(battle, true, _enemy);
        }

        private void ClearFighter(bool enemy)
        {
            int start = enemy ? SlotsPerFighter : 0;
            for (int i = 0; i < SlotsPerFighter; i++)
                Hide(start + i);
        }

        private void SynchronizeFighter(BattleState battle, bool enemy, Image art, StatusCategory? onlyCategory = null, bool playerPhase = false)
        {
            int start = enemy ? SlotsPerFighter : 0;
            int count = 0, activeCategories = 0;
            for (int slot = 0; slot < SlotsPerFighter; slot++)
            {
                if (Turns(battle, enemy, slot, playerPhase) <= 0) continue;
                count++;
                activeCategories |= 1 << (int)CategoryOf(slot);
            }
            int badge = 0;
            for (int slot = 0; slot < SlotsPerFighter; slot++)
            {
                var category = CategoryOf(slot);
                if (onlyCategory.HasValue && category != onlyCategory.Value) continue;
                int index = start + slot, turns = Turns(battle, enemy, slot, playerPhase);
                if (turns <= 0 || art == null)
                {
                    bool replaced = (activeCategories & (1 << (int)category)) != 0;
                    Hide(index, !replaced);
                    continue;
                }
                string sourceId = battle.GetStatusSource(enemy, category, playerPhase);
                BattleSkill source = BattleSkills.Find(sourceId) ?? BattleSkillPipeline.Find(sourceId);
                if (source != null && !MatchesSlot(source, slot, Condition(battle, enemy, playerPhase)))
                {
                    sourceId = null;
                    source = null;
                }
                if (source == null && string.IsNullOrEmpty(sourceId)) source = LegacySource(battle, enemy, slot, playerPhase);
                var prefab = slot == 0 && source != null && _catalog != null ? _catalog.Find(source.Id) : null;
                var template = prefab != null ? prefab.GetComponentInChildren<SkillStatusPresentation>(true) : null;
                // A new source can have a different authored hierarchy. Instantiate that template,
                // rather than retaining another skill's art or creating fixed visual children at runtime.
                if(_views[index]!=null && _templates[index]!=template)
                {
                    _views[index].ClearStatus(); _views[index].gameObject.SetActive(false);
                    if (Application.isPlaying) Destroy(_views[index].gameObject); else DestroyImmediate(_views[index].gameObject);
                    _views[index]=null;
                }
                if (_views[index] == null)
                {
                    Transform parent = _statusRoot != null ? _statusRoot : art.transform.parent;
                    _views[index] = template != null ? Instantiate(template, parent, false) :
                        SkillStatusPresentation.Create(parent, source, Color.white);
                    if (_views[index] == null) continue;
                    _templates[index]=template;
                    _views[index].name = (enemy ? "Enemy " : "Player ") + (slot == 0 ? "Shield" : slot == ConditionSlot ? "Condition" : ((StatusKind)slot).ToString()) + " Status";
                }
                var view = _views[index];
                view.CopyDesign(template, source, slot == ConditionSlot ? StatusKind.Weaken : (StatusKind)slot, slot == 0);
                view.StatEffect = SkillStatIcon.For(source, (StatusKind)slot,
                    slot == ConditionSlot ? Condition(battle, enemy, playerPhase) : ElementalCondition.None);
                // The authored fighter pivot is its visible feet. Follow that point independently of breathing/cast scale.
                var rect = view.rectTransform; rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
                rect.pivot = Vector2.one * .5f; rect.localScale = Vector3.one; rect.localRotation = Quaternion.identity;
                rect.position = art.rectTransform.position;
                if (slot == 0) FitArtwork(view,art);
                float radius = Mathf.Clamp(art.rectTransform.rect.width * .3f, 90, enemy ? 140 : 180);
                int shield=playerPhase?battle.StatusAfterPlayerAction(enemy).Shield:enemy?battle.EnemyShield:battle.PlayerShield;
                view.SetStatus(turns, slot == 0 ? shield : 0, badge++, count, radius, Hits(battle, enemy, slot, playerPhase) > 0);
                if (slot == 0)
                    view.BindEnergy(art, sourceId ?? source?.Id ?? ("status-" + (slot == 0 ? "Shield" : view.Status.ToString())));
            }
        }

        private static StatusCategory CategoryOf(int slot) => slot == 0 ? StatusCategory.Shield :
            slot < (int)StatusKind.Weaken ? StatusCategory.Buff : StatusCategory.Debuff;

        private static bool MatchesSlot(BattleSkill source, int slot, ElementalCondition condition)
        {
            if (slot == ConditionSlot) return source.Effects?.Applies == condition;
            return slot == 0 ? source.Kind == SkillKind.Shield : source.Status == (StatusKind)slot;
        }

        private BattleSkill LegacySource(BattleState battle, bool enemy, int slot, bool playerPhase)
        {
            if (_catalog == null || (slot != (int)StatusKind.Poison && slot != ConditionSlot)) return null;
            var condition = Condition(battle, enemy, playerPhase);
            BattleSkill source = null;
            foreach (var candidate in BattleSkills.All)
            {
                if (!MatchesSlot(candidate, slot, condition)) continue;
                if (source != null) return null;
                source = candidate;
            }
            return source;
        }

        public void ClearPlayerStatusesForSwitch()
        {
            ClearFighter(false);
            _observedPlayer = -1;
            RefreshIndicatorRow(_playerIndicators, false, Time.unscaledTime, true, true);
        }

        public void PresentPlayerStatusesAfterDeployment(BattleState battle, bool playerPhase)
        {
            if (battle == null || battle != _battle) return;
            _observedPlayer = battle.ActivePlayerIndex;
            SynchronizeFighter(battle, false, _player, playerPhase: playerPhase);
        }

        public void BeginItemReplacementFade(ItemDefinition item, int targetIndex, float seconds, bool reducedMotion)
        {
            if (reducedMotion || _battle == null || item == null ||
                (item.Effect != ItemEffect.Empower && item.Effect != ItemEffect.Weaken && item.Effect != ItemEffect.Shield)) return;
            StatusCategory category = ItemCategory(item);
            bool enemy = category == StatusCategory.Debuff;
            if (!enemy && targetIndex != _battle.ActivePlayerIndex) return;
            int start = enemy ? SlotsPerFighter : 0;
            for (int i = start; i < start + SlotsPerFighter; i++)
                if (CategoryOf(i - start) == category) _views[i]?.BeginReplaceFade(seconds);
        }

        private static StatusCategory ItemCategory(ItemDefinition item) => item.Effect == ItemEffect.Shield ? StatusCategory.Shield :
            item.Effect == ItemEffect.Empower ? StatusCategory.Buff : StatusCategory.Debuff;

        /// <summary>Items reveal the saved player-action snapshot at activation, before the enemy response.</summary>
        public void PresentItemActivation(BattleState battle, ItemDefinition item, int targetIndex)
        {
            if (battle == null || battle != _battle || item == null || item.Effect == ItemEffect.Capture) return;
            bool enemy = item.Effect == ItemEffect.Weaken;
            if (!enemy && targetIndex != battle.ActivePlayerIndex) return;
            SynchronizeFighter(battle, enemy, enemy ? _enemy : _player, ItemCategory(item), true);
        }

        /// <summary>
        /// Fade the previous effect in this category before an assured Buff or Shield activation.
        /// Debuffs wait for confirmed application because a shield or resistance may prevent the replacement.
        /// </summary>
        public void BeginReplacementFade(BattleSkill skill, bool enemyCaster, float seconds, bool reducedMotion)
        {
            if (reducedMotion || skill?.Kind != SkillKind.Shield) return;
            int start = enemyCaster ? SlotsPerFighter : 0;
            for (int previous = 0; previous < SlotsPerFighter; previous++)
            {
                var view = _views[start + previous];
                if (CategoryOf(previous) != StatusCategory.Shield || view == null || !view.gameObject.activeSelf) continue;
                if (view.SourceSkillId == skill.Id) continue;
                view.BeginReplaceFade(seconds);
            }
        }

        /// <summary>Restores any effect that began a replacement fade when the replacing cast does not resolve.</summary>
        public void CancelReplacementFade()
        {
            for (int i = 0; i < _views.Length; i++)
                if (_views[i] != null && _views[i].IsReplacing) _views[i].CancelReplaceFade();
        }

        /// <summary>Reveal only this confirmed activation at its marker; other effects await their own presentation.</summary>
        public void PresentActivation(BattleState battle,BattleSkill skill,bool enemyCaster)
        {
            if (battle == null || skill == null || _battle != battle) return;
            bool playerPhase = !enemyCaster && !battle.HasPendingHitPlayback;
            int caster = enemyCaster ? 1 : 0;
            for (int side = 0; side < 2; side++)
            {
                bool enemy = side == 1;
                var art = enemy ? _enemy : _player;
                SynchronizeFighter(battle, enemy, art, StatusCategory.Buff, playerPhase);
                SynchronizeFighter(battle, enemy, art, StatusCategory.Debuff, playerPhase);
                if (side == caster && skill.Kind == SkillKind.Shield)
                    SynchronizeFighter(battle, enemy, art, StatusCategory.Shield, playerPhase);
            }
            if (skill.Kind == SkillKind.Shield)
            {
                var shield = Find(enemyCaster, StatusKind.None);
                shield?.Energy?.Restart();
                shield?.Aura?.RestartShieldOrbit();
            }
            RefreshIndicators(Time.unscaledTime, true, false);
        }

        private void FitArtwork(SkillStatusPresentation view,Image art)
        {
            // The status marker and all active artwork use the same visible-head
            // anchor, for shield, buff and debuff on both battle participants.
            float height=_layout!=null?
                (_layout.VisualCenter(art).y-art.rectTransform.anchoredPosition.y)*2:
                art.rectTransform.rect.height;
            float visibleTop;
            if(_layout!=null && art.rectTransform.parent!=null)
            {
                Vector2 delta=_layout.VisualTop(art)-art.rectTransform.anchoredPosition;
                Vector3 worldTop=art.rectTransform.position+
                    art.rectTransform.parent.TransformVector(new Vector3(delta.x,delta.y,0f));
                visibleTop=view.rectTransform.InverseTransformPoint(worldTop).y;
            }
            else
                visibleTop=art.rectTransform.rect.height*(1f-art.rectTransform.pivot.y);
            view.SetHeadAnchor(visibleTop);
            if(view.Artwork != null)
            {
                view.Artwork.FollowMonsterHead=true;
                // The effect's left and right limits are the status root's edges, in the view's own space.
                float minX=float.NegativeInfinity,maxX=float.PositiveInfinity;
                if(view.rectTransform.parent is RectTransform parent && parent.rect.width>0f)
                {
                    float viewX=parent.InverseTransformPoint(view.rectTransform.position).x;
                    minX=parent.rect.xMin+EdgeMargin-viewX; maxX=parent.rect.xMax-EdgeMargin-viewX;
                }
                view.Artwork.Fit(height,art==_enemy,visibleTop,_effectScale,minX,maxX,KeepClearTop(view,visibleTop));
            }
            var aura = view.Aura;
            if (aura != null && aura.HasShieldOrbit)
            {
                var space = (RectTransform)aura.transform;
                Rect bounds;
                if (_layout != null) bounds = _layout.VisualBoundsIn(art, space);
                else
                {
                    var local = RectTransformUtility.CalculateRelativeRectTransformBounds(space, art.rectTransform);
                    bounds = Rect.MinMaxRect(local.min.x, local.min.y, local.max.x, local.max.y);
                }
                float minX = float.NegativeInfinity, maxX = float.PositiveInfinity;
                if (view.rectTransform.parent is RectTransform root && root.rect.width > 0f)
                {
                    minX = space.InverseTransformPoint(root.TransformPoint(new Vector3(root.rect.xMin + EdgeMargin, 0f, 0f))).x;
                    maxX = space.InverseTransformPoint(root.TransformPoint(new Vector3(root.rect.xMax - EdgeMargin, 0f, 0f))).x;

                }
                aura.FitShieldOrbit(art, bounds, minX, maxX);
            }
            else if (aura != null)
            {
                aura.FollowMonsterHead=true;
                aura.Fit(height,art==_enemy,visibleTop,_effectScale);
            }
        }

        private static int Turns(BattleState battle, bool enemy, int slot, bool playerPhase = false)
        {
            if(playerPhase)
            {
                if((enemy?battle.EnemyHpAfterPlayerAction:battle.PlayerHpAfterPlayerAction)<=0)return 0;
                var frame=battle.StatusAfterPlayerAction(enemy);
                int remaining=Hits(battle,enemy,slot,true);
                return remaining > 0 ? remaining : slot == 0 ? (frame.Shield > 0 ? frame.ShieldTurns : 0) :
                    slot == ConditionSlot ? frame.ConditionTurns : frame.Turns((StatusKind)slot);
            }
            if ((enemy ? battle.EnemyHp : battle.PlayerHp) <= 0) return 0;
            int hits=Hits(battle,enemy,slot);
            if(hits>0)return hits;
            if (slot == ConditionSlot) return enemy ? battle.EnemyConditionTurns : battle.PlayerConditionTurns;
            if (slot != 0) return battle.GetStatusTurns(enemy, (StatusKind)slot);
            return (enemy ? battle.EnemyShield : battle.PlayerShield) > 0 ? (enemy ? battle.EnemyShieldTurns : battle.PlayerShieldTurns) : 0;
        }

        private static int Hits(BattleState battle, bool enemy, int slot, bool playerPhase = false)
        {
            if (playerPhase)
            {
                var frame = battle.StatusAfterPlayerAction(enemy);
                return slot == 0 ? frame.ShieldHits : slot == ConditionSlot ? frame.ConditionHits : frame.Hits((StatusKind)slot);
            }
            if (slot == 0) return enemy ? battle.EnemyShieldHits : battle.PlayerShieldHits;
            if (slot == ConditionSlot) return enemy ? battle.EnemyConditionHits : battle.PlayerConditionHits;
            return battle.GetStatusHits(enemy, (StatusKind)slot);
        }

        private static ElementalCondition Condition(BattleState battle, bool enemy, bool playerPhase) =>
            playerPhase ? battle.StatusAfterPlayerAction(enemy).Condition : enemy ? battle.EnemyCondition : battle.PlayerCondition;

        /// <summary>React at contact without revealing the already-resolved next combat snapshot early.</summary>
        public void ReactToHit(bool enemyCaster, int damage, int absorbed, bool shieldShattered = false, int reflected = 0,
            bool shieldDepleted = false)
        {
            if (damage <= 0 && absorbed <= 0 && !shieldShattered) return;
            int target = enemyCaster ? 0 : SlotsPerFighter;
            if (absorbed > 0 || shieldShattered)
            {
                float impactSide = _enemy != null && _player != null
                    ? Mathf.Sign(_enemy.rectTransform.position.x - _player.rectTransform.position.x) : 1f;
                var shield = _views[target];
                shield?.ReactToHit(enemyCaster ? impactSide : -impactSide, reflected > 0);
                if (shieldShattered || (shieldDepleted && shield?.Aura?.HasShieldOrbit == true))
                    Hide(target, animateExit: true);
            }
        }

        /// <summary>Refresh active hit counters from this contact's published combat frame.</summary>
        public void PresentStatusHits(BattleState battle, bool playerPhase)
        {
            if (battle == null || battle != _battle) return;
            for (int side = 0; side < 2; side++)
            for (int slot = 0; slot < SlotsPerFighter; slot++)
            {
                int index = side * SlotsPerFighter + slot;
                var view = _views[index];
                if (view == null || !view.gameObject.activeSelf || view.RemainingHits <= 0) continue;
                int remaining = Hits(battle, side != 0, slot, playerPhase);
                if (remaining == view.RemainingHits) continue;
                if (remaining == 0) Hide(index, animateExit: true);
                else view.SetRemainingHits(remaining);
            }
        }

        /// <summary>Follows the art; deliberately does not poll a future atomic BattleState during choreography.</summary>
        public void Sample(float time, bool reducedMotion, bool reducedFlash)
        {
            for (int i = 0; i < _views.Length; i++)
            {
                var view = _views[i]; if (view == null || !view.gameObject.activeSelf) continue;
                Image art = i >= SlotsPerFighter ? _enemy : _player;
                if (art == null || !art.isActiveAndEnabled) { Hide(i); continue; }
                view.rectTransform.position = art.rectTransform.position;
                if (!view.IsShield) continue;
                FitArtwork(view,art);
                view.Sample(time, reducedMotion, reducedFlash);
            }
        }

        public void Clear()
        {
            for (int i = 0; i < _views.Length; i++) Hide(i);
            RefreshIndicators(Time.unscaledTime, true, true);
        }
        private void Hide(int index, bool animateExit = false)
        {
            var view = _views[index]; if (view == null || !view.gameObject.activeSelf) return;
            if(animateExit && view.EndStatus())return;
            view.ClearStatus(); view.gameObject.SetActive(false);
        }
        private void OnDisable() => Clear();
        private void OnDestroy()
        {
            for (int i = 0; i < _views.Length; i++)
            {
                if (_views[i] == null) continue;
                if (Application.isPlaying) Destroy(_views[i].gameObject); else DestroyImmediate(_views[i].gameObject);
                _views[i] = null;
            }
        }
    }
}
