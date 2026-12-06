# Monster size and ground contacts

`MonsterStageSizing` is the shared presentation policy for battle, exploration,
and monster UI. Designers set context fills and preview bounds in
`Assets/_Aevareth_Monster_Realm/Resources/Aevareth/UI/MonsterStageSizing.asset`.
The existing gameplay owners determine evolution, combat, capture, progression,
and saves.

## Visible size standard

| Playable stage | Longest visible body axis | Exploration basis at World fill 0.8 |
| --- | ---: | ---: |
| 1 | 1.00? | 1.24 world units |
| 2 | 1.50? | 1.86 world units |
| 3 | 2.25? | 2.79 world units |

For registered monster sprites, `FitSpriteSize` uses the normalized visible
body rectangle from `CommerceUiTheme` or the artist's `SpriteAdjustments`
entry. It multiplies the shorter edge of the available art slot by its context
fill, which sets the longest visible axis at Stage 3. Stage 1 and 2 use the
same basis divided by 2.25 and multiplied by their respective evolution ratio.
Two monsters at the same stage and slot therefore have the same longest
visible axis. Their width-to-height ratios and original sprite pivots can
still differ. Transparent PNG padding stays outside that measurement.

Battle fits each Stage 3 monster to its reference slot and caps its longest
visible axis about 6% above Stage 2. The full silhouette scales uniformly to
fit the arena at both depths, with approach space measured from the painted
body. Scaling follows the fighter's ground contact or authored hover.
[Battle World depth composition](battle-world-depth.md)

`StageScales` retains the visual ratios of archived stages 4 and 5 relative to
Stage 3. The sprite registry retains every authored form and facing. A dedicated
archive preview can pass `maximumStage` to `FitSpriteSize` to reserve capacity
through Stage 4 or 5. Normal gameplay displays reserve through Stage 3. World
sockets start from `WorldReferenceSize`, which is 1.55 world units on both axes.

`Contexts` can set different fills for Battle, World, Home, Detail, Card,
Sanctuary, Shop, Dialogue, Progression, Result, Identity and SkillCutIn. Layouts
without a dedicated field use the shared defaults. `HeroViewportWidth` and
`HeroViewportHeight` define the large Home and shared Codex detail art slot.
All of these context settings apply to every stage together.

The main Home and Codex portraits project each monster's foot contact onto
the painted floor circle. The standard stage ratios set the target body size.
Every stage can scale down uniformly to fit the space around that contact,
including wide wings and tall horns. Codex Overview, Skills and Stats share
the same portrait frame.

Foot placement uses the visible rectangle's bottom center or the artist's
normalized contact override. `FitInRect` preserves the authored slot with
`MonsterArtworkSlot`, and live world swaps carry the current ground position
into the replacement sprite's fit. `MonsterIdleMotion` owns breath animation
around the same measured ground point. Form lookup and artist overrides are
cached. Runtime callers assigning policy arrays call `InvalidateCache` after
those changes.

## Presentation and authoring

The existing Home and Atlas Codex, companion collection, training and rest,
Sanctuary, starter details, shop, Draw odds and rewards, dialogue, progression,
skill cut-ins, battle party, capture and result displays use the shared fit.
Draw restores its authored slot when an icon shows an item. Battle keeps the
stage multiplier separate from perspective, and its near/far frame reserves
room for Stage 3. Camera previews apply the same visible-body geometry to both
sides.

Run `Aevareth.Editor.MonsterStageSizingAuthoring.Author` in a closed batch Editor
with a fresh `AEVARETH_TEST_SESSION` after adding or modifying a canonical form.
The existing **Tools / Aevareth / Monsters / Author Evolution Stage Sizes**
command registers sprites, validates the sizing policy, binds the saved Battle
layout, and fits existing monster renderers in the registered course prefabs and
Verdant's scene-owned additions. Expansion course scenes inherit prefab fits.
The original course camera and distant scenery retain their existing coverage
checks. The author keeps existing terrain, colliders, triggers, checkpoints,
sprites and IDs. It raises existing location captions when the larger monster
would obscure them.

