"""Generate the code-ready production kit for every prototype that is ready for visual production.

    python -I tools/skills/skill_pipeline.py            # write the generated files
    python -I tools/skills/skill_pipeline.py --check    # fail if any generated file is stale

Inputs:  Data/Adventure/Skills/Prototypes/skill-prototypes.json (the lab records) and the tables below.
Outputs (all deterministic, committed, never edited by hand):
  Runtime/Adventure/Combat/BattleSkillPipeline.Definitions.cs   production rules (C# keeps gameplay authority)
  Data/Adventure/Skills/Pipeline/skill-production-specs.json    Editor-only presentation, audio and art contract
  tools/artwork/sources/<slug>/source.json                       art prompts and the 16-frame contract

A pipeline skill is not playable until its art and audio exist and the explicit Editor tool
`Tools/Aevareth/Skills/Produce Pipeline Skill` adds it to the roster (docs/skill-production-pipeline.md).
"""
import json
import os
import re
import runpy
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
ROOT = os.path.join(REPO, 'Assets', '_Aevareth_Monster_Realm')
LAB = os.path.join(ROOT, 'Data', 'Adventure', 'Skills', 'Prototypes', 'skill-prototypes.json')
DEFINITIONS = os.path.join(ROOT, 'Runtime', 'Adventure', 'Combat', 'BattleSkillPipeline.Definitions.cs')
SPECS = os.path.join(ROOT, 'Data', 'Adventure', 'Skills', 'Pipeline', 'skill-production-specs.json')
ART_SOURCES = os.path.join(REPO, 'tools', 'artwork', 'sources')

# Lab records promoted by hand-written production code before the pipeline existed; never generated again.
HAND_AUTHORED_PROMOTIONS = {'proto-poison-venom-rupture'}

# Lab element name -> production MapElement and id prefix (Grass lab records map to the Grass element).
ELEMENTS = {'Grass': ('Grass', 'grass'), 'Air': ('Air', 'air'), 'Electric': ('Electric', 'electric'), 'Fire': ('Fire', 'fire'),
            'Ice': ('Ice', 'ice'), 'Water': ('Water', 'water'), 'Dark': ('Dark', 'dark'), 'Light': ('Light', 'light'),
            'Poison': ('Poison', 'poison'), 'Psychic': ('Psychic', 'psychic'),
            'Land': ('Land', 'terra'), 'Dragonic': ('Dragonic', 'dragonic'), 'Mythic': ('Mythic', 'mythic'),
            'Wood': ('Wood', 'wood'), 'Metal': ('Metal', 'metal'), 'Glass': ('Glass', 'glass'),
            'Crystal': ('Crystal', 'crystal'), 'Tech': ('Tech', 'tech')}

# Contact particle palette per element: primary, dark edge (with alpha), light core (with alpha); art palette words.
PALETTE = {
    'Grass': ((.55, .78, .28), (.16, .10, .04, .55), (.92, 1, .62, .6), 'moss green, bark brown, amber sap and stone grey'),
    'Air': ((.62, .90, .96), (.10, .20, .30, .45), (.94, 1, 1, .6), 'pale sky cyan, white wind ribbons and silver feather edges'),
    'Electric': ((1, .86, .22), (.20, .12, .02, .5), (1, 1, .75, .65), 'electric yellow, white-hot cores and indigo outlines'),
    'Fire': ((1, .52, .14), (.22, .05, .02, .55), (1, .92, .58, .65), 'ember orange, crimson cores, golden sparks and soot'),
    'Ice': ((.62, .88, 1), (.06, .14, .28, .5), (.92, .98, 1, .65), 'glacier blue, white frost, cyan facets and deep navy outlines'),
    'Water': ((.22, .66, .96), (.03, .12, .26, .5), (.82, .96, 1, .6), 'ocean blue, foam white, teal currents and deep navy outlines'),
    'Dark': ((.56, .36, .86), (.06, .02, .12, .6), (.86, .76, 1, .55), 'violet shadow, ink black, lilac edges and faint crimson'),
    'Light': ((1, .90, .52), (.24, .17, .04, .45), (1, 1, .9, .65), 'warm gold, ivory radiance and soft rose edges'),
    'Poison': ((.60, .86, .16), (.12, .02, .16, .55), (.86, 1, .56, .6), 'acid lime, plum-violet, emerald droplets and ivory highlights'),
    'Psychic': ((.86, .48, .98), (.14, .04, .24, .5), (.98, .86, 1, .6), 'magenta, violet rings, pearl white and prismatic edges'),
    'Land': ((.76, .53, .27), (.25, .14, .05, .55), (.94, .88, .69, .6), 'ochre and umber stone with ivory mineral seams'),
    'Dragonic': ((.24, .67, .49), (.09, .21, .16, .55), (.73, .38, .25, .6), 'jade scales, bronze and restrained crimson'),
    'Mythic': ((.92, .69, .78), (.17, .25, .28, .45), (.36, .80, .76, .6), 'opal, rose pink and teal woven constellations'),
    'Glass': ((.53, .83, .75), (.18, .12, .24, .55), (.95, .98, .89, .65), 'grey-green glass, ivory and muted purple edges'),
    'Wood': ((.61, .75, .28), (.20, .12, .05, .57), (.96, .81, .37, .67), 'elm bark, fern greens and honey sap'),
    'Metal': ((.65, .73, .83), (.13, .19, .23, .58), (.98, .83, .53, .66), 'cool steel, charcoal scale and brass wear lines'),
    'Crystal': ((.65, .52, .92), (.17, .09, .30, .59), (.85, .96, 1, .69), 'purple crystal, turquoise facets and pearl-lit edges'),
    'Tech': ((.22, .78, .90), (.06, .15, .29, .55), (.68, 1, .85, .65), 'navy circuit ceramic, mint traces and cobalt halftones'),
}

