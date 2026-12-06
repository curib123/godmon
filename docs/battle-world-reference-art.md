# Battle World reference artwork

This production contract covers the 25 battle backgrounds. The player stands
at the near left and the enemy stands at the far right on the same level
surface. Use the current exploration environment for each realm as the visual
reference. Use the Atlas continent art for realms without an authored course.
Preserve the existing monster art, placements, sizing and battle perspective.

The production ledger is
[`tools/artwork/battle-world-manifest.json`](../tools/artwork/battle-world-manifest.json).
It contains all 25 installed paintings, each at 1086 × 1448, with its source
prompt and SHA-256. The destination table below defines the complete catalog
contract.

## Painting and contact convention

Create one opaque, full-bleed **3:4 portrait PNG** for each world. Retain the
generated PNG bytes and record their actual dimensions rather than resizing
to a nominal resolution. Use rich painterly fantasy-anime rendering, a mildly
elevated three-quarter camera, atmospheric distance and each world's own
materials, architecture and elemental identity. The output contains the
environment only: no creatures, people, character statues, HUD, text, borders
or watermark.

Paint one broad, level ground surface from the foreground to behind the far
contact. Keep the route between the two contacts clear and continuous. Use
receding surface detail to show depth. Keep ledges, stairs, waterways and
other changes in elevation outside the playable clearing. Match the realm's
palette, ground materials and distant landmarks to its world artwork.

| Contact | Normalized source coordinates, bottom-left origin | Equivalent coordinates, top-left origin | Serialized anchor units |
|---|---|---|---|
| Player | `(0.285, 0.19)` | `(28.5%, 81%)` | `(307.8, 364.8)` |
| Enemy | `(0.728, 0.49)` | `(72.8%, 51%)` | `(786.24, 940.8)` |

The serialized values use the existing 1080 × 1920 logical anchor space;
they are not the PNG's pixel dimensions. `PaintingContacts = true` tells
`BattleStageLayout` to project them through `BattleEnvironmentMotion` and the
actual `BattleBackdropMesh` cover crop. The artwork retains its aspect ratio.
The common world horizon is `0.56`, the viewport horizon is `0.66`, and painting
zoom is `1`. On unusually tall crops, the stable largest-form envelope can
shift contacts inward on the broad landing surfaces to preserve visibility.

**Sizing calibration and painted placement are separate.** The historical
`_referencePlayerContact = (0.285, 0.19)` and
`_referenceEnemyContact = (0.80, 0.41)` remain the fitting calibration.
The layout first computes the existing sprite sizes at those contacts, then
translates the fitted sprites to the painted contacts. Changing the historical
enemy contact to `(0.728, 0.49)` would alter the available fitting room and can
change monster sizes. Preserve the existing size multipliers and
`MonsterStageSizing.asset`; background replacement does not require rebaking
monster measurements.

All 25 worlds use the same painted contact convention. The saved contacts
are indexed by element, and several Hybrid worlds share one anchor entry.
Keep both contacts and their approach on the same continuous terrain.

## Catalog destinations

Every map lives at
`Assets/_Aevareth_Monster_Realm/Data/Adventure/Maps/{id}.asset` and supplies its
painting through `MapDefinition.BattleArt`. Paths in the last column are
relative to `Assets/_Aevareth_Monster_Realm/Art/Battle/`.

