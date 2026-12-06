using System;
using System.Collections.Generic;
using System.Linq;
using Aevareth.UI;
using UnityEngine;
using static Aevareth.Editor.CinematicAssetAuthoring;

namespace Aevareth.Editor
{
    public static partial class PipelineSkillProduction
    {
        private static readonly Dictionary<string, (float Size, float Height, float Lean)> LargeFormations = new()
        {
            ["thunderhead-verdict"] = (512, 228, -5),
            ["hurricane-eye"] = (544, 182, -3),
            ["spirewind-tornado"] = (526, 203, -4),
            ["molten-fault"] = (530, 170, -5),
            ["gravewake-phantom"] = (540, 223, -2),
            ["breakwater-tsunami"] = (546, 214, -4),
            ["iceberg-rise"] = (530, 242, -4),
            ["whitecrag-avalanche"] = (524, 209, -5),
            ["needlestorm-rain"] = (510, 226, -2),
            ["meteor-crown"] = (540, 224, -5),
            ["world-tree"] = (625, 282, -4)
        };

        private static void LargeFormationScore(Spec spec, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            var (size, height, lean) = LargeFormations[spec.motion];
            float release = spec.release, contact = spec.contact, recovery = spec.recovery;
            if (spec.hits > 1)
            {
                if (spec.strikeMarkers == null || spec.strikeMarkers.Length != spec.hits || spec.strikeMarkers[^1] >= recovery)
                    throw new InvalidOperationException(spec.productionId + " needs one marker per hit before recovery.");
                score.StrikeMarkers = spec.strikeMarkers;
                contact = spec.strikeMarkers[^1];
            }
            float end = Mathf.Min(recovery, contact + .12f / spec.duration);

            score.CasterAnimatesAfterContact = true;
            score.CasterLean = Curve(0, 0, release - .08f, lean, release + .06f, -lean * .5f, spec.contact, 0, 1, 0);
            score.CasterScaleY = Curve(0, 1, release - .08f, .97f, release + .045f, 1.03f, spec.contact, 1, 1, 1);

            var charge = Row(spec, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, spec.preparation, release,
                245, new Vector2(48, 42), false, Curve(0, .76f, .66f, 1, 1, 1), Curve(0, 0, .22f, .9f, 1, .8f));
            // The two middle rows form one continuous silhouette. Native emitters handle all resolved contacts.
            bool tree = spec.motion == "world-tree";
            float formationEnd = tree ? Mathf.Lerp(release, contact, .72f) : end;
            int formationFrames = tree ? 4 : 8;
            var formation = Track(root, spec.tracks[1], frames.Skip(4).Take(formationFrames).ToArray(), SkillAuthoredSequence.Anchor.TargetGround,
                release, formationEnd, Vector2.one * size, new Vector2(0, height), Fps(spec, formationFrames, release, formationEnd), false, false,
                Curve(0, .86f, .48f, 1, 1, 1), Curve(0, .34f, .27f, .89f, .79f, .95f, 1, 0));
            ShapeLargeFormation(spec.motion, formation, score.StrikeMarkers);
            var settle = Row(spec, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster, recovery, .985f,
                180, new Vector2(38, -25), false, Curve(0, .96f, 1, .82f), Curve(0, .55f, .45f, .4f, 1, 0));
            score.Sprites = new[] { charge, formation, settle };
            if (tree)
            {
                formation.Offset.y -= 35;
                formation.Travel = new Vector2(0, 35);
                formation.TravelProgress = Curve(0, 0, 1, 1);
                formation.ScaleX = Curve(0, .41f, .55f, .88f, .85f, 1.08f, 1, 1);
                formation.ScaleY = Curve(0, .56f, .42f, .92f, 1, 1.05f);
                var spear = Row(spec, root, frames, 2, 4, SkillAuthoredSequence.Anchor.Target,
                    formationEnd - .065f, contact, 385, new Vector2(0, 258), false,
                    Curve(0, .7f, .48f, .82f, 1, 1), Curve(0, 0, .24f, .96f, 1, 1));
                spear.Rotation = Curve(0, -66, 1, -88);
                spear.Travel = new Vector2(0, -234);
                spear.TravelProgress = Curve(0, 0, .4f, .13f, .76f, .62f, 1, 1);
                score.Sprites = new[] { charge, formation, spear, settle };
            }
        }

        private static void GodspeedScore(Spec spec, SkillAuthoredSequence score)
        {
            var strikes = spec.strikeMarkers;
            float r = spec.release, first = strikes[0], second = strikes[1], last = strikes[2];
            score.StrikeMarkers = strikes;
            score.CasterAdvance = Curve(0, 0, r, 0, first - .05f, .76f, first, 1,
                second - .04f, .91f, second, 1, last - .055f, .79f, last, 1, last + .07f, 1, .94f, .13f, 1, 0);
            score.CasterLift = Curve(0, 0, r, 0, first - .035f, 31, first, 4, second - .026f, 19,
                second, 0, last - .08f, 55, last, 3, last + .07f, 3, .92f, 0, 1, 0);
            score.CasterOpacity = Curve(0, 1, r - .035f, 1, r + .027f, 0, first - .038f, 0,
                first, 1, second, 1, last - .085f, .62f, last - .025f, 1, 1, 1);
            score.CasterLean = Curve(0, 0, r, -8, first, 10, second, -7, last - .075f, -12, last, 15,
                last + .07f, 9, .92f, -3, 1, 0);
            score.Sprites[1].End = last + .035f;
            score.Sprites[1].FramesPerSecond = Fps(spec, 4, r, score.Sprites[1].End);
            score.Sprites[1].Opacity = Curve(0, 1, .59f, .8f, .68f, .36f, .91f, .87f, 1, 0);
        }