# Per-skill choreography: duration, motion preset and the four sprite-track names (frames 0-3, 4-7, 8-11, 12-15).
# Track names are the beats the audio score and art contract refer to; keep them unique within a skill.
SKILLS = {
    'proto-grass-ultimate-thornbind': (2.42, 'briar-labyrinth', ('Seeds rattle', 'Hedge corridors hinge', 'Briar seam closes', 'Thorns sink')),
    'proto-water-ultimate-undertow-collapse': (2.53, 'tidal-grave', ('Undertow gathers', 'Trench pulls inward', 'Tidal lip rebounds', 'Bubbles loosen')),
    'proto-fire-ultimate-flarecaster-salvo': (2.59, 'furnace-gates', ('Forge breathes', 'First furnace vents', 'Furnace gate closes', 'Clinker drops')),
    'proto-air-ultimate-swiftwing-rush': (2.52, 'split-wing', ('Feathers fan low', 'Wing carves forward', 'Reverse wing catches', 'Feathers return')),
    'proto-electric-ultimate-chainspark-lash': (2.62, 'stormsmith-chain', ('Copper links spark', 'First conductor flies', 'Weighted arc connects', 'Links fall dark')),
    'proto-ice-ultimate-iceberg-rise': (2.47, 'blue-shelf', ('Ice shelf creaks', 'Fractured shelf rises', 'Blue shelf rolls through', 'Ice floes settle')),
    'proto-light-ultimate-sunpierce-ray': (2.3, 'heliograph', ('Mirror facets incline', 'Heliograph beam', 'Mirrors focus', 'Light returns to the first facet')),
    'proto-dark-ultimate-hexfang-bite': (2.44, 'long-night-bite', ('Fangs rattle', 'Fang shadow descends', 'Lower jaw closes', 'Shadow filament retracts')),
    'proto-poison-ultimate-toxic-spore-rain': (2.66, 'venom-garden', ('Venom lanterns ripen', 'First spore falls', 'Green spore opens', 'Stems fold')),
    'proto-psychic-ultimate-psyshard-sigil': (2.31, 'unspoken-sentence', ('Stone sigil turns', 'Pieces trade position', 'Final mark inverts', 'Glyph edges erase')),
    'proto-terra-ultimate-fault-shoulder': (2.47, 'continental-shoulder', ('Basalt beds slide', 'Continental slab drives', 'Ridge seats', 'Grit runs out')),
    'proto-dragonic-ultimate-crown-vise': (2.63, 'four-fangs', ('Bronze fangs align', 'Fang crown hinges', 'Fourth tooth clamps', 'Fine teeth fall')),
    'proto-mythic-ultimate-fable-accordion': (2.41, 'fable-concertina', ('Paper breathes', 'Fable opens in folds', 'Last page clasps', 'Two fibers unwind')),
    'proto-metal-ultimate-ferric-salvo': (2.55, 'magnetic-siege', ('Wedges magnetize', 'Leading wedge flies', 'Magnetic wedge seats', 'Field loses charge')),
    'proto-crystal-ultimate-geode-eruption': (2.57, 'world-geode', ('Mica trembles', 'Amethyst pillars tip', 'Geode fracture', 'Crystal chips fall')),
    'proto-wood-ultimate-acorn-knock': (2.46, 'falling', ('Amber cup turns', 'Oak acorn drops', 'Acorn cap splits', 'Oak leaves drift')),
    'proto-glass-ultimate-sliver-step': (2.46, 'sliver-waltz', ('Mirror heels ring', 'Glass pane cuts', 'True pane shears', 'Glass returns')),
    'proto-tech-ultimate-pulse-jammer': (2.34, 'silent-frequency', ('Relay interrupts', 'Antenna fins slot in', 'Null line snaps', 'Dead pixels fall')),
    'proto-grass-ultimate-root-aegis': (1.97, 'living-citadel', ('Olive pegs rise', 'Four root buttresses knit', 'Branching lintel closes', 'Leaves separate')),
    'proto-water-ultimate-mirrorpool-shield': (2.09, 'drowned-palace', ('Coral columns bubble', 'Nacre sides surface', 'Surf locks the roofline', 'Pillars subside')),
    'proto-light-zenith-crown-ray': (2.18, 'zenith-ray', ('Sun crown calibrates', 'Zenith beam', 'Prism contact', 'Gold filament collapses')),
    'proto-water-abyssal-pressure-beam': (2.36, 'pressure-beam', ('Undertow compresses', 'Abyssal water jet', 'Hydraulic contact', 'Broken foam drains')),
    'proto-metal-ultimate-plate-latch': (2.12, 'four-gate-ancile', ("Bronze pins unlock in a spiral", "Gates interlock around the caster", "The ancile seats securely", "The latch pins retract")),
    'proto-crystal-ultimate-lattice-spear': (2.28, 'last-lattice-spear', ("Quartz beams rotate off-axis", "The crystal passage comes to a point", "One turquoise spear clears the gate", "Passage facets drift away")),
    'proto-wood-ultimate-bough-lever': (2.41, 'worldbough-lever', ("A dry fork bends under load", "The large bough travels with the caster", "The rooted fulcrum releases", "Cedar grains and bark split away")),
    'proto-glass-ultimate-razor-refract': (2.45, 'bent-light-cathedral', ("Two mirrors focus out of step", "The angled cathedral unfolds", "One refracted edge crosses the pane", "The remaining panes turn edge-on")),
    'proto-tech-ultimate-grid-shear': (2.37, 'terminal-grid-shear', ("Offset relays arm", "Two ceramic meshes cross", "The last aligned nodes shear", "Isolated circuits drain in strips")),
    'proto-fire-ultimate-ember-mantle': (2.06, 'crucible-wall', ("Billets rise from the floor", "The iron panels quench upright", "The crucible locks into place", "Spent clinker breaks away")),
    'proto-ice-ultimate-glacial-bastion': (2.21, 'polar-vault', ("Cold facets settle at the feet", "Four buttresses unfold", "The ice keystone clasps", "Facets relax into frost")),
    'proto-light-ultimate-radiant-lance-charge': (2.39, 'high-noon', ("Two lenses tip inward", "A long spear follows the shoulder", "The spear breaks the facing guard", "A gold rim folds back")),
    'proto-poison-ultimate-venomglass-dart': (2.25, 'basilisk-fang', ("An acid drop gathers", "A hollow glass fang forms", "The falling drop releases venom", "The glass thread beads and breaks")),
    'proto-terra-ultimate-mesa-overturn': (2.64, 'atlas-overturn', ("One stone edge lifts", "The inverted mesa turns with the caster", "A steep ledge presses the target", "The overhang comes apart")),
    'proto-dragonic-ultimate-regal-piledive': (2.6, 'jade-descent', ("A jade crest lifts", "The layered spine rolls into the dive", "The plated horn lands", "Loose scales float back")),
    'proto-electric-ultimate-lightning-strike': (2.36, 'heavenly-cataclysm', ("Distant electrodes flicker", "Two storm anvils lock", "The crown bolt hits", "The lower branches untether")),
    'proto-air-ultimate-spirewind-tornado': (2.64, 'divine-sky-collapse', ("Loose uplifts gather", "Twin vortices tilt inwards", "Three compression fronts hit", "The last spiral unwinds")),
    'proto-dark-ultimate-moonclaw-rend': (2.48, 'eclipse-reaper', ("Three crescents mark the route", "The caster reaps along the crescent", "The crescent scores one contact", "Lunar fragments return")),
    'proto-psychic-ultimate-orbitfall-breaker': (2.69, 'universal-collapse', ("Three moons leave orbit", "Planetary force follows the caster", "The orbit breaks across the guard", "One ring escapes")),
    'proto-dark-ultimate-abyssal-orb': (2.42, 'infinite-abyss', ("A starless seed turns", "The singularity draws in its halo", "Gravity fractures the dark rim", "Violet remnants retract")),
    'proto-water-ultimate-breakwater-tsunami': (2.57, 'poseidon-breaker', ("An offshore current lifts", "The shelf curls beyond the defender", "The foam ridge breaks", "Spent foam sinks")),
    'proto-mythic-ultimate-meteor-crown': (2.84, 'celestial-extinction', ("Bronze fragments align", "Satellites wheel around a falling core", "The core fractures at the receiver", "Ash drifts in orbit")),
    'proto-grass-ultimate-leaf-dart': (2.33, 'world-tree', ('Amber seed kindles', 'Yggdrasil shelters the spear', 'Leaf spear descends', 'Canopy sheds its leaves')),
    'proto-electric-ultimate-lightning-dash': (2.37, 'godspeed', ('Twin electrodes charge', 'Current carries the caster', 'Three lightning cuts', 'Afterimage unwinds')),
    'proto-electric-ultimate-faraday-lattice': (1.94, 'olympus-fortress', ('Pylons rise from the floor', 'Electrum gateway assembles', 'Fortress closes around the caster', 'Armour seams discharge')),
    'proto-glass-razor-refract': (1.9, 'refract', ('Asymmetric pane turns', 'Bent glass edge flies', 'Silver pane snaps', 'Two glass curls dissolve')),
    # Native starter sets and the missing Land, Dragonic and Mythic buffs.
    'proto-wood-acorn-knock': (1.78, 'flick', ('Sap cup winds tight', 'Acorn darts and tumbles', 'Seed shell pops', 'Two oak whorls settle')),
    'proto-wood-bough-lever': (2.05, 'bound', ('Bough cants up', 'Fork sweeps with the body', 'Bough cracks through roots', 'Twig wake follows home')),
    'proto-wood-sapwood-mend': (1.94, 'anchored', ('Amber seam beads', 'Sap bridges the split', 'Bark seam brightens', 'Sap ring lets go')),
    'proto-wood-woven-bark': (1.91, 'anchored', ('Wicker slats fan out', 'Bark slats weave upright', 'Two bark wings hold', 'Wicker curls and falls')),
    'proto-wood-briar-tangle': (1.99, 'lean', ('Two shoot tips open', 'Thorn cinch reaches', 'Briar knot creeps', 'Thorns sink one by one')),
    'proto-wood-timberfall': (1.52, 'falling', ('Sap grain assembles', 'Trunk falls through the opening', 'Timber closes the fall', 'Splinters drift low')),
    'proto-wood-bark-palisade': (1.24, 'anchored', ('Fern fibres prise up', 'Bark wings pivot', 'Amber seam confirms the guard', 'Staves shed their grain')),
    'proto-grass-dawnpetal-mend': (1.12, 'blossom', ('Leaves circle a seed', 'Sun filament lifts', 'Dawnpetal opens', 'Pollen drifts upward')),
    'proto-metal-rivet-cast': (1.67, 'brace', ('Head clamps square', 'Rivet skips toe-first', 'Steel head rings', 'Offset sparks cool')),
    'proto-metal-ferric-salvo': (1.79, 'recoil', ('Bronze jaws rise', 'Slotted wedges converge', 'Steel chips ring', 'Brass dust settles')),
    'proto-metal-seam-wedge': (2.0, 'lunge', ('Steel wedge hooks', 'Wedge rides the shoulder', 'Off-centre seam splits', 'Plane retracts to the shoulder')),
    'proto-metal-anneal-crack': (1.91, 'lean', ('Copper edge blushes', 'Hot fracture walks', 'Fracture cools in layers', 'Flakes shed in one direction')),
    'proto-metal-plate-latch': (1.87, 'anchored', ('Iron tabs swing upright', 'Latch bars meet', 'Two leaves hold open', 'Bar retracts with chips')),
    'proto-metal-tempered-focus': (1.95, 'anchored', ('Anvil jaw tilts', 'Quenched edge locks', 'Quench seam breathes', 'Warm scale falls')),
    'proto-glass-sliver-step': (1.88, 'zigzag', ('Chevron facets lean', 'Glass skirt trails the dash', 'Thin corner scores once', 'Glass corner folds away')),
    'proto-glass-hairline-trace': (1.92, 'still', ('One flaw glints', 'Hairline runs across panes', 'Glass fault advances', 'The last split unthreads')),
    'proto-glass-mirror-petals': (1.84, 'anchored', ('Mirror blades part', 'Petals interleave', 'Three petals hold their angle', 'Broken petals turn outward')),
    'proto-glass-clear-facet': (1.90, 'anchored', ('Two angled faces catch light', 'Optical seam clears', 'Clear seam breathes', 'Reflections peel apart')),
    'proto-crystal-lattice-spear': (1.85, 'still', ('Unequal prisms align', 'Prism spear cuts forward', 'Crystal point scatters', 'Crystal fringe descends')),
    'proto-crystal-cleavage-step': (2.08, 'glide', ('Monolith leans into a fault', 'Tall edge rides the step', 'Fault breaks at the base', 'Facets glide outward')),
    'proto-crystal-facet-alignment': (1.82, 'anchored', ('Three prisms tilt', 'Facet slit opens', 'Unequal planes glint', 'Facet seam relaxes')),
    'proto-crystal-geode-shell': (1.98, 'anchored', ('Geode halves emerge', 'Shell closes around a gap', 'Clusters catch stray light', 'Crystal teeth drop')),
    'proto-crystal-fracture-mark': (1.9, 'lean', ('Fault line draws in quartz', 'Crystal splinters orbit inward', 'Rosette fracture holds', 'The fracture draws back')),
    'proto-crystal-geode-eruption': (1.74, 'ground-crown', ('Pearl chips close', 'Amethyst crown rises', 'Geode rim fractures', 'Pearl chips settle')),
    'proto-glass-shatter-bloom': (1.62, 'mirror-bloom', ('Silver hinges fold', 'Mirror panes converge', 'Silvered edges shatter', 'Last glint falls')),
    'proto-water-undertow-collapse': (1.84, 'undertow-collapse', ('A bead curls', 'Whirlpool draws inward', 'Low foam breaks apart', 'Shallow ripples settle')),
    'proto-dragonic-wyrmcoil-judgment': (2.02, 'wyrmcoil', ('Crescent teeth gather', 'Spectral jaws enclose', 'Amber horn breaks', 'Last crown motes fade')),
    'proto-metal-alloy-reforge': (1.81, 'alloy-reforge', ('Brass seams warm', 'Open plates interlock', 'Warm filings lift', 'Last pins settle')),
    'proto-wood-heartwood-cadence': (2.18, 'heartwood-cadence', ('Heartwood seed', 'Split trunks rise', 'Three grain breaks', 'Loose splinters sink')),
    'proto-glass-clearvault-ward': (1.88, 'clearvault-ward', ('Glass hinges gather', 'Vault architecture unfolds', 'Keystone shimmers', 'Glass corners settle')),
    'proto-tech-pulse-jammer': (1.68, 'recoil', ('Circuit corners compress', 'Jammer pulse skips', 'Pulse breaks into traces', 'Traces discharge outward')),
    'proto-tech-servo-feint': (1.85, 'dash', ('Servo arms preload', 'Linkages follow the lunge', 'Pivot snaps into place', 'Linkages release in sequence')),
    'proto-tech-offset-scan': (1.87, 'still', ('Scanner brackets boot', 'Gapped scan sweeps', 'Offset segments cycle', 'Display blanks in strips')),
    'proto-tech-grid-shear': (1.67, 'grid-shear', ('Relay contacts close', 'Vertical grid opens', 'Sheared grid scatters', 'Stray pixels switch off')),
    'proto-tech-partition-field': (1.84, 'anchored', ('Emitter pins unfold', 'Ceramic grid projects', 'Grid panels hold apart', 'Panel pixels drain')),
    'proto-tech-clock-sync': (1.91, 'anchored', ('Missing ticks fill in', 'Timing contacts align', 'One interval pulses', 'Timing traces blink out')),
    'proto-terra-bedrock-stance': (1.98, 'anchored', ('Bedrock wedges rise', 'Three ledges settle', 'Open stone cradle holds', 'Anchors sink into grit')),
    'proto-dragonic-scale-temper': (1.92, 'anchored', ('Two scale edges warm', 'Scale hooks flex in sequence', 'Overlapping spine plates glow', 'Brassy shavings shed')),
    'proto-mythic-storyweave': (2.02, 'anchored', ('Three filaments rise', 'An open knot forms', 'Opal thread follows breath', 'A last ribbon unspools')),
    # --- original wave-one plans
    'proto-land-bramblequake-stomp': (2.3, 'bound', ('Bramble roots coil', 'Heavy double bound', 'Foreleg slam and root burst', 'Roots sink back')),
    'proto-air-emberwake-gale': (2.2, 'hop', ('Cyclone spins up', 'Tight cyclone flight', 'Updraft eruption', 'Updraft disperses')),
    'proto-electric-tidecall-arc': (2.1, 'lean', ('Moisture drawn upward', 'Bright tide arc', 'Single snapback discharge', 'Static droplets fade')),
    'proto-fire-cinder-brand': (2.0, 'flick', ('Branding ember kindles', 'Ember brand flight', 'Brand sticks and smoulders', 'Smoulder cools to ash')),
    'proto-ice-rimeshard-volley': (2.3, 'brace', ('Crystal lattice forms', 'Three shard volley', 'Frosted shard impacts', 'Lattice shatters away')),
    'proto-dark-hexfang-bite': (2.1, 'vanish', ('Melts into shadow', 'Shadow flank slide', 'Hexfang bite and curse mark', 'Shadow re-forms home')),
    'proto-light-dawnward-purge': (2.0, 'anchored', ('Dawn ring rises', 'Curses burn away', 'Dawnward glow loop', 'Dawn glow fades')),
    'proto-psychic-psyshard-sigil': (2.2, 'levitate', ('Psyshards orbit', 'Shards lance together', 'Sigil brands target', 'Sigil shimmer fades')),
    # --- the forty authored sequences (formerly wave two)
    'proto-land-thornspire-barrage': (2.4, 'recoil', ('Seed pods swell', 'Thorn spike fan', 'Spike strikes and stalks', 'Stalks crumble to leaves')),
    'proto-land-rootbind-crush': (2.2, 'burrow', ('Ground shivers', 'Racing dirt ridge', 'Erupting root headbutt', 'Ridge runs home')),
    'proto-land-grovebark-bulwark': (1.8, 'anchored', ('Bark creaks', 'Bark plates assemble', 'Shoulder plates loop', 'Plates flake away')),
    'proto-air-featherfan-flurry': (2.0, 'hop', ('Feathers lift', 'Boomerang feather arcs', 'Left to right feather strikes', 'Wind ribbon unspins')),
    'proto-air-swiftwing-rush': (2.0, 'aerial', ('Air thins', 'Low sweep afterimages', 'Rising strike', 'Spiral return trails')),
    'proto-air-vortex-snare': (1.8, 'lean', ('Pinprick of wind', 'Whirlwind climbs limbs', 'Wind ring loop', 'Wind ring unwinds')),
    'proto-air-zephyr-shell': (1.6, 'anchored', ('Leaves swirl inward', 'Breeze ribbons coil', 'Nautilus shell loop', 'Shell unspools')),
    'proto-electric-chainspark-lash': (2.2, 'lean', ('Three motes crackle', 'Spark relay', 'Chained arc strikes', 'Motes pop out')),
    'proto-electric-voltstride-knee': (1.9, 'zigzag', ('Heel coil spins up', 'Zigzag strobe strides', 'Discharging knee strike', 'Ground arcs fade')),
    'proto-electric-capacitor-hum': (1.8, 'anchored', ('Grounding hum', 'Coil rings lock', 'Spine arc loop', 'Arcs ground out')),
    'proto-electric-faraday-lattice': (1.6, 'anchored', ('Pylons spark', 'Lattice snaps together', 'Lattice current loop', 'Bars go dark')),
    'proto-fire-flarecaster-salvo': (2.4, 'recoil', ('Heat shimmer gathers', 'Fireball fountain', 'Fireball drops', 'Embers float upward')),
    'proto-fire-pyreclaw-swipe': (2.0, 'dash', ('Claws ignite', 'Low flame dash', 'Burning X rake', 'Scorch cools to ash')),
    'proto-fire-smoke-screen-hex': (1.9, 'lean', ('Ember-lit puff', 'Smoke ring rolls', 'Smoke cuff loop', 'Soot drifts away')),
    'proto-fire-ember-mantle': (1.6, 'anchored', ('Sparks drift up', 'Ember cape sweeps', 'Ember mantle loop', 'Embers dim to ash')),
    'proto-ice-glacier-needle': (2.3, 'still', ('Icicle needle grows', 'Straight needle shot', 'Brittle frost shatter', 'Crystal fragments melt')),
    'proto-ice-frostbite-fang': (1.9, 'lunge', ('Jaw frosts over', 'Frost footprint lunge', 'Bite and frost bloom', 'Frost bloom melts')),
    'proto-ice-crystal-poise': (1.8, 'anchored', ('Stillness breath', 'Spine facets rise', 'Facet star loop', 'Facets sink away')),
    'proto-ice-glacial-bastion': (1.7, 'anchored', ('Frost half ring', 'Ice slabs rise', 'Bastion slab loop', 'Slabs shatter to snow')),
    'proto-water-riptide-lance': (2.1, 'squash', ('Whirlpool spins', 'Corkscrew spear flight', 'Drilling contact', 'Droplet rain')),
    'proto-water-tidal-hammerfin': (2.2, 'surf', ('Wave lifts caster', 'Surfing approach', 'Tail hammer splash', 'Receding water return')),
    'proto-water-waterlogged-drag': (1.9, 'lean', ('Heavy swell gathers', 'Water sheet pours', 'Dripping weight loop', 'Puddle shrinks')),
    'proto-water-mirrorpool-shield': (1.7, 'anchored', ('Ground ripples', 'Mirror disc rises', 'Mirror disc loop', 'Disc drops as splash')),
    'proto-dark-gloomshard-spread': (2.2, 'lean', ('Shadow splits in three', 'Shards fan wide', 'Converging shard impacts', 'Flecks sink away')),
    'proto-dark-wraithstep-slash': (2.0, 'vanish', ('Outline darkens', 'Smoke vanish streak', 'Mid-slash reappearance', 'Smoke curls home')),
    'proto-dark-nightfall-pact': (1.8, 'anchored', ('Light dims', 'Sigils orbit and sink', 'Crescent shimmer loop', 'Eyes cool')),
    'proto-dark-umbral-veil': (1.7, 'anchored', ('Shadow lifts', 'Veil folds around', 'Tendril veil loop', 'Veil unravels')),
    'proto-light-sunpierce-ray': (2.0, 'still', ('Lensing rings tighten', 'Needle-thin ray', 'Star flare contact', 'Light motes drift')),
    'proto-light-radiant-lance-charge': (2.0, 'transform', ('Caster glows', 'Lance of light streak', 'Guard-piercing burst', 'Light dust ring')),
    'proto-light-blinding-glare': (1.7, 'lean', ('Bright point forms', 'Controlled glare', 'Afterglow halo loop', 'Motes drift out')),
    'proto-light-sanctum-aegis': (1.8, 'anchored', ('Light petals fall', 'Glyph dome closes', 'Sanctum ring loop', 'Dome opens as petals')),
    'proto-poison-toxic-spore-rain': (2.4, 'puff', ('Spore sacs puff', 'Drifting spore arc', 'Popping spore rain', 'Spores settle')),
    'proto-poison-nettle-lash': (1.9, 'dash', ('Tendrils uncoil', 'Low hunched sprint', 'Triple nettle lash', 'Venom flecks sizzle')),
    'proto-poison-toxin-gland-surge': (1.8, 'anchored', ('Flanks twitch', 'Glands swell', 'Gland pulse loop', 'Glands shrink')),
    'proto-poison-thornshell-ward': (1.7, 'anchored', ('Thorns sprout', 'Thorn cone closes', 'Thornshell loop', 'Thorns wither')),
    'proto-psychic-mindwave-ripple': (2.2, 'levitate', ('Brow ring forms', 'Concentric thought rings', 'Ring strikes', 'Distortion smooths')),
    'proto-psychic-foresight-palm': (2.0, 'glide', ('Foresight echo appears', 'Footless glide', 'Palm strike on echo', 'Force ring fades')),
    'proto-psychic-thought-siphon': (1.9, 'lean', ('Palm lifts', 'Thought thread drawn', 'Broken thread loop', 'Orb dims')),
    'proto-psychic-prism-mind-ward': (1.7, 'anchored', ('Light point hangs', 'Prism panes assemble', 'Prism pane loop', 'Panes drift apart')),
    # --- ten Area and ten Multi-Hit skills (delivery layered on Ranged and Direct; code-ready, awaiting art)
    'proto-land-quakeroot-ring': (2.3, 'brace', ('Roots stir underfoot', 'Root ring races outward', 'Ring closes on the target', 'Roots sink into soil')),
    'proto-air-skyspiral-cyclone': (2.2, 'hop', ('Wind ribbons gather', 'Spiral widens upward', 'Cyclone closes on the target', 'Ribbons unspin')),
    'proto-electric-stormveil-surge': (2.3, 'lean', ('Static veil rises', 'Current sheet advances', 'Veil falls on the target', 'Static drains away')),
    'proto-fire-cinderstorm-nova': (2.4, 'recoil', ('Heat shimmer swells', 'Ember halo expands', 'Nova closes on the target', 'Cinders settle')),
    'proto-ice-whiteout-basin': (2.3, 'brace', ('Frost mist gathers', 'Snow basin spreads', 'Frost closes on the target', 'Snow melts away')),
    'proto-water-tidebloom-surge': (2.3, 'squash', ('Water wells up', 'Tide ring rolls out', 'Bloom closes on the target', 'Spray rains down')),
    'proto-dark-eclipse-shroud': (2.3, 'levitate', ('Light dims around caster', 'Shadow dome spreads', 'Shroud closes on the target', 'Shadow lifts')),
    'proto-light-dawnbreak-halo': (2.2, 'still', ('Dawn glow gathers', 'Halo ring expands', 'Light closes on the target', 'Glow fades to motes')),
    'proto-poison-miasma-bloom': (2.3, 'puff', ('Spore sacs swell', 'Miasma cloud drifts', 'Bloom closes on the target', 'Cloud thins away')),
    'proto-psychic-mindquake-dome': (2.3, 'levitate', ('Thought rings form', 'Dome of rings expands', 'Dome closes on the target', 'Rings smooth out')),
    'proto-land-rootfist-barrage': (2.4, 'bound', ('Fists wrap in roots', 'Bounding approach', 'Three rooted punches', 'Roots shed and return')),
    'proto-land-leafsplit-volley': (1.85, 'leafsplit', ('Leaf crown gathers', 'Three leaves release', 'Three-leaf contact', 'Leaf motes dissolve')),
    'proto-electric-voltpunch-chain': (2.1, 'zigzag', ('Fists crackle', 'Zigzag strobe approach', 'Three chained punches', 'Sparks bleed off')),
    'proto-fire-emberfist-flurry': (2.3, 'dash', ('Fists ignite', 'Low flame dash', 'Four flame punches', 'Ash flakes fall')),
    'proto-water-torrent-combo': (2.2, 'surf', ('Water coils on fins', 'Surfing approach', 'Two water strikes', 'Wake recedes')),
    'proto-dark-nightclaw-triple': (2.2, 'vanish', ('Outline darkens', 'Vanish and flank', 'Three shadow slashes', 'Shadow re-forms home')),
    'proto-psychic-echo-palm-series': (2.2, 'glide', ('Echo images appear', 'Footless glide', 'Palm and echo palm', 'Force rings fade')),
    'proto-air-gale-talon-volley': (2.2, 'hop', ('Talons of wind form', 'Four feathers fly', 'Feathers strike in turn', 'Wind unspins')),
    'proto-ice-hailstep-volley': (2.3, 'brace', ('Hailstones form', 'Three stones arc', 'Stones strike in turn', 'Frost scatters')),
    'proto-light-prism-lance-salvo': (2.3, 'still', ('Prism lances form', 'Four lances fly', 'Lances strike in turn', 'Light disperses')),
    'proto-poison-venomthorn-spray': (2.3, 'puff', ('Thorn sacs swell', 'Three thorns spit', 'Thorns strike in turn', 'Venom drips away')),
    'proto-air-eagle-eye': (1.8, 'anchored', ('Sightwind gathers', 'Feathered iris aligns', 'Iris glints on hit', 'Feathers fade')),
    'proto-electric-static-interference': (1.9, 'lean', ('Static fractures', 'Broken arc reaches', 'Interference field loops', 'Sparks discharge')),
    'proto-fire-kiln-heart': (1.8, 'anchored', ('Banked embers breathe', 'Kiln core ignites', 'Heart pulses on hit', 'Ash cools')),
    'proto-ice-permafrost-seal': (1.8, 'still', ('Frost seal etches', 'Cracked plate forms', 'Seal fractures on hit', 'Ice melts')),
    'proto-water-restoring-current': (1.9, 'anchored', ('Water wells upward', 'Current closes around caster', 'Ripple answers a hit', 'Current settles')),
    'proto-dark-hollow-curse': (1.9, 'lean', ('Shadow hollow opens', 'Curse ring travels', 'Hollow ring dims healing', 'Ring lifts away')),
    'proto-psychic-lucid-focus': (1.8, 'anchored', ('Thought noise clears', 'Lucid rings align', 'Focus iris pulses', 'Rings soften')),
    # --- locked Land, Dragonic and Mythic native skills (phase 3a)
    'proto-terra-scree-skip': (1.75, 'flick', ('Scree chip compresses', 'Flat scree skipping flight', 'Scree coin flattens on contact', 'Scree grit falls')),
    'proto-terra-silt-burden': (1.9, 'anchored', ('Silt weights gather', 'Offset plumb blocks appear', 'Broken plumb brackets loop', 'Silt brackets slough')),
    'proto-terra-fault-shoulder': (1.95, 'lunge', ('Fault wedges brace', 'Oblique shoulder wake', 'Off-centre fault compression', 'Oblique grit recovery')),
    'proto-terra-strata-lock': (1.85, 'anchored', ('Lintel layers lift', 'Strata lock closes', 'Three strata lintels loop', 'Strata absorbs and unkeys')),
    'proto-terra-closing-escarpment': (2.35, 'brace', ('Twin terrace seeds gather', 'Terrace panels spread', 'Stepped escarpments close', 'Terrace flakes separate')),
    'proto-terra-mesa-overturn': (2.45, 'bound', ('Mesa torque braces', 'Overturn body arc', 'Inverted trapezoid strike', 'Mesa torque unwinds')),
    'proto-dragonic-scale-piston': (1.8, 'recoil', ('Scale sleeves nest', 'Nested sleeve flight', 'Sleeves telescope shut', 'Scale cuffs open')),
    'proto-dragonic-crest-forfeit': (1.85, 'anchored', ('Crest bars gather', 'Middle crest notch drops', 'Broken three-prong crest loop', 'Crest chips and exits')),
    'proto-dragonic-keel-drive': (2.05, 'glide', ('Keel folds brace', 'Low keel body glide', 'Keel notch presses', 'Keel wake closes')),
    'proto-dragonic-overlap-coat': (1.95, 'anchored', ('Lamella tabs rise', 'Diagonal tabs overlap', 'Herringbone coat loop', 'Lamella catch and shed')),
    'proto-dragonic-crown-vise': (2.3, 'puff', ('Four scale corners gather', 'Scale corners surround', 'Four corner latch closes', 'Corner tabs fold out')),
    'proto-dragonic-regal-piledive': (2.4, 'aerial', ('Regal spine compresses', 'Steep visible body dive', 'Stacked scale pillar strike', 'Spine fragments lift home')),
    'proto-mythic-weft-shuttle': (1.85, 'still', ('Hollow weave gathers', 'Stepped shuttle flight', 'Single weft knot contact', 'Loose threads fall')),
    'proto-mythic-loosened-legend': (1.9, 'anchored', ('Hem corners gather', 'Open chevrons unthread', 'Unstitched chevrons loop', 'Hem reacts and unravels')),
    'proto-mythic-foldstep-press': (2.0, 'lunge', ('Fold corners brace', 'Folded body wake', 'Box corner compression', 'Fold wake unfolds home')),
    'proto-mythic-selvedge-shelter': (2.05, 'anchored', ('Selvedge strips rise', 'Open weave canopy closes', 'Selvedge canopy loop', 'Weave catches and loosens')),
    'proto-mythic-fable-accordion': (2.4, 'squash', ('Pleat seed gathers', 'Pleat bands surround', 'Accordion seam closes', 'Pleat threads retract')),
    'proto-mythic-lastfold-descent': (2.5, 'aerial', ('Lastfold canopy gathers', 'Visible folded body descent', 'Single diagonal fold press', 'Lastfold unfurls home')),
    'proto-electric-thunderhead-verdict': (2.06, 'thunderhead-verdict', ('Static forks gather', 'Cloud locks and strikes', 'Thunder fractures', 'Last arcs fade')),
    'proto-air-hurricane-eye': (2.26, 'hurricane-eye', ('Crosswind gathers', 'Storm bands enclose', 'The eye contracts', 'Crosswind recedes')),
    'proto-air-spirewind-tornado': (2.28, 'spirewind-tornado', ('Dust lifts', 'The funnel climbs', 'Three crosswinds strike', 'Funnel unwinds')),
    'proto-fire-molten-fault': (2.12, 'molten-fault', ('Stone warms', 'Magma widens the fault', 'Hot crust snaps', 'Embers cool')),
    'proto-dark-gravewake-phantom': (2.29, 'gravewake-phantom', ('Motes breathe', 'The phantom unfolds', 'Wraith arms close', 'Violet wisps vanish')),
    'proto-water-breakwater-tsunami': (2.20, 'breakwater-tsunami', ('Crosscurrent coils', 'The breaker rises', 'The crest folds', 'Sea foam drains')),
    'proto-ice-iceberg-rise': (2.17, 'iceberg-rise', ('Frost scales turn', 'Deep ice heaves', 'The shelf splits', 'Blue shards fall')),
    'proto-ice-whitecrag-avalanche': (2.28, 'whitecrag-avalanche', ('Snow gathers', 'White shelves slump', 'Two snow banks break', 'Powder settles')),
    'proto-ice-needlestorm-rain': (2.48, 'needlestorm-rain', ('Icicles glitter', 'Four cold bands develop', 'Needles hit in sequence', 'Frost needles break')),
    'proto-mythic-meteor-crown': (2.40, 'meteor-crown', ('Stardust aligns', 'The meteor descends', 'The crown fractures', 'Star ash falls')),
}

