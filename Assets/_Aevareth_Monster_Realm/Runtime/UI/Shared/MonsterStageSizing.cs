using System;
using System.Collections.Generic;
using Aevareth.Adventure;
using UnityEngine;

namespace Aevareth.UI
{
    public enum MonsterSizeContext { Interface, Card, Home, Detail, Sanctuary, Shop, Dialogue, Progression, Result, Identity, SkillCutIn, Battle, World }

    /// <summary>Shared visual growth, independent of combat stats and texture padding.</summary>
    [CreateAssetMenu(menuName = "Aevareth/UI/Monster Stage Sizing")]
    public sealed class MonsterStageSizing : ScriptableObject
    {
        [Tooltip("Global visible silhouette multipliers. Stages four and five are reserved for archived artwork previews.")]
        public float[] StageScales = { 1f, 1.5f, 2.25f, 2.25f * 1.1f / .85f, 2.25f * 1.4f / .85f };
        [Tooltip("Stage-one reference bounds in course world units, before context fill.")]
        public Vector2 WorldReferenceSize = new Vector2(1.55f, 1.55f);
        [Header("Battle-inspired full-screen monster portraits")]
        [Tooltip("Width of full Home and Monster View portrait artwork relative to the safe viewport.")]
        [Range(.1f, 1f)] public float HeroViewportWidth = .86f;
        [Tooltip("Height of full Home and Monster View portrait artwork relative to the safe viewport.")]
        [Range(.1f, .8f)] public float HeroViewportHeight = .4f;
        [Serializable] public struct SpriteForm { public Sprite Sprite; public MonsterDefinition Monster; public int Stage; }
        [Serializable] public struct BattleFinalFormMeasure
        {
            public Sprite Sprite;
            [Tooltip("Painted body size relative to the sprite's longest texture dimension.")]
            public float OpticalSpan;
            [Tooltip("Left and right edges containing the central 90% of painted mass, normalized within the unflipped sprite rectangle.")]
            public Vector2 CoreX;
        }
        [Serializable] public struct SpriteAdjustment
        {
            public Sprite Sprite;
            public bool OverrideVisibleBounds;
            public Rect VisibleBounds;
            public bool OverrideGroundContact;
            public Vector2 GroundContact;
        }
        [Serializable] public struct ContextSetting { public MonsterSizeContext Context; [Range(.1f, 1f)] public float Fill; }

        [Tooltip("Explicitly baked by the monster author; no texture reads or catalog searches at runtime.")]
        public SpriteForm[] Forms = Array.Empty<SpriteForm>();
        [Tooltip("Baked from the original Stage 3 artwork for battle camera framing.")]
        public BattleFinalFormMeasure[] BattleFinalForms = Array.Empty<BattleFinalFormMeasure>();
        [Tooltip("Optional artist body bounds and natural ground contacts in normalized sprite coordinates. Original artwork stays unchanged.")]
        public SpriteAdjustment[] SpriteAdjustments = Array.Empty<SpriteAdjustment>();
        public ContextSetting[] Contexts = {
            new ContextSetting { Context = MonsterSizeContext.Interface, Fill = .9f },
            new ContextSetting { Context = MonsterSizeContext.Battle, Fill = .9f },
            new ContextSetting { Context = MonsterSizeContext.World, Fill = .8f }
        };
        private Dictionary<Sprite, SpriteForm> _forms;
        private Dictionary<Sprite, BattleFinalFormMeasure> _battleFinalFormMeasures;
        private Dictionary<Sprite, Rect> _visibleOverrides;
        private Dictionary<Sprite, Vector2> _groundOverrides;
        private CommerceUiTheme _theme;

