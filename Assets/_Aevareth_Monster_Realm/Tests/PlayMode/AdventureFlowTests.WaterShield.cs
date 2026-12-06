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
        private const string WaterShieldSkill = "water-mirrorpool-shield";
        private static IEnumerable<bool> WaterShieldMotionSettings() => new[] { false, true };

        [UnityTest]
        public IEnumerator WaterShieldOrbitOpensAtContactFollowsThePlayerAndReleasesOnBreak()
        {
            var skill = BattleSkills.Find(WaterShieldSkill);
            var lead = AuditLearner(skill);
            var arena = RealmAdventureCatalog.Load().Worlds.Single(map => map.Element == MapElement.Water);
            var opponent = arena.EncounterPool.First(monster => monster != null && monster != lead && !monster.IsRetired);
            yield return OpenAuthoredSkillBattle(lead.Id, skill.Id, SkillLearning.UnlockLevel(lead, skill),
                auditArena: arena, auditOpponent: opponent);

            var screen = CurrentBattleScreen();
            var battle = screen.State;
            var cinematic = SceneComponent<BattleCinematicPlayer>();
            var statuses = screen.GetComponent<SkillStatusController>();
            var actor = FindImage("Player Back Art");
            var prefab = cinematic.Catalog.Find(skill.Id);
            int slot = Enumerable.Range(0, battle.Skills.Count).Single(i => battle.Skills[i].Id == skill.Id);
            int startingUses = battle.GetSkillUses(slot), startingTurn = battle.TurnNumber;
            int shieldHp = battle.PlayerMaxHp * skill.ShieldHpPercent / 100;

            // An ordinary authored attack will chip the shield without immediately exhausting it.
            SetShieldFixtureEnemyMove(battle, BattleSkills.Find("grass-leaf-dart"));
            var enemy = NativeField<object>(battle, "_enemy");
            enemy.GetType().GetField("Stats", HitTimingMembers).SetValue(enemy,
                new MonsterStats(10000, Mathf.Max(1, battle.PlayerDefence / 2), 20, 0));
            enemy.GetType().GetField("Hp", HitTimingMembers).SetValue(enemy, 10000);

            var move = FindButton("BattleMoveButton" + slot);
            yield return Click(move);
            yield return WaitFor(() => cinematic.IsPlaying && cinematic.NormalizedTime >= prefab.ReleaseTime,
                "The Water Shield cast should reach its release before the contact marker.");
            Assert.That(cinematic.HasImpacted, Is.False);
            Assert.That(statuses.Find(false, StatusKind.None), Is.Null);
            screen.enabled = false;
            yield return null;
            Assert.That(statuses.ActiveCount, Is.Zero);
            Assert.That(battle.GetSkillUses(slot), Is.EqualTo(startingUses));
            Assert.That(battle.TurnNumber, Is.EqualTo(startingTurn));
            screen.enabled = true;
            yield return null;

            yield return Click(move);
            yield return WaitFor(() => cinematic.IsPlaying && cinematic.HasImpacted,
                "Mirrorpool Shield should open on the confirmed player contact.");
            statuses.Sample(Time.unscaledTime, false, false);
            var view = statuses.Find(false, StatusKind.None);
            var aura = AssertElementalShieldLayers(view, actor, WaterShieldSkill);
            Assert.That(view.RemainingHits, Is.EqualTo(skill.DurationHits));
            Assert.That(view.ShieldHp, Is.EqualTo(shieldHp));
            Assert.That(statuses.Find(true, StatusKind.None), Is.Null);

            yield return WaitForBattleAction();
            Assert.That(battle.LastPlayerDamage, Is.Zero);
            Assert.That(battle.GetSkillUses(slot), Is.EqualTo(startingUses - 1));
            Assert.That(battle.LastEnemyShieldAbsorbed, Is.GreaterThan(0).And.LessThan(shieldHp));
            Assert.That(battle.LastEnemyReflected,
                Is.EqualTo(Mathf.Max(1, battle.LastEnemyShieldAbsorbed * skill.Effects.ReflectPercent / 100)));
            Assert.That(view.RemainingHits, Is.EqualTo(skill.DurationHits - 1));
            Assert.That(view.ShieldHp, Is.EqualTo(shieldHp - battle.LastEnemyShieldAbsorbed));
            Assert.That(statuses.Find(false, StatusKind.None), Is.SameAs(view));
            if (!AevarethUiPreferences.Muted) Assert.That(aura.Voice.clip, Is.SameAs(aura.HitCue));
            yield return new WaitForSecondsRealtime(.5f);
            AssertShieldOrbitMotion(statuses, aura, reduced: false);

            Vector3 home = actor.rectTransform.position;
            try
            {
                actor.rectTransform.position += actor.rectTransform.parent.TransformVector(Vector3.right * 24);
                statuses.Sample(Time.unscaledTime, false, false);
                Assert.That(Vector3.Distance(view.rectTransform.position, actor.rectTransform.position), Is.LessThan(.01f));
            }
            finally
            {
                actor.rectTransform.position = home;
                statuses.Sample(Time.unscaledTime, false, false);
            }
            yield return CaptureWaterShieldOrbit(cinematic, statuses, aura, "player", 76, .04f, reduced: false);

            var fighter = NativeField<object>(battle, "_player");
            fighter.GetType().GetField("Shield", HitTimingMembers).SetValue(fighter, 1);
            screen.Fight();
            yield return WaitForBattleAction();
            Assert.That(battle.LastEnemyShieldAbsorbed, Is.EqualTo(1));
            Assert.That(battle.PlayerShield, Is.Zero);
            Assert.That(statuses.Find(false, StatusKind.None), Is.Null);
            if (!AevarethUiPreferences.Muted) Assert.That(aura.Voice.clip, Is.SameAs(aura.ExitCue));
            yield return WaitFor(() => !view.gameObject.activeSelf, "The orbit should finish fading after the shield breaks.");
            AssertWaterShieldHidden(aura);

            yield return Click(move);
            yield return WaitFor(() => statuses.Find(false, StatusKind.None) != null,
                "The previous Water Shield should be ready for a fresh confirmed cast.");
            Assert.That(statuses.Find(false, StatusKind.None), Is.SameAs(view), "The existing orbit should be reused.");
            Assert.That(statuses.ActiveCount, Is.EqualTo(1));
            yield return WaitForBattleAction();
        }

        [UnityTest]
        public IEnumerator WaterShieldOrbitUsesTheFarFighterLayersAndHonorsReducedMotion(
            [ValueSource(nameof(WaterShieldMotionSettings))] bool reduced)
        {
            bool previousMotion = AevarethUiPreferences.ReducedMotion, previousFlash = AevarethUiPreferences.ReducedFlash;
            try
            {
                AevarethUiPreferences.ReducedMotion = reduced;
                AevarethUiPreferences.ReducedFlash = reduced;
                var skill = BattleSkills.Find(WaterShieldSkill);
                var caster = AuditLearner(skill);
                var opening = BattleSkills.Find("grass-leaf-dart");
                var lead = AuditLearner(opening);
                var arena = RealmAdventureCatalog.Load().Worlds.Single(map => map.Element == MapElement.Water);
                yield return OpenAuthoredSkillBattle(lead.Id, opening.Id, 100, auditArena: arena, auditOpponent: caster,
                    auditOpponentLevel: SkillLearning.UnlockLevel(caster, skill));

                var screen = CurrentBattleScreen();
                var battle = screen.State;
                var cinematic = SceneComponent<BattleCinematicPlayer>();
                var statuses = screen.GetComponent<SkillStatusController>();
                var actor = FindImage("Enemy Front Art");
                SetBuffIndicatorFixtureDamage(battle, false);
                SetShieldFixtureEnemyMove(battle, skill);
                int slot = Enumerable.Range(0, battle.Skills.Count).Single(i => battle.Skills[i].Id == opening.Id);
                yield return Click(FindButton("BattleMoveButton" + slot));
                yield return WaitFor(() => statuses.Find(true, StatusKind.None) != null,
                    "The Water Shield should open around the enemy when its reply activates.");
                statuses.Sample(Time.unscaledTime, reduced, reduced);
                var view = statuses.Find(true, StatusKind.None);
                var aura = AssertElementalShieldLayers(view, actor, WaterShieldSkill);
                Assert.That(view.ShieldHp, Is.EqualTo(battle.EnemyMaxHp * skill.ShieldHpPercent / 100));
                Assert.That(view.RemainingHits, Is.EqualTo(skill.DurationHits));
                Assert.That(statuses.Find(false, StatusKind.None), Is.Null);
                yield return WaitForBattleAction();
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(battle.LastEnemySkill, Is.SameAs(skill));
                AssertShieldOrbitMotion(statuses, aura, reduced);
                yield return CaptureWaterShieldOrbit(cinematic, statuses, aura,
                    reduced ? "enemy-reduced" : "enemy", reduced ? 2 : 8, .34f, reduced);

                screen.enabled = false;
                yield return null;
                Assert.That(statuses.ActiveCount, Is.Zero);
                AssertWaterShieldHidden(aura);
            }
            finally
            {
                AevarethUiPreferences.ReducedMotion = previousMotion;
                AevarethUiPreferences.ReducedFlash = previousFlash;
            }
        }

        private static void SetShieldFixtureEnemyMove(BattleState battle, BattleSkill skill)
        {
            typeof(BattleState).GetField("_enemySkills", HitTimingMembers).SetValue(battle, new[] { skill });
            typeof(BattleState).GetField("_enemyUses", HitTimingMembers).SetValue(battle,
                new Dictionary<string, int> { { skill.Id, skill.MaxUses } });
            typeof(BattleState).GetProperty("EnemyIntentSkill", HitTimingMembers).SetValue(battle, skill);
        }

        private static SkillAuraPresentation AssertElementalShieldLayers(SkillStatusPresentation view, Image actor, string id)
        {
            Assert.That(view, Is.Not.Null);
            Assert.That(view.SourceSkillId, Is.EqualTo(id));
            var renderer = actor.GetComponent<BattleMonsterVisual>().Renderer;
            Assert.That(renderer, Is.Not.Null);
            Assert.That(renderer.enabled, Is.True);
            var aura = view.Aura;
            Assert.That(aura, Is.Not.Null);
            Assert.That(aura.HasShieldOrbit, Is.True);
            Assert.That(aura.Voice, Is.Not.Null);
            Assert.That(aura.HitCue, Is.Not.Null);
            Assert.That(aura.ExitCue, Is.Not.Null);
            Assert.That(aura.FrontRibbon, Is.Not.Null);
            Assert.That(aura.RearRibbon, Is.Not.Null);
            Assert.That(aura.FrontRibbon.Style, Is.Not.Null);
            Assert.That(aura.RearRibbon.Style, Is.SameAs(aura.FrontRibbon.Style));
            Assert.That(aura.FrontRibbon.Current, Is.Not.Null);
            Assert.That(aura.FrontRibbon.mainTexture, Is.SameAs(aura.RearRibbon.mainTexture));
            Assert.That(aura.FrontRibbon.Current.width, Is.EqualTo(aura.FrontRibbon.Current.height));
            Assert.That(aura.FrontRibbon.Current.wrapModeU, Is.EqualTo(TextureWrapMode.Clamp));
            Assert.That(aura.FrontRibbon.Current.wrapModeV, Is.EqualTo(TextureWrapMode.Clamp));
            Assert.That(aura.FrontRibbon.Rear, Is.False);
            Assert.That(aura.RearRibbon.Rear, Is.True);
            Camera camera = actor.canvas.rootCanvas.worldCamera;
            Assert.That(camera, Is.Not.Null);
            foreach (var ribbon in new[] { aura.FrontRibbon, aura.RearRibbon })
            {
                Assert.That(ribbon.raycastTarget, Is.False);
                Assert.That((camera.cullingMask & (1 << ribbon.gameObject.layer)) != 0, Is.True,
                    "The game camera must include both shield layers.");
                var canvas = ribbon.canvas;
                Assert.That(canvas, Is.Not.Null);
                Assert.That(canvas.overrideSorting, Is.True);
                Assert.That(canvas.sortingLayerID, Is.EqualTo(renderer.sortingLayerID));
                Assert.That(canvas.sortingOrder, Is.EqualTo(renderer.sortingOrder + (ribbon.Rear ? -1 : 1)),
                    "The two real render orders must enclose the shield owner's SpriteRenderer.");
            }
            return aura;
        }

        private static void AssertShieldOrbitMotion(SkillStatusController statuses, SkillAuraPresentation aura, bool reduced)
        {
            float now = Time.unscaledTime;
            statuses.Sample(now, reduced, reduced);
            var front = CaptureRenderedGraphic(aura.FrontRibbon);
            var rear = CaptureRenderedGraphic(aura.RearRibbon);
            AssertShieldOrbitMesh(front, rear, aura.FrontRibbon.Style.FaceCount);
            bool frontChanged = false, rearChanged = false;
            int samples = reduced ? 1 : 8;
            for (int sample = 1; sample <= samples; sample++)
            {
                statuses.Sample(now + sample * .21f, reduced, reduced);
                var nextFront = CaptureRenderedGraphic(aura.FrontRibbon);
                var nextRear = CaptureRenderedGraphic(aura.RearRibbon);
                AssertShieldOrbitMesh(nextFront, nextRear, aura.FrontRibbon.Style.FaceCount);
                frontChanged |= ShieldOrbitChanged(front, nextFront);
                rearChanged |= ShieldOrbitChanged(rear, nextRear);
            }
            Assert.That(frontChanged, Is.EqualTo(!reduced), "Near shields must animate only with motion enabled.");
            Assert.That(rearChanged, Is.EqualTo(!reduced), "Far shields must animate only with motion enabled.");
            statuses.Sample(now, reduced, reduced);
        }

        private static void AssertShieldOrbitMesh(RenderedGraphicSnapshot front, RenderedGraphicSnapshot rear, int faces = 3)
        {
            Assert.That(front.Vertices.Length + rear.Vertices.Length, Is.EqualTo(faces * 4));
            var centers = new List<(Vector3 position, float radius)>(faces);
            foreach (var layer in new[] { front, rear })
            {
                Assert.That(layer.Vertices.Length, Is.EqualTo(4).Or.EqualTo(8));
                Assert.That(layer.Triangles.Length, Is.EqualTo(layer.Vertices.Length / 4 * 6));
                for (int i = 0; i < layer.Vertices.Length; i += 4)
                {
                    Assert.That(layer.Uvs.Skip(i).Take(4), Is.EqualTo(new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right }));
                    Vector3 diagonal = layer.Vertices[i + 2] - layer.Vertices[i];
                    float height = Vector3.Distance(layer.Vertices[i], layer.Vertices[i + 1]);
                    float width = Vector3.Distance(layer.Vertices[i], layer.Vertices[i + 3]);
                    Assert.That(width, Is.EqualTo(height).Within(.01f), "The full square PNG keeps its aspect ratio.");
                    centers.Add((layer.Vertices[i] + diagonal * .5f, diagonal.magnitude * .5f));
                }
            }
            for (int i = 0; i < centers.Count; i++)
            for (int j = i + 1; j < centers.Count; j++)
                Assert.That(Vector3.Distance(centers[i].position, centers[j].position),
                    Is.GreaterThan(centers[i].radius + centers[j].radius), "The orbit keeps the shield faces apart.");
        }

        private static bool ShieldOrbitChanged(RenderedGraphicSnapshot before, RenderedGraphicSnapshot after) =>
            GeometryChanged(before, after) || !before.Uvs.SequenceEqual(after.Uvs) || !before.Colors.SequenceEqual(after.Colors);

        private static void AssertWaterShieldHidden(SkillAuraPresentation aura)
        {
            Assert.That(aura.FrontRibbon.isActiveAndEnabled, Is.False);
            Assert.That(aura.RearRibbon.isActiveAndEnabled, Is.False);
            Assert.That(aura.Voice.isPlaying, Is.False);
        }

        private static IEnumerator CaptureWaterShieldOrbit(BattleCinematicPlayer cinematic, SkillStatusController statuses,
            SkillAuraPresentation aura, string side, int count, float interval, bool reduced) =>
            CaptureElementalShieldOrbit(cinematic, statuses, aura, Environment.GetEnvironmentVariable("AEVARETH_WATER_SHIELD_CAPTURE_DIR"),
                side, count, interval, reduced);

        private static IEnumerator CaptureElementalShieldOrbit(BattleCinematicPlayer cinematic, SkillStatusController statuses,
            SkillAuraPresentation aura, string configured, string relativeFolder, int count, float interval, bool reduced)
        {
            if (string.IsNullOrWhiteSpace(configured)) yield break;
            Assert.That(JourneySavePaths.IsTestSession, Is.True);
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null));
            string folder = Path.Combine(Path.GetFullPath(configured), relativeFolder);
            Assert.That((folder + Path.DirectorySeparatorChar).StartsWith(Path.GetFullPath(Application.dataPath) +
                Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), Is.False);
            Directory.CreateDirectory(folder);

            var canvas = cinematic.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.worldCamera;
            var scaler = canvas.GetComponent<CanvasScaler>();
            var stage = canvas.GetComponent<BattleStageLayout>();
            var portrait = canvas.GetComponent<PortraitFrame>();
            var target = new RenderTexture(360, 640, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var pixels = new Texture2D(360, 640, TextureFormat.RGB24, false);
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            float oldAspect = camera.aspect, oldScale = canvas.scaleFactor;
            bool oldScaler = scaler.enabled;
            try
            {
                Assert.That(target.Create(), Is.True);
                camera.targetTexture = target;
                camera.aspect = 360f / 640;
                scaler.enabled = false;
                canvas.scaleFactor = Mathf.Sqrt(360f / scaler.referenceResolution.x * 640f / scaler.referenceResolution.y);
                yield return null;
                Canvas.ForceUpdateCanvases();
                portrait?.ApplyLayout();
                stage.ApplyResponsiveLayout();
                Canvas.ForceUpdateCanvases();
                float start = Time.unscaledTime;
                statuses.Sample(start, reduced, reduced);
                Color32[] opening = null;
                var layers = new[] { aura.FrontRibbon, aura.RearRibbon };
                var layerVisible = new bool[layers.Length];
                for (int frame = 0; frame < count; frame++)
                {
                    // Keep every other skill and the arena still while testing the shield's visible motion.
                    float time = start + frame * interval;
                    aura.Sample(time, reduced, reduced);
                    Color32[] rendered = CaptureBattleParticles(camera, target, pixels);
                    if (frame == 0) opening = rendered;
                    if (frame == Mathf.Max(1, count / 3))
                        Assert.That(opening.SequenceEqual(rendered), Is.EqualTo(reduced),
                            "The battle camera should show the shields rotating only when motion is enabled.");
                    File.WriteAllBytes(Path.Combine(folder, frame.ToString("D3") + ".png"), pixels.EncodeToPNG());

                    // The monster can fully cover the far arc at some points of the orbit.
                    for (int layer = 0; layer < layers.Length; layer++)
                    {
                        if (layerVisible[layer]) continue;
                        layers[layer].enabled = false;
                        Color32[] withoutLayer = CaptureBattleParticles(camera, target, pixels);
                        aura.Sample(time, reduced, reduced);
                        layerVisible[layer] = !rendered.SequenceEqual(withoutLayer);
                    }
                }
                Assert.That(layerVisible[0], Is.True, "The front shields must contribute to the camera image.");
                if (!reduced)
                    Assert.That(layerVisible[1], Is.True, "The rear shields must pass visibly behind the monster.");
            }
            finally
            {
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                camera.aspect = oldAspect;
                scaler.enabled = oldScaler;
                canvas.scaleFactor = oldScale;
                portrait?.ApplyLayout();
                stage.ApplyResponsiveLayout();
                Canvas.ForceUpdateCanvases();
                statuses.Sample(Time.unscaledTime, reduced, reduced);
                UnityEngine.Object.Destroy(pixels);
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }
    }
}
#endif