# Normalized markers per category: (preparation, release, contact, recovery).
MARKERS = {'Ranged': (.06, .30, .60, .82), 'Direct': (.08, .26, .56, .82), 'Debuff': (.06, .30, .60, .82),
           'Buff': (.12, .40, .70, .86), 'Shield': (.12, .40, .70, .86)}

# A short ranged signature can tighten the shared markers without introducing a runtime timing exception.
MARKER_OVERRIDES = {'proto-land-leafsplit-volley': (.05, .28, .50, .80),
                    'proto-grass-ultimate-thornbind': tuple(time / 2.42 for time in (0.12, 0.57, 1.4, 1.91)),
                    'proto-water-ultimate-undertow-collapse': tuple(time / 2.53 for time in (0.13, 0.54, 1.54, 2)),
                    'proto-fire-ultimate-flarecaster-salvo': tuple(time / 2.59 for time in (0.12, 0.59, 1.2, 2.15)),
                    'proto-air-ultimate-swiftwing-rush': tuple(time / 2.52 for time in (0.11, 0.56, 1.22, 2.06)),
                    'proto-electric-ultimate-chainspark-lash': tuple(time / 2.62 for time in (0.13, 0.52, 1.24, 2.07)),
                    'proto-ice-ultimate-iceberg-rise': tuple(time / 2.47 for time in (0.14, 0.6, 1.45, 1.91)),
                    'proto-light-ultimate-sunpierce-ray': tuple(time / 2.3 for time in (0.1, 0.82, 1.07, 1.76)),
                    'proto-dark-ultimate-hexfang-bite': tuple(time / 2.44 for time in (0.12, 0.54, 1.4, 1.89)),
                    'proto-poison-ultimate-toxic-spore-rain': tuple(time / 2.66 for time in (0.11, 0.56, 1.25, 2.19)),
                    'proto-psychic-ultimate-psyshard-sigil': tuple(time / 2.31 for time in (0.10, 0.51, 1.32, 1.77)),
                    'proto-terra-ultimate-fault-shoulder': tuple(time / 2.47 for time in (0.13, 0.58, 1.43, 1.97)),
                    'proto-dragonic-ultimate-crown-vise': tuple(time / 2.63 for time in (0.13, 0.58, 1.55, 2.03)),
                    'proto-mythic-ultimate-fable-accordion': tuple(time / 2.41 for time in (0.12, 0.52, 1.41, 1.94)),
                    'proto-metal-ultimate-ferric-salvo': tuple(time / 2.55 for time in (0.12, 0.6, 1.28, 2.11)),
                    'proto-crystal-ultimate-geode-eruption': tuple(time / 2.57 for time in (0.13, 0.63, 1.43, 1.99)),
                    'proto-wood-ultimate-acorn-knock': tuple(time / 2.46 for time in (0.11, 0.53, 1.38, 1.87)),
                    'proto-glass-ultimate-sliver-step': tuple(time / 2.46 for time in (0.1, 0.53, 1.36, 1.97)),
                    'proto-tech-ultimate-pulse-jammer': tuple(time / 2.34 for time in (0.10, 0.48, 1.26, 1.77)),
                    'proto-grass-ultimate-root-aegis': tuple(time / 1.97 for time in (0.11, 0.52, 1.03, 1.67)),
                    'proto-water-ultimate-mirrorpool-shield': tuple(time / 2.09 for time in (0.13, 0.58, 1.13, 1.74)),
                    'proto-light-zenith-crown-ray': tuple(time / 2.18 for time in (.09, .82, 1.00, 1.65)),
                    'proto-water-abyssal-pressure-beam': tuple(time / 2.36 for time in (.11, .88, 1.10, 1.87)),
                    'proto-metal-ultimate-plate-latch': tuple(time / 2.12 for time in (0.13, 0.51, 1.19, 1.72)),
                    'proto-wood-ultimate-bough-lever': tuple(time / 2.41 for time in (0.11, 0.57, 1.42, 1.9)),
                    'proto-fire-ultimate-ember-mantle': tuple(time / 2.06 for time in (0.12, 0.5, 1.22, 1.65)),
                    'proto-ice-ultimate-glacial-bastion': tuple(time / 2.21 for time in (0.15, 0.53, 1.29, 1.72)),
                    'proto-light-ultimate-radiant-lance-charge': tuple(time / 2.39 for time in (0.13, 0.51, 1.48, 1.94)),
                    'proto-terra-ultimate-mesa-overturn': tuple(time / 2.64 for time in (0.14, 0.66, 1.71, 2.18)),
                    'proto-dragonic-ultimate-regal-piledive': tuple(time / 2.6 for time in (0.15, 0.61, 1.65, 2.12)),
                    'proto-dark-ultimate-moonclaw-rend': tuple(time / 2.48 for time in (0.12, 0.55, 1.55, 1.95)),
                    'proto-psychic-ultimate-orbitfall-breaker': tuple(time / 2.69 for time in (0.13, 0.72, 1.72, 2.19)),
                    'proto-electric-ultimate-lightning-dash': tuple(time / 2.37 for time in (.11, .57, 1.10, 1.89)),
                    'proto-electric-ultimate-faraday-lattice': tuple(time / 1.94 for time in (.10, .43, 1.15, 1.58)),
                    'proto-metal-alloy-reforge': (.06, .30, .60, .82),
                    'proto-wood-heartwood-cadence': tuple(time / 2.18 for time in (.10, .53, 1.00, 1.83)),
                    'proto-glass-clearvault-ward': tuple(time / 1.88 for time in (.09, .49, .97, 1.36))}

