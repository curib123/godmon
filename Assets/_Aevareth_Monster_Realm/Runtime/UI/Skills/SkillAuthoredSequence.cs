using System;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>Editable visual tracks sampled by the existing battle clock. No gameplay authority.</summary>
    [DisallowMultipleComponent]
    public sealed partial class SkillAuthoredSequence : MonoBehaviour
    {
        public enum Anchor { Caster, Target, Projectile, TargetGround, Beam }

        [Serializable]
        public sealed class SpriteTrack
        {
            public Image Image;
            [Tooltip("Retained source artwork replaced by authored particles at contact.")]
            public bool Suppressed, EndAtContact;
            public Sprite[] Frames = Array.Empty<Sprite>();
            public Anchor Anchor;
            public Vector2 Offset;
            public Vector2 Travel;
            [Tooltip("Optional timing curve for local travel. Reduced motion samples the end of the path.")]
            public AnimationCurve TravelProgress;
            [Tooltip("Reference pixel size. Beam width follows the live sockets and height controls its thickness.")]
            public Vector2 Size = new Vector2(240, 240);
            [Range(0, 1)] public float Start, End = 1;
            public float FramesPerSecond = 12;
            public bool Loop, Aim;
            [Tooltip("Fly from the release pose to the target over this track's own Start/End window.")]
            public bool IndependentFlight;
            [Tooltip("Additional arc height for this member of a volley, in portrait reference pixels.")]
            public float FlightLaneHeight;
            [Tooltip("Late extension of a caster-held striking edge toward the target. X and Y are fractions of the remaining distance between the animated cast socket and the hit socket.")]
            public Vector2 MeleeReach;
            [Tooltip("Optional far-side reach for the front-facing form. Zero uses Melee Reach on both sides.")]
            public Vector2 EnemyMeleeReach;
            [Tooltip("Swing a far caster's illustrated edge down toward the near receiver. The edge turns around its animated cast socket during the late release.")]
            public bool TurnMeleeDownstage;
            public AnimationCurve Scale = AnimationCurve.Linear(0, 1, 1, 1);
            [Tooltip("Additional local X/Y stretch, multiplied by Scale. Reduced motion keeps the initial values.")]
            public AnimationCurve ScaleX = AnimationCurve.Linear(0, 1, 1, 1);
            public AnimationCurve ScaleY = AnimationCurve.Linear(0, 1, 1, 1);
            [Tooltip("Degrees added to the aiming angle, mirrored with the caster. Reduced motion keeps the initial angle.")]
            public AnimationCurve Rotation = AnimationCurve.Linear(0, 0, 1, 0);
            [Tooltip("Optional tint multiplied by the authored Image color. No gradient preserves that color.")]
            public Gradient ColorOverLife;
            public AnimationCurve Opacity = AnimationCurve.Linear(0, 1, 1, 0);

            [NonSerialized] private Image _sampledImage;
            [NonSerialized] private Color _authoredColor;

            internal void SampleColor(float age, bool softFlash)
            {
                if (_sampledImage != Image)
                {
                    RestoreColor();
                    _sampledImage = Image;
                    _authoredColor = Image.color;
                }
                Color tint = _authoredColor * (ColorOverLife != null ? ColorOverLife.Evaluate(age) : Color.white);
                tint.a *= Mathf.Clamp01(Opacity.Evaluate(age)) * (softFlash ? .45f : 1);
                Image.color = tint;
            }

            internal void RestoreColor()
            {
                if (_sampledImage != null) _sampledImage.color = _authoredColor;
                _sampledImage = null;
            }
        }

        [Serializable]
        public sealed class ParticleTrack
        {
            public ParticleSystem System;
            public bool Suppressed, Impact, Essential, Bright, SuppressWhenBlocked, OnlyWhenBlocked;
            [Tooltip("Rotate this contact fan into the incoming attack direction.")]
            public bool AlignToTravel;
            [Tooltip("Place this activation above the caster's visible silhouette.")]
            public bool AboveCaster;
            [NonSerialized] internal bool WasVisible;
            public Anchor Anchor;
            public Vector2 Offset;
            [Range(0, 1)] public float Start, End = 1;
            [NonSerialized] internal Vector3 BaseScale;
            [NonSerialized] internal bool HasBaseScale;
        }

        [Tooltip("Uniform size of this skill's cast artwork (sprites, meshes, trails and particles). 1 keeps the authored size; tune each skill to its own animation. Positions, timing and gameplay are unchanged.")]
        [Range(.25f, 2f)] public float EffectScale = 1f;
        [Tooltip("Share of the screen width to move the caster's own activation label toward the arena centre.")]
        [Range(0f, .15f)] public float SelfFeedbackInset;
        [Tooltip("Off (default): once the target reacts, the caster holds its at-contact pose until the cast ends. On: the caster keeps following its own curves after contact, so it can strike in sequence and return home smoothly before the cast ends.")]
        public bool CasterAnimatesAfterContact;
        public AnimationCurve CasterLift = AnimationCurve.Linear(0, 0, 1, 0);
        [Tooltip("Fraction of the layout's safe direct-strike displacement; 0 is home, 1 is contact.")]
        public AnimationCurve CasterAdvance = AnimationCurve.Linear(0, 0, 1, 0);
        public AnimationCurve CasterLean = AnimationCurve.Linear(0, 0, 1, 0);
        public AnimationCurve CasterScaleX = AnimationCurve.Linear(0, 1, 1, 1);
        public AnimationCurve CasterScaleY = AnimationCurve.Linear(0, 1, 1, 1);
        [Tooltip("Caster visibility multiplier; 0 hides the monster, e.g. inside a covering effect. The original colour is restored after every cast.")]
        public AnimationCurve CasterOpacity = AnimationCurve.Linear(0, 1, 1, 1);
        [Tooltip("Camera tracks are applied only during the short attack-contact accent; preparation and self-effects keep the arena still.")]
        public AnimationCurve CameraZoom = AnimationCurve.Linear(0, 1, 1, 1);
        public AnimationCurve CameraPanX = AnimationCurve.Linear(0, 0, 1, 0);
        public AnimationCurve CameraPanY = AnimationCurve.Linear(0, 0, 1, 0);
        public AnimationCurve CameraTilt = AnimationCurve.Linear(0, 0, 1, 0);
        [Tooltip("Camera displacement in reference pixels, sampled at contact and recovery.")]
        public AnimationCurve CameraShake = AnimationCurve.Linear(0, 0, 1, 0);
        [Tooltip("Progress between release and contact; endpoints are pinned to the caster and target.")]
        public AnimationCurve ProjectileProgress = AnimationCurve.Linear(0, 0, 1, 1);
        [Tooltip("Vertical arc height in reference pixels; positive values arch upwards.")]
        public float ProjectileArc;
        [Tooltip("Height along the flight path, as a fraction of Projectile Arc. An empty curve uses a parabola.")]
        public AnimationCurve ProjectileArcShape;
        public bool AuthoredTargetReaction;
        public AnimationCurve TargetRecoil = AnimationCurve.Linear(0, 0, 1, 0);
        public AnimationCurve TargetLift = AnimationCurve.Linear(0, 0, 1, 0);
        public AnimationCurve TargetLean = AnimationCurve.Linear(0, 0, 1, 0);
        public AnimationCurve TargetScaleX = AnimationCurve.Linear(0, 1, 1, 1);
        public AnimationCurve TargetScaleY = AnimationCurve.Linear(0, 1, 1, 1);
        public Vector2 EmissionOffset;
        [Tooltip("Keeps the lower edge of caster-anchored cast sprites clear of the monster's visible head.")]
        public bool AnchorCasterSpritesAboveMonster;
        [Min(0f)] public float CasterTopGap = 12f;
        public SpriteTrack[] Sprites = Array.Empty<SpriteTrack>();
        public ParticleTrack[] Particles = Array.Empty<ParticleTrack>();
        [Tooltip("Contact effects use procedural particle materials instead of animated impact sheets.")]
        public bool UseParticleImpacts;
        public ParticleTrack[] ImpactParticles = Array.Empty<ParticleTrack>();
        [Tooltip("Normalized contact times for a multi-hit cast, starting with the first gameplay hit.")]
        public float[] StrikeMarkers = Array.Empty<float>();
        [Tooltip("Allow the optional warm GPU glints on contact.")]
        public bool ShowContactGlints = true;
        // In battle only accepted hits can start a pulse. Standalone previews sample the full score.
        [NonSerialized] public int LastResolvedStrike = int.MaxValue;
        private int _previousStrike = -1;
        public SkillImpactGraph ImpactGraph;
        private RectTransform _rect;
        private float _previousTime = -1;
        private Vector2 _strikeDelta, _pivotToCenter;
        private float _facing;
        private float _casterTopFromHitPoint;

        public void ConfigureCasterMotion(Vector2 strikeDelta, Vector2 pivotToCenter,
            bool enemyCaster, float casterTopFromHitPoint = 0f)
        {
            _strikeDelta = strikeDelta;
            _pivotToCenter = pivotToCenter;
            _facing = enemyCaster ? -1 : 1;
            _casterTopFromHitPoint = Mathf.Max(0f, casterTopFromHitPoint);
        }

        public Vector2 ProjectilePoint(Vector2 from, Vector2 to, float time, float release, float contact)
            => ProjectilePoint(from, to, time, release, contact, 0);

        private Vector2 ProjectilePoint(Vector2 from, Vector2 to, float time, float release, float contact, float lane)
        {
            float flight = Mathf.InverseLerp(release, contact, time);
            if (flight <= 0) return from;
            if (flight >= 1) return to;
            float progress = Mathf.Clamp01(ProjectileProgress.Evaluate(flight));
            float arch = 4 * progress * (1 - progress);
            float height = ProjectileArcShape != null && ProjectileArcShape.length > 1 ? ProjectileArcShape.Evaluate(progress) : arch;
            return Vector2.Lerp(from, to, progress) + Vector2.up * (height * ProjectileArc + arch * lane);
        }

        private Vector2 EmissionPoint(Vector2 origin, float time, float direction, bool reduced)
        {
            var offset = new Vector2(EmissionOffset.x * direction, EmissionOffset.y);
            if (reduced) return origin + offset;
            Vector2 scale = new Vector2(Mathf.Clamp(CasterScaleX.Evaluate(time), .85f, 1.15f),
                Mathf.Clamp(CasterScaleY.Evaluate(time), .85f, 1.15f));
            Vector2 rotated = Quaternion.Euler(0, 0, CasterLean.Evaluate(time) * direction) *
                Vector2.Scale(_pivotToCenter + offset, scale);
            return origin - _pivotToCenter + rotated + Vector2.up * CasterLift.Evaluate(time) +
                _strikeDelta * CasterAdvance.Evaluate(time);
        }

        public void Sample(Vector2 from, Vector2 to, float time, float duration, float release, float contact, bool reduced,
            bool softFlash, bool blocked = false, Vector2? targetGround = null)
        {
            if (_rect == null) _rect = (RectTransform)transform;
            float direction = _facing == 0 ? to.x < from.x ? -1 : 1 : _facing;
            // Reconstruct the release pose analytically so slow frames and caster recovery
            // cannot drag an airborne projectile's launch point across the arena.
            Vector2 casterCenter = from;
            Vector2 origin = from;
            Vector2 launch = EmissionPoint(origin, release, direction, reduced);
            from = EmissionPoint(from, time, direction, reduced);
            Vector2 projectile = time < release ? from : ProjectilePoint(launch, to, time, release, contact);
            SampleDepth(from, launch, to, projectile, targetGround ?? to, time, duration, release, contact, direction, reduced, softFlash);
            foreach (var track in Sprites)
            {
                if (track.Image == null) continue;
                bool visible = !track.Suppressed && !(track.EndAtContact && time >= contact) &&
                    time >= track.Start && time < track.End && track.Frames.Length > 0;
                track.Image.enabled = visible;
                if (!visible) continue;
                float age = Mathf.InverseLerp(track.Start, track.End, time);
                int frame = Mathf.FloorToInt((time - track.Start) * duration * track.FramesPerSecond);
                frame = track.Loop ? frame % track.Frames.Length : Mathf.Min(frame, track.Frames.Length - 1);
                track.Image.sprite = track.Frames[frame];
                if (track.Anchor == Anchor.Beam)
                {
                    SampleBeam(track, from, to, time, release, contact, age, reduced);
                    track.SampleColor(age, softFlash);
                    continue;
                }
                var travel = track.TravelProgress;
                float progress = travel == null || travel.length == 0 ? age : reduced ? 1 : Mathf.Clamp01(travel.Evaluate(age));
                Vector2 offset = track.Offset + track.Travel * progress;
                if (AnchorCasterSpritesAboveMonster && track.Anchor == Anchor.Caster)
                {
                    float halfHeight = track.Size.y * EffectScale * _rect.rect.height / 1920f * .5f *
                        Mathf.Max(1f, track.Scale != null ? track.Scale.Evaluate(age) : 1f);
                    // Follow the caster's visible head precisely rather than
                    // retaining the old fixed 420px offset on smaller stages.
                    offset.y = _casterTopFromHitPoint +
                        Mathf.Max(0f, CasterTopGap) + halfHeight + 3f;
                }
                bool ownFlight = track.IndependentFlight && track.Anchor == Anchor.Projectile;
                float launchTime = ownFlight ? track.Start : release;
                float landingTime = ownFlight ? track.End : contact;
                float lane = ownFlight && !reduced ? track.FlightLaneHeight : 0;
                Vector2 trackLaunch = ownFlight ? EmissionPoint(origin, launchTime, direction, reduced) : launch;
                Vector2 trackPoint = ownFlight ? ProjectilePoint(trackLaunch, to, time, launchTime, landingTime, lane) : projectile;
                Vector2 point = Point(track.Anchor, from, to, trackPoint, targetGround ?? to) + new Vector2(offset.x * direction, offset.y);
                float tiltDownstage = 0;
                Vector2 reach = direction < 0 && track.EnemyMeleeReach != Vector2.zero ? track.EnemyMeleeReach : track.MeleeReach;
                if (track.Anchor == Anchor.Caster && (reach != Vector2.zero || track.TurnMeleeDownstage))
                {
                    float extension = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.26f, .94f, age));
                    Vector2 attackVector = to - from;
                    if (direction < 0 && attackVector.y < 0 && track.TurnMeleeDownstage && !track.Aim)
                    {
                        // A horizontal mirror keeps a rising blade rising. Swing it across the
                        // mirrored lane into the actual descending lane without inverting the art.
                        float slope = Mathf.Atan2(-attackVector.y, Mathf.Abs(attackVector.x)) * Mathf.Rad2Deg;
                        tiltDownstage = Mathf.Min(90f, 2 * slope) * extension;
                        point = from + (Vector2)(Quaternion.Euler(0, 0, tiltDownstage) * (point - from));
                    }
                    point += Vector2.Scale(attackVector, reach) * extension;
                }
                var rect = track.Image.rectTransform;
                rect.anchoredPosition = Local(point);
                rect.sizeDelta = Vector2.Scale(track.Size * EffectScale, _rect.rect.size / new Vector2(1080, 1920));
                float motionAge = reduced ? 0 : age;
                float scale = Mathf.Max(0, track.Scale.Evaluate(age));
                float scaleX = Mathf.Max(0, track.ScaleX?.Evaluate(motionAge) ?? 1);
                float scaleY = Mathf.Max(0, track.ScaleY?.Evaluate(motionAge) ?? 1);
                rect.localScale = new Vector3(scale * scaleX * (track.Aim ? 1 : direction), scale * scaleY, scale);
                Vector2 aim = to - from;
                if (track.Aim && track.Anchor == Anchor.Projectile && time >= launchTime)
                {
                    aim = ProjectilePoint(trackLaunch, to, time + .001f, launchTime, landingTime, lane) -
                        ProjectilePoint(trackLaunch, to, time - .001f, launchTime, landingTime, lane);
                    if (aim.sqrMagnitude < .000001f) aim = to - trackLaunch;
                }
                float angle = track.Aim ? Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg : 0;
                angle += (track.Rotation?.Evaluate(motionAge) ?? 0) * direction + tiltDownstage;
                rect.localRotation = Quaternion.Euler(0, 0, angle);
                track.SampleColor(age, softFlash);
            }
            // Glows copy the frame each original track has just shown, so they cannot run ahead or behind it.
            SampleGlows(time, duration, reduced, softFlash);
            SampleParticles(Particles, from, to, projectile, time, duration, direction, reduced, softFlash, blocked, targetGround: targetGround);
            if (UseParticleImpacts)
            {
                int strike = 0;
                while (strike + 1 < StrikeMarkers.Length && strike < LastResolvedStrike &&
                       time >= StrikeMarkers[strike + 1]) strike++;
                float hit = strike > 0 ? StrikeMarkers[strike] : contact;
                float offset = hit - contact;
                // Tilt only directional wakes. Gravity, rising smoke and falling debris stay upright.
                Vector2 incoming = Vector2.Scale(to - launch, _rect.rect.size / new Vector2(1080, 1920)) * direction;
                float angle = Mathf.Atan2(incoming.y, incoming.x) * Mathf.Rad2Deg;
                float weight = 1f;
                if (!reduced && StrikeMarkers.Length > 1)
                {
                    float progress = strike / (float)(StrikeMarkers.Length - 1);
                    weight = Mathf.Lerp(.86f, 1.12f, progress);
                    // Alternate the rake of a combo, then drive the final accent down its true axis.
                    if (strike < StrikeMarkers.Length - 1) angle += (strike % 2 == 0 ? 9f : -9f) * direction;
                }
                SampleParticles(ImpactParticles, casterCenter, to, projectile, time, duration, direction, reduced,
                    softFlash, blocked, offset, strike != _previousStrike, angle, weight, targetGround);
                if (ImpactGraph != null)
                    ImpactGraph.Sample(Local(to), (time - hit) * duration,
                        ShowContactGlints && AllowsGpuGraph && !reduced && !blocked && time >= hit && time < 1, softFlash);
                _previousStrike = strike;
            }
            _previousTime = time;
        }

        private void SampleParticles(ParticleTrack[] tracks, Vector2 from, Vector2 to, Vector2 projectile,
            float time, float duration, float direction, bool reduced, bool softFlash, bool blocked,
            float beatOffset = 0f, bool newBeat = false, float attackAngle = 0f, float beatScale = 1f, Vector2? targetGround = null)
        {
            foreach (var track in tracks)
            {
                if (track.System == null) continue;
                bool visible = !track.Suppressed && (!reduced || track.Essential) && !(softFlash && track.Bright) &&
                    !(blocked && track.SuppressWhenBlocked) && (!track.OnlyWhenBlocked || blocked) &&
                    time >= track.Start + beatOffset && time < Mathf.Min(1, track.End + beatOffset);
                if (!visible)
                {
                    // A held or inactive frame should not repeatedly reset an already
                    // stopped emitter. Still clear any emitter Unity started externally.
                    if (track.WasVisible || track.System.isPlaying)
                        track.System.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    track.WasVisible = false;
                    continue;
                }
                Vector2 point = Point(track.Anchor, from, to, projectile, targetGround ?? to) + new Vector2(track.Offset.x * direction, track.Offset.y);
                if (track.AboveCaster) point.y += _casterTopFromHitPoint;
                track.System.transform.localPosition = new Vector3(Local(point).x, Local(point).y, -.1f);
                if (track.AlignToTravel) track.System.transform.localRotation = Quaternion.Euler(0, 0, attackAngle);
                if (track.Impact)
                    track.System.transform.localScale = new Vector3(_rect.rect.width / 1080f * direction * EffectScale * beatScale,
                        _rect.rect.height / 1920f * EffectScale * beatScale, 1);
                else if (!Mathf.Approximately(EffectScale, 1f))
                {
                    if (!track.HasBaseScale) { track.BaseScale = track.System.transform.localScale; track.HasBaseScale = true; }
                    track.System.transform.localScale = track.BaseScale * EffectScale;
                }
                float start = track.Start + beatOffset;
                bool restart = newBeat || !track.WasVisible || _previousTime < start || time < _previousTime;
                float seconds = (time - (restart ? start : _previousTime)) * duration;
                // A burst at t=0 needs a simulation step to be visible during the contact hold.
                if (restart && track.Impact) seconds += .001f;
                // Hit-stop samples the same timeline instant repeatedly; only
                // rebuild on entry/rewind, or advance when the clock has moved.
                if (restart || seconds > 0f)
                    track.System.Simulate(Mathf.Max(0, seconds), true, restart, false);
                track.WasVisible = true;
            }
        }

        private static Vector2 Point(Anchor anchor, Vector2 from, Vector2 to, Vector2 projectile, Vector2 targetGround) => anchor switch
        {
            Anchor.Caster => from,
            Anchor.Target => to,
            Anchor.TargetGround => targetGround,
            _ => projectile
        };
        private Vector2 Local(Vector2 point) => _rect.rect.min + Vector2.Scale(point / new Vector2(1080, 1920), _rect.rect.size);

        private void SampleBeam(SpriteTrack track, Vector2 from, Vector2 to, float time, float release, float contact,
            float age, bool reduced)
        {
            // Apply the viewport conversion before measuring the lane, so both ends stay on their sockets in portrait.
            float progress = Mathf.Clamp01(ProjectileProgress.Evaluate(Mathf.InverseLerp(release, contact, time)));
            Vector2 origin = Local(from);
            Vector2 span = (Local(to) - origin) * progress;
            var rect = track.Image.rectTransform;
            rect.anchoredPosition = origin + span * .5f;
            rect.sizeDelta = new Vector2(span.magnitude, track.Size.y * EffectScale * _rect.rect.height / 1920f);
            float thickness = Mathf.Max(0, track.Scale.Evaluate(age) * (track.ScaleY?.Evaluate(reduced ? 0 : age) ?? 1));
            rect.localScale = new Vector3(1, thickness * (span.x < 0 ? -1 : 1), 1);
            rect.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg);
        }

        public void ResetEffect()
        {
            ResetDepth();
            _previousTime = -1;
            _previousStrike = -1;
            LastResolvedStrike = int.MaxValue;
            _strikeDelta = _pivotToCenter = Vector2.zero;
            _facing = 0;
            foreach (var track in Sprites)
            {
                if (track.Image != null) track.Image.enabled = false;
                track.RestoreColor();
            }
            ResetGlows();
            ResetParticles(Particles);
            ResetParticles(ImpactParticles);
            if (ImpactGraph != null) ImpactGraph.ResetEffect();
        }
        private static void ResetParticles(ParticleTrack[] tracks)
        {
            foreach (var track in tracks)
            {
                track.WasVisible = false;
                if (track.System != null)
                {
                    track.System.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    if (track.HasBaseScale) track.System.transform.localScale = track.BaseScale;
                }
            }
        }
        private void OnDisable() => ResetEffect();
    }
}
