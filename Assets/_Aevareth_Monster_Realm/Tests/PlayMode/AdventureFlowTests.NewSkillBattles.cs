using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
        private const string HeartwoodCadence = "wood-heartwood-cadence";
        private const string ClearvaultWard = "glass-clearvault-ward";

        [UnityTest] public IEnumerator MoonclawRendInterruptionThenOneHitAtContactRestoresTheBattle() => NewSkillCastsOnceAtContact("dark-moonclaw-rend", 6, true);
        [UnityTest] public IEnumerator OrbitfallBreakerInterruptionThenOneHitAtContactRestoresTheBattle() => NewSkillCastsOnceAtContact("psychic-orbitfall-breaker", 5, true);
        [UnityTest] public IEnumerator NightravenVolleyInterruptionThenOneHitAtContactRestoresTheBattle() => NewSkillCastsOnceAtContact("dark-nightraven-volley", 15, false);
        [UnityTest] public IEnumerator VenomglassDartInterruptionThenOneHitAtContactRestoresTheBattle() => NewSkillCastsOnceAtContact("poison-venomglass-dart", 5, false);
        [UnityTest] public IEnumerator VenomRuptureInterruptionThenOneHitAtContactRestoresTheBattle() => NewSkillCastsOnceAtContact("poison-venom-rupture", 8, true);
        [UnityTest] public IEnumerator AbyssalOrbInterruptionThenOneHitAtContactRestoresTheBattle()
        {
            var fixture = Fixture(BattleSkills.Find("dark-abyssal-orb"));
            yield return NewSkillCastsOnceAtContact("dark-abyssal-orb", 12, false, level: fixture.level, monsterId: fixture.monster);
        }

        [UnityTest] public IEnumerator AbyssalOrbReducedMotionKeepsOneHitAndRestoresTheBattle()
        {
            var fixture = Fixture(BattleSkills.Find("dark-abyssal-orb"));
            yield return NewSkillCastsOnceAtContact("dark-abyssal-orb", 12, false, true, fixture.level, fixture.monster);
        }

        [UnityTest] public IEnumerator AbyssalOrbLiveCastsRenderFromBothSides()
            => CaptureLiveSkillCasts(new[] { "dark-abyssal-orb" }, false, MapElement.Dark, true);

        [UnityTest] public IEnumerator GeodeEruptionReducedFormationRestoresAfterInterruptAndReplay()
            => TargetFormationCastsWithReducedPresentation("crystal-geode-eruption", 7, 3);

        [UnityTest] public IEnumerator ShatterBloomReducedFormationRestoresAfterInterruptAndReplay()
            => TargetFormationCastsWithReducedPresentation("glass-shatter-bloom", 6, 1);

        [UnityTest] public IEnumerator GridShearReducedFormationRestoresAfterInterruptAndReplay()
            => TargetFormationCastsWithReducedPresentation("tech-grid-shear", 6, 3);

        [UnityTest] public IEnumerator UndertowCollapseReducedFormationRestoresAfterInterruptAndReplay()
            => TargetFormationCastsWithReducedPresentation("water-undertow-collapse", 8, 1);

        [UnityTest] public IEnumerator WyrmcoilJudgmentReducedFormationRestoresAfterInterruptAndReplay()
            => TargetFormationCastsWithReducedPresentation("dragonic-wyrmcoil-judgment", 7, 3);

        [UnityTest] public IEnumerator AnnealCrackReducedFormationRestoresAfterInterruptAndReplay()
            => TargetFormationCastsWithReducedPresentation("metal-anneal-crack", 6, 1);

        [UnityTest] public IEnumerator HeartwoodCadenceReducedFormationRestoresAfterInterruptAndReplay()
            => TargetFormationCastsWithReducedPresentation(HeartwoodCadence, 8, 3);

        [UnityTest] public IEnumerator ClearvaultWardReducedFormationRestoresAfterInterruptAndReplay()
            => TargetFormationCastsWithReducedPresentation(ClearvaultWard, 3, 1);

        [UnityTest]
        public IEnumerator ClearvaultWardAppearsAtContactAndClearsAfterTwoAbsorbedHits()
        {
            var fixture = Fixture(BattleSkills.Find(ClearvaultWard));
            yield return OpenAuthoredSkillBattle(fixture.monster, ClearvaultWard, fixture.level);
            var screen = CurrentBattleScreen();
            var battle = screen.State;
            var player = SceneComponent<BattleCinematicPlayer>();
            var statuses = screen.GetComponent<SkillStatusController>();
            var presentation = player.Catalog.Find(ClearvaultWard);
            var reply = BattleSkills.Find("grass-leaf-dart");
            typeof(BattleState).GetField("_enemySkills", HitTimingMembers).SetValue(battle, new[] { reply });
            typeof(BattleState).GetField("_enemyUses", HitTimingMembers).SetValue(battle, new Dictionary<string, int> { { reply.Id, reply.MaxUses } });
            typeof(BattleState).GetProperty("EnemyIntentSkill", HitTimingMembers).SetValue(battle, reply);
            var enemy = NativeField<object>(battle, "_enemy");
            // Keep the enemy alive for two real responses and leave shield HP after the first one.
            enemy.GetType().GetField("Stats", HitTimingMembers).SetValue(enemy,
                new MonsterStats(10000, Mathf.Max(1, battle.PlayerDefence / 2), 20, 0));
            enemy.GetType().GetField("Hp", HitTimingMembers).SetValue(enemy, 10000);

            int slot = Enumerable.Range(0, battle.Skills.Count).Single(i => battle.Skills[i].Id == ClearvaultWard);
            int shield = battle.PlayerMaxHp * battle.Skills[slot].ShieldHpPercent / 100, hp = battle.PlayerHp;
            var move = FindButton("BattleMoveButton" + slot);
            yield return Click(move);
            float forming = Mathf.Lerp(presentation.ReleaseTime, presentation.ContactTime, .4f);
            yield return WaitFor(() => player.IsPlaying && player.NormalizedTime >= forming, "The vault forms before the protection applies.");
            Assert.That(player.HasImpacted, Is.False);
            Assert.That(statuses.Find(false, StatusKind.None), Is.Null);
            Assert.That(battle.PlayerShield, Is.Zero);
            Assert.That(battle.GetSkillUses(slot), Is.EqualTo(3));

            yield return WaitFor(() => player.IsPlaying && player.HasImpacted, "The shield should publish at the contact marker.");
            var ward = statuses.Find(false, StatusKind.None);
            Assert.That(ward, Is.Not.Null);
            Assert.That(ward.SourceSkillId, Is.EqualTo(ClearvaultWard));
            Assert.That(ward.RemainingHits, Is.EqualTo(2));
            Assert.That(ward.ShieldHp, Is.EqualTo(shield));
            Assert.That(statuses.Find(true, StatusKind.None), Is.Null);
            var orbit = AssertElementalShieldLayers(ward, FindImage("Player Back Art"), ClearvaultWard);
            float beforeAbsorption = NativeField<float>(orbit, "_hitAt");
            yield return WaitForBattleAction();
            Assert.That(battle.GetSkillUses(slot), Is.EqualTo(2));
            Assert.That(battle.LastPlayerHits, Is.Zero);
            Assert.That(battle.LastPlayerDamage, Is.Zero);
            Assert.That(battle.LastEnemyReflected, Is.Zero);
            Assert.That(battle.LastEnemyShieldAbsorbed, Is.GreaterThan(0).And.LessThan(shield));
            Assert.That(battle.PlayerHp, Is.EqualTo(hp));
            Assert.That(statuses.Find(false, StatusKind.None), Is.SameAs(ward));
            Assert.That(ward.RemainingHits, Is.EqualTo(1));
            Assert.That(ward.ShieldHp, Is.EqualTo(shield - battle.LastEnemyShieldAbsorbed));
            Assert.That(NativeField<float>(orbit, "_hitAt"), Is.GreaterThan(beforeAbsorption));

            screen.Fight();
            yield return WaitForBattleAction();
            Assert.That(battle.LastEnemyShieldAbsorbed, Is.GreaterThan(0));
            Assert.That(battle.LastEnemyReflected, Is.Zero);
            Assert.That(battle.PlayerHp, Is.EqualTo(hp));
            Assert.That(battle.PlayerShield, Is.Zero);
            Assert.That(battle.PlayerShieldHits, Is.Zero);
            Assert.That(statuses.Find(false, StatusKind.None), Is.Null);
            yield return WaitFor(() => !ward.gameObject.activeSelf, "The last absorbed hit clears the pooled vault artwork.");
            Assert.That(orbit.FrontRibbon.isActiveAndEnabled || orbit.RearRibbon.isActiveAndEnabled, Is.False);
            Assert.That(orbit.Voice.isPlaying, Is.False);
            Assert.That(battle.GetSkillUses(slot), Is.EqualTo(2));
        }

        private IEnumerator TargetFormationCastsWithReducedPresentation(string id, int maximumUses, int targetStage)
        {
            bool motion = AevarethUiPreferences.ReducedMotion, flash = AevarethUiPreferences.ReducedFlash;
            try
            {
                AevarethUiPreferences.ReducedMotion = true;
                AevarethUiPreferences.ReducedFlash = true;
                yield return NewSkillCastsOnceAtContact(id, maximumUses, false, reducedMotion: true, targetStage: targetStage);
            }
            finally
            {
                AevarethUiPreferences.ReducedMotion = motion;
                AevarethUiPreferences.ReducedFlash = flash;
            }
        }

        // The monster's idle breathing moves its scale by about one percent; anything more is a leftover cast offset.
        private static void AssertIdlePose(RectTransform caster, Vector3 scale, Quaternion rotation)
        {
            Assert.That((caster.localScale - scale).magnitude, Is.LessThan(.05f), "Scale restored.");
            Assert.That(Quaternion.Angle(caster.localRotation, rotation), Is.LessThan(1.5f), "Rotation restored.");
        }

        /// <summary>
        /// A live production battle: an interrupted cast spends nothing and restores every pose; a full cast commits exactly one
        /// turn (hp and uses change only from the contact marker on), the enemy does not move before it, and the caster's
        /// position, scale, rotation and opacity are exactly restored afterwards.
        /// </summary>
        private IEnumerator NewSkillCastsOnceAtContact(string id, int maximumUses, bool travels, bool reducedMotion = false, int level = 0,
            string monsterId = null, int targetStage = 0)
        {
            if (monsterId == null)
            {
                var fixture = Fixture(BattleSkills.Find(id));
                monsterId = fixture.monster;
                level = Mathf.Max(level, fixture.level);
            }
            if (targetStage == 0) yield return OpenAuthoredSkillBattle(monsterId, id, level);
            else
            {
                var map = RealmAdventureCatalog.Load().Worlds.Single(world => world.Element == BattleSkills.Find(id).Element);
                int opponentLevel = targetStage == 1
                    ? Enumerable.Range(1, MonsterGrowth.MaxLevel).Last(value => MonsterGrowth.EvolutionStageForLevel(value) == 1)
                    : Mathf.Max(level, 65);
                var opponent = map.EncounterPool.Where(candidate => candidate != null && candidate.Id != monsterId &&
                    !candidate.IsRetired && candidate.GetEvolutionStage(opponentLevel) == targetStage)
                    .OrderByDescending(candidate => MonsterStats.For(candidate, opponentLevel).MaxHp).First();
                yield return OpenAuthoredSkillBattle(monsterId, id, level, auditArena: map, auditOpponent: opponent,
                    auditOpponentLevel: opponentLevel);
            }
            var screen = CurrentBattleScreen(); var battle = screen.State;
            if (targetStage != 0) Assert.That(battle.EnemyStage, Is.EqualTo(targetStage));
            int slot = Enumerable.Range(0, battle.Skills.Count).Single(i => battle.Skills[i].Id == id);
            Assert.That(battle.Skills[slot].MaxUses, Is.EqualTo(maximumUses));
            Assert.That(battle.GetSkillUses(slot), Is.EqualTo(maximumUses), "A fresh battle starts with every use.");
            var player = SceneComponent<BattleCinematicPlayer>();
            player.ReducedMotion = reducedMotion;
            var presentation = player.Catalog.Find(id);
            float contact = presentation.ContactTime;
            var arena = NativeField<RectTransform>(player, "_arena");
            var casterImage = FindImage("Player Back Art"); var caster = casterImage.rectTransform;
            var targetImage = FindImage("Enemy Front Art"); var target = targetImage.rectTransform;
            Vector2 origin = caster.anchoredPosition, targetOrigin = target.anchoredPosition, cameraOrigin = arena.anchoredPosition;
            Vector3 casterScale = caster.localScale, cameraScale = arena.localScale;
            Quaternion casterRotation = caster.localRotation; Color casterColor = casterImage.color;
            int turn = battle.TurnNumber, uses = battle.GetSkillUses(slot), hp = battle.EnemyHp;

            // Interrupted before the contact marker: nothing is spent and every pose is back at once.
            var move = FindButton("BattleMoveButton" + slot);
            BattleSkillPresentation interruptedFormation = null;
            if (targetStage == 0)
            {
                yield return Click(move);
                yield return new WaitForSecondsRealtime(.65f);
            }
            else
            {
                move.onClick.Invoke();
                yield return WaitFor(() => player.IsPlaying && player.NormalizedTime >= presentation.ReleaseTime,
                    "The cast must reach release before interruption.");
                Assert.That(player.NormalizedTime, Is.LessThan(contact));
                Assert.That(player.HasImpacted, Is.False);
                interruptedFormation = NativeField<BattleSkillPresentation>(player, "_active");
                bool casterFormation = battle.Skills[slot].Kind == SkillKind.Shield;
                var layout = casterImage.GetComponentInParent<BattleStageLayout>();
                Vector2 from = casterFormation ? layout.HitPoint(casterImage) : layout.CastPoint(casterImage);
                Vector2 to = casterFormation ? from : layout.HitPoint(targetImage);
                float forming = Mathf.Lerp(presentation.ReleaseTime, contact, .28f);
                // Sample the released artwork without relying on an Editor frame landing between the two markers.
                interruptedFormation.Sample(from, to, forming, reducedMotion, false,
                    layout.GroundPoint(casterFormation ? casterImage : targetImage));
                Assert.That(interruptedFormation.AuthoredSequence.Sprites.Any(track => track.Image != null && track.Image.enabled &&
                    track.Image.color.a > .03f &&
                    (casterFormation ? track.Anchor == SkillAuthoredSequence.Anchor.Caster :
                        track.Anchor is SkillAuthoredSequence.Anchor.Target or SkillAuthoredSequence.Anchor.TargetGround)), Is.True);
            }
            Assert.That(player.IsPlaying, Is.True);
            Assert.That(battle.TurnNumber, Is.EqualTo(turn)); Assert.That(battle.GetSkillUses(slot), Is.EqualTo(uses)); Assert.That(battle.EnemyHp, Is.EqualTo(hp));
            screen.enabled = false; yield return null; screen.enabled = true; yield return null;
            Assert.That(player.IsPlaying, Is.False);
            Assert.That(caster.anchoredPosition, Is.EqualTo(origin)); AssertIdlePose(caster, casterScale, casterRotation);
            Assert.That(casterImage.color, Is.EqualTo(casterColor), "Opacity restored after an interruption.");
            Assert.That(arena.anchoredPosition, Is.EqualTo(cameraOrigin)); Assert.That(arena.localScale, Is.EqualTo(cameraScale));
            foreach (var sequence in arena.GetComponentsInChildren<SkillAuthoredSequence>(true))
                Assert.That(sequence.Sprites.All(track => track.Image == null || !track.Image.enabled), Is.True, "No effect sprite is left on screen.");
            if (interruptedFormation != null) AssertFormationCleared(interruptedFormation);

            // The painted bodies set the safe horizontal run-up. The saved motion curve sets the contact pose.
            float facing = Mathf.Sign(targetOrigin.x - origin.x);
            float expectedContactAdvance = 0f;
            if (travels)
            {
                var stage = casterImage.GetComponentInParent<BattleStageLayout>();
                Assert.That(stage, Is.Not.Null);
                Assert.That(presentation.AuthoredSequence, Is.Not.Null);
                expectedContactAdvance = facing * stage.DirectStrikeDisplacement(casterImage, targetImage).x *
                    presentation.AuthoredSequence.CasterAdvance.Evaluate(contact);
                Assert.That(expectedContactAdvance, Is.GreaterThan(12f), "This live pairing has room for a visible approach.");
            }

            // A full cast: one committed turn, no effects before contact, enemy still until then, everything restored.
            yield return Click(move);
            if (interruptedFormation != null)
                Assert.That(NativeField<BattleSkillPresentation>(player, "_active"), Is.SameAs(interruptedFormation),
                    "The replay uses the same pooled formation.");
            float? contactAdvance = null;
            float maxToward = 0; int commits = 0, previous = turn; float firstChange = -1;
            double deadline = Time.realtimeSinceStartupAsDouble + 12;
            while (player.IsPlaying && Time.realtimeSinceStartupAsDouble < deadline)
            {
                float t = player.NormalizedTime;
                if (reducedMotion)
                {
                    Assert.That(arena.anchoredPosition, Is.EqualTo(cameraOrigin));
                    Assert.That(arena.localScale, Is.EqualTo(cameraScale));
                    Assert.That(caster.anchoredPosition, Is.EqualTo(origin));
                    Assert.That(target.anchoredPosition, Is.EqualTo(targetOrigin));
                }
                if (battle.TurnNumber == turn && t < contact)
                {
                    Assert.That(battle.EnemyHp, Is.EqualTo(hp), "No damage before the contact marker, t=" + t);
                    Assert.That(battle.GetSkillUses(slot), Is.EqualTo(uses));
                    Assert.That(target.anchoredPosition, Is.EqualTo(targetOrigin), "The waiting monster does not move before the hit, t=" + t);
                }
                if (battle.TurnNumber != previous) { commits++; previous = battle.TurnNumber; if (firstChange < 0) firstChange = t; }
                if (travels && !contactAdvance.HasValue && player.HasImpacted)
                    contactAdvance = facing * (caster.anchoredPosition.x - origin.x);
                // The opponent's reply (after the commit) also plays on this clock and may move this monster as its target.
                if (battle.TurnNumber == turn) maxToward = Mathf.Max(maxToward, Vector2.Dot(caster.anchoredPosition - origin, (targetOrigin - origin).normalized));
                yield return null;
            }
            yield return WaitForBattleAction();
            Assert.That(commits, Is.EqualTo(1), "All resolved contacts belong to the same turn.");
            if (travels)
            {
                Assert.That(contactAdvance, Is.Not.Null, "The player's contact pose was sampled.");
                Assert.That(contactAdvance.Value, Is.EqualTo(expectedContactAdvance).Within(8f),
                    "At contact the caster has reached its authored advance for these painted bodies.");
            }
            else Assert.That(maxToward, Is.LessThan(60f), "A stationary cast allows only a local hop or recoil.");
            Assert.That(battle.GetSkillUses(slot), Is.EqualTo(uses - 1), "Exactly one use is spent.");
            var skill = battle.Skills[slot];
            if (skill.DealsDamage) Assert.That(battle.LastPlayerDamage, Is.GreaterThan(0));
            else Assert.That(battle.LastPlayerDamage, Is.Zero, "Support effects cannot deal decorative damage.");
            if (SkillStatusPresentation.Supports(skill))
            {
                bool enemy = skill.Kind == SkillKind.Debuff;
                var kind = skill.Kind == SkillKind.Shield ? StatusKind.None : skill.Status;
                var indicator = screen.GetComponent<SkillStatusController>().Find(enemy, kind);
                int hits = kind == StatusKind.None ? battle.PlayerShieldHits : battle.GetStatusHits(enemy, kind);
                int turns = kind == StatusKind.None ? battle.PlayerShieldTurns : battle.GetStatusTurns(enemy, kind);
                bool recipientAlive = (enemy ? battle.EnemyHp : battle.PlayerHp) > 0;
                bool persists = !battle.IsOver && recipientAlive && (hits > 0 || turns > 0) &&
                    (kind != StatusKind.None || battle.PlayerShield > 0);
                if (persists)
                {
                    Assert.That(indicator, Is.Not.Null, "A surviving effect remains visible on its actual recipient.");
                    Assert.That(indicator.SourceSkillId, Is.EqualTo(id));
                    Assert.That(indicator.RemainingHits, Is.EqualTo(hits));
                }
                else Assert.That(indicator, Is.Null, "A resisted, spent, expired or completed effect leaves no persistent indicator.");
            }
            Assert.That(firstChange, Is.GreaterThanOrEqualTo(contact - .02f), "The hit commits at the contact marker.");
            Assert.That(caster.anchoredPosition, Is.EqualTo(origin)); AssertIdlePose(caster, casterScale, casterRotation);
            Assert.That(casterImage.color, Is.EqualTo(casterColor), "Opacity restored.");
            Assert.That(target.anchoredPosition, Is.EqualTo(targetOrigin));
            Assert.That(arena.anchoredPosition, Is.EqualTo(cameraOrigin)); Assert.That(arena.localScale, Is.EqualTo(cameraScale));
            Assert.That(player.IsPlaying, Is.False);
            foreach (var track in arena.GetComponentsInChildren<SkillAuthoredSequence>(true).SelectMany(s => s.Particles.Concat(s.ImpactParticles)))
                Assert.That(track.System.particleCount, Is.Zero, "Particles are cleaned up.");
            if (interruptedFormation != null) AssertFormationCleared(interruptedFormation);
        }

        private static void AssertFormationCleared(BattleSkillPresentation instance)
        {
            Assert.That(instance.gameObject.activeSelf, Is.False);
            var score = instance.AuthoredSequence;
            Assert.That(score.Sprites.All(track => track.Image == null || !track.Image.enabled), Is.True);
            Assert.That(score.Particles.Concat(score.ImpactParticles).All(track => track.System == null || track.System.particleCount == 0), Is.True);
        }
    }
}