# Authored seconds for the large, local formations. Normalize against their cast duration.
LOCAL_FORMATION_TIMES = {
    'proto-crystal-ultimate-lattice-spear': (0.13, 0.55, 1.49, 1.8),
    'proto-glass-ultimate-razor-refract': (0.15, 0.61, 1.59, 2.01),
    'proto-tech-ultimate-grid-shear': (0.12, 0.53, 1.4, 1.85),
    'proto-poison-ultimate-venomglass-dart': (0.12, 0.52, 1.49, 1.77),
    'proto-electric-ultimate-lightning-strike': (0.12, 0.52, 1.52, 1.81),
    'proto-air-ultimate-spirewind-tornado': (0.13, 0.53, 1.22, 2.2),
    'proto-dark-ultimate-abyssal-orb': (0.12, 0.58, 1.47, 1.98),
    'proto-water-ultimate-breakwater-tsunami': (0.13, 0.62, 1.78, 2.10),
    'proto-mythic-ultimate-meteor-crown': (0.15, 0.69, 1.92, 2.32),
    'proto-grass-ultimate-leaf-dart': (0.14, 0.54, 1.61, 1.87),
    'proto-electric-thunderhead-verdict': (0.11, 0.51, 1.17, 1.65),
    'proto-air-hurricane-eye': (0.13, 0.52, 1.31, 1.85),
    'proto-air-spirewind-tornado': (0.11, 0.50, 1.05, 1.92),
    'proto-fire-molten-fault': (0.10, 0.53, 1.18, 1.72),
    'proto-dark-gravewake-phantom': (0.13, 0.54, 1.34, 1.88),
    'proto-water-breakwater-tsunami': (0.12, 0.51, 1.27, 1.80),
    'proto-ice-iceberg-rise': (0.10, 0.51, 1.22, 1.80),
    'proto-ice-whitecrag-avalanche': (0.12, 0.53, 1.07, 1.94),
    'proto-ice-needlestorm-rain': (0.11, 0.54, 1.14, 2.13),
    'proto-mythic-meteor-crown': (0.12, 0.53, 1.40, 1.97),
}

