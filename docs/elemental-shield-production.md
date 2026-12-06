# Elemental Shield production tracker

This tracker records the original ribbon implementation and its verification.
The [elemental shield orbit guide](water-shield-orbit.md) describes the current
three-shield presentation and artwork.

The published catalog contains 20 playable Shield skills across 18 individual elements. Each element has one master artwork slot. Wood and Glass each have two playable Shields that share their element's master. Hybrid uses the existing matchup architecture. [Published skill inventory](skill-catalog-inventory.csv)

Every row passed the source PNG and native import and saved-binding checks. The live cases checked gathering, activation at combat contact, settled motion, reduced-motion pose, absorption, real reflection where applicable, and cleanup. The separate stage matrix covers all 18 profiles in stages 1 through 3 on both sides. The totals below combine the two depth layers.

| Element and master PNG | Playable Shields and reflection | Live stages (player / enemy) | Peak vertices / triangles | Native camera evidence | Authoring commit |
| --- | --- | --- | ---: | --- | --- |
| [Grass master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/grass.png) | `grass-root-aegis` 0% | 1 / 3 | 418 / 316 | [grass-root-aegis](../Logs/SkillSystem20261204/elemental-shields-final/grass-root-aegis/) | `a68d2d6a9` |
| [Supplied Water master](../Assets/_Aevareth_Monster_Realm/Art/VFX/MirrorpoolShield/glowing-swirling-water-shield.png) | `water-mirrorpool-shield` 25% | 3 / 3 | 423 / 320 | [water-mirrorpool-shield](../Logs/SkillSystem20261204/elemental-shields-final/water-mirrorpool-shield/) | `a68d2d6a9` |
| [Fire master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/fire.png) | `fire-ember-mantle` 40% | 3 / 3 | 428 / 324 | [fire-ember-mantle](../Logs/SkillSystem20261204/elemental-shields-final/fire-ember-mantle/) | `a68d2d6a9` |
| [Air master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/air.png) | `air-zephyr-shell` 15% | 3 / 3 | 296 / 224 | [air-zephyr-shell](../Logs/SkillSystem20261204/elemental-shields-final/air-zephyr-shell/) | `a68d2d6a9` |
| [Electric master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/electric.png) | `electric-faraday-lattice` 30% | 2 / 3 | 530 / 400 | [electric-faraday-lattice](../Logs/SkillSystem20261204/elemental-shields-final/electric-faraday-lattice/) | `a68d2d6a9` |
| [Ice master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/ice.png) | `ice-glacial-bastion` 20% | 3 / 3 | 525 / 396 | [ice-glacial-bastion](../Logs/SkillSystem20261204/elemental-shields-final/ice-glacial-bastion/) | `a68d2d6a9` |
| [Light master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/light.png) | `light-sanctum-aegis` 0%, cleanse | 3 / 3 | 413 / 312 | [light-sanctum-aegis](../Logs/SkillSystem20261204/elemental-shields-final/light-sanctum-aegis/) | `a68d2d6a9` |
| [Dark master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/dark.png) | `dark-umbral-veil` 20% | 2 / 3 | 408 / 308 | [dark-umbral-veil](../Logs/SkillSystem20261204/elemental-shields-final/dark-umbral-veil/) | `a68d2d6a9` |
| [Poison master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/poison.png) | `poison-thornshell-ward` 25% | 3 / 3 | 423 / 320 | [poison-thornshell-ward](../Logs/SkillSystem20261204/elemental-shields-final/poison-thornshell-ward/) | `a68d2d6a9` |
| [Psychic master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/psychic.png) | `psychic-prism-mind-ward` 20% | 3 / 3 | 525 / 396 | [psychic-prism-mind-ward](../Logs/SkillSystem20261204/elemental-shields-final/psychic-prism-mind-ward/) | `f8273c093` |
| [Land master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/land.png) | `terra-strata-lock` 0% | 2 / 3 | 530 / 400 | [terra-strata-lock](../Logs/SkillSystem20261204/elemental-shields-final/terra-strata-lock/) | `f8273c093` |
| [Dragonic master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/dragonic.png) | `dragonic-overlap-coat` 0% | 2 / 3 | 530 / 400 | [dragonic-overlap-coat](../Logs/SkillSystem20261204/elemental-shields-final/dragonic-overlap-coat/) | `f8273c093` |
| [Mythic master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/mythic.png) | `mythic-selvedge-shelter` 0%, cleanse | 2 / 3 | 413 / 312 | [mythic-selvedge-shelter](../Logs/SkillSystem20261204/elemental-shields-final/mythic-selvedge-shelter/) | `f8273c093` |
| [Metal master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/metal.png) | `metal-plate-latch` 0% | 2 / 3 | 520 / 392 | [metal-plate-latch](../Logs/SkillSystem20261204/elemental-shields-final/metal-plate-latch/) | `bc76b7281` |
| [Crystal master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/crystal.png) | `crystal-geode-shell` 10% | 2 / 3 | 530 / 400 | [crystal-geode-shell](../Logs/SkillSystem20261204/elemental-shields-final/crystal-geode-shell/) | `bc76b7281` |
| [Wood master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/wood.png) | `wood-woven-bark` 0%, `wood-bark-palisade` 32% | 3 / 3 | 413 / 312 | [wood-woven-bark](../Logs/SkillSystem20261204/elemental-shields-final/wood-woven-bark/), [wood-bark-palisade](../Logs/SkillSystem20261204/elemental-shields-final/wood-bark-palisade/) | `bc76b7281` |
| [Glass master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/glass.png) | `glass-mirror-petals` 40%, `glass-clearvault-ward` 0% | 2 / 3 and 3 / 3 | 535 / 404 | [glass-mirror-petals](../Logs/SkillSystem20261204/elemental-shields-final/glass-mirror-petals/), [glass-clearvault-ward](../Logs/SkillSystem20261204/elemental-shields-final/glass-clearvault-ward/) | `bc76b7281` |
| [Tech master](../Assets/_Aevareth_Monster_Realm/Art/VFX/ElementalShields/tech.png) | `tech-partition-field` 0% | 2 / 3 | 629 / 474 | [tech-partition-field](../Logs/SkillSystem20261204/elemental-shields-final/tech-partition-field/) | `bc76b7281` |

