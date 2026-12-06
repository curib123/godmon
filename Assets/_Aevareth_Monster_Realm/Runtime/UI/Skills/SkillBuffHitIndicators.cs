using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>Clones one authored status mark per remaining hit or turn.</summary>
    [DisallowMultipleComponent]
    public sealed class SkillBuffHitIndicators : MonoBehaviour
    {
        [SerializeField] private Image _unit;
        [SerializeField] private Sprite[] _frames = Array.Empty<Sprite>();
        [SerializeField] private Color _accent = Color.white;
        [SerializeField, Range(0, 12)] private float _framesPerSecond = 4;
        [SerializeField, Range(0, 8)] private float _bob = 2;
        [SerializeField, Range(.12f, .4f)] private float _transition = .2f;

        [SerializeField] private SkillStatIcon _statTemplate;
        private SkillStatIcon.Effect _stat;
        private string _magnitude;
        private readonly List<SkillStatIcon> _statMarks = new List<SkillStatIcon>(5);
        private readonly List<Image> _marks = new List<Image>(5);
        private SkillBuffHitIndicators _design;
        private Sprite _shieldSprite;
        private int _visibleCount;
        private float _startedAt;
        private float _center, _size, _gap;

        private SkillBuffHitIndicators Design => _design != null ? _design : this;
        public int VisibleCount => _visibleCount;
        public Sprite UnitSprite => _statTemplate != null ? _statTemplate.StatSprite(_stat) :
            _shieldSprite != null ? _shieldSprite :
            Design._frames.Length > 0 ? Design._frames[0] : null;

        public bool HasStatTemplate => _statTemplate != null;

        internal void SetStat(SkillStatIcon.Effect stat)
        {
            if (_stat.Stat == stat.Stat && _stat.Delta == stat.Delta && _stat.Unit == stat.Unit &&
                _stat.Beneficial == stat.Beneficial) return;
            _stat = stat;
            _magnitude = stat.Magnitude;
            foreach (var mark in _statMarks) mark.Bind(stat, _magnitude);
        }
        internal Image GetUnit(int index) => index >= 0 && index < _visibleCount ? _marks[index] : null;

        public void Configure(Image unit, Sprite[] frames, Color accent, float framesPerSecond, float bob)
        {
            _unit = unit;
            _frames = frames;
            _accent = accent;
            _framesPerSecond = framesPerSecond;
            _bob = Mathf.Clamp(bob, 0f, 3f);
        }

        internal void SetDesign(SkillBuffHitIndicators design)
        {
            if (_design == design) return;
            _design = design;
            _startedAt = Time.unscaledTime;
        }

        internal void SetShieldSprite(Sprite sprite)
        {
            if (_shieldSprite == sprite) return;
            _shieldSprite = sprite;
            _startedAt = Time.unscaledTime;
        }

        internal void SetLayout(float center, float size, float gap)
        {
            _center = center;
            _size = size;
            _gap = gap;
        }

        internal void SetCount(int remaining)
        {
            remaining = _unit != null && UnitSprite != null ? Mathf.Max(0, remaining) : 0;
            if (remaining == _visibleCount) return;
            if (_visibleCount == 0) _startedAt = Time.unscaledTime;
            while (_marks.Count < remaining)
            {
                var mark = Instantiate(_unit, transform, false);
                mark.enabled = false;
                mark.gameObject.SetActive(true);
                _marks.Add(mark);
                if (_statTemplate != null)
                {
                    var stat = mark.GetComponent<SkillStatIcon>();
                    stat.Bind(_stat, _magnitude ?? string.Empty);
                    _statMarks.Add(stat);
                }
            }
            for (int index = remaining; index < _visibleCount; index++)
                _marks[index].gameObject.SetActive(false);
            _visibleCount = remaining;
        }

        internal void Sample(float time, bool reducedMotion, bool reducedFlash)
        {
            if (_visibleCount == 0) return;
            if (_statTemplate != null)
            {
                for (int index = 0; index < _visibleCount; index++)
                {
                    var mark = _marks[index];
                    float seat = index - (_visibleCount - 1f) * .5f;
                    var point = new Vector2(_center + seat * (_size + _gap), 0);
                    var size = Vector2.one * _size;
                    if (mark.rectTransform.anchoredPosition != point) mark.rectTransform.anchoredPosition = point;
                    if (mark.rectTransform.sizeDelta != size) mark.rectTransform.sizeDelta = size;
                    if (!mark.enabled) mark.enabled = true;
                    if (!mark.gameObject.activeSelf) mark.gameObject.SetActive(true);
                }
                return;
            }
            var design = Design;
            float age = Mathf.Max(0f, time - _startedAt);
            float enter = reducedMotion ? 1f : Mathf.SmoothStep(0f, 1f, age / _transition);
            float opacity = Mathf.Lerp(.78f, 1f, enter) * (reducedFlash ? .82f : 1f);
            bool hasShieldSprite = _shieldSprite != null;
            int frame = hasShieldSprite || reducedMotion ? 0 : Mathf.FloorToInt(age * design._framesPerSecond) % design._frames.Length;
            Sprite sprite = hasShieldSprite ? _shieldSprite : design._frames[frame];
            Color tint = hasShieldSprite ? Color.white : Color.Lerp(design._accent, Color.white, .8f);
            tint.a = opacity;
            for (int index = 0; index < _visibleCount; index++)
            {
                var mark = _marks[index];
                float seat = index - (_visibleCount - 1f) * .5f;
                float bob = reducedMotion ? 0f : Mathf.Sin(age * 2.3f + index * .45f) * design._bob * _size / 48f;
                Vector2 point = new Vector2(_center + seat * (_size + _gap), bob);
                Vector2 size = Vector2.one * (_size * Mathf.Lerp(.88f, 1f, enter));
                if (mark.sprite != sprite) mark.sprite = sprite;
                if (mark.rectTransform.anchoredPosition != point) mark.rectTransform.anchoredPosition = point;
                if (mark.rectTransform.sizeDelta != size) mark.rectTransform.sizeDelta = size;
                if (mark.color != tint) mark.color = tint;
                if (!mark.enabled) mark.enabled = true;
                if (!mark.gameObject.activeSelf) mark.gameObject.SetActive(true);
            }
        }

        private void OnDisable() => SetCount(0);
    }
}
