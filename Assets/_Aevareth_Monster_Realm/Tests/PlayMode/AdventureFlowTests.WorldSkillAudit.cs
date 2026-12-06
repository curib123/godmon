#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
        private static IEnumerable<string> AuditSkillIds() => BattleSkills.All.Select(skill => skill.Id);

        private static string WorldAuditDirectory()
        {
            string output = Environment.GetEnvironmentVariable("AEVARETH_WORLD_SKILL_AUDIT");
            if (string.IsNullOrWhiteSpace(output) || !JourneySavePaths.IsTestSession ||
                SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("World skill captures require a scoped, graphics-enabled Editor and AEVARETH_WORLD_SKILL_AUDIT.");
            string path = Path.GetFullPath(output);
            string assets = Path.GetFullPath(Application.dataPath) + Path.DirectorySeparatorChar;
            Assert.That((path + Path.DirectorySeparatorChar).StartsWith(assets, StringComparison.OrdinalIgnoreCase), Is.False);
            return path;
        }

        [UnityTest]
        public IEnumerator WorldSkillTurnRendersAndResolves([ValueSource(nameof(AuditSkillIds))] string id)
        {
            bool soundOnly = Environment.GetEnvironmentVariable("AEVARETH_WORLD_SKILL_SOUND_ONLY") == "1";
            string dir = Path.Combine(WorldAuditDirectory(), soundOnly ? "latency" : "turns", id);
            Directory.CreateDirectory(dir);
            var skill = BattleSkills.Find(id);
            var map = RealmAdventureCatalog.Load().Worlds.Single(m => m.Element == skill.Element);
            var caster = AuditLearner(skill);
            int level = Mathf.Max(15, SkillLearning.UnlockLevel(caster, skill));
            var opponent = map.EncounterPool.Where(m => m != null && m != caster && !m.IsRetired)
                .OrderByDescending(m => MonsterStats.For(m, Mathf.Max(level, 65)).MaxHp).First();
            yield return OpenAuthoredSkillBattle(caster.Id, id, level, auditArena: map, auditOpponent: opponent);
            var screen = CurrentBattleScreen();
            var battle = screen.State;
            bool healingCast = PrepareWorldHealingCapture(id, screen, false);
            int originalCasterHp = battle.PlayerHp;
            var player = SceneComponent<BattleCinematicPlayer>();
            var canvas = player.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.worldCamera;
            var stage = canvas.GetComponent<BattleStageLayout>();
            var scaler = canvas.GetComponent<CanvasScaler>();
            var originalTarget = camera.targetTexture;
            var originalActive = RenderTexture.active;
            float originalAspect = camera.aspect, originalScale = canvas.scaleFactor;
            bool originalScaler = scaler.enabled, originalMute = player.Muted, originalMotion = player.ReducedMotion;
            float originalVolume = AudioListener.volume;
            var listener = camera.GetComponent<AudioListener>();
            Assert.That(listener, Is.Not.Null);
            var mix = listener.gameObject.AddComponent<WorldBattleMixCapture>();
            var target = new RenderTexture(360, 640, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var image = new Texture2D(360, 640, TextureFormat.RGB24, false);
            var rendered = new List<(float normalized, double dspTime)>();
            bool recordingCamera = false;
            void OnCameraRendered(UnityEngine.Rendering.ScriptableRenderContext context, Camera completed)
            {
                if (recordingCamera && completed == camera && player.IsPlaying)
                    rendered.Add((player.NormalizedTime, AudioSettings.dspTime));
            }
            if (soundOnly) UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += OnCameraRendered;
            try
            {
                Assert.That(target.Create(), Is.True);
                player.Muted = false;
                player.ReducedMotion = false;
                camera.targetTexture = target;
                camera.aspect = 360f / 640f;
                scaler.enabled = false;
                canvas.scaleFactor = Mathf.Sqrt(360f / scaler.referenceResolution.x * 640f / scaler.referenceResolution.y);
                yield return null;
                canvas.GetComponent<PortraitFrame>()?.ApplyLayout();
                stage.ApplyResponsiveLayout();
                Canvas.ForceUpdateCanvases();
                Assert.That(NativeField<Image>(screen, "_background").sprite, Is.SameAs(map.BattleArt));
                var actor = FindImage("Player Back Art");
                var receiver = FindImage("Enemy Front Art");
                var prefab = NativeField<BattleSkillPresentationCatalog>(player, "_catalog").Find(id);
                var voices = NativeField<AudioSource[]>(player, "_voices");
                var observed = new HashSet<AudioClip>();
                int slot = Enumerable.Range(0, battle.Skills.Count).Single(i => battle.Skills[i].Id == id);
                int originalUses = battle.GetSkillUses(slot), originalHp = battle.EnemyHp;
                var expected = HitTimingPreview(battle);
                Assert.That(expected.TryUseSkill(slot), Is.True);
                if (healingCast) Assert.That(expected.LastPlayerHealing, Is.Positive);
                Vector3 sourceHome = actor.rectTransform.localPosition, targetHome = receiver.rectTransform.localPosition;
                string F(float v) => v.ToString("0.0000", CultureInfo.InvariantCulture);
                var arena = NativeField<RectTransform>(player, "_arena");
                var effects = NativeField<RectTransform>(player, "_effectRoot");
                var sockets = new List<string> { "socket\tlayoutX\tlayoutY\tarenaX\tarenaY\tfxX\tfxY\tarenaWidth\tarenaHeight\tfxWidth\tfxHeight" };
                void Socket(string name, Vector2 point)
                {
                    Vector3 a = camera.WorldToViewportPoint(arena.TransformPoint(arena.rect.min + point));
                    Vector3 b = camera.WorldToViewportPoint(effects.TransformPoint(effects.rect.min +
                        Vector2.Scale(point / new Vector2(1080,1920), effects.rect.size)));
                    sockets.Add(string.Join("\t", name, F(point.x), F(point.y), F(a.x), F(a.y), F(b.x), F(b.y),
                        F(arena.rect.width), F(arena.rect.height), F(effects.rect.width), F(effects.rect.height)));
                }
                Socket("caster pivot", actor.rectTransform.anchoredPosition);
                Socket("cast", stage.CastPoint(actor)); Socket("caster center", stage.VisualCenter(actor));
                Socket("caster crown", stage.VisualTop(actor)); Socket("receiver", stage.HitPoint(receiver));
                File.WriteAllLines(Path.Combine(dir, "sockets.tsv"), sockets);
                File.WriteAllLines(Path.Combine(dir, "cast.tsv"), new[] {
                    "world\tskill\tcaster\ttarget\tduration\trelease\tcontact\trecovery\telement\tkind\thits",
                    string.Join("\t", map.Id, id, caster.Id, opponent.Id, F(prefab.Duration), F(prefab.ReleaseTime),
                        F(prefab.ContactTime), F(prefab.RecoveryTime), skill.Element, skill.Kind, skill.Effects?.Hits ?? 1) });
                var frames = new List<string> { "file\tnormalized\twallSeconds\timpacted\tpublishedHits\tenemyHp\tuses\tcasterX\tcasterY\ttargetX\ttargetY\tvoices\tdspTime\tvoicePitch\tvoiceSamples" };
                var move = FindButton("BattleMoveButton" + slot);
                Assert.That(move.interactable, Is.True);
                AudioListener.volume = 1;
                mix.Begin();
                recordingCamera = true;
                move.onClick.Invoke();
                float deadline = Time.realtimeSinceStartup + 12f;
                while (!player.IsPlaying && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(player.IsPlaying, Is.True, AppRoot.Instance.World.LastError);
                int castGeneration = NativeField<int>(player, "_generation");
                float start = Time.realtimeSinceStartup;
                int lastSample = -1, lastHits = -1, peakParticles = 0;
                bool impacted = false, spentEarly = false;
                bool healingLabelObserved = false;
                while (player.IsPlaying && NativeField<int>(player, "_generation") == castGeneration && Time.realtimeSinceStartup < deadline)
                {
                    float time = player.NormalizedTime;
                    foreach (var voice in voices) if (voice.clip != null) observed.Add(voice.clip);
                    if (!player.HasImpacted && (battle.GetSkillUses(slot) != originalUses || battle.EnemyHp != originalHp ||
                        healingCast && battle.PlayerHp != originalCasterHp))
                        spentEarly = true;
                    if (id == "metal-alloy-reforge" && player.HasImpacted && !healingLabelObserved)
                    {
                        AssertRecoveryFeedback(player, expected.LastPlayerHealing);
                        healingLabelObserved = true;
                    }
                    int tick = Mathf.FloorToInt(time * prefab.Duration * 20);
                    if (tick != lastSample || impacted != player.HasImpacted || lastHits != battle.LastPlayerHits)
                    {
                        var score = NativeField<BattleSkillPresentation>(player, "_active")?.AuthoredSequence;
                        if (score != null)
                            peakParticles = Mathf.Max(peakParticles, score.Particles.Concat(score.ImpactParticles)
                                .Where(track => !track.Suppressed && track.System != null).Sum(track => track.System.particleCount));
                        string file = (frames.Count - 1).ToString("D3") + ".png";
                        float wall = Time.realtimeSinceStartup - start;
                        double dsp = AudioSettings.dspTime;
                        if (!soundOnly)
                        {
                            CaptureBattleParticles(camera, target, image);
                            File.WriteAllBytes(Path.Combine(dir, file), image.EncodeToPNG());
                        }
                        else file = lastSample < 0 ? "first sample" : "sample " + (frames.Count - 1);
                        Vector3 a = camera.WorldToViewportPoint(actor.rectTransform.position);
                        Vector3 b = camera.WorldToViewportPoint(receiver.rectTransform.position);
                        frames.Add(string.Join("\t", file, F(time), F(wall), player.HasImpacted,
                            battle.LastPlayerHits, battle.EnemyHp, battle.GetSkillUses(slot), F(a.x), F(a.y), F(b.x), F(b.y),
                            string.Join("|", voices.Select(v => v.clip == null ? "" : AssetDatabase.GetAssetPath(v.clip))),
                            dsp.ToString("F5", CultureInfo.InvariantCulture), string.Join("|", voices.Select(v => F(v.pitch))),
                            string.Join("|", voices.Select(v => v.isPlaying ? v.timeSamples.ToString(CultureInfo.InvariantCulture) : ""))));
                        lastSample = tick; impacted = player.HasImpacted; lastHits = battle.LastPlayerHits;
                    }
                    yield return null;
                }
                recordingCamera = false;
                mix.Save(dir);
                File.WriteAllLines(Path.Combine(dir, "frames.tsv"), frames);
                if (soundOnly)
                {
                    File.WriteAllLines(Path.Combine(dir, "rendered.tsv"), new[] { "normalized\tdspTime" }
                        .Concat(rendered.Select(r => F(r.normalized) + "\t" + r.dspTime.ToString("F5", CultureInfo.InvariantCulture))));
                    Assert.That(rendered, Is.Not.Empty, id + " production camera never rendered");
                }
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), id + " did not finish its player cast");
                Assert.That(spentEarly, Is.False, id + " changed the battle before contact");
                Assert.That(impacted, Is.True);
                Assert.That(battle.LastPlayerSkill, Is.SameAs(skill));
                File.WriteAllLines(Path.Combine(dir, "outcome.tsv"), new[] { "skill\tdebuffApplied\tblocked",
                    string.Join("\t", id, battle.LastPlayerDebuffApplied?.ToString() ?? "", battle.LastPlayerDebuffBlocked) });
                if (Environment.GetEnvironmentVariable("AEVARETH_WORLD_SKILL_REQUIRE_APPLICATION") == "1")
                    Assert.That(battle.LastPlayerDebuffApplied, Is.True, id + " needs a separate successful application capture");
                Assert.That(Vector3.Distance(actor.rectTransform.localPosition, sourceHome), Is.LessThan(1f), id + " caster restoration");
                Assert.That(Vector3.Distance(receiver.rectTransform.localPosition, targetHome), Is.LessThan(1f), id + " receiver restoration");
                foreach (var clip in new[] { prefab.Cue(0), prefab.Cue(1), prefab.RecoveryCue })
                    Assert.That(observed.Contains(clip), Is.True, id + " missing audible phase " + clip.name);
                Assert.That(observed.Contains(prefab.Cue(2)) || prefab.ImpactStrikeCues.Any(observed.Contains) ||
                    observed.Contains(prefab.ComboImpactCue) || observed.Contains(prefab.Cue(3)), Is.True, id + " missing contact cue");
                if (skill.Effects != null && skill.Effects.Hits > 1 && battle.EnemyHpAfterPlayerAction > 0)
                    Assert.That(battle.LastPlayerHits, Is.EqualTo(skill.Effects.Hits));
                // A deferred enemy response can still disrupt the just-used move. Its secured
                // snapshot is comparable to the independent turn only after publication finishes.
                yield return WaitForBattleAction();
                Assert.That(battle.GetSkillUses(slot), Is.EqualTo(expected.GetSkillUses(slot)));
                Assert.That(battle.EnemyHpAfterPlayerAction, Is.EqualTo(expected.EnemyHpAfterPlayerAction));
                if (healingCast) Assert.That(battle.LastPlayerHealing, Is.EqualTo(expected.LastPlayerHealing));
                if (id == "metal-alloy-reforge") Assert.That(healingLabelObserved, Is.True);
                TestContext.WriteLine($"WORLD_SKILL_TURN {map.Id}/{id} frames={frames.Count-1} clips={observed.Count} hits={lastHits} peakParticles={peakParticles}");
            }
            finally
            {
                if (soundOnly) UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= OnCameraRendered;
                RenderTexture.active = originalActive;
                camera.targetTexture = originalTarget; camera.aspect = originalAspect;
                scaler.enabled = originalScaler; canvas.scaleFactor = originalScale;
                player.Muted = originalMute; player.ReducedMotion = originalMotion;
                AudioListener.volume = originalVolume;
                UnityEngine.Object.Destroy(mix);
                UnityEngine.Object.Destroy(image); target.Release(); UnityEngine.Object.Destroy(target);
            }
        }

        private static MonsterDefinition AuditLearner(BattleSkill skill)
        {
            return AssetDatabase.FindAssets("t:MonsterDefinition", new[] { "Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters" })
                .Select(g => AssetDatabase.LoadAssetAtPath<MonsterDefinition>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(m => !m.IsRetired && SkillLearning.UnlockLevel(m, skill) > 0)
                .OrderBy(m => m.Element == skill.Element ? 0 : 1).ThenBy(m => SkillLearning.UnlockLevel(m, skill))
                .ThenBy(m => m.Id, StringComparer.Ordinal).First();
        }

        private static bool PrepareWorldHealingCapture(string id, BattleScreen screen, bool enemyCaster)
        {
            if (id is not ("metal-alloy-reforge" or "dragonic-wyrmcoil-judgment")) return false;
            var battle = screen.State;
            var caster = NativeField<object>(battle, enemyCaster ? "_enemy" : "_player");
            int maximum = enemyCaster ? battle.EnemyMaxHp : battle.PlayerMaxHp;
            caster.GetType().GetField("Hp", HitTimingMembers).SetValue(caster, maximum * 3 / 5);
            typeof(BattleScreen).GetMethod("SetDisplayedHp", HitTimingMembers)
                .Invoke(screen, new object[] { battle.PlayerHp, battle.EnemyHp });
            return true;
        }

        private static void AssertRecoveryFeedback(BattleCinematicPlayer player, int healing)
        {
            var label = NativeField<Text>(player, "_feedback");
            Assert.That(label.isActiveAndEnabled, Is.True);
            Assert.That(label.text, Is.EqualTo($"+{healing} HP"));
            Assert.That(label.color.g, Is.GreaterThan(.95f));
            Assert.That(label.color.g, Is.GreaterThan(Mathf.Max(label.color.r, label.color.b)));
        }

        [UnityTest]
        public IEnumerator WorldSkillEnemyTurnPlaysFromTheFarPlane([ValueSource(nameof(AuditSkillIds))] string id)
        {
            string output = Path.Combine(WorldAuditDirectory(), "enemy", id);
            Directory.CreateDirectory(output);
            var skill = BattleSkills.Find(id);
            var enemy = AuditLearner(skill);
            var map = RealmAdventureCatalog.Load().Worlds.Single(m => m.Element == skill.Element);
            // A non-damaging opening turn keeps the opposing caster alive. Both fighters legally
            // know their moves. Only this isolated encounter's planned enemy move is supplied.
            bool verifyShieldBreak = id is "tech-grid-shear" or "ice-iceberg-rise";
            var openingMove = BattleSkills.Find(verifyShieldBreak ? "metal-plate-latch" : "fire-ember-mantle");
            var lead = AuditLearner(openingMove);
            int enemyLevel = Mathf.Max(15, SkillLearning.UnlockLevel(enemy, skill));
            yield return OpenAuthoredSkillBattle(lead.Id, openingMove.Id, 100, auditArena: map, auditOpponent: enemy, auditOpponentLevel: enemyLevel);
            var screen = CurrentBattleScreen();
            var battle = screen.State;
            bool healingCast = PrepareWorldHealingCapture(id, screen, true);
            typeof(BattleState).GetField("_enemySkills", HitTimingMembers).SetValue(battle, new[] { skill });
            typeof(BattleState).GetField("_enemyUses", HitTimingMembers).SetValue(battle, new Dictionary<string,int> { { id, skill.MaxUses } });
            typeof(BattleState).GetProperty("EnemyIntentSkill", HitTimingMembers).SetValue(battle, skill);
            var player = SceneComponent<BattleCinematicPlayer>();
            var caster = FindImage("Enemy Front Art");
            var target = FindImage("Player Back Art");
            var prefab = NativeField<BattleSkillPresentationCatalog>(player, "_catalog").Find(id);
            int slot = Enumerable.Range(0, battle.Skills.Count).Single(i => battle.Skills[i].Id == openingMove.Id);
            var expected = HitTimingPreview(battle);
            Assert.That(expected.TryUseSkill(slot), Is.True);
            Assert.That(expected.LastEnemySkill, Is.SameAs(skill));
            if (healingCast) Assert.That(expected.LastEnemyHealing, Is.Positive);
            if (verifyShieldBreak)
            {
                Assert.That(expected.StatusAfterPlayerAction(false).Shield, Is.Positive);
                Assert.That(expected.PlayerShield, Is.Zero);
                Assert.That(expected.LastEnemyShieldAbsorbed, Is.Zero);
            }
            Text playerCondition = null;
            if (id == "glass-shatter-bloom")
            {
                playerCondition = NativeField<Text>(screen, "_playerCondition");
                Assert.That(playerCondition, Is.Not.Null, "The authored battle scene binds the player condition label.");
                Assert.That(expected.PlayerCondition, Is.EqualTo(ElementalCondition.Mark), "This fixture must resolve an actual Mark.");
            }
            var camera = player.GetComponentInParent<Canvas>().rootCanvas.worldCamera;
            var canvas = player.GetComponentInParent<Canvas>().rootCanvas;
            var scaler = canvas.GetComponent<CanvasScaler>();
            var portrait = canvas.GetComponent<PortraitFrame>(); var stage = canvas.GetComponent<BattleStageLayout>();
            var previousTarget = camera.targetTexture; var previousActive = RenderTexture.active;
            float aspect = camera.aspect, scale = canvas.scaleFactor; bool enabledScaler = scaler.enabled;
            var texture = new RenderTexture(360,640,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var image = new Texture2D(360,640,TextureFormat.RGB24,false);
            try
            {
                Assert.That(texture.Create(), Is.True);
                camera.targetTexture = texture; camera.aspect = 360f / 640f; scaler.enabled = false;
                canvas.scaleFactor = Mathf.Sqrt(360f / scaler.referenceResolution.x * 640f / scaler.referenceResolution.y);
                yield return null; portrait?.ApplyLayout(); stage.ApplyResponsiveLayout(); Canvas.ForceUpdateCanvases();
                Vector3 home = caster.rectTransform.localPosition, otherHome = target.rectTransform.localPosition;
                FindButton("BattleMoveButton" + slot).onClick.Invoke();
                yield return WaitFor(() => player.IsPlaying && NativeField<Image>(player, "_caster") == caster, id + " opposing turn");
                var status = screen.GetComponent<SkillStatusController>();
                var shieldOrbit = verifyShieldBreak
                    ? AssertElementalShieldLayers(status.Find(false, StatusKind.None), target, openingMove.Id)
                    : null;
                float shieldPulse = shieldOrbit != null ? NativeField<float>(shieldOrbit, "_hitAt") : 0;
                int generation = NativeField<int>(player, "_generation");
                bool contacted = false; int phase = 0;
                var marks = new List<float> { prefab.ReleaseTime * .5f, Mathf.Lerp(prefab.ReleaseTime, prefab.ContactTime, .55f),
                    Mathf.Lerp(prefab.ReleaseTime, prefab.ContactTime, .75f), prefab.ContactTime + .065f / prefab.Duration };
                var names = new List<string> { "gather", "release", "arrival", "contact" };
                bool captureStrikes = prefab.AuthoredSequence.StrikeMarkers.Length > 1;
                if (captureStrikes && expected.LastEnemyHits > 1)
                {
                    marks.AddRange(prefab.AuthoredSequence.StrikeMarkers.Skip(1).Take(expected.LastEnemyHits - 1)
                        .Select(mark => mark + .065f / prefab.Duration));
                    names.AddRange(new[] { "second-contact", "third-contact", "fourth-contact" }.Take(expected.LastEnemyHits - 1));
                }
                marks.Add(Mathf.Lerp(prefab.RecoveryTime, 1f, .55f));
                names.Add("recovery");
                var phases = new List<string> { "phase\tnormalized\timpacted" };
                var captures = new List<(string Name, Color32[] Pixels)>();
                float deadline = Time.realtimeSinceStartup + 12f;
                while (player.IsPlaying && generation == NativeField<int>(player, "_generation") && Time.realtimeSinceStartup < deadline)
                {
                    contacted |= player.HasImpacted;
                    if (playerCondition != null && !player.HasImpacted)
                        Assert.That(playerCondition.isActiveAndEnabled && playerCondition.text.Length > 0, Is.False,
                            "The enemy's condition label must wait for the resolved contact.");
                    if (phase < marks.Count && player.NormalizedTime >= marks[phase])
                    {
                        string name = names[phase++];
                        if (name == "arrival")
                        {
                            Assert.That(player.HasImpacted, Is.False, id + " arrival must precede contact");
                            if (shieldOrbit != null)
                            {
                                Assert.That(status.Find(false, StatusKind.None), Is.Not.Null);
                                Assert.That(NativeField<float>(shieldOrbit, "_hitAt"), Is.EqualTo(shieldPulse));
                            }
                        }
                        if (name == "contact")
                        {
                            Assert.That(player.HasImpacted, Is.True, id + " contact must have happened");
                            if (id == "metal-alloy-reforge")
                                AssertRecoveryFeedback(player, expected.LastEnemyHealing);
                            if (captureStrikes)
                                Assert.That(battle.LastEnemyHits, Is.EqualTo(1), "Only the first strike has resolved.");
                            if (id == ClearvaultWard)
                            {
                                var ward = status.Find(true, StatusKind.None);
                                Assert.That(ward, Is.Not.Null, "The ward appears on the enemy caster at contact.");
                                Assert.That(ward.ShieldHp, Is.EqualTo(battle.EnemyMaxHp * skill.ShieldHpPercent / 100));
                                Assert.That(ward.RemainingHits, Is.EqualTo(skill.DurationHits));
                                Assert.That(status.Find(false, StatusKind.None)?.SourceSkillId, Is.EqualTo(openingMove.Id),
                                    "The player's opening Shield still belongs to the player.");
                            }
                            if (shieldOrbit != null)
                            {
                                Assert.That(status.Find(false, StatusKind.None), Is.Null, "The broken shield leaves the HUD at contact.");
                                Assert.That(NativeField<float>(shieldOrbit, "_hitAt"), Is.GreaterThan(shieldPulse),
                                    "Breaking a shield triggers its visible reaction at contact.");
                            }
                            if (playerCondition != null)
                            {
                                Assert.That(playerCondition.isActiveAndEnabled, Is.True, "The resolved Mark must be visible on the player.");
                                Assert.That(playerCondition.text, Does.StartWith("MARK · "));
                            }
                        }
                        if (name == "second-contact") Assert.That(battle.LastEnemyHits, Is.EqualTo(2));
                        if (name == "third-contact") Assert.That(battle.LastEnemyHits, Is.EqualTo(3));
                        if (name == "fourth-contact") Assert.That(battle.LastEnemyHits, Is.EqualTo(4));
                        phases.Add(string.Join("\t", name, player.NormalizedTime.ToString("0.0000", CultureInfo.InvariantCulture), player.HasImpacted));
                        float readbackStarted = Time.realtimeSinceStartup;
                        captures.Add((name, CaptureBattleParticles(camera, texture, image)));
                        deadline += Time.realtimeSinceStartup - readbackStarted;
                    }
                    yield return null;
                }
                bool finishedInTime = Time.realtimeSinceStartup < deadline && !player.IsPlaying;
                // Readback, encoding and file writes belong to the capture, outside the playback budget.
                foreach (var capture in captures)
                {
                    image.SetPixels32(capture.Pixels);
                    File.WriteAllBytes(Path.Combine(output, capture.Name + ".png"), image.EncodeToPNG());
                }
                File.WriteAllLines(Path.Combine(output, "phases.tsv"), phases);
                Assert.That(finishedInTime, Is.True, id + " enemy cast did not finish");
                Assert.That(phase, Is.EqualTo(marks.Count), id);
                Assert.That(contacted, Is.True);
                Assert.That(battle.LastEnemySkill, Is.SameAs(skill));
                Assert.That(battle.LastEnemyDamage, Is.EqualTo(expected.LastEnemyDamage));
                if (healingCast) Assert.That(battle.LastEnemyHealing, Is.EqualTo(expected.LastEnemyHealing));
                Assert.That(Vector3.Distance(caster.rectTransform.localPosition,home), Is.LessThan(1f));
                Assert.That(Vector3.Distance(target.rectTransform.localPosition,otherHome), Is.LessThan(1f));
            }
            finally
            {
                RenderTexture.active = previousActive; camera.targetTexture = previousTarget; camera.aspect = aspect;
                scaler.enabled = enabledScaler; canvas.scaleFactor = scale;
                UnityEngine.Object.Destroy(image); texture.Release(); UnityEngine.Object.Destroy(texture);
            }
        }
    }
}
#endif
