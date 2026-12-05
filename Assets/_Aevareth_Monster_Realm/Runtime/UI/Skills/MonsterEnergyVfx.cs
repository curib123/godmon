using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>Pooled prefab rig. Copies art state; never changes the monster, its material, or combat.</summary>
    [DisallowMultipleComponent]
    public sealed class MonsterEnergyVfx : MonoBehaviour
    {
        public MonsterEnergyCatalog Catalog;
        public SpriteRenderer Rim, Aura;
        public ParticleSystem Particles;
        [Tooltip("Normalized body bounds are shared with the existing monster presentation.")]
        public MonsterStageSizing Sizing;
        private Image _target;
        private BattleMonsterVisual _visual;
        private MonsterEnergyCatalog.Style _style;
        private MaterialPropertyBlock _properties;
        private float _started, _exitAt = -1, _hitAt = -100, _fade = 1, _lastAge = -1;
        private bool _persistent, _activated;
        private static readonly int Primary = Shader.PropertyToID("_EnergyPrimary"), Secondary = Shader.PropertyToID("_EnergySecondary"),
            Data = Shader.PropertyToID("_EnergyData"), Frame = Shader.PropertyToID("_EnergyFrame"),
            Motion = Shader.PropertyToID("_EnergyMotion"), Mode = Shader.PropertyToID("_EnergyMode"), ParticleOpacity = Shader.PropertyToID("_Opacity");

        public string StyleId => _style != null ? _style.Id : string.Empty;
        public float Duration => _style != null ? _style.Duration : 0;
        public float Buildup => _style != null ? _style.Buildup : 0;
        public bool Finished { get; private set; }
        public float Opacity { get; private set; }

        public void Bind(Image target, string styleId, bool persistent)
        {
            var style = Catalog != null ? Catalog.Find(styleId) : null;
            if (_target == target && _style == style && _persistent == persistent) return;
            Stop(); _target = target; _style = style; _persistent = persistent;
            _visual = target != null ? target.GetComponent<BattleMonsterVisual>() : null;
            if (_style != null && _visual != null) Restart();
        }

        public void Restart()
        {
            _started = Time.unscaledTime; _exitAt = -1; _hitAt = -100; _fade = 1;
            _lastAge = -1; _activated = false; Finished = false;
            if (Particles != null && _style != null)
            {
                Particles.Simulate(0f, true, true, false);
                var renderer = Particles.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = _style.ParticleMaterial;
                var main = Particles.main; main.startColor = _style.Primary;
                main.startSizeX = .045f * _style.ParticleStretch.x;
                main.startSizeY = .045f * _style.ParticleStretch.y;
                var velocity = Particles.velocityOverLifetime; velocity.y = _style.ParticleRise;
                var emission = Particles.emission; emission.rateOverTime = _persistent ? _style.AmbientRate : 0;
            }
        }

        public bool BeginExit()
        {
            if (_exitAt < 0) _exitAt = Time.unscaledTime;
            return _style != null;
        }
        public void SetFade(float fade) => _fade = Mathf.Clamp01(fade);
        public void React() => _hitAt = Time.unscaledTime;
        public void Sample(float time, bool reducedMotion, bool reducedFlash) =>
            SampleAge(Mathf.Max(0, time - _started), reducedMotion, reducedFlash);

        public void SampleAge(float age, bool reducedMotion, bool reducedFlash)
        {
            if (_visual != null) _visual.Synchronize();
            var source = _visual != null ? _visual.Renderer : null;
            if (_style == null || source == null || source.sprite == null || _target == null) { Hide(); return; }
            if (age < _lastAge)
            {
                Particles.Simulate(0f, true, true, false);
                _activated = false;
                _lastAge = -1f;
            }
            float buildup = Mathf.SmoothStep(0, 1, age / _style.Buildup);
            float tail = _persistent ? 1 : 1 - Mathf.SmoothStep(0, 1, (age - _style.Buildup - _style.Hold) / _style.Fade);
            if (_exitAt >= 0) tail *= 1 - Mathf.SmoothStep(0, 1, (Time.unscaledTime - _exitAt) / Mathf.Min(.3f, _style.Fade));
            Finished = tail <= 0;
            Opacity = buildup * tail * _fade * source.color.a * (_target.isActiveAndEnabled && source.enabled ? 1 : 0);
            if (Finished || Opacity <= .001f) { Hide(); return; }

            // Separate rig follows the exact source transform and facing, including vanish/capture opacity.
            transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            Vector3 size = source.transform.lossyScale;
            transform.localScale = new Vector3(SafeRatio(size.x, parentScale.x), SafeRatio(size.y, parentScale.y), SafeRatio(size.z, parentScale.z));
            Rim.sprite = source.sprite; Rim.flipX = source.flipX; Rim.flipY = source.flipY;
            Rim.sortingLayerID = Aura.sortingLayerID = source.sortingLayerID;
            Rim.sortingOrder = source.sortingOrder + 1; Aura.sortingOrder = source.sortingOrder - 1;

            Rect visible = Sizing != null ? Sizing.VisibleBounds(source.sprite, new Rect(0, 0, 1, 1)) : new Rect(0, 0, 1, 1);
            Vector2 spriteSize = source.sprite.rect.size / source.sprite.pixelsPerUnit;
            Vector2 pivot = source.sprite.pivot / source.sprite.pixelsPerUnit;
            Vector2 center = Vector2.Scale(visible.center, spriteSize) - pivot;
            if (source.flipX) center.x = -center.x;
            if (source.flipY) center.y = -center.y;
            Vector2 body = Vector2.Scale(visible.size, spriteSize);
            Aura.transform.localPosition = center;
            Aura.transform.localScale = new Vector3(body.x * 1.48f / Aura.sprite.bounds.size.x,
                body.y * 1.38f / Aura.sprite.bounds.size.y, 1);
            Particles.transform.localPosition = center;
            Particles.transform.localScale = new Vector3(body.x, body.y, Mathf.Max(body.x, body.y));
            var particleRenderer = Particles.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sortingLayerID = source.sortingLayerID; particleRenderer.sortingOrder = source.sortingOrder + 2;

            _properties ??= new MaterialPropertyBlock();
            _properties.Clear();
            _properties.SetColor(Primary, _style.Primary); _properties.SetColor(Secondary, _style.Secondary);
            float hit = reducedFlash ? 0 : Mathf.Clamp01(1 - (Time.unscaledTime - _hitAt) / .28f);
            _properties.SetVector(Data, new Vector4(Opacity * (reducedFlash ? .5f : 1), (int)_style.Pattern, _style.Phase, hit));
            _properties.SetVector(Motion, new Vector4(reducedMotion || reducedFlash ? 0 : age * _style.Speed, _style.Rim, _style.Aura, buildup));
            _properties.SetVector(Frame, DataUtility.GetOuterUV(source.sprite));
            _properties.SetFloat(Mode, 0); Rim.SetPropertyBlock(_properties);
            _properties.SetFloat(Mode, 1); Aura.SetPropertyBlock(_properties);
            Rim.enabled = _style.Rim > 0; Aura.enabled = _style.Aura > 0;
            _properties.Clear(); _properties.SetFloat(ParticleOpacity, Opacity);
            particleRenderer.SetPropertyBlock(_properties);
            if (reducedMotion || reducedFlash)
                Particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            else
            {
                bool emit = _exitAt < 0 && _fade >= .99f && (_persistent || age <= _style.Buildup + _style.Hold);
                var emission = Particles.emission; emission.rateOverTime = emit && _persistent ? _style.AmbientRate : 0;
                if (emit && !_activated && age >= _style.Buildup) { Particles.Emit(_style.ActivationParticles); _activated = true; }
                // Manual bounded simulation keeps pooled auras independent of combat clocks and stalled frames.
                float step = _lastAge < 0 ? .001f : Mathf.Clamp(age - _lastAge, 0, .1f);
                Particles.Simulate(step, true, false, false);
            }
            _lastAge = age;
        }

        private static float SafeRatio(float value, float divisor) => Mathf.Abs(divisor) > .00001f ? value / divisor : 1;
        private void Hide()
        {
            if (Rim != null) Rim.enabled = false;
            if (Aura != null) Aura.enabled = false;
            if (Particles != null) Particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        public void Stop()
        {
            Hide(); _target = null; _visual = null; _style = null; Opacity = 0; Finished = true;
        }
        private void OnDisable() => Stop();
    }
}