# Existing authored assets may be reused by a new production record. The override is explicit so the generated spec and
# provenance record make it impossible to accidentally create a same-looking replacement atlas or rune.
ASSET_REUSE = {
    'proto-land-leafsplit-volley': {
        'assetReuse': 'grass-leaf-dart',
        'atlas': 'Assets/_Aevareth_Monster_Realm/Art/VFX/LeafDart/leaf-dart-atlas.png',
        'icon': 'Assets/_Aevareth_Monster_Realm/Art/UI/Generated/Icons/Skills/rune_grass-leaf-dart.png',
        'smallIcon': 'Assets/_Aevareth_Monster_Realm/Resources/Aevareth/BattleHud/Skills/grass-leaf-dart.png',
        'material': 'leaf',
    },
}

# Frame-row contract per category, written into every art prompt and enforced by the Editor tool.
ROWS = {
    'Ranged': ('caster-side charge around an open centre for the still-visible caster', 'the projectile or effect in flight, leading RIGHT',
               'contact at the target: a centred hit and directional scatter', 'the remnants dissipating with large transparent gaps'),
    'Direct': ('anticipation effects around an open centre for the caster', 'the travel or transformation effect leading RIGHT, never a detached bullet',
               'contact at the target: a centred strike and directional scatter', 'recovery effects dissolving behind the returning monster'),
    'Debuff': ('caster-side gathering around an open centre', 'the effect manifesting over a target, open centre for the target',
               'a compact looping indicator that sits above the target (four loop frames)', 'the indicator reacting to a hit, then dispersing'),
    'Buff': ('energy gathering around an open centre for the caster', 'the activation forming around the caster',
             'a compact looping indicator that sits above the caster (four loop frames)', 'the indicator reacting to a hit, then fading out'),
    'Shield': ('the first half of the shield formation in front of an open centre', 'the shield completing its formation',
               'the formed shield, four seamless loop frames, never hiding the monster', 'the shield absorbing a hit, then breaking or fading'),
}


