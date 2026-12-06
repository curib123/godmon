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
            ["last-lattice-spear"] = (550, 245, -3),
            ["bent-light-cathedral"] = (565, 234, -3),
            ["terminal-grid-shear"] = (567, 228, -5),
            ["basilisk-fang"] = (505, 238, -4),
            ["heavenly-cataclysm"] = (586, 268, -4),
            ["divine-sky-collapse"] = (584, 240, -6),
            ["infinite-abyss"] = (612, 240, -3),
            ["poseidon-breaker"] = (626, 203, -5),
            ["celestial-extinction"] = (587, 257, -7),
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
            ["world-tree"] = (625, 282, -4),
            ["briar-labyrinth"] = (583, 222, -3),
            ["tidal-grave"] = (620, 207, -5),
            ["blue-shelf"] = (592, 215, -5),
            ["unspoken-sentence"] = (518, 244, -3),
            ["four-fangs"] = (567, 246, -6),
            ["fable-concertina"] = (610, 230, -2),
            ["world-geode"] = (574, 194, -5),
            ["silent-frequency"] = (525, 236, -2)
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

        private static void RefineUltimateDirect(Spec spec, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float r = spec.release, c = spec.contact, v = spec.recovery;
            var edge = score.Sprites[1];
            switch (spec.motion)
            {
                case "split-wing":
                    float last = spec.strikeMarkers[^1];
                    score.CasterLift = Curve(0, 0, r, 12, .45f, 62, c, 9, last - .058f, 69, last, 24, v, 13, .96f, 0, 1, 0);
                    score.CasterLean = Curve(0, 0, r, -12, c, 14, last - .045f, -16, last, -9, v, 5, 1, 0);
                    edge.Rotation = Curve(0, -32, .65f, -8, 1, 7);
                    edge.MeleeReach = new Vector2(.47f, .70f);
                    float reverseStart = Mathf.Lerp(c, last, .68f);
                    var reverse = Row(spec, root, frames, 2, 4, SkillAuthoredSequence.Anchor.Caster,
                        reverseStart, last + .04f, 386, new Vector2(64, 26), false,
                        Curve(0, .57f, .52f, 1.04f, 1, .73f), Curve(0, 0, .29f, .87f, .76f, .92f, 1, 0));
                    reverse.Rotation = Curve(0, 64, .57f, 26, 1, -22);
                    reverse.MeleeReach = new Vector2(.39f, .66f);
                    score.Sprites = score.Sprites.Append(reverse).ToArray();
                    break;
                case "long-night-bite":
                    score.CasterAdvance = Curve(0, 0, r, 0, .37f, .48f, .47f, .54f, .53f, .82f,
                        c, 1, c + .08f, 1, v, .45f, .96f, 0, 1, 0);
                    score.CasterOpacity = Curve(0, 1, r, 1, .34f, .42f, .46f, .52f, c - .026f, 1, 1, 1);
                    score.CasterLift = Curve(0, 0, r, 0, .43f, 41, .49f, 27, c, 2, v, 7, .95f, 0, 1, 0);
                    edge.Rotation = Curve(0, -21, .59f, 25, 1, -14);
                    edge.MeleeReach = new Vector2(.58f, .66f);
                    break;
                case "continental-shoulder":
                    var fault = score.Sprites[0];
                    fault.Offset = new Vector2(24, -57);
                    fault.Travel = new Vector2(30, 85);
                    fault.TravelProgress = Curve(0, 0, .40f, .19f, .76f, .82f, 1, 1);
                    fault.Opacity = Curve(0, 0, .22f, .87f, .74f, .97f, 1, .79f);
                    score.CasterAdvance = Curve(0, 0, r, 0, .42f, .24f, .50f, .41f, c, 1, c + .11f, 1,
                        v, .66f, .97f, 0, 1, 0);
                    score.CasterLift = Curve(0, 0, r, 0, .44f, -9, .53f, 8, c, 4, v, 0, 1, 0);
                    score.CasterLean = Curve(0, 0, r, -6, .47f, -13, c, 19, c + .08f, 17, v, 1, 1, 0);
                    edge.Size = new Vector2(612, 563);
                    edge.Offset = new Vector2(113, 18);
                    edge.Rotation = Curve(0, -8, .52f, -29, .82f, -11, 1, 7);
                    edge.ScaleX = Curve(0, .69f, .58f, .94f, 1, 1.06f);
                    edge.Opacity = Curve(0, .63f, .29f, .94f, .86f, .98f, 1, .84f);
                    edge.MeleeReach = new Vector2(.44f, .55f);
                    edge.EnemyMeleeReach = new Vector2(.52f, .66f);
                    break;
                case "sliver-waltz":
                    score.CasterAdvance = Curve(0, 0, r, 0, .38f, .63f, .44f, .39f, .49f, .77f, c, 1,
                        c + .065f, 1, v, .51f, .97f, 0, 1, 0);
                    score.CasterLift = Curve(0, 0, r, 3, .37f, 27, .43f, 8, .49f, 38, c, 3, v, 22, .98f, 0, 1, 0);
                    score.CasterLean = Curve(0, 0, r, -7, .37f, 13, .44f, -11, c, 14, c + .08f, 12, v, -5, 1, 0);
                    edge.Rotation = Curve(0, 24, .28f, -16, .63f, 18, 1, 7);
                    edge.MeleeReach = new Vector2(.50f, .72f);
                    break;
            }
        }

        private static void ShapeLargeFormation(string motion, SkillAuthoredSequence.SpriteTrack shape, float[] strikes)
        {
            switch (motion)
            {
                case "briar-labyrinth":
                    shape.ScaleX = Curve(0, .55f, .58f, 1.04f, .81f, .76f, 1, .66f);
                    shape.ScaleY = Curve(0, .3f, .31f, .84f, .76f, 1, 1, .7f);
                    shape.Rotation = Curve(0, -12, .44f, 5, .75f, -4, 1, 0);
                    ApproachReceiver(shape, new Vector2(-31, 78));
                    break;
                case "tidal-grave":
                    shape.ScaleX = Curve(0, .84f, .61f, .97f, .81f, .63f, 1, 1.03f);
                    shape.ScaleY = Curve(0, .62f, .59f, 1.01f, .85f, .93f, 1, .47f);
                    shape.Rotation = Curve(0, -16, .61f, 26, 1, 54);
                    ApproachReceiver(shape, new Vector2(34, 104));
                    break;
                case "blue-shelf":
                    shape.ScaleX = Curve(0, .48f, .45f, .88f, .82f, 1.08f, 1, 1.02f);
                    shape.ScaleY = Curve(0, .65f, .26f, .78f, .81f, 1.03f, 1, .72f);
                    shape.Rotation = Curve(0, -23, .54f, -14, .82f, 7, 1, 14);
                    ApproachReceiver(shape, new Vector2(-64, 148));
                    break;
                case "unspoken-sentence":
                    shape.ScaleX = Curve(0, .79f, .43f, .96f, .76f, .74f, 1, .40f);
                    shape.ScaleY = Curve(0, .56f, .58f, .97f, .86f, .81f, 1, .62f);
                    shape.Rotation = Curve(0, 31, .34f, -14, .65f, -32, .86f, 0, 1, 9);
                    ApproachReceiver(shape, new Vector2(-84, 59));
                    break;
                case "four-fangs":
                    shape.ScaleX = Curve(0, .71f, .28f, 1.14f, .73f, 1, 1, .52f);
                    shape.ScaleY = Curve(0, .42f, .39f, 1.02f, .78f, 1.01f, 1, .71f);
                    shape.Rotation = Curve(0, -27, .58f, -8, .80f, 8, 1, 0);
                    ApproachReceiver(shape, new Vector2(28, 130));
                    break;
                case "fable-concertina":
                    shape.ScaleX = Curve(0, .33f, .39f, .94f, .58f, 1.05f, .79f, .92f, 1, .25f);
                    shape.ScaleY = Curve(0, .79f, .58f, .95f, .83f, .94f, 1, .73f);
                    shape.Rotation = Curve(0, -9, .43f, 13, .73f, 7, 1, -8);
                    ApproachReceiver(shape, new Vector2(112, 61));
                    break;
                case "world-geode":
                    shape.ScaleX = Curve(0, .68f, .47f, .78f, .79f, .95f, 1, 1.06f);
                    shape.ScaleY = Curve(0, .37f, .47f, .93f, .79f, 1.12f, 1, .71f);
                    shape.Rotation = Curve(0, 12, .48f, -15, .81f, -5, 1, 3);
                    ApproachReceiver(shape, new Vector2(-38, 117));
                    break;
                case "silent-frequency":
                    shape.ScaleX = Curve(0, .45f, .28f, .86f, .70f, 1.08f, 1, .88f);
                    shape.ScaleY = Curve(0, .67f, .53f, 1, .78f, .94f, 1, .18f);
                    shape.Rotation = Curve(0, -8, .35f, -7, .57f, 0, 1, 0);
                    ApproachReceiver(shape, new Vector2(94, 22));
                    break;
                case "last-lattice-spear":
                    shape.ScaleX = Curve(0, .67f, .44f, 1.02f, .65f, .85f, 1, .42f);
                    shape.ScaleY = Curve(0, .52f, .56f, 1, .88f, 1.06f, 1, .97f);
                    shape.Rotation = Curve(0, 11, .41f, 7, .68f, -9, 1, -13);
                    ApproachReceiver(shape, new Vector2(42, 94));
                    break;
                case "bent-light-cathedral":
                    shape.ScaleX = Curve(0, .71f, .32f, .88f, .63f, 1.11f, .82f, .96f, 1, .56f);
                    shape.ScaleY = Curve(0, .92f, .55f, 1.03f, .80f, .96f, 1, .87f);
                    shape.Rotation = Curve(0, -19, .27f, -4, .52f, 8, .76f, -10, 1, 4);
                    shape.Opacity = Curve(0, .28f, .29f, .69f, .71f, .78f, 1, 0);
                    break;
                case "terminal-grid-shear":
                    shape.ScaleX = Curve(0, .54f, .34f, .68f, .58f, 1.10f, .72f, .96f, 1, .72f);
                    shape.ScaleY = Curve(0, .87f, .59f, .90f, .76f, 1.09f, 1, .41f);
                    shape.Rotation = Curve(0, 19, .43f, -8, .61f, -5, .86f, 15, 1, 19);
                    ApproachReceiver(shape, new Vector2(32, 14));
                    break;
                case "basilisk-fang":
                    shape.ScaleX = Curve(0, .49f, .41f, .86f, .75f, .96f, 1, .81f);
                    shape.ScaleY = Curve(0, .63f, .55f, 1, .84f, 1.15f, 1, .83f);
                    shape.Rotation = Curve(0, -16, .38f, -10, .82f, 4, 1, 10);
                    ApproachReceiver(shape, new Vector2(-40, 80));
                    break;
                case "heavenly-cataclysm":
                    shape.ScaleX = Curve(0, .73f, .46f, 1.06f, .69f, 1, .81f, .72f, 1, .81f);
                    shape.ScaleY = Curve(0, .59f, .62f, .93f, .78f, 1.09f, 1, 1.04f);
                    shape.Opacity = Curve(0, .26f, .3f, .8f, .78f, .91f, 1, 0);
                    break;
                case "divine-sky-collapse":
                    shape.ScaleX = StrikeWidths(shape, strikes, .80f, 1.07f);
                    shape.ScaleY = Curve(0, .63f, .37f, 1, .78f, 1.09f, 1, .78f);
                    shape.Rotation = Curve(0, -12, .36f, 7, .65f, -5, 1, 0);
                    ApproachReceiver(shape, new Vector2(32, 34));
                    break;
                case "infinite-abyss":
                    shape.Offset.y += 76;
                    shape.ScaleX = Curve(0, .52f, .40f, .95f, .59f, 1.08f, .77f, .89f, 1, .45f);
                    shape.ScaleY = Curve(0, .63f, .46f, 1, .68f, .86f, 1, .4f);
                    shape.Rotation = Curve(0, -12, .50f, -4, .74f, 6, 1, 14);
                    shape.Opacity = Curve(0, .24f, .27f, .69f, .82f, .62f, 1, 0);
                    break;
                case "poseidon-breaker":
                    shape.ScaleX = Curve(0, .50f, .38f, .76f, .71f, 1, 1, 1.1f);
                    shape.ScaleY = Curve(0, .6f, .62f, 1.08f, .79f, 1.03f, 1, .75f);
                    shape.Opacity = Curve(0, .22f, .19f, .64f, .75f, .8f, 1, 0);
                    ApproachReceiver(shape, new Vector2(-98, 32));
                    break;
                case "celestial-extinction":
                    shape.ScaleX = Curve(0, .58f, .35f, .94f, .68f, 1.06f, 1, .6f);
                    shape.ScaleY = Curve(0, .72f, .52f, .89f, .82f, 1.04f, 1, .75f);
                    shape.Rotation = Curve(0, 13, .55f, -7, .80f, 5, 1, -9);
                    ApproachReceiver(shape, new Vector2(55, 178));
                    break;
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