A campaign Guardian's course art must show the form its battle resolves: the team
lead at its level, which cannot exceed the level-derived stage. After changing a
Guardian's level, lead or form, run **Tools / Aevareth / Monsters / Align Guardian
Course Art** in a closed batch Editor with a fresh `AEVARETH_TEST_SESSION`. It
swaps and re-fits only mismatched Guardian visuals in their course prefabs, so
worlds that already match stay byte for byte unchanged, and scenes inherit the
result. `PlatformerWorldSceneBindingTests.GuardianCourseArtShowsTheFormItsBattleUses`
checks all 24 campaign worlds.

## Earlier validation and preview tools

These receipts precede the 1.00?, 1.50? and 2.25? standard. The older runs
used Unity 6000.5.6f1 and scoped test sessions. Local receipts and PNGs are
under `Logs/MonsterSizing/`.

- `final-edit.xml`: 188 passed, zero failed. Covers policy, grounding, UI
  resizing/rebinding, saved world content and references, and battle geometry
  for all 80 families in every available gameplay stage at seven portrait and
  safe-area configurations.
- `final-play.xml`: 17 passed, zero failed. Covers live breathing, Home/Codex
  navigation, shop/recovery flows, committed progression animation, and all ten
  realms' live encounters. Both sides execute ranged, direct and ultimate
  cinematics with largest-form geometry; all five ordinary forms are sampled.
  Presentation substitutions leave encounter levels and combat rules intact.
  The run produced 307 runtime frames and checks body bounds and pose recovery.
- `world-play.xml`: three passed, including physical traversal of all 1,414
  saved checkpoints, ten-world load/resume and story presentation.
- `camera3-edit.xml`: 125 passed, zero failed after the visual refinements.
  This follow-up covers the policy's mixed override cache, all saved monster
  approach bounds, background coverage at east/west/high checkpoints and three
  portrait shapes, authoring preservation, parallax seams and project references.
  Together with `final-edit.xml`, 224 distinct EditMode cases passed.
- `camera-play.xml`: seven passed, including camera resize/restore, physical
  traversal and ten-world resume. `camera3-play.xml` repeats five camera and
  ten-world resume checks against the final authored scenery; all passed.
- `camera3-author-repeat-idempotent.txt`: a repeated explicit author left all
  policy, scene and prefab bytes unchanged. `preservation-audit.json` confirms
  original record IDs remain in all 12 changed scenes/prefabs, new asset metadata
  is complete with unique GUIDs, and artwork/monster-definition/manifest files
  are unchanged.
- Saved-scene camera evidence includes 100 battle images covering all ten
  realms, stages 1–5, Rare/Legendary/Guardian forms, and tall/compact portraits;
  20 Home, shared detail, collection, shop and result images; and 40 final world
  approach images (`Previews/World-v4` and `Previews/World-tall-v3`). Visual review
  identified and drove the Guardian camera correction. An additional tall
  Astral `wild-meadow` render verifies the widest saved approach gap. Earlier
  failed diagnostic runs are retained locally and superseded by the passing
  runs above.

The receipts cover saved-scene previews and PlayMode journeys. Android-device
performance and a full human campaign playthrough remain separate checks.

To reproduce saved UI/battle previews, set `AEVARETH_PREVIEW_DIR` to a fresh
directory outside Assets and invoke `MonsterStageSizingAuthoring.RenderBattleSizes`,
`MonsterViewAuthoring.RenderSizingHomeAndDetails`, or
`MonsterViewAuthoring.RenderSizingCommerceAndProgression` with graphics enabled.
Shop shots can supply alternate artwork for the camera preview while using the
same purchase level. For course previews invoke `PlatformerCampaignPreview.Capture`
with `AEVARETH_PREVIEW_LOCATIONS=roaming-wild-1,guardian,secret`, optional
`AEVARETH_PREVIEW_SIZE=540x1200`, and `AEVARETH_PREVIEW_OUTPUT` beneath project
Logs. Defaults retain the established campaign-preview location and 540×960 size.