def pascal(slug):
    return ''.join(part.capitalize() for part in slug.split('-'))


def production_id(record):
    _, prefix = ELEMENTS[record['element']]
    return prefix + '-' + record['id'][len('proto-'):].split('-', 1)[1]


def production_rules(record):
    """The production definition: the lab rules, with the owner's documented exceptions."""
    rules = dict.fromkeys(('pierce', 'shieldPierce', 'lifesteal', 'critBonus', 'finisherThreshold', 'finisherBonus',
                           'conditionTurns', 'exploitBonus', 'selfHeal', 'reflect', 'disrupt'), 0)
    rules.update(dict.fromkeys(('breakShield', 'consumes', 'consumesPoison', 'cleanseSelf'), False))
    rules.update(record)
    if record['id'] == 'proto-fire-cinder-brand':
        rules['applies'], rules['conditionTurns'] = 'None', 0   # 2026-11-14: plain Fire Ranged, no Burn (owner decision).
    return rules


def has_effects(r):
    return (r['hits'] != 1 or r['pierce'] > 0 or r['breakShield'] or r['shieldPierce'] > 0 or r['lifesteal'] > 0 or
            r['critBonus'] > 0 or r['finisherBonus'] > 0 or r['finisherThreshold'] > 0 or r['applies'] != 'None' or
            r['conditionTurns'] > 0 or r['exploits'] != 'None' or r['exploitBonus'] > 0 or r['consumes'] or
            r['consumesPoison'] or r['selfHeal'] > 0 or r['cleanseSelf'] or r['reflect'] > 0 or r['disrupt'] > 0 or
            r.get('delivery', 'Standard') not in ('', 'Standard'))


