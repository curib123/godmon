using Aevareth.Adventure;

namespace Aevareth.Editor
{
    public static partial class SkillPresentationPolishAuthoring
    {
        // Angles and apertures describe the silhouette in the battle plane. A spear's wake follows
        // its incoming vector; a geyser, fall or ground fracture stays aligned with gravity.
        private enum Gesture { Pierce, Rake, Rise, Fall, Fracture, Orbit, Gather, Bloom, Seal }
        private readonly struct Contact
        {
            public readonly Gesture Gesture;
            public readonly float Angle, Aperture, Span;
            public readonly bool Grounded;
            public Contact(Gesture gesture, float angle, float aperture, float span, bool grounded = false)
            { Gesture = gesture; Angle = angle; Aperture = aperture; Span = span; Grounded = grounded; }

            public bool Axial => Gesture == Gesture.Pierce || Gesture == Gesture.Rake;
            public bool Inward => Gesture == Gesture.Gather || Gesture == Gesture.Seal;
            public bool Circular => Inward || Gesture == Gesture.Orbit || Gesture == Gesture.Bloom;
        }

        // Individually composed from the attack drawings: heading, sweep in degrees and footprint in reference pixels.
        private static Contact ContactFor(BattleSkill skill) => skill.Id switch
        {
            "crystal-ultimate-lattice-spear" => new Contact(Gesture.Pierce, -47, 64, 148),
            "wood-ultimate-bough-lever" => new Contact(Gesture.Rake, 38, 117, 168),
            "glass-ultimate-razor-refract" => new Contact(Gesture.Fracture, -37, 103, 162),
            "tech-ultimate-grid-shear" => new Contact(Gesture.Fall, -63, 91, 167),
            "light-ultimate-radiant-lance-charge" => new Contact(Gesture.Pierce, -6, 65, 183),
            "poison-ultimate-venomglass-dart" => new Contact(Gesture.Pierce, -74, 55, 129),
            "terra-ultimate-mesa-overturn" => new Contact(Gesture.Fracture, -69, 142, 175, grounded: true),
            "dragonic-ultimate-regal-piledive" => new Contact(Gesture.Fall, -72, 52, 153),
            "dark-ultimate-abyssal-orb" => new Contact(Gesture.Gather, -15, 296, 176),
            "water-ultimate-breakwater-tsunami" => new Contact(Gesture.Rake, 8, 133, 193, grounded: true),
            "mythic-ultimate-meteor-crown" => new Contact(Gesture.Fall, -81, 90, 182, grounded: true),
            "electric-ultimate-lightning-strike" => new Contact(Gesture.Fall, -86, 86, 162, grounded: true),
            "air-ultimate-spirewind-tornado" => new Contact(Gesture.Orbit, 63, 216, 159),
            "dark-ultimate-moonclaw-rend" => new Contact(Gesture.Rake, 39, 111, 171),
            "psychic-ultimate-orbitfall-breaker" => new Contact(Gesture.Seal, -61, 257, 186),
            "grass-leaf-dart" => new Contact(Gesture.Rake, 24, 74, 124),
            "metal-ferric-salvo" => new Contact(Gesture.Fracture, -24, 79, 106),
            "crystal-geode-eruption" => new Contact(Gesture.Rise, 90, 64, 125),
            "glass-shatter-bloom" => new Contact(Gesture.Fracture, -20, 108, 116),
            "tech-grid-shear" => new Contact(Gesture.Fall, -90, 43, 106),
            "dragonic-wyrmcoil-judgment" => new Contact(Gesture.Fracture, 76, 138, 156),
            "metal-alloy-reforge" => new Contact(Gesture.Seal, 90, 211, 140, grounded: true),
            "wood-heartwood-cadence" => new Contact(Gesture.Rise, 93, 115, 148, grounded: true),
            "glass-clearvault-ward" => new Contact(Gesture.Seal, 90, 138, 121, grounded: true),
            "electric-thunderhead-verdict" => new Contact(Gesture.Fall, -90, 72, 156, grounded: true),
            "air-hurricane-eye" => new Contact(Gesture.Orbit, 19, 316, 169, grounded: true),
            "air-spirewind-tornado" => new Contact(Gesture.Rise, 82, 141, 137, grounded: true),
            "fire-molten-fault" => new Contact(Gesture.Fracture, 76, 154, 166, grounded: true),
            "dark-gravewake-phantom" => new Contact(Gesture.Gather, -28, 208, 151),
            "water-breakwater-tsunami" => new Contact(Gesture.Rake, 12, 124, 180, grounded: true),
            "ice-iceberg-rise" => new Contact(Gesture.Rise, 96, 101, 162, grounded: true),
            "ice-whitecrag-avalanche" => new Contact(Gesture.Fall, -62, 132, 164, grounded: true),
            "ice-needlestorm-rain" => new Contact(Gesture.Fall, -90, 53, 133, grounded: true),
            "mythic-meteor-crown" => new Contact(Gesture.Fracture, 79, 157, 181, grounded: true),
            "grass-seed-lance" => new Contact(Gesture.Pierce, 0, 35, 154),
            "grass-leafsplit-volley" => new Contact(Gesture.Rake, -16, 96, 118),
            "grass-thornspire-barrage" => new Contact(Gesture.Rise, 76, 62, 146),
            "grass-rootbind-crush" => new Contact(Gesture.Rise, 103, 95, 168),
            "grass-bramblequake-stomp" => new Contact(Gesture.Fracture, 90, 161, 192),
            "grass-rootfist-barrage" => new Contact(Gesture.Pierce, -8, 65, 139),
            "grass-quakeroot-ring" => new Contact(Gesture.Gather, 12, 360, 191),
            "grass-thornbind" => new Contact(Gesture.Gather, 38, 245, 138),
            "grass-root-aegis" => new Contact(Gesture.Seal, 90, 164, 142),
            "grass-grovebark-bulwark" => new Contact(Gesture.Rise, 87, 117, 126),
            "grass-dawnpetal-mend" => new Contact(Gesture.Bloom, 82, 202, 119),

            "water-pressure-needle" => new Contact(Gesture.Pierce, 0, 28, 134),
            "water-abyssal-pressure-beam" => new Contact(Gesture.Rake, 7, 113, 176),
            "water-riptide-lance" => new Contact(Gesture.Orbit, 25, 218, 145),
            "water-tidal-hammerfin" => new Contact(Gesture.Fracture, 101, 146, 185),
            "water-torrent-combo" => new Contact(Gesture.Rake, 17, 94, 145),
            "water-tidebloom-surge" => new Contact(Gesture.Bloom, 75, 326, 182),
            "water-undertow-collapse" => new Contact(Gesture.Orbit, 12, 272, 108, grounded: true),
            "water-waterlogged-drag" => new Contact(Gesture.Fall, -84, 76, 119),
            "water-mirrorpool-shield" => new Contact(Gesture.Seal, 8, 360, 155),

            "fire-pyreclaw-swipe" => new Contact(Gesture.Rake, 32, 53, 157),
            "fire-cinder-brand" => new Contact(Gesture.Rise, 82, 58, 101),
            "fire-emberfist-flurry" => new Contact(Gesture.Pierce, 16, 84, 136),
            "fire-flarecaster-salvo" => new Contact(Gesture.Fracture, 84, 121, 148),
            "fire-cinderstorm-nova" => new Contact(Gesture.Bloom, 28, 360, 193),
            "fire-kiln-heart" => new Contact(Gesture.Gather, 88, 204, 114),
            "fire-ember-mantle" => new Contact(Gesture.Rise, 95, 131, 141),
            "fire-smoke-screen-hex" => new Contact(Gesture.Orbit, 172, 248, 127),

            "air-skyfang-blitz" => new Contact(Gesture.Fall, -62, 95, 178),
            "air-featherfan-flurry" => new Contact(Gesture.Rake, 24, 121, 136),
            "air-gale-talon-volley" => new Contact(Gesture.Pierce, -12, 52, 129),
            "air-swiftwing-rush" => new Contact(Gesture.Rise, 58, 66, 163),
            "air-skyspiral-cyclone" => new Contact(Gesture.Orbit, 105, 311, 184),
            "air-emberwake-gale" => new Contact(Gesture.Rise, 72, 107, 154),
            "air-vortex-snare" => new Contact(Gesture.Gather, -28, 285, 132),
            "air-eagle-eye" => new Contact(Gesture.Seal, 0, 184, 110),
            "air-zephyr-shell" => new Contact(Gesture.Orbit, 14, 270, 146),

            "electric-lightning-dash" => new Contact(Gesture.Pierce, -4, 48, 174),
            "electric-lightning-strike" => new Contact(Gesture.Fracture, 90, 166, 183),
            "electric-chainspark-lash" => new Contact(Gesture.Rake, -18, 128, 129),
            "electric-tidecall-arc" => new Contact(Gesture.Rake, 24, 79, 151),
            "electric-voltstride-knee" => new Contact(Gesture.Rise, 63, 67, 153),
            "electric-voltpunch-chain" => new Contact(Gesture.Pierce, 9, 73, 134),
            "electric-stormveil-surge" => new Contact(Gesture.Fall, -87, 121, 185),
            "electric-static-interference" => new Contact(Gesture.Gather, -16, 234, 129),
            "electric-capacitor-hum" => new Contact(Gesture.Bloom, 45, 212, 111),
            "electric-faraday-lattice" => new Contact(Gesture.Seal, 45, 360, 141),

            "ice-frostbite-fang" => new Contact(Gesture.Gather, -32, 174, 145),
            "ice-glacier-needle" => new Contact(Gesture.Pierce, 0, 44, 142),
            "ice-hailstep-volley" => new Contact(Gesture.Fracture, 94, 108, 137),
            "ice-rimeshard-volley" => new Contact(Gesture.Rake, 15, 88, 131),
            "ice-whiteout-basin" => new Contact(Gesture.Gather, 8, 360, 187),
            "ice-crystal-poise" => new Contact(Gesture.Bloom, 55, 224, 119),
            "ice-glacial-bastion" => new Contact(Gesture.Rise, 90, 88, 147),
            "ice-permafrost-seal" => new Contact(Gesture.Seal, 55, 284, 132),

            "light-sunpierce-ray" => new Contact(Gesture.Pierce, 0, 30, 159),
            "light-zenith-crown-ray" => new Contact(Gesture.Pierce, 0, 47, 161),
            "light-radiant-lance-charge" => new Contact(Gesture.Pierce, 8, 63, 177),
            "light-prism-lance-salvo" => new Contact(Gesture.Rake, -12, 88, 140),
            "light-dawnbreak-halo" => new Contact(Gesture.Bloom, 90, 360, 191),
            "light-dawnward-purge" => new Contact(Gesture.Rise, 90, 121, 133),
            "light-blinding-glare" => new Contact(Gesture.Seal, 8, 217, 121),
            "light-sanctum-aegis" => new Contact(Gesture.Orbit, 42, 332, 150),

            "dark-abyssal-orb" => new Contact(Gesture.Gather, -20, 360, 172),
            "dark-eclipse-shroud" => new Contact(Gesture.Orbit, 168, 335, 188),
            "dark-gloomshard-spread" => new Contact(Gesture.Gather, -2, 265, 135),
            "dark-hexfang-bite" => new Contact(Gesture.Seal, 125, 155, 132),
            "dark-moonclaw-rend" => new Contact(Gesture.Rake, -43, 56, 174),
            "dark-nightclaw-triple" => new Contact(Gesture.Rake, 30, 81, 137),
            "dark-nightraven-volley" => new Contact(Gesture.Rise, 126, 107, 159),
            "dark-wraithstep-slash" => new Contact(Gesture.Pierce, -19, 39, 154),
            "dark-hollow-curse" => new Contact(Gesture.Gather, -70, 211, 126),
            "dark-nightfall-pact" => new Contact(Gesture.Orbit, 34, 192, 117),
            "dark-umbral-veil" => new Contact(Gesture.Fall, -83, 128, 139),

            "poison-miasma-bloom" => new Contact(Gesture.Bloom, 74, 305, 172),
            "poison-nettle-lash" => new Contact(Gesture.Rake, -23, 70, 145),
            "poison-toxic-spore-rain" => new Contact(Gesture.Fall, -90, 92, 138),
            "poison-venom-rupture" => new Contact(Gesture.Fracture, 104, 148, 174),
            "poison-venomglass-dart" => new Contact(Gesture.Pierce, 9, 40, 119),
            "poison-venomthorn-spray" => new Contact(Gesture.Rake, 14, 118, 132),
            "poison-thornshell-ward" => new Contact(Gesture.Seal, 60, 263, 139),
            "poison-toxin-gland-surge" => new Contact(Gesture.Rise, 85, 86, 107),

            "psychic-echo-palm-series" => new Contact(Gesture.Pierce, 0, 90, 142),
            "psychic-foresight-palm" => new Contact(Gesture.Gather, 12, 180, 158),
            "psychic-mindquake-dome" => new Contact(Gesture.Bloom, 6, 360, 186),
            "psychic-mindwave-ripple" => new Contact(Gesture.Orbit, 10, 242, 138),
            "psychic-orbitfall-breaker" => new Contact(Gesture.Fracture, 90, 142, 184),
            "psychic-psyshard-sigil" => new Contact(Gesture.Seal, 45, 195, 130),
            "psychic-thought-siphon" => new Contact(Gesture.Gather, 156, 166, 122),
            "psychic-lucid-focus" => new Contact(Gesture.Seal, -45, 266, 114),
            "psychic-prism-mind-ward" => new Contact(Gesture.Orbit, 55, 305, 143),

            "terra-closing-escarpment" => new Contact(Gesture.Gather, 0, 276, 191),
            "terra-fault-shoulder" => new Contact(Gesture.Fracture, 32, 78, 159),
            "terra-mesa-overturn" => new Contact(Gesture.Fracture, 93, 157, 186),
            "terra-scree-skip" => new Contact(Gesture.Rake, 12, 47, 124),
            "terra-silt-burden" => new Contact(Gesture.Fall, -91, 71, 121),
            "terra-strata-lock" => new Contact(Gesture.Seal, 0, 187, 148),

            "wood-timberfall" => new Contact(Gesture.Fall, -90, 112, 174),
            "wood-bark-palisade" => new Contact(Gesture.Seal, 0, 194, 128),

            "dragonic-crest-forfeit" => new Contact(Gesture.Fall, -72, 101, 125),
            "dragonic-crown-vise" => new Contact(Gesture.Gather, 45, 360, 174),
            "dragonic-keel-drive" => new Contact(Gesture.Pierce, 9, 41, 157),
            "dragonic-overlap-coat" => new Contact(Gesture.Seal, -31, 304, 144),
            "dragonic-regal-piledive" => new Contact(Gesture.Fall, -89, 82, 188),
            "dragonic-scale-piston" => new Contact(Gesture.Pierce, 0, 68, 142),

            "mythic-fable-accordion" => new Contact(Gesture.Gather, -10, 214, 169),
            "mythic-foldstep-press" => new Contact(Gesture.Pierce, -26, 47, 148),
            "mythic-lastfold-descent" => new Contact(Gesture.Fall, -54, 62, 181),
            "mythic-loosened-legend" => new Contact(Gesture.Orbit, -20, 178, 120),
            "mythic-selvedge-shelter" => new Contact(Gesture.Seal, 23, 248, 147),
            "mythic-weft-shuttle" => new Contact(Gesture.Rake, 8, 35, 134),
            _ => new Contact(skill.DealsDamage ? Gesture.Rake : Gesture.Seal, 15, 100, 135)
        };
    }
}