        /// <summary>
        /// Shared near-side Battle World silhouette footprint for large portrait displays.
        /// Home and the full Monster View use the same target; individual panels may
        /// reduce it only when their actual available artwork space is smaller.
        /// Units are in the caller's responsive UI coordinate space.
        /// </summary>
        public static Vector2 BattleReferencePortraitMaximum(Vector2 viewport, Vector2 available)
        {
            if (viewport.x <= 0f || viewport.y <= 0f || available.x <= 0f || available.y <= 0f)
                return Vector2.zero;
            // Reference sizing is authored in the shared Inspector policy, not
            // separately hard-coded in each presentation screen.
            var sizing = Load();
            float width = sizing != null ? sizing.HeroViewportWidth : .86f;
            float height = sizing != null ? sizing.HeroViewportHeight : .4f;
            return new Vector2(
                Mathf.Min(viewport.x * Mathf.Clamp(width, .1f, 1f), available.x),
                Mathf.Min(viewport.y * Mathf.Clamp(height, .1f, .8f), available.y));
        }

        public float ForStage(int stage)
        {
            if (StageScales == null || StageScales.Length == 0) return 1f;
            float scale = StageScales[Mathf.Clamp(stage, 1, StageScales.Length) - 1];
            return Positive(scale) ? scale : 1f;
        }
        public float MaximumScale => ForStage(MonsterGrowth.MaxEvolutionStage);
        public bool TryGetBattleFinalFormMeasure(Sprite sprite, out BattleFinalFormMeasure measure)
        {
            measure = default;
            if (sprite == null) return false;
            if (_battleFinalFormMeasures == null)
            {
                _battleFinalFormMeasures = new Dictionary<Sprite, BattleFinalFormMeasure>();
                if (BattleFinalForms != null)
                    foreach (var entry in BattleFinalForms)
                        if (entry.Sprite != null && Positive(entry.OpticalSpan) && ValidCoreX(entry.CoreX))
                            _battleFinalFormMeasures[entry.Sprite] = entry;
            }
            return _battleFinalFormMeasures.TryGetValue(sprite, out measure);
        }
        public Vector2 WorldSize(int stage) => WorldReferenceSize * ForStage(stage) * ContextFill(MonsterSizeContext.World);

        public bool TryGetForm(Sprite sprite, out SpriteForm form)
        {
            EnsureLookup();
            if (sprite != null && _forms.TryGetValue(sprite, out form)) return true;
            form = default; return false;
        }
        public bool TryGetForm(Sprite sprite, out MonsterDefinition monster, out int stage)
        {
            bool found = TryGetForm(sprite, out SpriteForm form);
            monster = form.Monster; stage = found ? form.Stage : 1; return found;
        }

        public Rect VisibleBounds(Sprite sprite, Rect fallback)
        {
            EnsureAdjustmentLookups();
            if (sprite != null && _visibleOverrides.TryGetValue(sprite, out Rect overridden)) return overridden;
            if (sprite == null && SpriteAdjustments != null)
                foreach (var adjustment in SpriteAdjustments)
                    if (adjustment.Sprite == null && adjustment.OverrideVisibleBounds && ValidRect(adjustment.VisibleBounds)) return adjustment.VisibleBounds;
            if (_theme == null) _theme = CommerceUiTheme.Load();
            if (sprite != null && TryGetForm(sprite, out _) && _theme != null && _theme.TryVisibleBounds(sprite, out Rect authored)) fallback = authored;
            return ValidRect(fallback) ? fallback : new Rect(0, 0, 1, 1);
        }

        public Vector2 GroundContact(Sprite sprite, Rect visible)
        {
            EnsureAdjustmentLookups();
            if (sprite != null && _groundOverrides.TryGetValue(sprite, out Vector2 overridden)) return overridden;
            if (sprite == null && SpriteAdjustments != null)
                foreach (var adjustment in SpriteAdjustments)
                    if (adjustment.Sprite == null && adjustment.OverrideGroundContact && UnitPoint(adjustment.GroundContact)) return adjustment.GroundContact;
            return new Vector2(visible.center.x, visible.yMin);
        }

