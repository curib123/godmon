using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>Draws one depth half of the authored shield orbit.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(CanvasRenderer))]
    public sealed class SkillShieldRibbon : MaskableGraphic
    {
        private const float Turn = 2f * Mathf.PI;

        [Tooltip("Draw full shield faces on the far side of the monster.")]
        public bool Rear;
        public ElementalShieldStyle Style;
        public Texture2D Current => Style != null ? Style.Master : null;
        public override Texture mainTexture => Current != null ? Current : base.mainTexture;

        private Vector2 _center, _radius;
        private float _flow, _envelope, _recoil, _impactSide;
        private bool _softFlash;

        public void SetSample(Vector2 center, Vector2 radius, float flow, float envelope, float recoil,
            bool reducedFlash, float impactSide)
        {
            if (Current == null || envelope <= .001f || radius.x < 1f || radius.y < 1f) { Hide(); return; }
            if (enabled && _center == center && _radius == radius && _flow == flow && _envelope == envelope &&
                _recoil == recoil && _softFlash == reducedFlash && _impactSide == impactSide) return;
            _center = center; _radius = radius;
            _flow = flow; _envelope = envelope; _recoil = recoil; _softFlash = reducedFlash;
            _impactSide = impactSide;
            enabled = true;
            SetVerticesDirty();
        }

        public void Hide()
        {
            _envelope = 0f;
            if (enabled) enabled = false;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_envelope <= .001f || Style == null) return;

            float phase = Mathf.Repeat(_flow / Mathf.Max(.1f, Style.Period), 1f) * Turn;
            float direction = Style.SpinDirection < 0 ? -1f : 1f;
            float opacity = _envelope * (_softFlash ? .59f : 1f);
            DrawShields(mesh, .38f + phase * direction, opacity);
        }

        private void DrawShields(VertexHelper mesh, float phase, float opacity)
        {
            int shieldCount = Style.FaceCount;
            float halfSize = Mathf.Min(_radius.x, _radius.y) * (shieldCount == 4 ? .43f : .54f);
            Color artwork = color;
            artwork.a *= opacity;
            for (int shield = 0; shield < shieldCount; shield++)
            {
                float angle = phase + shield * Turn / shieldCount;
                float depth = Mathf.Sin(angle);
                if (Rear != (depth < 0f)) continue;

                float side = Mathf.Cos(angle);
                var center = _center + new Vector2(side * _radius.x, -depth * _radius.y);
                float scale = .94f + .06f * depth + .06f * ImpactAt(side);
                float roll = side * .14f;
                var right = new Vector2(Mathf.Cos(roll), Mathf.Sin(roll)) * (halfSize * scale);
                var up = new Vector2(-right.y, right.x);
                int start = mesh.currentVertCount;
                mesh.AddVert(center - right - up, artwork, Vector2.zero);
                mesh.AddVert(center - right + up, artwork, Vector2.up);
                mesh.AddVert(center + right + up, artwork, Vector2.one);
                mesh.AddVert(center + right - up, artwork, Vector2.right);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
        }

        private float ImpactAt(float side)
        {
            float local = Mathf.Clamp01((1f + side * _impactSide) * .5f);
            return _recoil * Style.Recoil * local * local * local;
        }
    }
}
