# Battle World depth composition

`Battle.unity` owns the authored battle plane, the three moving depth planes,
the atmosphere graphics, and the monster, shadow, and HUD sockets.
`MonsterStageSizing` measures the visible body, including for artwork with
uneven padding. `BattleStageLayout` reserves enough room for the largest
form at both contacts and uses a fixed Stage 1 size within each viewport.
Stage 1 targets 0.80× the unscaled fitted silhouette. The shared viewport
fit can reduce that target to leave room for Stage 3. Stage 2 uses 1.3×
the resulting Stage 1 size. The Stage 3 reference slot is 1.5× the Stage 1
slot. The battle scene targets 92% of that fit at Stage 3, placing its longest
visible axis up to about 6% above Stage 2. Each final form scales uniformly
around its ground contact. Its full silhouette fits the margins and health
plates at both battle depths, and the painted body retains approach space
for direct attacks. Stage 1 and Stage 2 use the same reference reserve.

To refresh the measurements after an art edit, run
`Aevareth.Editor.MonsterStageSizingAuthoring.BakeBattleFinalFormSizes`
in a scoped batch Editor. The command writes to `MonsterStageSizing.asset`.
The far contact displays the same monster form at 80% of its near-contact
scale. Movement during a direct attack uses the same perspective, with
elevation independent of depth.

The arena takes up the upper 75% of the playable portrait area. The lower
25% holds the command deck with a two-by-two skill grid and the Items,
Switch, and Retreat controls. The deck and the four painting planes share
an edge at the safe-area boundary. The player stands low on the left and the
opponent stands higher on the right. The enemy health plate is in the upper
left, and the player's health plate sits 16 reference pixels above the
deck. Each plate gives the element icon its own column beside the
fighter's name, level, and HP.

## Paintings and depth

Each realm supplies one arena texture through its existing `MapDefinition`.
The full-size battlefield layer stays fixed. The midground samples a feathered
band around the painted horizon, the background samples the upper sky and
distant forms, and the foreground samples the lower outer edges. Each layer
has a separate authored motion range. Source-edge attenuation keeps every
sample inside the painting. The moving layers use the same texture as the
battlefield and only emit geometry for their visible regions. Their combined
painting meshes use at most 436 vertices. The battlefield is a fixed quad, and
the ambient clock samples moving geometry at up to 24 Hz.

The scene's `BattleEnvironmentMotion` stores a painted horizon and ambient
color for each realm. All four planes use the same horizon-aligned cover
crop, which preserves the art's proportions as the portrait viewport changes.
The existing elemental atmosphere follows the battle motion clock and the
reduced-motion setting. Native creature renderers take a small amount of
the realm color while retaining their sprite and skill-driven color.

The 25 realms each have an original portrait painting. Each uses mildly
elevated, three-quarter perspective, with open foreground to frame the
fighters. Verdant Reach has a battle-only painting so the original title
and loading backdrop can serve its existing screens.

## Authoring and verification

Run the following explicit menu methods in a clean batch Editor with a fresh
`AEVARETH_TEST_SESSION` token when applying the Battle World defaults.
The first method binds the paintings, positions the depth planes, and sets
their horizon defaults. The second styles and positions the saved battle HUD.

- `Aevareth.Editor.BattleGroundPerspectiveAuthoring.AuthorDepthPlanes`
- `Aevareth.Editor.BattleGroundPerspectiveAuthoring.AuthorReferenceComposition`

Use `Aevareth.Editor.BattleGroundPerspectiveAuthoring.AuthorFinalFormHeight`
to apply the saved Stage 3 display scale.

For portrait camera evidence, run
`Aevareth.Editor.BattleGroundPerspectiveAuthoring.CaptureBattleWorlds` with
graphics and `AEVARETH_CATALOG_CAPTURE_DIR` set to a new output folder outside
`Assets`. It captures early and final forms from each world's encounter
roster at both battle depths and writes the exact map, form, and contact
data beside the images.
Use `CaptureFinalFormComparisons` on the same authoring class to render every
active Stage 3 form on both sides in Verdant Reach and four mixed pairs at
the same camera settings.
The native layout tests exercise the entire active Stage 1–3 catalog and
check critical shape and safe-area limits across all worlds.

The December 4 longest-axis adjustment passed all 29 focused EditMode cases,
including both battle depths, canonical forms, painted contacts and strike
clearance. The saved-scene preview produced 50 images across ten arenas with
standard, tall and compact portrait frames. Receipts and renders are under
`Logs/SkillSystem20261204/stage-extent-edit-final.xml` and `stage-extent-previews/`.
Four graphics-enabled PlayMode checks then passed at the saved size. They
covered Ferric Salvo from both battle sides and shared reduced-motion and
reduced-flash behavior. See `stage-extent-play.xml` and
`ferric-live-final-extent/` in the same log directory.

The 2026-11-30 size increase passed 59 focused EditMode checks across the
roster, seven viewport/safe-area cases, painted contacts, shared depth,
direct-strike clearance, cinematic containment and saved script bindings.
The existing `EveryKnownSkillResolvesItsCanonicalSharedRune` failure remains:
`grass-leafsplit-volley` resolves to the Leaf Dart rune. Native camera evidence
contains 21 updated Verdant Reach frames and seven Stage 3 comparisons.
At 540 × 960, those seven final forms grow by 24.4–50%; all 14 Stage 1/2
frames are pixel-identical to the prior captures. Source hashes are unchanged
by capture. Evidence is local under `Logs/Stage3Growth-20261130-1796019469112/`.
PlayMode and device validation were not run for this size change.

In the earlier 360 × 640 comparison, the 30% reduction took all 174 active
final forms from 181.1 to 126.8 pixels tall in the foreground and from 115.9
to 81.1 pixels at the far contact. In those captures and four mixed pairs at
540 × 960, both painted dimensions measured 70% of their prior sizes. Foot
positions and near-to-far perspective matched the full-size frames.

The original depth validation on November 27, 2026 produced 50 battle camera
frames across 25 worlds and native visibility checks on both sides for 552 forms across
184 illustrated families. Within that catalog, 522 forms are active. The
largest deviation between the expected 1.50× or 2.25× ratio and the
projected visible body bounds was below 0.000005. The focused suite passed
151 EditMode and 18 PlayMode checks, including all-world texture rebinding,
actual Grass and Tideglass encounters, and restored direct-attack poses.
The workspace had no Android device or emulator for on-device profiling.

Before this size adjustment, the portrait redesign's native sizing test
measured the Stage 1 pair at 543.2 and 347.7 reference pixels, up from
216.0 and 138.2 under the same layout with magnification set to one.
The catalog test also checked all 522 active forms for visibility at both
battle depths.
Unity rendered 52 camera frames across all 25 worlds, including Stage 1
matchups in Verdant Reach and Emberfall Peaks. All five selected PlayMode
checks and both camera checks for the item drawer passed. The headless
EditMode suite passed 121 checks and reproduced eight existing failures.