        /// <summary>Full image size in a shared maximum-stage slot, using the visible body's longest axis as the size unit.</summary>
        public Vector2 FitSpriteSize(Sprite sprite, Rect fallback, Vector2 maximum, MonsterSizeContext context = MonsterSizeContext.Interface,
            int maximumStage = MonsterGrowth.MaxEvolutionStage)
        {
            if (sprite == null || !Positive(maximum.x) || !Positive(maximum.y)) return Vector2.zero;
            Rect visible = VisibleBounds(sprite, fallback);
            Vector2 pixels = sprite.rect.size, body = Vector2.Scale(pixels, visible.size);
            float fill = ContextFill(context);
            if (!TryGetForm(sprite, out SpriteForm form))
                return pixels * (Mathf.Min(maximum.x / body.x, maximum.y / body.y) * fill);
            // The same square capacity fits both wide and tall artwork without a per-family or per-stage crop.
            float stage = ForStage(Mathf.Min(form.Stage, maximumStage)) / ForStage(maximumStage);
            float size = Mathf.Min(maximum.x, maximum.y) * stage * fill;
            return pixels * (size / Mathf.Max(body.x, body.y));
        }

        public bool FitWorldSprite(SpriteRenderer renderer, Vector3 ground)
        {
            if (renderer == null || !TryGetForm(renderer.sprite, out _)) return false;
            Vector2 size = FitSpriteSize(renderer.sprite, new Rect(0, 0, 1, 1),
                WorldReferenceSize * MaximumScale, MonsterSizeContext.World);
            Vector3 scale = renderer.transform.lossyScale;
            Vector3 bounds = renderer.sprite.bounds.size;
            float width = bounds.x * Mathf.Abs(scale.x), height = bounds.y * Mathf.Abs(scale.y);
            if (width <= .000001f || height <= .000001f || size.x <= 0f || size.y <= 0f) return false;

            float x = size.x / width, y = size.y / height;
            bool resized = Mathf.Abs(x - 1f) >= .00001f || Mathf.Abs(y - 1f) >= .00001f;
            if (resized)
            {
                Vector3 local = renderer.transform.localScale;
                renderer.transform.localScale = new Vector3(local.x * x, local.y * y, local.z);
            }
            Vector3 correction = ground - WorldGroundPoint(renderer);
            if (correction.sqrMagnitude <= .0000000001f) return resized;
            renderer.transform.position += correction;
            return true;
        }

        public Vector3 WorldGroundPoint(SpriteRenderer renderer)
        {
            Rect visible = VisibleBounds(renderer.sprite, new Rect(0, 0, 1, 1));
            return renderer.transform.TransformPoint(WorldSpritePoint(renderer, GroundContact(renderer.sprite, visible)));
        }

        public static Vector3 WorldSpritePoint(SpriteRenderer renderer, Vector2 point)
        {
            Bounds bounds = renderer.sprite.bounds;
            return new Vector3((bounds.min.x + bounds.size.x * point.x) * (renderer.flipX ? -1f : 1f),
                (bounds.min.y + bounds.size.y * point.y) * (renderer.flipY ? -1f : 1f), 0f);
        }

        private float ContextFill(MonsterSizeContext context)
        {
            // Battle World is the visual-size baseline for every monster UI socket.
            // A screen can still opt into its own Inspector fill; exploration keeps
            // a smaller world-space default for camera and collision clearance.
            float fill = context == MonsterSizeContext.World ? .8f : .9f;
            if (Contexts != null)
            {
                if (context != MonsterSizeContext.World)
                    foreach (var setting in Contexts)
                        if (setting.Context == MonsterSizeContext.Battle && Positive(setting.Fill))
                        { fill = setting.Fill; break; }
                foreach (var setting in Contexts)
                    if (setting.Context == context && Positive(setting.Fill))
                    { fill = setting.Fill; break; }
            }
            return Mathf.Clamp(fill, .025f, 1f);
        }

        // Index the author's sprite overrides once, keeping first-valid-entry precedence.
        // The public InvalidateCache method already handles Inspector and authoring updates.
        private void EnsureAdjustmentLookups()
        {
            if (_visibleOverrides != null && _groundOverrides != null) return;
            int capacity = SpriteAdjustments?.Length ?? 0;
            var visible = new Dictionary<Sprite, Rect>(capacity);
            var ground = new Dictionary<Sprite, Vector2>(capacity);
            if (SpriteAdjustments != null)
                foreach (var adjustment in SpriteAdjustments)
                {
                    Sprite key = adjustment.Sprite;
                    if (key == null) continue;
                    if (adjustment.OverrideVisibleBounds && ValidRect(adjustment.VisibleBounds) && !visible.ContainsKey(key))
                        visible.Add(key, adjustment.VisibleBounds);
                    if (adjustment.OverrideGroundContact && UnitPoint(adjustment.GroundContact) && !ground.ContainsKey(key))
                        ground.Add(key, adjustment.GroundContact);
                }
            _visibleOverrides = visible;
            _groundOverrides = ground;
        }

