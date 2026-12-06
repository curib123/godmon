# Published skill inventory

The playable CSV comes from the running `BattleSkills.All` registry and the saved battle presentation catalog. Battle, training and family counts use those rows. [Playable CSV](skill-catalog-inventory.csv)

The unpublished CSV lists the `BattleSkillPipeline.All` entries whose IDs are absent from `BattleSkills.All`. Lab designs outside the code-ready pipeline live in the existing prototype catalog. [Unpublished CSV](skill-pipeline-unpublished.csv)

## December 6 Shield faces and profiles

The 26 published Shields have individual faces, display names and defensive profiles. Their HP markers use the same artwork as the active orbit. The other 142 published rows match the preceding export. [Shield names and properties](elemental-shield-production.md#individual-shield-faces-and-hp-markers)

## December 6 twenty-Ultimate release

Unity exported 168 playable skills and 1,085 bound sound cues. The 20 new Ultimates have 40 family unlocks. Every field in the previous 148 published rows matches this release. [Skills and family unlocks](divine-ultimate-design.md#twenty-more-playable-counterparts)

## December 6 elemental beams

Zenith Crown Ray and Abyssal Pressure Beam bring the native inventory to 148 playable skills and 953 cue bindings. Both are level 70 Ranged attacks with one resolved contact. The beam artwork follows the live caster and receiver sockets through the sustained part of the cast. Every field in the previous 146 published rows matches the current export.

| Skill | Power and uses | Effect | Authored families |
| --- | --- | --- | --- |
| Zenith Crown Ray | 146% Offence, 7 uses | Pierces 28% of Defence | Dayfoal, Lumink, Aurorhart, Celestwing |
| Abyssal Pressure Beam | 142% Offence, 8 uses | Applies Soaked for 2 turns after HP damage | Aquafin, Mantarill, Nebulawhale, Tideserpent |

Unity PlayMode captured both skills from the player and enemy sides in the authored arenas. The player tests confirmed one contact, one use spent and the expected damage. Abyssal Pressure Beam applied Soaked on its player hit. The camera and mixer evidence is under `Logs/ElementalBeams/live/`.

## December 6 Ultimate release

The native export contains 146 published skills and 943 cue bindings. Twenty-one Ultimate counterparts are playable across all 18 elements. The original 125 rows match the December 6 pre-expansion export field for field. [Ultimate designs and production evidence](divine-ultimate-design.md#production-coverage-across-all-elements)

## December 5 roster

The current native export validates 125 published skills, 818 cast and Shield cue bindings,
and 174 active monster families. The 20 Shield card icons match the sprites used in battle.
All 105 Attack prefabs keep their cast tracks without a persistent status artwork track.
The code-ready production pipeline has zero unpublished entries. Developer-only prototypes
are listed separately in the lab catalog.

## Reproduce the export

Close the interactive Editor and use a fresh `AEVARETH_TEST_SESSION` in the current project. Run Unity 6000.5.6f1 with `-batchmode -nographics -quit -projectPath <project> -executeMethod Aevareth.Editor.CompletedSkillBaselineAudit.ExportInventory -logFile <log>`. The default destination is `docs/`. Set `AEVARETH_SKILL_INVENTORY_DIRECTORY` to a directory outside `Assets` when capturing a comparison or keeping a receipt under `Logs/`.

The export runs the published presentation validator before writing. It verifies unique active IDs, registered persistent prefabs, rune bindings, nonempty bound sprite tracks, bound audio cues, positive use counts and playable IDs in each active family. It queries the actual card icon resolver, marker arrays, prefab GUIDs and serialized sprite, particle and audio bindings. The exporter writes only report files.

## Read the records

- `deliveryMethod` is the runtime motion classification. `hitDelivery` records Standard, Area or MultiHit. `hits` is the maximum number of damaging gameplay contacts. A support move can have a visual activation at zero gameplay hits.
- `applicationChance` is the nominal passive roll before combat requirements. A confirmed attack applies its passive after damage resolution. A fully shielded hit applies no passive. `offenceModifier`, `defenceModifier` and `criticalModifier` are explicit authored overrides. The `status`, `behavior` and `description` fields retain the corresponding legacy effects. `legacyPiercing` records the half-defence behavior that Frostbite enhances. `additionalDefencePiercing` records the modular percentage applied to the remaining defence.
- `assignedActiveFamilies` lists authored family grants and `actualFamilyUnlocks` pairs each family ID with its effective level through `SkillLearning.UnlockLevel`. Seeded instance additions belong to individual saves. They use separate eligibility and can unlock earlier than an authored grant for that individual.
- Prefab, rune, icon, and audio bindings refer to project paths. `#` identifies a named sprite subasset. Track entries include their saved names and normalized timing where applicable. Semicolons divide entries within a CSV cell. Contact and loop details beyond those fields remain in the prefab.
- `readiness` uses the existing `SkillReadiness` enum. Published rows report the runtime definition. Unpublished rows report the prototype's authored readiness because the generated combat definition is already configured for its eventual release. `technicalVerification` reports the batch export's binding validation. `documentedVisualEvidence` links to the prior desktop evidence for the named release. Fresh camera, mixer, device, or manual playback verification requires a separate run. A blank evidence cell means this inventory has no documented desktop receipt for that row.

## Comparison baseline

The pre-change repository revision is `9c9a531895d7670f17825e1b87f8fae60d3c0528`. It contains 138 playable skills, including 124 promoted pipeline entries and 14 hand-authored definitions. At that revision every code-ready pipeline definition was promoted. The original combat and save owners, authored family assets and presentation GUIDs can be recovered directly from this revision.

The source baseline capture is under `Logs/SkillSystem20261204/source-inventory-baseline/`. Its playable CSV SHA-256 is `9991f792a8ab321470e3cac689a0380fe33bb9911208c3d348c4ddb5a9bdd350`. At capture the family assets, saved presentation catalog, skill prefabs, rune library and card theme matched the reference revision byte for byte. The current comparison found every original ID and its authored gameplay arguments preserved. It excluded delivery metadata from that comparison. [Combat, save and balance receipts](skill-system-audit.md)

The first release reached 139 published skills. Geode Eruption and Shatter Bloom brought it to 141, Grid Shear and Undertow Collapse brought it to 143, Wyrmcoil Judgment and Alloy Reforge brought it to 145, and Heartwood Cadence and Clearvault Ward brought it to 147. All 138 original entries retained their combat values, prefab GUIDs, audio paths, cast durations, phase timing, strike markers and existing family levels. Hollow Curse's delivery was corrected from Projectile to Enemy Activation. The 147-skill release receipt is in `Logs/SkillSystem20261204/target-formations-wave-4-register.log`. [Ferric Salvo evidence](metal-skill-expansion.md) [Target-centered skill expansion](target-centered-skill-expansion.md)

## Earlier storm expansion distribution

The native storm release export contains 157 playable skills. Two new Area skills resolve one contact each, and three new Multi-Hit attacks resolve separate contacts. The five remaining attacks each resolve a single hit. [Combat rules and cast times](target-centered-skill-expansion.md#thunder-storms-and-heavy-formations)

| Element | Skills | Element | Skills |
| --- | ---: | --- | ---: |
| Grass | 12 | Psychic | 9 |
| Water | 10 | Land | 7 |
| Fire | 9 | Dragonic | 8 |
| Air | 11 | Mythic | 8 |
| Electric | 11 | Metal | 7 |
| Ice | 11 | Crystal | 6 |
| Light | 7 | Wood | 8 |
| Dark | 12 | Glass | 7 |
| Poison | 8 | Tech | 6 |

Functional categories are 79 Offensive, 35 Hybrid, 19 Defensive, 12 Disruption, 11 Support and 1 Recovery.

| Delivery method | Skills | Delivery method | Skills |
| --- | ---: | --- | ---: |
| Self activation | 40 | Falling strike | 7 |
| Direct strike | 34 | Ground eruption | 7 |
| Projectile | 31 | Summoned attack | 3 |
| Enemy activation | 16 | Pulsing beam | 1 |
| Area formation | 17 | Continuous beam | 1 |