| Order | World ID | World / element | Battle PNG path |
|---:|---|---|---|
| 1 | `verdant-reach` | Verdant Reach / Grass | `V3/verdant-reach-arena.png` |
| 2 | `terra-crown-badlands` | Terra Crown Badlands / Land | `V3/terra-crown-badlands-battle.png` |
| 3 | `tideglass-coast` | Tideglass Coast / Water | `water-battle.png` |
| 4 | `emberfall-peaks` | Emberfall Peaks / Fire | `V3/emberfall-peaks-battle.png` |
| 5 | `zephyr-heights` | Zephyr Heights / Air | `V3/zephyr-heights-battle.png` |
| 6 | `cedarheart-grove` | Cedarheart Grove / Wood | `V3/cedarheart-grove-battle.png` |
| 7 | `frostveil-expanse` | Frostveil Expanse / Ice | `V3/frostveil-expanse-battle.png` |
| 8 | `stormforge-reach` | Stormforge Reach / Electric | `V3/stormforge-reach-battle.png` |
| 9 | `venomfen-marsh` | Venomfen Marsh / Poison | `V3/venomfen-marsh-battle.png` |
| 10 | `steelcrest-citadel` | Steelcrest Citadel / Metal | `V3/steelcrest-citadel-battle.png` |
| 11 | `clearpane-terraces` | Clearpane Terraces / Glass | `V3/clearpane-terraces-battle.png` |
| 12 | `sapphire-spires` | Sapphire Spires / Crystal | `V3/sapphire-spires-battle.png` |
| 13 | `neonvault-sanctum` | Neonvault Sanctum / Tech | `V3/neonvault-sanctum-battle.png` |
| 14 | `dawnspire-sanctuary` | Dawnspire Sanctuary / Light | `V3/dawnspire-sanctuary-battle.png` |
| 15 | `umbral-hollow` | Umbral Hollow / Dark | `V3/umbral-hollow-battle.png` |
| 16 | `astral-reverie` | Astral Reverie / Psychic | `V3/astral-reverie-battle.png` |
| 17 | `dragonspire-aerie` | Dragonspire Aerie / Dragonic | `V3/dragonspire-aerie-battle.png` |
| 18 | `mythveil-gardens` | Mythveil Gardens / Mythic | `V3/mythveil-gardens-battle.png` |
| 19 | `emberfrost-rift` | Emberfrost Rift / Hybrid: Fire + Ice | `V3/emberfrost-rift-battle.png` |
| 20 | `prismtide-lagoon` | Prismtide Lagoon / Hybrid: Crystal + Water | `V3/prismtide-lagoon-battle.png` |
| 21 | `stormroot-wilds` | Stormroot Wilds / Hybrid: Electric + Wood | `V3/stormroot-wilds-battle.png` |
| 22 | `twinfold-confluence` | Twinfold Confluence / Hybrid: authored warm/cool fusion | `V3/twinfold-confluence-battle.png` |
| 23 | `psionic-crystal-nexus` | Psionic Crystal Nexus / Hybrid: Psychic + Crystal | `V3/psionic-crystal-nexus-battle.png` |
| 24 | `eclipse-eternum` | Eclipse Eternum / Hybrid: Light + Dark | `V3/eclipse-eternum-arena.png` |
| 25 | `aevareth-origin-realm` | Aevareth: Origin Realm / all-element convergence | `V3/aevareth-origin-realm-arena.png` |

Twinfold has no authored constituent pair; keep its amber sandstone, blue
slate and crimson-gold joining architecture without inventing a pair. Origin
converges the 18 concrete elements; `Hybrid` is not a nineteenth constituent.

## Preserve narrative artwork and asset identity

Replace each battle-only PNG in place while retaining its `.meta`, GUID,
sprite identity and existing map and scene bindings.

Verdant, Eclipse and Origin use the dedicated `-arena.png` siblings above.
Their original `V3/{id}-battle.png` textures serve narrative artwork:

| Retained original | Existing narrative consumers |
|---|---|
| `V3/verdant-reach-battle.png` | `JourneyOpening.asset` |
| `V3/eclipse-eternum-battle.png` | `JourneyOpening.asset`, `CampaignEnding.asset` |
| `V3/aevareth-origin-realm-battle.png` | `JourneyOpening.asset`, `CampaignEnding.asset` |

Preserve those original PNGs, metadata and narrative references.

## Production ledger and safe authoring

Manifest schema version `1` records the request, generator, target count,
aspect ratio, bottom-left contacts and source policy. Each installed `worlds`
entry records `order`, `id`, `display_name`, `element`, repository-relative
`path`, metadata `guid`, actual `width` and `height`, PNG `sha256`,
`generated_source`, `world_art_reference`, exact `prompt` and a scoped
`review` statement. Add or update an entry after the painting is installed
and inspected. Record Unity validation separately.