## Artwork and motion

The Water master is a byte-identical copy of the supplied 1,254 × 1,254 RGBA PNG. In its central 15%-radius sample, median alpha is 13/255 and 79.78% of pixels are below alpha 32. The 17 other original masters have the same dimensions and an entirely clear central sample.

The final render review sampled four phases in all 18 pairs of player and enemy orbits. The bands changed visibly around each fighter while feet or hover anchors stayed stable. Ice, Metal, Wood, and some pale Mythic bands have lower contrast in matching arenas. Fire and Poison cross more of the body during near-side phases, with faces still readable in the sampled frames. The 24 fps reel edits native samples for review. [Both-side contact sheet](../Logs/SkillSystem20261204/elemental-shields-final-contact-sheet.png) · [Orbit reel](../Logs/SkillSystem20261204/elemental-shields-final-orbits.mp4)

## Saved assets, gameplay, and sound

The shared renderer tessellates the master artwork into two orbiting bands and clips each band at the near/far seam. Two saved depth canvases bracket the active monster renderer. Their orbit fits the visible sprite bounds, including when the battle moves a fighter in depth. The profile supplies the master, opacity, spin, tilt, panel size, gathering, contact recoil and the direction of released fragments on expiration. The existing cast audio and combat resolver remain authoritative. Reflected feedback is keyed to actual resolved reflected damage, with a distinct accent on the existing hit cue.

The closed Editor validated all 157 published prefabs and 1,050 catalog cues after cleanup. The inventory comparison found changes only in the 20 Shield presentation rows. Each retained its published ID, prefab GUID, icon, gameplay fields, progression and exact cue assets. All 137 other rows, the family catalog and the unpublished inventory matched. [Updated published inventory](skill-catalog-inventory.csv) · [Editor inventory log](../Logs/SkillSystem20261204/elemental-shields-inventory.log)

The three cast phases, blocked accent, recovery, status hit and status exit use 140 distinct 48 kHz, mono, 16-bit PCM waveforms across the 20 Shield skills. Peak levels span −5.75 to −3.20 dBFS with zero clipped samples. The status exits were digitally silent by 250 ms, and their last 10 ms windows above −45 dBFS fell between 50 and 180 ms. This is a source-waveform check. [Per-cue measurements](../Logs/SkillSystem20261204/elemental-shield-audio-analysis.csv)

