using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>Fits the visible artwork; the padded texture never determines its feet.</summary>
    public static class MonsterSilhouetteLayout
    {
        private static Material _divineSilhouette;

        internal static void SetDivineSilhouette(Image image, bool visible)
        {
            if (image == null) return;
            if (visible && _divineSilhouette == null) _divineSilhouette = CommerceUiTheme.Load()?.DivineSilhouette;
            if (_divineSilhouette == null) return;
            if (visible) image.material = _divineSilhouette;
            else if (image.material == _divineSilhouette) image.material = null;
        }

        public static void Fit(Image image, Sprite sprite, Rect visible, Vector2 ground, Vector2 maximum,
            MonsterSizeContext context = MonsterSizeContext.Interface) =>
            FitTinted(image,sprite,visible,ground,maximum,Color.white,context);

        public static void FitTinted(Image image, Sprite sprite, Rect visible, Vector2 ground, Vector2 maximum, Color tint,
            MonsterSizeContext context = MonsterSizeContext.Interface, int maximumStage = Adventure.MonsterGrowth.MaxEvolutionStage)
        {
            if (image == null) return;
            image.sprite = sprite; image.enabled = sprite != null;
            if (image.GetComponent<Button>() == null) image.raycastTarget = false;
            if (sprite == null) return;
            if (visible.width <= 0 || visible.height <= 0) visible = new Rect(0,0,1,1);
            var sizing = MonsterStageSizing.Load();
            if (sizing != null) visible = sizing.VisibleBounds(sprite, visible);
            Vector2 pixels = sprite.rect.size;
            Vector2 size = sizing != null ? sizing.FitSpriteSize(sprite, visible, maximum, context, maximumStage) :
                pixels * Mathf.Min(maximum.x / (pixels.x * visible.width), maximum.y / (pixels.y * visible.height));
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = sizing != null ? sizing.GroundContact(sprite, visible) : new Vector2(visible.center.x, visible.yMin);
            rect.anchoredPosition = ground; rect.sizeDelta = size; rect.localScale = Vector3.one;
            image.type = Image.Type.Simple; image.preserveAspect = true; image.color = tint;
        }

        /// <summary>Projects a painted landmark into the monster's bottom-left-anchored layout space.</summary>
        public static Vector2 PaintedPoint(Image background, Vector2 normalized, RectTransform artParent)
        {
            var rect = background.rectTransform;
            Rect bounds = background.GetPixelAdjustedRect();
            Vector2 drawnSize = bounds.size;
            if (background.preserveAspect)
            {
                Vector2 pixels = background.sprite.rect.size;
                drawnSize = pixels * Mathf.Min(bounds.width / pixels.x, bounds.height / pixels.y);
            }
            Vector2 origin = bounds.min + Vector2.Scale(bounds.size - drawnSize, rect.pivot);
            Vector3 world = rect.TransformPoint(origin + Vector2.Scale(drawnSize, normalized));
            return (Vector2)artParent.InverseTransformPoint(world) - artParent.rect.min;
        }

        /// <summary>Fits the main portrait within the safe space around its painted ground contact.</summary>
        public static void FitHero(Image image, Sprite sprite, Rect visible, Vector2 ground, Vector2 referenceMaximum,
            Rect clearance, MonsterSizeContext context)
        {
            if (image == null) return;
            FitTinted(image, sprite, visible, ground, referenceMaximum, image.color, context);
            var sizing = MonsterStageSizing.Load();
            if (sizing == null || !sizing.TryGetForm(sprite, out _)) return;

            var rect = image.rectTransform;
            visible = sizing.VisibleBounds(sprite, visible);
            Vector2 below = Vector2.Scale(rect.sizeDelta, rect.pivot - visible.min);
            Vector2 above = Vector2.Scale(rect.sizeDelta, visible.max - rect.pivot);
            float scale = 1f;
            if (below.x > 0f) scale = Mathf.Min(scale, (ground.x - clearance.xMin) / below.x);
            if (above.x > 0f) scale = Mathf.Min(scale, (clearance.xMax - ground.x) / above.x);
            if (below.y > 0f) scale = Mathf.Min(scale, (ground.y - clearance.yMin) / below.y);
            if (above.y > 0f) scale = Mathf.Min(scale, (clearance.yMax - ground.y) / above.y);
            rect.sizeDelta *= Mathf.Max(0f, scale);
        }

        /// <summary>Fits within a saved parent-local slot without changing tint, input or animation scale.</summary>
        public static bool FitInRect(Image image, Sprite sprite, Rect visible, Rect slot,
            MonsterSizeContext context = MonsterSizeContext.Interface, int maximumStage = Adventure.MonsterGrowth.MaxEvolutionStage)
        {
            if (image == null || sprite == null || slot.width <= 0 || slot.height <= 0) return false;
            var sizing = MonsterStageSizing.Load();
            if (sizing == null || !sizing.TryGetForm(sprite, out _)) return false;
            visible = sizing.VisibleBounds(sprite, visible);
            Vector2 size = sizing.FitSpriteSize(sprite, visible, slot.size, context, maximumStage);
            Vector2 contact = sizing.GroundContact(sprite, visible);
            var parent = image.rectTransform.parent as RectTransform;
            Vector2 ground = new Vector2(slot.center.x + size.x * (contact.x - visible.center.x),
                slot.yMin + size.y * (contact.y - visible.yMin));
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = contact; rect.sizeDelta = size;
            rect.anchoredPosition = ground - (parent != null ? parent.rect.min : Vector2.zero);
            image.sprite = sprite; image.type = Image.Type.Simple; image.preserveAspect = true;
            return true;
        }
    }
}
