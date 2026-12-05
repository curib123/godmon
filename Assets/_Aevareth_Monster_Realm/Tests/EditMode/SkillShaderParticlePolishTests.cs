using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Aevareth.Adventure;
using Aevareth.Editor;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    /// <summary>
    /// Elemental shader glows and phase particles on the twelve production casts: original frames, timing and emitters
    /// stay intact; glows copy their source frame on the battle clock; particles follow the existing markers and never
    /// touch gameplay; and the result renders only around each frame.
    /// </summary>
    public sealed class SkillShaderParticlePolishTests
    {
        private const string Shader = "Aevareth/UI/Skill Elemental Glow";
        private static readonly Vector2 From = new Vector2(300, 650), To = new Vector2(760, 1280);
        private readonly List<Object> _objects = new List<Object>();
        private int _quality;

        [SetUp] public void SetUp()
        {
            _quality = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(2, false); // the Android default (Medium)
        }

        [TearDown] public void TearDown()
        {
            QualitySettings.SetQualityLevel(_quality, false);
            foreach (var item in _objects) if (item != null) Object.DestroyImmediate(item);
            _objects.Clear();
        }

        private static BattleSkillPresentation Prefab(string id) =>
            AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(SkillPresentationPolishAuthoring.PrefabPath(id));

        // ------------------------------------------------------------------ preservation and bindings

        [Test] public void OriginalAttackFramesAndRevisedRootAegisArtworkStayBound()
        {
            var baseline = SkillPrefabFingerprint.LoadBaseline();
            Assert.That(baseline, Is.Not.Null);
            foreach (string id in SkillShaderParticlePolishAuthoring.SkillIds)
            {
                var score = Prefab(id).AuthoredSequence;
                if (id == RootAegisAuthoring.Id)
                {
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                        "Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/grass.png");
                    Assert.That(sprite, Is.Not.Null);
                    var activeTracks = score.Sprites.Where(track => !track.Suppressed).ToArray();
                    Assert.That(activeTracks, Is.Not.Empty);
                    foreach (var track in activeTracks)
                    {
                        Assert.That(track.Frames, Is.Not.Empty);
                        Assert.That(track.Frames.All(frame => frame == sprite), Is.True, track.Image.name);
                        Assert.That(track.Image.sprite, Is.SameAs(sprite), track.Image.name);
                    }
                    continue;
                }
                var original = baseline.Skills.Single(s => s.Id == id);
                Assert.That(SkillPrefabFingerprint.ReleaseFrames(score), Is.EqualTo(original.ReleaseFrameHash), id);
            }
        }

        [Test] public void EveryCastHasElementalGlowsBoundToItsOwnFrames()
        {
            foreach (var design in SkillShaderParticlePolishAuthoring.Designs)
            {
                var owner = Prefab(design.Id);
                Assert.That(AssetDatabase.GetLabels(owner.gameObject), Does.Contain(SkillShaderParticlePolishAuthoring.Label), design.Id);
                var score = owner.AuthoredSequence;
                var material = AssetDatabase.LoadAssetAtPath<Material>(SkillShaderParticlePolishAuthoring.MaterialPath(design.Id));
                Assert.That(material, Is.Not.Null, design.Id);
                Assert.That(material.shader.name, Is.EqualTo(Shader));
                Assert.That(material.IsKeywordEnabled("_MOTION_" + design.Look.Motion.ToString().ToUpperInvariant()), Is.True, design.Id + " elemental motion");
                Assert.That(score.Glows.Length, Is.EqualTo(design.Glows.Length), design.Id);
                for (int i = 0; i < score.Glows.Length; i++)
                {
                    var glow = score.Glows[i];
                    var source = score.Sprites[glow.Source];
                    Assert.That(source.Image.name, Is.EqualTo(design.Glows[i].Source), design.Id);
                    Assert.That(glow.Image.material, Is.SameAs(material), "One shared material per skill; never instanced.");
                    Assert.That(glow.Layer, Is.Not.Null); Assert.That(glow.Image.raycastTarget, Is.False);
                    Assert.That(glow.Image.enabled, Is.False, "Hidden at rest.");
                    Assert.That(glow.Image.transform.parent, Is.SameAs(source.Image.transform.parent));
                    Assert.That(glow.Image.transform.GetSiblingIndex(), Is.EqualTo(source.Image.transform.GetSiblingIndex() - 1), "Drawn just behind its source frame.");
                    Assert.That(source.Frames, Does.Contain(glow.Image.sprite), "No new texture: the glow shows the source's own frames.");
                    Assert.That(glow.Image.GetComponents<Component>().Select(c => c.GetType()),
                        Is.EquivalentTo(new[] { typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(SkillGlowLayer) }), "Presentation only.");
                    float peak = Enumerable.Range(0, 401).Max(k => glow.Intensity.Evaluate(k / 400f));
                    Assert.That(peak, Is.GreaterThan(0f).And.LessThanOrEqualTo(design.Glows[i].Peak + 1e-4f), design.Id + " stays restrained");
                    if (source.Start < owner.ReleaseTime - .005f)
                        Assert.That(glow.Intensity.Evaluate(source.Start), Is.LessThan(peak), design.Id + " charge builds into its release");
                }
            }
        }

        // ------------------------------------------------------------------ the battle clock

        [Test] public void GlowsMirrorTheirSourceFrameForFrameOnTheBattleClock()
        {
            foreach (var design in SkillShaderParticlePolishAuthoring.Designs)
                foreach (bool enemy in new[] { false, true })
                {
                    var (owner, _, _) = Instance(design.Id, channels: true);
                    var score = owner.AuthoredSequence;
                    score.ConfigureCasterMotion((To - From) * .8f, new Vector2(0, 120), enemy, 220);
                    var seen = new int[score.Glows.Length];
                    for (int step = 0; step <= 300; step++)
                    {
                        float t = step / 300f;
                        score.Sample(enemy ? To : From, enemy ? From : To, t, owner.Duration, owner.ReleaseTime, owner.ContactTime, false, false);
                        for (int i = 0; i < score.Glows.Length; i++)
                        {
                            var glow = score.Glows[i]; var source = score.Sprites[glow.Source].Image;
                            if (!glow.Image.enabled) continue;
                            seen[i]++;
                            string where = design.Id + " glow " + i + " at " + t.ToString("0.000") + (enemy ? " (enemy side)" : "");
                            Assert.That(source.enabled, Is.True, where + " only with its source");
                            Assert.That(glow.Image.sprite, Is.SameAs(source.sprite), where + " same frame");
                            Assert.That(glow.Image.rectTransform.anchoredPosition, Is.EqualTo(source.rectTransform.anchoredPosition), where);
                            Assert.That(glow.Image.rectTransform.localRotation, Is.EqualTo(source.rectTransform.localRotation), where);
                            Assert.That(glow.Image.rectTransform.localScale, Is.EqualTo(source.rectTransform.localScale), where);
                            Assert.That(glow.Image.rectTransform.sizeDelta, Is.EqualTo(source.rectTransform.sizeDelta * Mathf.Max(1f, glow.Spread)), where);
                            Assert.That(glow.Image.color.a, Is.LessThanOrEqualTo(glow.Intensity.Evaluate(t) * source.color.a + 1e-4f), where);
                            Assert.That(glow.Layer.Clock, Is.EqualTo(t * owner.Duration).Within(1e-3f), where + " follows the battle clock");
                        }
                    }
                    for (int i = 0; i < seen.Length; i++) Assert.That(seen[i], Is.GreaterThan(0), design.Id + " glow " + i + " appears during its source");
                    score.ResetEffect();
                    Assert.That(score.Glows.All(g => !g.Image.enabled && g.Layer.Clock == 0f), Is.True, design.Id + ": reset leaves nothing behind");
                }
        }

        [Test] public void ReducedMotionAndReducedFlashHoldTheGlowMotionAndSoftenIt()
        {
            var (owner, _, _) = Instance("electric-lightning-strike", channels: true);
            var score = owner.AuthoredSequence;
            score.ConfigureCasterMotion(Vector2.zero, Vector2.zero, false, 200);
            float t = (owner.ReleaseTime + owner.ContactTime) * .5f;
            score.Sample(From, To, t, owner.Duration, owner.ReleaseTime, owner.ContactTime, false, false);
            var lit = score.Glows.Where(g => g.Image.enabled).ToDictionary(g => g, g => g.Image.color.a);
            Assert.That(lit, Is.Not.Empty);
            score.Sample(From, To, t, owner.Duration, owner.ReleaseTime, owner.ContactTime, true, false);
            Assert.That(lit.Keys.All(g => g.Layer.Clock == 0f), Is.True, "Reduced Motion holds the elemental motion still.");
            score.Sample(From, To, t, owner.Duration, owner.ReleaseTime, owner.ContactTime, false, true);
            foreach (var pair in lit)
            {
                Assert.That(pair.Key.Layer.Clock, Is.Zero, "Reduced Flash stops the flicker.");
                Assert.That(pair.Key.Image.enabled ? pair.Key.Image.color.a : 0f, Is.LessThanOrEqualTo(pair.Value * .45f + 1e-4f), "Reduced Flash softens the glow.");
            }
        }

        [Test] public void VeryLowQualityAndCanvasesWithoutTheChannelsShowNoGlow()
        {
            var (owner, _, _) = Instance("grass-leaf-dart", channels: true);
            var score = owner.AuthoredSequence;
            score.ConfigureCasterMotion(Vector2.zero, Vector2.zero, false, 200);
            QualitySettings.SetQualityLevel(0, false);
            for (int step = 0; step <= 100; step++)
            {
                score.Sample(From, To, step / 100f, owner.Duration, owner.ReleaseTime, owner.ContactTime, false, false);
                Assert.That(score.Glows.Any(g => g.Image.enabled), Is.False, "Very Low quality draws no glow layers.");
            }
            QualitySettings.SetQualityLevel(2, false);
            var (bare, _, _) = Instance("grass-leaf-dart", channels: false);
            LogAssert.Expect(LogType.Warning, new Regex("TexCoord1 and TexCoord2"));
            for (int step = 0; step <= 100; step++)
            {
                bare.AuthoredSequence.Sample(From, To, step / 100f, bare.Duration, bare.ReleaseTime, bare.ContactTime, false, false);
                Assert.That(bare.AuthoredSequence.Glows.Any(g => g.Image.enabled), Is.False, "Without the data channels the halo would read the wrong cell.");
            }
        }

        // ------------------------------------------------------------------ particles

        [Test] public void PhaseParticlesFollowTheExistingMarkersAndNeverTouchGameplay()
        {
            var baseline = SkillPrefabFingerprint.LoadBaseline();
            var shared = new[] { "skill-impact-soft", "skill-impact-ring", "skill-impact-shard", "skill-impact-flare" }
                .Select(n => AssetDatabase.LoadAssetAtPath<Material>("Assets/_Aevareth_Monster_Realm/Art/VFX/" + n + ".mat")).ToArray();
            foreach (string id in SkillShaderParticlePolishAuthoring.ParticleSkillIds)
            {
                var owner = Prefab(id);
                var score = owner.AuthoredSequence;
                int original = baseline.Skills.Single(s => s.Id == id).OriginalParticles;
                var added = score.Particles.Skip(original).ToArray();
                Assert.That(added.Length, Is.EqualTo(3), id + ": charge, travel and dispersal");
                Assert.That(added.Sum(t => t.System.main.maxParticles), Is.LessThanOrEqualTo(48), id + " stays within a mobile budget");
                var kind = BattleSkills.Find(id).Kind;
                var gather = added[0]; var travel = added[1]; var disperse = added[2];
                Assert.That(gather.End, Is.EqualTo(owner.ReleaseTime).Within(1e-4f), id + ": energy gathers until the release frame");
                Assert.That(gather.Start, Is.LessThan(owner.ReleaseTime));
                Assert.That(gather.Anchor, Is.EqualTo(SkillAuthoredSequence.Anchor.Caster), id + ": gathers at the casting monster");
                Assert.That(travel.Start, Is.EqualTo(owner.ReleaseTime).Within(1e-4f), id + ": travel begins on the release frame");
                Assert.That(travel.End, Is.LessThanOrEqualTo(owner.ContactTime + .025f));
                if (id == "electric-lightning-strike") Assert.That(travel.Anchor, Is.EqualTo(SkillAuthoredSequence.Anchor.Target), "The bolt column is at the target.");
                else
                {
                    Assert.That(travel.Anchor, Is.EqualTo(kind == SkillKind.Direct ? SkillAuthoredSequence.Anchor.Caster : SkillAuthoredSequence.Anchor.Projectile),
                        id + ": the wake follows the moving monster or the projectile");
                    Assert.That(travel.System.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.Custom), id + ": the wake stays where it was left");
                    Assert.That(travel.System.main.customSimulationSpace, Is.SameAs(owner.transform));
                }
                Assert.That(disperse.Start, Is.GreaterThanOrEqualTo(owner.ContactTime - 1e-4f), id + ": dispersal starts at contact");
                Assert.That(disperse.Anchor, Is.EqualTo(SkillAuthoredSequence.Anchor.Target));
                Assert.That(disperse.SuppressWhenBlocked, Is.True, id + ": a blocked hit keeps the existing deflection instead");
                foreach (var track in added)
                {
                    Assert.That(track.Essential, Is.False, id + ": decorative, hidden for Reduced Motion");
                    Assert.That(track.System.main.playOnAwake, Is.False);
                    Assert.That(track.System.collision.enabled || track.System.trigger.enabled, Is.False, "No physics or triggers.");
                    Assert.That(track.System.GetComponents<Component>().Select(c => c.GetType()),
                        Is.EquivalentTo(new[] { typeof(Transform), typeof(ParticleSystem), typeof(ParticleSystemRenderer) }), "Presentation only.");
                    var renderer = track.System.GetComponent<ParticleSystemRenderer>();
                    Assert.That(shared, Does.Contain(renderer.sharedMaterial), id + " reuses the shared procedural materials");
                    Assert.That(renderer.sortingOrder, Is.EqualTo(1001));
                    Assert.That(track.System.main.maxParticles, Is.LessThanOrEqualTo(18));
                }
            }
        }

        [Test] public void PhaseParticlesEmitOnlyInsideTheirWindows()
        {
            var baseline = SkillPrefabFingerprint.LoadBaseline();
            foreach (string id in SkillShaderParticlePolishAuthoring.ParticleSkillIds)
            {
                var (owner, _, _) = Instance(id, channels: true);
                var score = owner.AuthoredSequence;
                score.ConfigureCasterMotion((To - From) * .8f, new Vector2(0, 120), false, 220);
                int original = baseline.Skills.Single(s => s.Id == id).OriginalParticles;
                var added = score.Particles.Skip(original).ToArray();
                var peak = new int[added.Length];
                for (int step = 0; step <= 400; step++)
                {
                    float t = step / 400f;
                    score.Sample(From, To, t, owner.Duration, owner.ReleaseTime, owner.ContactTime, false, false);
                    for (int i = 0; i < added.Length; i++)
                    {
                        int count = added[i].System.particleCount;
                        if (t < added[i].Start - 1e-4f || t >= added[i].End + 1e-4f)
                            Assert.That(count, Is.Zero, id + " " + added[i].System.name + " outside its window at " + t.ToString("0.000"));
                        peak[i] = Math.Max(peak[i], count);
                    }
                }
                for (int i = 0; i < added.Length; i++) Assert.That(peak[i], Is.GreaterThan(0), id + " " + added[i].System.name + " is seen in its window");
                score.Sample(From, To, .5f, owner.Duration, owner.ReleaseTime, owner.ContactTime, true, false);
                Assert.That(added.All(t => t.System.particleCount == 0), Is.True, id + ": Reduced Motion clears the decorative particles");
                score.ResetEffect();
                Assert.That(score.Particles.All(t => t.System.particleCount == 0), Is.True, id + ": nothing lingers after the cast");
            }
        }

        [Test] public void TheBattleCastCanvasCarriesTheGlowChannels()
        {
            var scene = EditorSceneManager.OpenPreviewScene(SkillShaderParticlePolishAuthoring.BattleScenePath);
            try
            {
                var canvas = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Canvas>(true))
                    .Single(c => c.name == SkillShaderParticlePolishAuthoring.CastCanvasName);
                Assert.That(canvas.additionalShaderChannels & SkillShaderParticlePolishAuthoring.GlowChannels, Is.EqualTo(SkillShaderParticlePolishAuthoring.GlowChannels));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        // ------------------------------------------------------------------ rendered result

        [Test] public void GlowsRenderASoftHaloOnlyAroundTheirOwnFrames()
        {
            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null), "Camera evidence needs a graphics device; run without -nographics.");
            ValidationSession.RequireSafeStorage();
            string directory = Environment.GetEnvironmentVariable("AEVARETH_SKILL_GLOW_DIR");
            bool retain = !string.IsNullOrEmpty(directory);
            if (!retain) directory = Path.Combine(Path.GetTempPath(), "aevareth-glow-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var render = Type.GetType("Aevareth.Editor.StartupSceneBuilder, Aevareth.Editor").GetMethod("RenderPreview", BindingFlags.Static | BindingFlags.NonPublic);
            try
            {
                foreach (var design in SkillShaderParticlePolishAuthoring.Designs)
                {
                    var (owner, root, camera) = Instance(design.Id, channels: true);
                    var score = owner.AuthoredSequence;
                    score.ConfigureCasterMotion((To - From) * .8f, new Vector2(0, 120), false, 220);
                    // The strongest moment of this skill's first glow, on its own clock.
                    var first = score.Glows[0];
                    var source = score.Sprites[first.Source];
                    float t = Enumerable.Range(0, 201).Select(k => Mathf.Lerp(source.Start, source.End - .001f, k / 200f))
                        .OrderByDescending(x => first.Intensity.Evaluate(x) *
                            source.Opacity.Evaluate(Mathf.InverseLerp(source.Start, source.End, x))).First();
                    Rect[] lit = null;
                    Texture2D Shot(string name, bool glows)
                    {
                        string path = Path.Combine(directory, design.Id + "-" + name + ".png");
                        render.Invoke(null, new object[] { root, camera, 360, 640, path, (Action)(() =>
                        {
                            score.Sample(From, To, t, owner.Duration, owner.ReleaseTime, owner.ContactTime, false, false);
                            // Measured inside the render's own layout and camera framing.
                            if (glows) lit = score.Glows.Where(g => g.Image.enabled).Select(g => ScreenRect(g.Image.rectTransform, camera, 360, 640)).ToArray();
                            else foreach (var glow in score.Glows) glow.Image.enabled = false;
                            foreach (var track in score.Particles.Concat(score.ImpactParticles)) if (track.System != null) track.System.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        }) });
                        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false); _objects.Add(texture);
                        Assert.That(texture.LoadImage(File.ReadAllBytes(path)), Is.True);
                        return texture;
                    }
                    var with = Shot("glow", true);
                    var without = Shot("plain", false);
                    Assert.That(lit, Is.Not.Empty, design.Id + ": its first glow is lit at its strongest moment");
                    int changed = 0, outside = 0;
                    for (int y = 0; y < 640; y++)
                        for (int x = 0; x < 360; x++)
                        {
                            Color a = with.GetPixel(x, y), b = without.GetPixel(x, y);
                            if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 6f / 255f) continue;
                            changed++;
                            if (!lit.Any(r => r.Contains(new Vector2(x + .5f, y + .5f)))) outside++;
                        }
                    float share = changed / (360f * 640f);
                    Assert.That(share, Is.GreaterThan(.0015f), design.Id + ": the glow is visible around its frame");
                    Assert.That(share, Is.LessThan(.25f), design.Id + ": no full-screen wash");
                    Assert.That(outside, Is.Zero, design.Id + ": the glow never draws outside its own frame");
                    root.gameObject.SetActive(false);
                    camera.gameObject.SetActive(false);
                }
            }
            finally { if (!retain && Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        // ------------------------------------------------------------------ fixture

        /// <summary>A battle-like host: a root camera canvas without extra channels and a nested, separately sorted cast canvas.</summary>
        private (BattleSkillPresentation, Canvas, Camera) Instance(string id, bool channels)
        {
            var cameraObject = new GameObject("Glow Test Camera", typeof(Camera)); _objects.Add(cameraObject);
            var camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.32f, .36f, .3f, 1f);
            camera.cullingMask = 1 << 5; camera.transform.position = new Vector3(5000f, 5000f, -10f);
            var rootObject = new GameObject("Glow Test Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler)); _objects.Add(rootObject);
            rootObject.layer = 5;
            var root = rootObject.GetComponent<Canvas>();
            root.renderMode = RenderMode.ScreenSpaceCamera; root.worldCamera = camera; root.planeDistance = 5f;
            var scaler = rootObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1080f, 1920f); scaler.matchWidthOrHeight = .5f;
            var castObject = new GameObject(SkillShaderParticlePolishAuthoring.CastCanvasName, typeof(RectTransform), typeof(Canvas));
            castObject.layer = 5; castObject.transform.SetParent(rootObject.transform, false);
            var cast = castObject.GetComponent<Canvas>();
            cast.overrideSorting = true; cast.sortingOrder = 20;
            if (channels) cast.additionalShaderChannels |= SkillShaderParticlePolishAuthoring.GlowChannels;
            var castRect = (RectTransform)castObject.transform;
            castRect.anchorMin = Vector2.zero; castRect.anchorMax = Vector2.one; castRect.offsetMin = castRect.offsetMax = Vector2.zero;
            var instance = Object.Instantiate(Prefab(id), castRect, false);
            var rect = (RectTransform)instance.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; rect.localScale = Vector3.one;
            Canvas.ForceUpdateCanvases();
            return (instance, root, camera);
        }

        private static Rect ScreenRect(RectTransform rect, Camera camera, int width, int height)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            foreach (var corner in corners)
            {
                Vector3 v = camera.WorldToViewportPoint(corner);
                xMin = Mathf.Min(xMin, v.x * width); xMax = Mathf.Max(xMax, v.x * width);
                yMin = Mathf.Min(yMin, v.y * height); yMax = Mathf.Max(yMax, v.y * height);
            }
            return Rect.MinMaxRect(xMin - 2f, yMin - 2f, xMax + 2f, yMax + 2f);
        }
    }
}