        private void EnsureLookup()
        {
            if (_forms != null) return;
            _forms = new Dictionary<Sprite, SpriteForm>();
            if (Forms == null) return;
            foreach (var form in Forms)
                if (form.Sprite != null && form.Monster != null && form.Stage > 0 && !_forms.ContainsKey(form.Sprite)) _forms.Add(form.Sprite, form);
        }
        public void InvalidateCache() { _forms = null; _theme = null; _battleFinalFormMeasures = null; _visibleOverrides = null; _groundOverrides = null; }
        private void OnEnable() => InvalidateCache();
        private void OnValidate() => InvalidateCache();

        public bool IsValid(out string error)
        {
            error = null;
            if (StageScales == null || StageScales.Length < 5) error = "Author at least five increasing stage sizes.";
            else for (int i = 0; i < StageScales.Length; i++)
                if (!Positive(StageScales[i]) || i > 0 && StageScales[i] <= StageScales[i - 1])
                { error = "Stage sizes must be positive, finite and increasing."; break; }
            if (error != null) return false;
            if (!Positive(WorldReferenceSize.x) || !Positive(WorldReferenceSize.y)) error = "World reference dimensions must be positive and finite.";
            if (!Positive(HeroViewportWidth) || HeroViewportWidth > 1f ||
                !Positive(HeroViewportHeight) || HeroViewportHeight > .8f)
                error = "Hero viewport width and height must be finite, positive fractions.";
            var sprites = new HashSet<Sprite>();
            if (Forms == null || BattleFinalForms == null || SpriteAdjustments == null || Contexts == null) error = "Sizing tables cannot be null.";
            if (error != null) return false;
            foreach (var form in Forms)
                if (form.Sprite == null || form.Monster == null || form.Stage < 1 || form.Stage > StageScales.Length || !sprites.Add(form.Sprite))
                { error = "Each sprite needs one valid family and stage."; return false; }
            sprites.Clear();
            foreach (var measure in BattleFinalForms)
                if (measure.Sprite == null || !Positive(measure.OpticalSpan) || measure.OpticalSpan > 1f ||
                    !ValidCoreX(measure.CoreX) || !sprites.Add(measure.Sprite))
                { error = "Each battle silhouette needs one valid optical span and horizontal body interval."; return false; }
            sprites.Clear();
            foreach (var adjustment in SpriteAdjustments)
                if (adjustment.Sprite == null || !sprites.Add(adjustment.Sprite) ||
                    adjustment.OverrideVisibleBounds && !ValidRect(adjustment.VisibleBounds) ||
                    adjustment.OverrideGroundContact && !UnitPoint(adjustment.GroundContact))
                { error = "Body and ground overrides must use finite normalized sprite coordinates."; return false; }
            var contexts = new HashSet<MonsterSizeContext>();
            foreach (var setting in Contexts)
                if (!Enum.IsDefined(typeof(MonsterSizeContext), setting.Context) || !Positive(setting.Fill) || setting.Fill > 1f || !contexts.Add(setting.Context))
                { error = "Context fills must be unique, positive and no greater than one."; return false; }
            return true;
        }
        private static bool Positive(float value) => value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool ValidCoreX(Vector2 interval) => interval.x >= 0f && interval.y <= 1f && interval.x < interval.y;
        private static bool UnitPoint(Vector2 point) => !float.IsNaN(point.x) && !float.IsNaN(point.y) && point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f;
        private static bool ValidRect(Rect rect) => Positive(rect.width) && Positive(rect.height) && UnitPoint(rect.min) && UnitPoint(rect.max);
        public static MonsterStageSizing Load() => Resources.Load<MonsterStageSizing>("Aevareth/UI/MonsterStageSizing");
    }
}