def cs_bool(value):
    return 'true' if value else 'false'


def cs_definition(record):
    r = production_rules(record)
    element, _ = ELEMENTS[r['element']]
    args = [f'"{production_id(r)}"', f'"{r["name"]}"', f'MapElement.{element}', '0', str(r['power']),
            f'SkillKind.{r["category"]}', f'StatusKind.{r["status"]}', str(r['statusTurns']), str(r['unlockLevel']),
            f'SkillBehavior.{r["behavior"]}']
    named = [f'maxUses: {r["uses"]}']
    for field in ('supportOffencePercent', 'supportDefencePercent', 'supportCriticalPoints', 'shieldHpPercent', 'applicationChancePercent'):
        if r.get(field, 0):
            named.append(f'{field}: {r[field]}')
    if has_effects(r):
        named.append('effects: new SkillEffects({}, {}, {}, {}, {}, {}, {}, {}, ElementalCondition.{}, {}, ElementalCondition.{}, {}, {}, {}, {}, {}, {}, {}{})'.format(
            r['hits'], r['pierce'], cs_bool(r['breakShield']), r['shieldPierce'], r['lifesteal'], r['critBonus'],
            r['finisherThreshold'], r['finisherBonus'], r['applies'], r['conditionTurns'], r['exploits'], r['exploitBonus'],
            cs_bool(r['consumes']), cs_bool(r['consumesPoison']), r['selfHeal'], cs_bool(r['cleanseSelf']), r['reflect'], r['disrupt'],
            '' if r.get('delivery', 'Standard') in ('', 'Standard') else ', delivery: SkillDelivery.' + r['delivery']))
    if r.get('conditionHits', 0):
        named[-1] = named[-1][:-1] + ', conditionHits: ' + str(r['conditionHits']) + ')'
    if r.get('deliveryMethod'):
        named.append('deliveryMethod: SkillDeliveryMethod.' + r['deliveryMethod'])
    if r.get('ultimateOf'):
        named.append(f'ultimateOf: "{r["ultimateOf"]}"')
    return '            Entry("{}", new BattleSkill({}, {})),'.format(r['id'], ', '.join(args), ', '.join(named))


def spec(record):
    duration, motion, tracks = SKILLS[record['id']]
    rules = production_rules(record)
    pid = production_id(record)
    slug = pid.split('-', 1)[1]
    category = record['category']
    prep, release, contact, recovery = MARKER_OVERRIDES.get(record['id'], MARKERS[category])
    if record['id'] in LOCAL_FORMATION_TIMES:
        prep, release, contact, recovery = (time / duration for time in LOCAL_FORMATION_TIMES[record['id']])
    primary, dark, light, words = PALETTE[record['element']]
    status = category in ('Shield', 'Debuff') or category == 'Buff' and record['status'] != 'None'
    base = 'Assets/_Aevareth_Monster_Realm/'
    phases = ['charge', 'release', 'impact', 'block', 'recovery'] + (['status-hit', 'status-exit'] if status else [])
    result = {
        'productionId': pid, 'prototypeId': record['id'], 'name': record['name'], 'element': record['element'],
        'category': category, 'motion': motion, 'duration': duration,
        'preparation': prep, 'release': release, 'contact': contact, 'recovery': recovery,
        'hits': record['hits'], 'delivery': record.get('delivery') or 'Standard', 'tracks': list(tracks), 'phases': phases,
        'persistent': status,
        'conditionIndicator': rules['applies'] != 'None',
        'accent': list(primary), 'edge': list(dark), 'core': list(light),
        'atlas': base + f'Art/VFX/{pascal(slug)}/{slug}-atlas.png',
        'icon': base + f'Art/UI/Generated/Icons/Skills/rune_{pid}.png',
        'smallIcon': base + f'Art/UI/Generated/Icons/Skills/rune_{pid}-small.png',
        'audioPrefix': base + f'Audio/Skills/V2/{pid}-',
        'prefab': base + f'Prefabs/Skills/{pid}.prefab',
        'artSource': f'tools/artwork/sources/{slug}',
    }
    result.update(ASSET_REUSE.get(record['id'], {}))
    strike_times = record.get('strikeTimes')
    if strike_times:
        result['strikeMarkers'] = [time / duration for time in strike_times]
    if 'finalFrameAlphaGain' in record:
        result['finalFrameAlphaGain'] = record['finalFrameAlphaGain']
    if record.get('shieldMaster'):
        result['shieldMaster'] = base + f'Art/VFX/{pascal(slug)}/{slug}-master.png'
    return result