The closed Editor detached the superseded persistent artwork bindings in all 20 prefabs. A project-wide Unity dependency check then cleared 19 generated atlas outputs and their matching metadata for deletion. The offline generation sources remain available. The Root Aegis source sheet and its former material are labeled historical assets with their original GUIDs. The historical painted Water texture keeps its existing retirement label. [Detachment log](../Logs/SkillSystem20261204/elemental-shields-detach-final.log) · [Purge log](../Logs/SkillSystem20261204/elemental-shields-purge.log) · [Retained asset labels](../Logs/SkillSystem20261204/elemental-shields-retained-labels.log)

The Android importer is configured for 512 px mipmapped ASTC 6×6. Theoretical compressed payload is 158,432 bytes per master, or 2.72 MiB for all 18 resident textures with full mip chains. Device layout, frame timing, overdraw and resident GPU memory require physical Android verification.

## Consolidated desktop verification

Unity 6000.5.6f1 on Windows passed all 40 paired battle cases for the 20 playable Shields. The suite also passed the stage matrix, the 20 native cast-audio timing cases, three Water reference cases, nine multi-hit cases, and the selected party, victory, defeat, retreat, Root Aegis, and world-skill regressions. The broad run was 81/84. Two Glass tests exposed a render-order mismatch on the activation frame, and one Clearvault test expected the superseded target-centered preparation. Both Clearvault cases passed the contact retest. The replacement and interruption case then passed the combined Buff and Shield smoke run after its capacity assertion was checked at the correct combat phase. The final EditMode run passed 173/173. [Broad PlayMode results](../Logs/SkillSystem20261204/elemental-shields-final-play.xml) · [Clearvault retest](../Logs/SkillSystem20261204/elemental-shields-contact-resumed.xml) · [Replacement retest](../Logs/SkillSystem20261204/buff-hit-indicators-smoke.xml) · [EditMode results](../Logs/SkillSystem20261204/elemental-shields-edit-final.xml)

The final camera capture contains 782 portrait stills across both sides, including 640 settled frames, 40 gather and 40 activation stills, 40 real hit or reflection stills, and 22 natural exits. All 782 passed the 360 × 640 framing check. Ring materials and silhouette visibility were reviewed using the 18-element gallery and representative lifecycle stills. The stage matrix verified 108 element, size and side combinations using Mosshellet and Rillo and their three canonical forms. [Final camera recordings](../Logs/SkillSystem20261204/elemental-shields-final/) · [Stage matrix](../Logs/SkillSystem20261204/elemental-shields-final/stage-matrix/) · [Both-side gallery](../Logs/SkillSystem20261204/elemental-shields-final-contact-sheet.png) · [Orbit reel](../Logs/SkillSystem20261204/elemental-shields-final-orbits.mp4)

Each of the 40 perspective cases sampled both native CanvasRenderer meshes eight times during a settled orbit. Their case peaks ranged from 296 to 629 vertices and 224 to 474 triangles combined. Two sorted meshes share one texture per visible Shield. Device CPU and GPU timings and subjective device-speaker playback remain outside this desktop evidence. [Native geometry measurements](../Logs/SkillSystem20261204/elemental-shield-geometry.csv)

A new checkpoint records the source Shield in the existing support-source field. The native restore test opened that checkpoint in a fresh battle, verified the original Water orbit, switched the protected monster out and back, then confirmed the orbit cleared on retreat. Older checkpoints with no recorded source retain their existing fallback. [Checkpoint and fighter switch results](../Logs/SkillSystem20261204/buff-indicators-final-play.xml)

The warmed desktop cast probe sampled all 157 published skills. The 20 Shields averaged 39.20 to 89.90 microseconds per cast sample, with peaks of 9 to 12 authored cast particles. The managed-allocation counter failed calibration in this Editor session. The timing covers cast sampling. [Cast profiling results](../Logs/SkillSystem20261204/buff-indicators-roster-play.xml)

The settled-orbit probe covered all 18 profiles on both fighter sides in Windows Unity 6000.5.6f1 with Direct3D 12 on AMD Radeon graphics. Each case timed 384 updates after a 128-sample warm-up. Case averages ranged from 309.51 to 577.08 microseconds in full motion, with a median of 474.22 microseconds, and from 47.63 to 85.79 microseconds in reduced motion, with a median of 53.89 microseconds. The timings cover aura sampling and two explicit mesh rebuilds on the Editor main thread. The full battle frame and Android GPU remain unmeasured. [Native probe results](../Logs/SkillSystem20261204/elemental-shields-rebuild-profile.xml) · [Per-profile timing CSV](../Logs/SkillSystem20261204/elemental-shields-rebuild-profile.csv)

## Individual Shield faces and HP markers