The 12 expansion-world `layout.json` files under
`tools/artwork/land-dragonic-mythic/worlds/` and
`tools/artwork/metal-crystal-wood-glass-hybrid-tech/worlds/` also contain a
`battle` measurement block used by historical authoring/preflight. Its
`width` and `height` must match the installed PNG. Compute
`player_contact_from_top` as `(0.285 × width, 0.81 × height)` and
`enemy_contact_from_top` as `(0.74 × width, 0.51 × height)`. Update only that
block for a battle replacement; retain the platformer measurement metadata.
Provisional measurements are not evidence of the final image dimensions.

1. Generate and inspect each world separately against the contact convention.
   Verify the shared floor, distinct world identity and absence of baked
   characters or interface. Copy the original returned PNG bytes to its
   existing destination and retain its metadata.
2. Confirm single-sprite import and GUID resolution. Retain the established
   importer settings for in-place replacements. New siblings must use the
   project's battle-texture import policy and unique GUIDs.
3. Confirm the existing map and scene bindings still resolve and capture the
   saved battle scene in a scoped batch Editor.

`AuthorReferenceComposition` is the broader HUD and sizing preset. It is not
the placement-only refresh command. Do not rerun broad world builders to
apply backgrounds: `AdventureSceneBuilder`,
`ElementalWorldContent.BattleArtPath`, and convergence world creation retain
older default/shared-art conventions. After an independently authorized
broader rebuild, reapply the narrow battle authoring and verify all bindings
against the manifest before accepting the result.

## Validation and evidence limits

The December 6 level-ground revision passed source checks for all 25 battle
PNGs, GUIDs and saved bindings. Unity rendered 52 matching before-and-after
pairs at 540 × 960 and 540 × 1200. Every pair retained identical monster
contacts and projected body bounds. All 13 targeted EditMode cases passed,
covering saved references, fighter clearance and the battle camera with and
without the item drawer. The captures and logs are local under
`Logs/BattleWorldLevelTerrain/`.

Delivery checks on 2026-11-29 confirmed all 25 PNGs, map bindings and unique
GUIDs, all 12 expansion measurement blocks, and preservation of the 22
existing texture metadata files plus the three original narrative paintings.
All 703 registered front-PNG Git LFS identities and their metadata match the
baseline. The original sizing calculation and final-form gains are unchanged.
Independent numerical projection covered 522 active forms on both sides in
seven viewport cases (7,308 resting/idle-breath footprints), with no screen or
health-panel overflow. Roslyn syntax parsing passed for all seven modified
C# files in player and editor configurations. These checks do not constitute
a Unity compilation or a rendered device test.

Source checks should verify PNG integrity, 3:4 dimensions and recorded hashes;
metadata GUID uniqueness; all 25 catalog `BattleArt` references; saved
battlefield/depth-plane defaults; and unchanged monster PNGs, sizing data,
map/exploration artwork and retained narrative textures. Check the actual
manifest entry count and IDs when deciding whether production is complete,
and compare the expansion-world battle measurements with the final PNGs.

Native validation is a separate gate. Run the relevant
`ReferenceBattleHudTests` and `ProjectAssetReferenceTests` in Unity, including
the comparison with `PaintingContacts` disabled/enabled that checks identical
sprite socket sizes and rendered scales. Review early and final forms,
wide/tall silhouettes, both battle depths, portrait aspect ratios, safe areas,
HUD clearance and direct-attack return positions.

For native camera evidence, run
`Aevareth.Editor.BattleGroundPerspectiveAuthoring.CaptureBattleWorlds` with
graphics and `AEVARETH_CATALOG_CAPTURE_DIR` pointing outside `Assets`.
`CaptureFinalFormComparisons` supplies additional final-form comparisons.
Use a fresh scoped test session; these capture methods use disposable preview
scenes and preserve the saved scene. See
[`battle-world-depth.md`](battle-world-depth.md) for the existing depth system.