def art_source(record, s):
    rows = ROWS[s['category']]
    if s['motion'] in ('zenith-ray', 'pressure-beam', 'heliograph'):
        rows = (rows[0], 'a single left-to-right horizontal beam in four frames, covering the same width',
                'a receiver lens forms before the beam arrives; native particles own the hit feedback',
                'the last threads or foam fall away at the caster')
    if s['motion'] in ('ground-crown', 'mirror-bloom', 'grid-shear', 'undertow-collapse', 'wyrmcoil'):
        rows = (rows[0], 'the elemental formation develops in place at the opponent',
                'runtime contact particle inspiration', 'the last reflection or fragments settle beside the caster')
    if s['motion'] == 'alloy-reforge':
        rows = (rows[0], rows[1], 'runtime contact particle inspiration', 'the last metal filings settle beside the caster')
    if s['motion'] == 'heartwood-cadence':
        rows = (rows[0], 'two split trunks rise at the opponent’s ground socket',
                'trunks brace and bend on each contact; native particles own hit feedback', 'the pair retracts into the ground')
    if record['id'] in LOCAL_FORMATION_TIMES:
        rows = (rows[0], 'the large formation develops in place at or directly above the opponent',
                'the formation reaches its marked contacts; native particles own the hit feedback',
                'the remaining formation falls or dissipates beside the receiver')
    # Retain the Grass-era source prompt wording as historical generation provenance.
    art_element = 'Land' if record['element'] == 'Grass' else record['element']
    primary, dark, light, words = PALETTE[record['element']]
    lines = []
    for i, (track, row) in enumerate(zip(s['tracks'], rows)):
        lines.append(f'Row {i + 1} frames {i * 4}-{i * 4 + 3} "{track}": {row}.')
    sequence = re.split(r' (Ranged|Direct|Buff|Debuff|Shield):', record['animation'])[0]
    delivery = record.get('delivery') or 'Standard'
    delivery_note = {
        'Area': ' AREA delivery: the effect must visibly expand, surround or converge on the target in rows 2 and 3, with one closing contact beat.',
        'MultiHit': f' MULTI-HIT delivery: row 3 holds {record["hits"]} clearly distinct strike beats, one per gameplay hit, each readable on its own.',
    }.get(delivery, '')
    atlas_prompt = (
        f'Use case: stylized-concept. Asset type: production 16-frame VFX animation atlas for a 2D anime-fantasy monster RPG, '
        f'{s["category"].upper()} {art_element} skill {record["name"].upper()}. Square 2048x2048 PNG, REAL TRANSPARENT alpha background. '
        f'EXACTLY 4 columns x 4 rows, 16 centered equal 512px cells, read left to right top to bottom; no grid lines, text, letters, numbers or labels. '
        f'Leave a 15% clear margin inside every cell; NO pixels crossing a cell edge. Original hand-painted crisp game illustration, '
        f'palette: {words}; clean silhouettes and minimal glow. These are effects around the existing monster; never draw a replacement monster, '
        f'character, face, scenery or ground. Choreography: {sequence} ' + ' '.join(lines) +
        delivery_note + ' Same rendering and palette in all frames. Exact transparency outside the effects: no haze, fog, checkerboard or borders.')
    rune_prompt = (
        f'Use case: stylized-concept. Asset type: original circular skill rune icon for a polished anime-fantasy 2D monster RPG, '
        f'{record["name"].upper()}, a {art_element} {s["category"]} skill. Square PNG with genuine transparent alpha outside one round disk, '
        f'circle diameter about 82% of canvas, narrow ornate aged-gold rim, solid enamel centre in {words}. Centre motif: the skill\'s signature, '
        f'"{s["tracks"][2]}", as one bold readable silhouette at 64px. No creature, face, text, numbers, letters, watermark, square panel or checkerboard.')
    if s['element'] in ('Land', 'Dragonic', 'Mythic'):
        briefs = runpy.run_path(os.path.join(REPO, 'tools', 'artwork', 'pipeline_briefs.py'))
        if s['productionId'] in briefs['DIRECTION']:
            atlas_prompt = briefs['brief'](s['productionId'], 'atlas', s)
            rune_prompt = briefs['brief'](s['productionId'], 'rune', s)
            if delivery == 'Area':
                lines.append('AREA delivery: one closing contact on the opposing active monster only.')
    if s.get('assetReuse'):
        generation = ('Reuse the existing Leaf Dart atlas, imported 16 sprite subassets, rune, small battle artwork and '
                      'serialized material bindings; do not generate or write any new image or sprite assets.')
        preparation = 'No artwork generation: the explicit Editor pipeline consumes the retained Leaf Dart assets.'
        atlas_prompt = 'Reuse-only provenance: ' + s['atlas'] + '. Do not generate an atlas or alter its sprite slicing.'
        rune_prompt = 'Reuse-only provenance: ' + s['icon'] + ' and ' + s['smallIcon'] + '. Do not generate a rune or small icon.'
    else:
        generation = 'Pending: supply atlas-source.png (4x4 transparent) and rune-source.png (1024 round rune) generated from these prompts.'
        preparation = 'python tools/artwork/pipeline-skill.py ' + s['productionId']
    return {
        'skill': record['name'], 'source_prototype': record['id'], 'production_id': s['productionId'],
        'generation': generation,
        'frame_contract': lines, 'atlas_prompt': atlas_prompt, 'rune_prompt': rune_prompt,
        'preparation': preparation,
        'atlas': s['atlas'], 'icon': s['icon'], 'small_icon': s['smallIcon'],
    }


def render():
    with open(LAB, encoding='utf-8-sig') as handle:
        # Ready records, plus pipeline records already produced and marked Tested; Venom Rupture was hand-authored.
        records = [r for r in json.load(handle)['skills'] if r['readiness'] == 'ReadyForVisualProduction' or
                   r['readiness'] == 'Tested' and r['id'] not in HAND_AUTHORED_PROMOTIONS]
    missing = sorted(set(r['id'] for r in records) ^ set(SKILLS))
    if missing:
        raise SystemExit('Pipeline table and ready lab records differ: ' + ', '.join(missing))
    entries = '\n'.join(cs_definition(r) for r in records)
    code = f'''// <auto-generated>
// Generated by tools/skills/skill_pipeline.py from the ready lab records. Do not edit by hand: change the lab record or
// the generator, run it, and review the diff. Gameplay authority stays in this C# table.
// </auto-generated>
namespace Aevareth.Adventure
{{
    public static partial class BattleSkillPipeline
    {{
        private static PipelineEntry[] CreateEntries() => new[]
        {{
{entries}
        }};
    }}
}}
'''
    # Legacy standalone status definitions remain available for active-save modifiers only.
    production = [r for r in records if r['category'] in ('Ranged', 'Direct', 'Shield')]
    specs = {'system': 'AevarethSkillProductionSpecs', 'version': 1, 'skills': [spec(r) for r in production]}
    outputs = {DEFINITIONS: code.replace('\n', '\r\n'),
               SPECS: json.dumps(specs, indent=1, ensure_ascii=False) + '\n'}
    for record, s in zip(production, specs['skills']):
        outputs[os.path.join(REPO, s['artSource'], 'source.json')] = json.dumps(art_source(record, s), indent=2, ensure_ascii=False) + '\n'
    return outputs


def main(argv):
    outputs = render()
    stale = []
    for path, text in outputs.items():
        current = open(path, encoding='utf-8', newline='').read() if os.path.exists(path) else None
        # Git may check files out with CRLF; only content differences make a generated file stale.
        if current is not None and current.replace('\r\n', '\n') == text.replace('\r\n', '\n'):
            continue
        stale.append(os.path.relpath(path, REPO))
        if '--check' not in argv:
            os.makedirs(os.path.dirname(path), exist_ok=True)
            if current is not None and '\r\n' in current:
                text = text.replace('\r\n', '\n').replace('\n', '\r\n')
            with open(path, 'w', encoding='utf-8', newline='') as handle:
                handle.write(text)
    if '--check' in argv and stale:
        raise SystemExit('Stale generated files: ' + ', '.join(stale))
    print(('Up to date: ' if not stale else 'Wrote ') + str(len(stale) or len(outputs)) + ' files.')


if __name__ == '__main__':
    main(sys.argv[1:])
