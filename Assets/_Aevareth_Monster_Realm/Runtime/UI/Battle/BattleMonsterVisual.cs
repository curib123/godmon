using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>Keeps the existing animated UI socket while drawing its canonical art with a SpriteRenderer.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Image))]
    public sealed class BattleMonsterVisual : BaseMeshEffect
    {
        [SerializeField] private SpriteRenderer _renderer;
        [SerializeField] private bool _flipX;
        [SerializeField] private float _depthOffset = -.02f;
        private Image _image;
        private Color _arenaTint = Color.white;
        private Sprite _fittedSprite;
        private Vector2 _fittedSize, _fittedPivot;
        private bool _fittedFlipX;
        private float _fittedDepthOffset;

        public SpriteRenderer Renderer => _renderer;
        public bool FlipX => _flipX;

        /// <summary>Used by explicit authoring; the visual child is never created at runtime.</summary>
        public void ConfigureRenderer(SpriteRenderer renderer)
        {
            _renderer = renderer;
            _fittedSprite = null;
            Synchronize();
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public void SetFacing(bool flipX)
        {
            _flipX = flipX;
            Synchronize();
        }

        public Vector2 FacingPoint(Vector2 canonicalPoint) =>
            _flipX ? new Vector2(1f - canonicalPoint.x, canonicalPoint.y) : canonicalPoint;

        internal void SetArenaTint(Color tint) => _arenaTint = tint;

        /// <summary>Copies presentation state only; gameplay and choreography continue owning the Image socket.</summary>
        public void Synchronize()
        {
            if (_renderer == null) return;
            if (_image == null) _image = GetComponent<Image>();
            Sprite sprite = _image != null ? _image.overrideSprite : null;
            bool visible = isActiveAndEnabled && _image != null && _image.isActiveAndEnabled && sprite != null;
            if (_renderer.enabled != visible) _renderer.enabled = visible;
            if (!visible) return;
            if (_renderer.sprite != sprite) _renderer.sprite = sprite;
            if (_renderer.flipX != _flipX) _renderer.flipX = _flipX;
            if (_renderer.flipY) _renderer.flipY = false;
            Color tint = _image.color;
            tint.r *= _arenaTint.r;
            tint.g *= _arenaTint.g;
            tint.b *= _arenaTint.b;
            tint.a *= _image.canvasRenderer.GetInheritedAlpha();
            if (!_renderer.color.Equals(tint)) _renderer.color = tint;

            RectTransform socket = _image.rectTransform;
            Vector2 size = socket.rect.size, pivot = socket.pivot;
            // The animated socket already moves and scales its child. Refit only when the sprite or socket geometry changes.
            if (Application.isPlaying && _fittedSprite == sprite && _fittedSize.Equals(size) &&
                _fittedPivot.Equals(pivot) && _fittedFlipX == _flipX && _fittedDepthOffset == _depthOffset) return;
            _fittedSprite = sprite;
            _fittedSize = size;
            _fittedPivot = pivot;
            _fittedFlipX = _flipX;
            _fittedDepthOffset = _depthOffset;
            Vector2 pixels = sprite.rect.size;
            Vector2 nativePivot = new Vector2(sprite.pivot.x / pixels.x, sprite.pivot.y / pixels.y);
            Vector2 offset = Vector2.Scale(FacingPoint(nativePivot) - pivot, size);
            Transform visual = _renderer.transform;
            visual.localPosition = new Vector3(offset.x, offset.y, _depthOffset);
            visual.localRotation = Quaternion.identity;
            float pixelsPerUnit = sprite.pixelsPerUnit;
            visual.localScale = new Vector3(size.x * pixelsPerUnit / pixels.x, size.y * pixelsPerUnit / pixels.y, 1f);
        }

        public override void ModifyMesh(VertexHelper vertices)
        {
            // A missing authored renderer leaves the original Image usable. The Image stays
            // enabled for the existing animation, status, capture and skill owners.
            if (IsActive() && _renderer != null) vertices.Clear();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Canvas.willRenderCanvases += Synchronize;
            Synchronize();
        }

        protected override void OnDisable()
        {
            Canvas.willRenderCanvases -= Synchronize;
            if (_renderer != null) _renderer.enabled = false;
            base.OnDisable();
        }

        private void LateUpdate() => Synchronize();
    }
}