        private static void ShapeLargeFormation(string motion, SkillAuthoredSequence.SpriteTrack shape, float[] strikes)
        {
            switch (motion)
            {
                case "thunderhead-verdict":
                    // The cloud remains over the receiver as the split bolt lengthens into the floor.
                    shape.ScaleX = Curve(0, .83f, .53f, 1, .84f, .94f, 1, .86f);
                    shape.ScaleY = Curve(0, .92f, .72f, 1.08f, 1, 1);
                    break;
                case "hurricane-eye":
                    shape.ScaleX = Curve(0, .8f, .59f, 1.07f, 1, .92f);
                    shape.ScaleY = Curve(0, .71f, .6f, .83f, 1, .71f);
                    shape.Rotation = Curve(0, -4, .56f, 4, 1, -2);
                    break;
                case "spirewind-tornado":
                    shape.ScaleY = Curve(0, .85f, .43f, 1.03f, 1, .92f);
                    shape.ScaleX = StrikeWidths(shape, strikes, .89f, 1.05f);
                    shape.Rotation = Curve(0, -5, .38f, 5, .76f, -4, 1, 1);
                    break;
                case "molten-fault":
                    shape.ScaleX = Curve(0, .81f, .63f, 1.02f, 1, .95f);
                    shape.ScaleY = Curve(0, .76f, .71f, 1.02f, 1, .91f);
                    break;
                case "gravewake-phantom":
                    shape.ScaleX = Curve(0, 1.02f, .59f, 1.07f, .84f, .91f, 1, .87f);
                    shape.Opacity = Curve(0, .15f, .34f, .68f, .75f, .8f, 1, 0);
                    ApproachReceiver(shape, new Vector2(3, -33));
                    break;
                case "breakwater-tsunami":
                    shape.ScaleX = Curve(0, .84f, .60f, 1.06f, 1, .91f);
                    shape.ScaleY = Curve(0, .88f, .74f, 1.02f, 1, .82f);
                    ApproachReceiver(shape, new Vector2(-49, 4));
                    break;
                case "iceberg-rise":
                    shape.ScaleX = Curve(0, .89f, .72f, 1.02f, 1, .97f);
                    shape.ScaleY = Curve(0, .85f, .71f, 1.05f, 1, 1);
                    // The dense slab fills the inside edge of the opponent's space and leaves it visible through the ice.
                    shape.Offset.x = -56f;
                    shape.Opacity = Curve(0, .24f, .27f, .58f, .72f, .64f, 1, 0);
                    ApproachReceiver(shape, new Vector2(-14, -54));
                    break;
                case "whitecrag-avalanche":
                    shape.ScaleX = StrikeWidths(shape, strikes, .86f, 1.03f);
                    shape.Rotation = Curve(0, -7, .59f, -1, 1, 1);
                    ApproachReceiver(shape, new Vector2(36, 66));
                    break;
                case "needlestorm-rain":
                    shape.ScaleX = StrikeWidths(shape, strikes, .88f, 1.01f);
                    shape.ScaleY = Curve(0, .92f, .52f, 1.03f, 1, 1);
                    shape.Opacity = Curve(0, .34f, .27f, .9f, .80f, .96f, .93f, .82f, 1, 0);
                    break;
                case "meteor-crown":
                    shape.ScaleX = Curve(0, .82f, .72f, 1, 1, 1.04f);
                    shape.ScaleY = Curve(0, .96f, .71f, 1.07f, 1, .9f);
                    ApproachReceiver(shape, new Vector2(22, 104));
                    break;
            }
        }

        private static void ApproachReceiver(SkillAuthoredSequence.SpriteTrack shape, Vector2 lead)
        {
            shape.Offset += lead;
            shape.Travel = -lead;
            shape.TravelProgress = Curve(0, 0, .31f, .09f, .72f, .69f, .89f, 1, 1, 1);
        }

        private static AnimationCurve StrikeWidths(SkillAuthoredSequence.SpriteTrack shape, float[] strikes, float rest, float spread)
        {
            var width = Curve(0, rest, 1, rest);
            foreach (float strike in strikes)
            {
                float age = Mathf.InverseLerp(shape.Start, shape.End, strike);
                width.AddKey(new Keyframe(age - .042f, rest, 0, 0));
                width.AddKey(new Keyframe(age, spread, 0, 0));
                width.AddKey(new Keyframe(age + .047f, rest, 0, 0));
            }
            return width;
        }
    }
}