The 26 playable Shields have individual painted faces based on their exploration courses. Each of the player and enemy HP rows uses the Sprite subasset of the active Shield orbit texture. The same face supplies the matching skill rune. Shield replacement switches both the faces and the remaining-hit marks at the activation marker. A Shield item without an authored orbit uses the existing fallback mark.

| Shield | Capacity | Absorbed hits | Reflection | Uses |
| --- | ---: | ---: | ---: | ---: |
| Oliveheart Phalanx | 38% max HP | 4 | 0% | 4 |
| Citadel of the Golden Grove | 43% max HP | 3 | 0% | 1 |
| Pearltide Reprisal | 22% max HP | 4 | 24% | 3 |
| Nacre Floodgate | 38% max HP | 2 | 34% | 1 |
| Cinderforge Buckler | 26% max HP | 2 | 36% | 4 |
| Inferno Crucible Vault | 42% max HP | 2 | 30% | 1 |
| Cloudharp Canopy | 21% max HP | 2 | 18% | 6 |
| Stormcoil Relay | 28% max HP | 2 | 34% | 4 |
| Skybreaker Redoubt | 41% max HP | 2 | 27% | 1 |
| Rimeglass Bulwark | 44% max HP | 1 | 18% | 3 |
| Glacier Crown Vault | 50% max HP | 1 | 12% | 1 |
| Sunburst Purification (cleanses) | 24% max HP | 2 | 0% | 3 |
| Crescentwing Mantle | 17% max HP | 3 | 24% | 5 |
| Serpentjade Carapace | 24% max HP | 3 | 28% | 4 |
| Noetic Prism Ward | 33% max HP | 2 | 22% | 3 |
| Lionstone Rampart | 34% max HP | 2 | 0% | 4 |
| Jadewyrm Scaleplate | 29% max HP | 3 | 0% | 4 |
| Peacock Vow Aegis (cleanses) | 19% max HP | 3 | 0% | 3 |
| Bronze Twinlock | 39% max HP | 2 | 0% | 4 |
| Iron Citadel Lock | 47% max HP | 2 | 0% | 1 |
| Amethyst Spireguard | 36% max HP | 3 | 11% | 3 |
| Oakwatch Scutum | 24% max HP | 4 | 0% | 4 |
| Runebark Hallgate | 18% max HP | 2 | 31% | 3 |
| Mirrorpetal Rebound | 19% max HP | 2 | 40% | 3 |
| Azure Glassvault | 31% max HP | 2 | 0% | 3 |
| Violet Circuit Bastion | 36% max HP | 1 | 0% | 4 |

Each face is authored as a transparent 512 px master, with an ASTC override for Android. The six Ultimate cast sheets use materials from their matching painted faces. Run `python tools/artwork/shield-faces.py` to rebuild the faces and runes, and `python tools/artwork/pipeline-skill.py <ultimate-id>` to rebuild a cast atlas. [Shield art sources and prompts](../tools/artwork/sources/shield-faces.json)

The exploration redraw passed 103 Windows Unity EditMode cases and 21 PlayMode cases. PlayMode covered both fighter positions for all six Ultimates and the Grass and Glass regular Shields. The portrait captures show the matching markers beside both fighters' HP panels. Physical Android verification remains open. [Exploration art previews](../Logs/ShieldExplorationStyle/painted-shields-and-hp-marks.jpg) · [Portrait battle captures](../Logs/ShieldExplorationStyle/shields-in-portrait-battle.jpg) · [EditMode results](../Logs/ShieldExplorationStyle/EditMode.xml) · [PlayMode results](../Logs/ShieldExplorationStyle/PlayMode.xml)

The earlier orbit migration passed 259 Windows Unity EditMode cases and 64 distinct PlayMode cases after targeted retests. All 52 paired Shield battle cases checked the active sprite and visible hit markers at contact and exercised absorption, reflection and cleanup. The refit retest checked the old face during preparation and the new face at contact. The far-side Glass retest confirmed that both fighters retain their own Shields. The 52 activation captures use the 360 × 640 portrait camera. [EditMode results](../Logs/ShieldFaces/edit-final.xml) · [Paired PlayMode results](../Logs/ShieldFaces/play.xml) · [Refit retest](../Logs/ShieldFaces/play-refit.xml) · [Far-side retest](../Logs/ShieldFaces/play-clearvault-final.xml) · [Camera examples](../Logs/ShieldFaces/shield-hp-in-battle.jpg)
