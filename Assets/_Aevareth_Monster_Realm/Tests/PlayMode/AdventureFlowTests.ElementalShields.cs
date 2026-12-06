#if UNITY_EDITOR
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
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
        private static IEnumerable<string> ElementalShieldAuditIds()
        {
            string[] selection = (Environment.GetEnvironmentVariable("AEVARETH_ELEMENTAL_SHIELD_ELEMENT") ?? string.Empty)
                .Split(',').Select(value => value.Trim()).Where(value => value.Length > 0).ToArray();
            var shields = BattleSkills.All.Where(skill => skill.Kind == SkillKind.Shield).ToArray();
            foreach (string value in selection)
                if (!shields.Any(skill => MatchesShieldSelection(skill, value)))
                    throw new ArgumentException("Unknown Shield element or skill ID: " + value);
            return shields.Where(skill => selection.Length == 0 || selection.Any(value => MatchesShieldSelection(skill, value)))
                .Select(skill => skill.Id);
        }

        private static bool MatchesShieldSelection(BattleSkill skill, string value) =>
            string.Equals(skill.Element.ToString(), value, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(skill.Id, value, StringComparison.OrdinalIgnoreCase);

        [UnityTest]
        public IEnumerator ElementalShieldOpensOnThePlayerAndHandlesRealAbsorption([ValueSource(nameof(ElementalShieldAuditIds))] string id)
            => AuditElementalShieldBattle(id, enemyCaster: false);

        [UnityTest]
        public IEnumerator ElementalShieldUsesTheEnemyRenderLayersAndCleansUp([ValueSource(nameof(ElementalShieldAuditIds))] string id)
            => AuditElementalShieldBattle(id, enemyCaster: true);

        [UnityTest]
        public IEnumerator ElementalShieldRefitReplacesAtContactAndInterruptClearsTheShell()
        {
            const string firstId = "glass-mirror-petals", replacementId = "glass-clearvault-ward";
            var first = BattleSkills.Find(firstId);
            var replacement = BattleSkills.Find(replacementId);
            var caster = AuditLearner(replacement);
            var arena = RealmAdventureCatalog.Load().Worlds.Single(map => map.Element == replacement.Element);
            var opponent = arena.EncounterPool.First(monster => monster != null && monster != caster && !monster.IsRetired);
            int level = Mathf.Max(SkillLearning.UnlockLevel(caster, first), SkillLearning.UnlockLevel(caster, replacement));
            yield return OpenAuthoredSkillBattle(caster.Id, firstId, level, additionalSkills: new[] { replacementId },
                auditArena: arena, auditOpponent: opponent, auditOpponentLevel: 20);

            var screen = CurrentBattleScreen();
            var battle = screen.State;
            var statuses = screen.GetComponent<SkillStatusController>();
            var cinematic = SceneComponent<BattleCinematicPlayer>();
            var actor = FindImage("Player Back Art");
            var slots = Enumerable.Range(0, battle.Skills.Count).ToDictionary(index => battle.Skills[index].Id);
            SetShieldFixtureEnemyMove(battle, BattleSkills.Find("grass-root-aegis"));
            Assert.That(cinematic.ReducedMotion, Is.False);

            yield return Click(FindButton("BattleMoveButton" + slots[firstId]));
            yield return WaitForBattleAction();
            var firstView = statuses.Find(false, StatusKind.None);
            var firstStyle = AssertElementalShieldLayers(firstView, actor, firstId).FrontRibbon.Style;
            Assert.That(firstView.Indicators.UnitSprite, Is.SameAs(firstStyle.IndicatorSprite));

            yield return Click(FindButton("BattleMoveButton" + slots[replacementId]));
            yield return WaitFor(() => (firstView != null && firstView.IsReplacing) || cinematic.HasImpacted,
                "The older shield must fade before the refit.");
            Assert.That(firstView != null && firstView.IsReplacing, Is.True);
            Assert.That(cinematic.HasImpacted, Is.False);
            Assert.That(statuses.Find(false, StatusKind.None), Is.SameAs(firstView));
            Assert.That(firstView.Indicators.UnitSprite, Is.SameAs(firstStyle.IndicatorSprite));
            yield return WaitFor(() => statuses.Find(false, StatusKind.None)?.SourceSkillId == replacementId,
                "The replacement must install at the confirmed cast marker.");
            Assert.That(cinematic.HasImpacted, Is.True);
            Assert.That(firstView == null || !firstView.gameObject.activeSelf, Is.True, "The two shield views must never overlap.");
            var replacementView = statuses.Find(false, StatusKind.None);
            var replacementAura = AssertElementalShieldLayers(replacementView, actor, replacementId);
            var replacementStyle = replacementAura.FrontRibbon.Style;
            Assert.That(replacementStyle, Is.Not.SameAs(firstStyle));
            Assert.That(replacementView.Indicators.UnitSprite, Is.SameAs(replacementStyle.IndicatorSprite));
            Assert.That(replacementStyle.IndicatorSprite, Is.Not.SameAs(firstStyle.IndicatorSprite));
            int replacementHp = battle.PlayerMaxHp * replacement.ShieldHpPercent / 100;
            Assert.That(battle.StatusAfterPlayerAction(false).Shield, Is.EqualTo(replacementHp));
            Assert.That(replacementView.ShieldHp, Is.EqualTo(replacementHp));
            yield return WaitForBattleAction();
            Assert.That(battle.PlayerShield, Is.EqualTo(replacementHp - battle.LastEnemyShieldAbsorbed));

            int uses = battle.GetSkillUses(slots[firstId]), turn = battle.TurnNumber;
            yield return Click(FindButton("BattleMoveButton" + slots[firstId]));
            yield return WaitFor(() => cinematic.IsPlaying && cinematic.NormalizedTime >= cinematic.Catalog.Find(firstId).ReleaseTime,
                "Interrupt the returning skill before its contact.");
            Assert.That(cinematic.HasImpacted, Is.False);
            screen.enabled = false;
            yield return null;
            Assert.That(statuses.ActiveCount, Is.Zero);
            AssertWaterShieldHidden(replacementAura);
            Assert.That(battle.GetSkillUses(slots[firstId]), Is.EqualTo(uses));
            Assert.That(battle.TurnNumber, Is.EqualTo(turn));
        }

        [UnityTest]
        public IEnumerator ElementalShieldRestoresFromTheCheckpointAndFollowsItsFighter()
        {
            var skill = BattleSkills.Find(WaterShieldSkill);
            var caster = AuditLearner(skill);
            yield return OpenAuthoredSkillBattle(caster.Id, skill.Id, 100, withCompanion: true, battleSeed: 31);
            var screen = CurrentBattleScreen();
            var battle = screen.State;
            int slot = Enumerable.Range(0, battle.Skills.Count).Single(i => battle.Skills[i].Id == skill.Id);
            yield return Click(FindButton("BattleMoveButton" + slot));
            yield return WaitForBattleAction();
            int capacity = battle.PlayerShield, hits = battle.PlayerShieldHits;
            Assert.That(capacity, Is.Positive);
            Assert.That(hits, Is.Positive);

            string saved = File.ReadAllText(WorldPath);
            var reopened = new WorldSession(WorldPath);
            var monsters = NativeField<MonsterDefinition[]>(screen, "_monsters");
            var app = AppRoot.Instance;
            Assert.That(reopened.TryResumeItemBattle(new[] { screen.MusicEncounter.Map }, monsters, app.Profile.StarterId),
                Is.True, reopened.LastError);
            typeof(AppRoot).GetField("_world", HitTimingMembers).SetValue(app, reopened);
            yield return LoadScene(BattlePath);
            screen = CurrentBattleScreen();
            var statuses = screen.GetComponent<SkillStatusController>();
            var actor = FindImage("Player Back Art");
            Assert.That(screen.State, Is.Not.SameAs(battle));
            var view = statuses.Find(false, StatusKind.None);
            var aura = AssertElementalShieldLayers(view, actor, skill.Id);
            Assert.That(view.ShieldHp, Is.EqualTo(capacity));
            Assert.That(view.RemainingHits, Is.EqualTo(hits));
            Assert.That(screen.State.GetSkillUses(slot), Is.EqualTo(battle.GetSkillUses(slot)));
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(saved));

            yield return Click(FindButton("BattleSwitchButton"));
            yield return Click(FindButton("Party Slot 2"));
            yield return WaitForBattleAction();
            Assert.That(screen.State.PlayerMonster.Id, Is.Not.EqualTo(caster.Id));
            Assert.That(statuses.Find(false, StatusKind.None), Is.Null);
            AssertWaterShieldHidden(aura);

            yield return Click(FindButton("BattleSwitchButton"));
            yield return Click(FindButton("Party Slot 1"));
            yield return WaitForBattleAction();
            Assert.That(screen.State.PlayerMonster.Id, Is.EqualTo(caster.Id));
            view = statuses.Find(false, StatusKind.None);
            aura = AssertElementalShieldLayers(view, actor, skill.Id);
            Assert.That(view.ShieldHp, Is.EqualTo(screen.State.PlayerShield));

            yield return ConfirmBattleRetreat();
            yield return WaitForBattleAction();
            Assert.That(statuses.ActiveCount, Is.Zero);
            AssertWaterShieldHidden(aura);
        }

        private IEnumerator AuditElementalShieldBattle(string id, bool enemyCaster)
        {
            var skill = BattleSkills.Find(id);
            var learner = AuditLearner(skill);
            var openingAttack = BattleSkills.Find("grass-leaf-dart");
            var arena = RealmAdventureCatalog.Load().Worlds.Single(map => map.Element == skill.Element);
            int unlock = SkillLearning.UnlockLevel(learner, skill);
            var lead = enemyCaster ? AuditLearner(openingAttack) : learner;
            var opponent = enemyCaster ? learner : arena.EncounterPool.First(monster => monster != null && monster != lead && !monster.IsRetired);
            // Use the first legal player form and the fully evolved opposing caster to exercise both projection scales.
            yield return OpenAuthoredSkillBattle(lead.Id, enemyCaster ? openingAttack.Id : id, enemyCaster ? 100 : unlock,
                auditArena: arena, auditOpponent: opponent, auditOpponentLevel: enemyCaster ? 100 : 20);

            var screen = CurrentBattleScreen();
            var battle = screen.State;
            var cinematic = SceneComponent<BattleCinematicPlayer>();
            var presentation = cinematic.Catalog.Find(id);
            var statuses = screen.GetComponent<SkillStatusController>();
            var actor = FindImage(enemyCaster ? "Enemy Front Art" : "Player Back Art");
            SetBuffIndicatorFixtureDamage(battle, false);
            // A shield reply keeps the tested player protection fresh, including one-hit shields.
            SetShieldFixtureEnemyMove(battle, enemyCaster ? skill : BattleSkills.Find("grass-root-aegis"));
            int slot = Enumerable.Range(0, battle.Skills.Count).Single(i => battle.Skills[i].Id == (enemyCaster ? openingAttack.Id : id));
            int uses = battle.GetSkillUses(slot);
            int maxHp = enemyCaster ? battle.EnemyMaxHp : battle.PlayerMaxHp;
            int shieldHp = maxHp * skill.ShieldHpPercent / 100;
            string evidence = Environment.GetEnvironmentVariable("AEVARETH_ELEMENTAL_SHIELD_CAPTURE_DIR");
            string side = enemyCaster ? "enemy" : "player";
            string relative = Path.Combine(id, side);
            using var proof = string.IsNullOrWhiteSpace(evidence) ? null :
                new ElementalShieldPortraitCapture(cinematic, Path.Combine(evidence, relative), id);
            if (proof != null)
            {
                proof.UsePortrait();
                yield return null;
                proof.RefreshLayout();
            }

            yield return Click(FindButton("BattleMoveButton" + slot));
            yield return WaitFor(() => cinematic.IsPlaying && NativeField<Image>(cinematic, "_caster") == actor &&
                    cinematic.NormalizedTime >= Mathf.Lerp(presentation.PreparationTime, presentation.ReleaseTime, .65f),
                id + " must gather from its shield owner before contact.");
            Assert.That(cinematic.HasImpacted, Is.False);
            Assert.That(statuses.Find(enemyCaster, StatusKind.None), Is.Null,
                "The persistent orbit must wait for the confirmed activation marker.");
            proof?.Capture("gather");

            yield return WaitFor(() => cinematic.HasImpacted && statuses.Find(enemyCaster, StatusKind.None) != null,
                id + " must install its shield at contact.");
            statuses.Sample(Time.unscaledTime, false, false);
            var view = statuses.Find(enemyCaster, StatusKind.None);
            var aura = AssertElementalShieldLayers(view, actor, id);
            var style = aura.FrontRibbon.Style;
            Assert.That(style.Element, Is.EqualTo(skill.Element));
            var indicators = view.Indicators;
            Assert.That(indicators, Is.Not.Null, "The active Shield is bound to its owner's HP panel.");
            Assert.That(style.IndicatorSprite, Is.Not.Null, id);
            Assert.That(indicators.UnitSprite, Is.SameAs(style.IndicatorSprite), id);
            var visibleMarks = indicators.GetComponentsInChildren<Image>().Where(image => image.enabled).ToArray();
            Assert.That(visibleMarks, Has.Length.EqualTo(indicators.VisibleCount), id);
            Assert.That(visibleMarks.All(image => image.sprite == style.IndicatorSprite), Is.True, id);
            var castTextures = presentation.AuthoredSequence.Sprites
                .Where(track => !track.Suppressed && track.Image != null)
                .SelectMany(track => track.Frames).Select(frame => frame.texture).Distinct().ToArray();
            if (skill.UltimateOf == null)
                Assert.That(castTextures, Is.EqualTo(new[] { style.Master }));
            else
            {
                Assert.That(castTextures, Has.Length.EqualTo(1));
                Assert.That(castTextures[0], Is.Not.SameAs(style.Master), "The individual animated cast has its own atlas.");
            }
            Assert.That(view.ShieldHp, Is.EqualTo(shieldHp));
            Assert.That(view.RemainingHits, Is.EqualTo(skill.DurationHits));
            Assert.That(statuses.Find(!enemyCaster, StatusKind.None), Is.Null);
            proof?.Capture("activation");

            yield return WaitForBattleAction();
            Assert.That(battle.GetSkillUses(slot), Is.EqualTo(uses - 1));
            Assert.That(enemyCaster ? battle.LastEnemySkill : battle.LastPlayerSkill, Is.SameAs(skill));
            Assert.That(enemyCaster ? battle.LastEnemyDamage : battle.LastPlayerDamage, Is.Zero);
            Assert.That(statuses.Find(enemyCaster, StatusKind.None)?.IsShield, Is.True);
            yield return new WaitForSecondsRealtime(style.GatherSeconds + .05f);
            AssertShieldOrbitMotion(statuses, aura, reduced: false);
            AssertShieldOrbitMotion(statuses, aura, reduced: true);
            RecordElementalShieldComplexity(aura, style.Period, id, side);
            statuses.Sample(Time.unscaledTime, false, false);
            yield return CaptureElementalShieldOrbit(cinematic, statuses, aura, evidence, relative, 16, style.Period / 16f, reduced: false);

            // Keep the authored matchup and form. Low offence makes the incoming hit harmless enough to isolate the shield rules.
            var attackingFighter = NativeField<object>(battle, enemyCaster ? "_player" : "_enemy");
            int attackerMaxHp = enemyCaster ? battle.PlayerMaxHp : battle.EnemyMaxHp;
            int attackerDefence = enemyCaster ? battle.PlayerDefence : battle.EnemyDefence;
            attackingFighter.GetType().GetField("Stats", HitTimingMembers).SetValue(attackingFighter,
                new MonsterStats(attackerMaxHp, 1, attackerDefence, 0f));
            SetShieldFixtureEnemyMove(battle, BattleSkills.Find("grass-leaf-dart"));
            int reflectionPercent = skill.Effects?.ReflectPercent ?? 0;
            float beforeHit = NativeField<float>(aura, "_hitAt");
            screen.Fight();
            yield return WaitFor(() => NativeField<float>(aura, "_hitAt") > beforeHit, id + " must react at the real shield contact.");
            Assert.That(NativeField<bool>(aura, "_shieldReflected"), Is.EqualTo(reflectionPercent != 0));
            if (proof != null)
            {
                statuses.Sample(Time.unscaledTime, false, false);
                proof.Capture(reflectionPercent == 0 ? "absorption" : "reflection");
            }
            if (skill.DurationHits == 1)
                yield return CaptureElementalShieldExit(proof, statuses, view, id);
            yield return WaitForBattleAction();
            int absorbed = enemyCaster ? battle.LastPlayerShieldAbsorbed : battle.LastEnemyShieldAbsorbed;
            int reflected = enemyCaster ? battle.LastPlayerReflected : battle.LastEnemyReflected;
            Assert.That(absorbed, Is.InRange(1, shieldHp));
            Assert.That(reflected, Is.EqualTo(reflectionPercent == 0 ? 0 : Mathf.Max(1, absorbed * reflectionPercent / 100)));

            if (shieldHp > absorbed && skill.DurationHits > 1)
            {
                Assert.That(statuses.Find(enemyCaster, StatusKind.None), Is.SameAs(view));
                Assert.That(view.ShieldHp, Is.EqualTo(shieldHp - absorbed));
                Assert.That(view.RemainingHits, Is.EqualTo(skill.DurationHits - 1));
                if (!enemyCaster)
                {
                    // Leave one point of capacity so the next actual hit breaks the shell without staging extra turns.
                    var defender = NativeField<object>(battle, "_player");
                    defender.GetType().GetField("Shield", HitTimingMembers).SetValue(defender, 1);
                    screen.Fight();
                    yield return CaptureElementalShieldExit(proof, statuses, view, id);
                    yield return WaitForBattleAction();
                    Assert.That(battle.LastEnemyShieldAbsorbed, Is.EqualTo(1));
                    Assert.That(battle.PlayerShield, Is.Zero);
                    Assert.That(statuses.Find(false, StatusKind.None), Is.Null);
                    yield return WaitFor(() => !view.gameObject.activeSelf, id + " must release the broken shield view.");
                }
            }
            else
            {
                Assert.That(statuses.Find(enemyCaster, StatusKind.None), Is.Null);
                yield return WaitFor(() => !view.gameObject.activeSelf, id + " must release the exhausted shield view.");
            }

            TestContext.WriteLine($"ELEMENTAL_SHIELD {id} {side} stage={(enemyCaster ? battle.EnemyStage : battle.PlayerStage)} " +
                $"capacity={shieldHp} hits={skill.DurationHits} absorbed={absorbed} reflected={reflected}");
            screen.enabled = false;
            yield return null;
            Assert.That(statuses.ActiveCount, Is.Zero);
            AssertWaterShieldHidden(aura);
        }

        private static IEnumerator CaptureElementalShieldExit(ElementalShieldPortraitCapture proof, SkillStatusController statuses,
            SkillStatusPresentation view, string id)
        {
            if (proof == null) yield break;
            yield return WaitFor(() => view.Aura.IsExiting || !view.gameObject.activeSelf, id + " must end its shield.");
            if (!view.gameObject.activeSelf) yield break;
            statuses.Sample(Time.unscaledTime, false, false);
            proof.Capture("expiration");
        }

        private static void RecordElementalShieldComplexity(SkillAuraPresentation aura, float period, string id, string side)
        {
            float start = Time.unscaledTime;
            int peakVertices = 0, peakTriangles = 0;
            const int samples = 8;
            for (int frame = 0; frame < samples; frame++)
            {
                aura.Sample(start + frame * period / samples, false, false);
                Canvas.ForceUpdateCanvases();
                var front = aura.FrontRibbon.canvasRenderer.GetMesh();
                var rear = aura.RearRibbon.canvasRenderer.GetMesh();
                Assert.That(front, Is.Not.Null);
                Assert.That(rear, Is.Not.Null);
                peakVertices = Mathf.Max(peakVertices, front.vertexCount + rear.vertexCount);
                peakTriangles = Mathf.Max(peakTriangles, (int)(front.GetIndexCount(0) + rear.GetIndexCount(0)) / 3);
            }
            int faces = BattleSkills.Find(id).UltimateOf == null ? 3 : 4;
            Assert.That(peakVertices, Is.EqualTo(faces * 4), "The two depth layers partition the shield faces.");
            Assert.That(peakTriangles, Is.EqualTo(faces * 2));
            TestContext.WriteLine($"ELEMENTAL_SHIELD_GEOMETRY {id} {side} samples={samples} " +
                $"peakCombinedVertices={peakVertices} peakCombinedTriangles={peakTriangles} depthCanvases=2 sharedTextures=1");
        }

        private sealed class ElementalShieldPortraitCapture : IDisposable
        {
            private const int Width = 360, Height = 640;
            private readonly Canvas _canvas;
            private readonly Camera _camera;
            private readonly CanvasScaler _scaler;
            private readonly RenderTexture _target, _oldTarget, _oldActive;
            private readonly Texture2D _pixels;
            private readonly Rect _oldViewport;
            private readonly float _oldAspect, _oldScale;
            private readonly bool _oldScaler;
            private readonly string _folder, _id;

            public ElementalShieldPortraitCapture(BattleCinematicPlayer cinematic, string folder, string id)
            {
                Assert.That(JourneySavePaths.IsTestSession, Is.True);
                Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null));
                _folder = Path.GetFullPath(folder);
                Assert.That((_folder + Path.DirectorySeparatorChar).StartsWith(Path.GetFullPath(Application.dataPath) +
                    Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), Is.False);
                Directory.CreateDirectory(_folder);
                _id = id;
                _canvas = cinematic.GetComponentInParent<Canvas>().rootCanvas;
                _camera = _canvas.worldCamera;
                _scaler = _canvas.GetComponent<CanvasScaler>();
                _oldTarget = _camera.targetTexture;
                _oldActive = RenderTexture.active;
                _oldViewport = _camera.rect;
                _oldAspect = _camera.aspect;
                _oldScale = _canvas.scaleFactor;
                _oldScaler = _scaler.enabled;
                _target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            }

            public void UsePortrait()
            {
                Assert.That(_target.Create(), Is.True);
                _camera.targetTexture = _target;
                _camera.rect = new Rect(0f, 0f, 1f, 1f);
                _camera.aspect = (float)Width / Height;
                _scaler.enabled = false;
                _canvas.scaleFactor = Mathf.Sqrt(Width / _scaler.referenceResolution.x * Height / _scaler.referenceResolution.y);
            }

            public void RefreshLayout()
            {
                Canvas.ForceUpdateCanvases();
                _canvas.GetComponent<PortraitFrame>()?.ApplyLayout();
                _canvas.GetComponent<BattleStageLayout>().ApplyResponsiveLayout();
                Canvas.ForceUpdateCanvases();
            }

            public void Capture(string phase)
            {
                CaptureBattleParticles(_camera, _target, _pixels);
                File.WriteAllBytes(Path.Combine(_folder, _id + "-" + phase + ".png"), _pixels.EncodeToPNG());
            }

            public void Dispose()
            {
                _camera.targetTexture = _oldTarget;
                _camera.rect = _oldViewport;
                _camera.aspect = _oldAspect;
                RenderTexture.active = _oldActive;
                _scaler.enabled = _oldScaler;
                _canvas.scaleFactor = _oldScale;
                RefreshLayout();
                UnityEngine.Object.Destroy(_pixels);
                _target.Release();
                UnityEngine.Object.Destroy(_target);
            }
        }
    }
}
#endif
