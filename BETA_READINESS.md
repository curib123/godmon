# Aevareth: Monster Realm — Open Beta Readiness

Updated December 5, 2026 for the current 25-map build: 24 campaign chapters plus the endless Origin Realm, each with its own saved
platformer course (25 prefab and scene pairs). `AUDIT.md`, `BALANCE.md` and `TEST_RESULTS.md` are dated records of the earlier
ten-world audits (16 to 20 November) and no longer describe the build.

## Public beta decision — NO-GO

Physical device validation is deferred. The device-independent gate requires complete passing native regression, measured
campaign and Origin progression, a manual gameplay pass where supported, and an offline-verified APK from the same candidate.
The evidence below records the revision and environment for each check.
The [gameplay quality scorecard](docs/gameplay-quality.md) tracks the 20 assessment areas and their remaining evidence gates.

## December 5 full regression checkpoint

Unity 6000.5.6f1 ran both unfiltered suites on clean revision `d92bccc72e91eed0113e24d5f858cbfbabfdb822`
in separate Direct3D 11 Windows Editor scopes. Burst JIT was disabled in the Editor batches after Windows Application
Control rejected a generated DLL.

| Suite | Result |
| --- | --- |
| EditMode | 4,732 passed, 1 failed, 3 skipped, 0 inconclusive out of 4,736 cases |
| PlayMode | 1,051 passed, 21 failed, 418 skipped, 0 inconclusive out of 1,490 cases |

The 418 PlayMode skips request additional graphical evidence. These include 275 world skill captures, 137 live skill
render captures and six individual camera or graphical-player captures. The three EditMode skips request portal captures.
Compared with the preceding full baseline, 64 named failures passed, six still failed and 26 test names were absent
or changed. Seven previously passing cases and eight newly present cases failed. Both Android settings rollback
cases passed. The EditMode failure expected the Root Aegis skill card artwork on a cast that uses the saved Grass shield master.

The native Origin Atlas route passed through all 25 courses. The run also passed the ten-world checkpoint route,
physical touch and mouse passage routes, all three starter selection routes and the read-only Atlas preview of all
25 world states. In the ten-world treasure test, a migration backup's temporary copy failed at a 260-character path.
Its retained backup destination was 223 characters. The managed storage check for the staged
same-directory fix passed on Linux. Unity verification is required on the same scenario.

All 12 saved-campaign cases passed. Leafkit, Aquafin and Flampio each finished 24 chapters and reopened the same
save through their first three Origin gates. All three seed-7 cache routes collected 19 main caches. The full Aquafin
seed-109 run completed 53 gates with 729 turns, 741 skill charges, 43 distinct champion leads, 6,265 coins, zero
healing items and 3,576 simulated recovery seconds. Its campaign party differed in levels from the earlier focused
measurement, which recorded 602 turns and 3,861 simulated recovery seconds.

All ten source checks passed at this revision. The branch validation passed all five hosted checks and GitHub main
passed all four workflows triggered there. [Main gameplay workflow](https://github.com/curib123/godmon/actions/runs/47509239573)

The PlayMode engine log recorded 1,399 loads across all 32 configured scenes and the Editor's temporary scene.
World Map was 3.90 s median and 8.84 s p95 across 236 loads. Battle was 0.41 s median and 3.14 s p95 across 476,
with a slowest load of 85.70 s. Home was 1.18 s median and 2.94 s p95 across 134 loads. The largest Unity memory
reading adjacent to an unload was 2.37 GB. The workstation's `GodMonBetaStabilization/full-d92bccc72/` receipt
directory contains both NUnit reports, triage, Windows Editor timing data and hosted check records. A matching APK
remains a release gate.

### Focused fixes from the December 5 baseline

Every failed case from the unfiltered baseline has a passing focused native result. The first PlayMode batch
passed 53 of 55 cases. Its failures were an intermittent enemy Glacier Needle gather check and the current
item particle rewind check. The follow-up passed all 41 PlayMode cases. The separate focused EditMode batch
passed all 40 cases. The workstation receipts are `focused-recovery-play-retry/`, `focused-recovery-edit/` and
`focused-status-clock-play/` under `GodMonBetaStabilization/`.

| Revision | Root cause, fix and native evidence |
| --- | --- |
| `b7f6df8a5` | Retained backup names made temporary save copies exceed the Windows path limit. World, profile and portable saves now use compact unique siblings for the atomic staging. The ten-world treasure test and native save storage checks passed, including the long-path migration regression. |
| `8cfcf9e1e` | Evolution and Verdant fixtures used previous skill assignments. Home and Codex fixtures omitted saved instance unlocks. The updated fixtures passed with the published skill IDs, full owned library, saved progress and real control input. |
| `1625e6253` | Cold course loading consumed the overlay's interaction wait, and two tests assumed specific Editor frames for tutorial motion and cast formation. The revised fixtures passed startup and healing, the full Home tutorial and pre-contact Anneal Crack interruption and replay. |
| `733b72df8` | Declining a trainer leaves it inactive while the player stays inside the same trigger. The fixture now leaves and re-enters the trigger. Both preview visits, read-only dismissal and actual battle entry passed. |
| `b268f87bf` | The shader fixture expected the card artwork in Root Aegis's cast. The active formation now has a passing binding check against the saved Grass shield master, while the preserved attack frame checks still run. |
| `51ecaf1c8` | Multi-hit attack Buffs activate at the final strike. All six previously failing player/enemy combinations passed the first-strike absence and final-strike status checks. The rerun also passed the earlier intermittent Glacier Needle case. |
| `cd961507e` | Particle rewind cleared emitted particles and retained their clock. Resampling now restarts the clock. The live regression checks that shield orbits and item particles seek, clear and replay while shield counts follow gameplay. |

An unfiltered `dbbf72121` PlayMode attempt was interrupted after 115 passes, one failure and 33 optional skips.
The Clearpane trainer fixture inherited the live encounter's clock seed and fainted before the reward assertion.
Both Clearpane fixtures now pin their journey and trainer seeds. The result-queue fixture uses 20 of Flampio's
available HP training points to absorb the extra response turns during switches. Both focused cases passed,
including the authored replacement deployment, exact victory reward and separate saved growth allocations.
The partial protocol is in `full-dbbf72121-play/` and the focused receipts are in `focused-clear-pane-seeds-retry/`
under the workstation's `GodMonBetaStabilization/` directory.

## Latest offline package

The isolated ARM64 package for clean revision `5a2fcf995` is
`build/Android/GodMon-beta-20261205-5a2fcf995.apk`. The build produced 716,668,735 bytes in
716.19 seconds with zero errors and 5 warnings. Two warnings
concern unused serialized UI fields. Three came from TextMeshPro during IL2CPP compilation.

Offline verification passed archive CRC, APK signing, 16 KiB alignment, portrait manifest,
minimum SDK 26 and target SDK 36, Unity Ads and the private save picker. The receipt matches
all 32 enabled scenes, including 24 campaign courses and the Origin course. Its SHA-256 is
`062f976bab70cb8082a998670383a6b8aa830515046c3c3dbb5dc3c79afd575c`. Build and offline receipts are in
`Logs/BetaContinuation-20261203/audit-android-stat-items-1205/`.

The unfiltered graphics-enabled EditMode run started on the same clean revision.
The December 5 unfiltered PlayMode baseline on `d14f11d57` planned 1,490 cases. It recorded
11 passes, one opt-in capture skip and one retired-status fixture error before it was stopped
for repairs. It produced no final NUnit report. The interruption is recorded in
`Logs/BetaContinuation-20261203/audit-full-play-1205/exit.json`.

## Earlier full regression baseline

Clean build revision `d1e74676f73c028ce93ac853fe4696befa98bb88` ran both unfiltered Direct3D 11 Unity suites with separate
validation scopes. EditMode recorded 4,583 passed, 1 failed, 0 skipped and 0 inconclusive.
PlayMode recorded **794 passed, 96 failed, and 363 optional capture or preview cases skipped** across 1,253 cases.
All 705 previously passing cases and 363 opt-in skips kept their status. Of the earlier 194 failures, 88 now pass under the same
names and 96 remain. One all-skills camera case now covers both sides and replaces ten older cases that assumed a retired catalog size.

All ten source checks passed at the same revision across Windows and Linux. Windows ran the four Python and JVM checks.
Microsoft's Ubuntu .NET 8 SDK container compiled and ran the six managed checks, including the 22 save-storage scenarios.
Windows Application Control blocked those local managed runners.

The provisional ARM64 APK is `build/Android/GodMon-beta-20261203-verdant-atlas.apk` at 738,159,974 bytes.
It retained 32 build scenes and passed the offline CRC, signature, manifest, campaign payload and 16 KiB alignment checks.
SHA-256 is `cfd83a25f818d7ba7ae09c57b821625ffd5674d02101be5b90aaabd0d240b051`.
The 96 PlayMode failures keep release qualification open. Full receipts are under `Logs/BetaReadiness-20261202/`.
[Evidence and triage](docs/gameplay-quality.md) · [Package measurements](docs/android-apk-size.md)

## December 5 audit continuation

The opening run at `064d745f2` passed eight of ten source checks and 11 of 18 focused Unity EditMode cases.
The source failures came from combat fixtures equipping retired support skills and the prototype validator enumerating
the published pipeline to find developer-only designs. The native failures also exposed stale skill identity and audio
score expectations.

- `ce4a3a213` verifies 145 isolated prototypes and the published catalog of 125 skills. The prototype source harness
  passed 188 assertions. All seven prototype and three skill-identity cases passed in
  `Logs/BetaContinuation-20261203/audit-skill-presentation-repair-1205/results.xml`.
- `4d16c5815` and `02f85311c` synchronize the live cue score and exercise blocked condition applications, Poison ownership,
  skill uses and enemy move rejection through the current combat rules. All 58 targeted Unity EditMode cases
  passed in `Logs/BetaContinuation-20261203/audit-combat-audio-1205/results.xml`. The serial source checks subsequently
  passed 10/10, including 22 save-storage cases. The cinematic asset preflight independently verified all 125 live
  prefab registrations. Android import checks passed for 300 canonical monster sprites and 420 UI sprites.
- The production combat harness measured all 125 current skills in 7,125 opening casts and 1,083 paired
  setup and payoff comparisons. Every opening cast spent one use. [Skill measurements](docs/skill-system-audit.md)
- `ddcf6ac08` updates legacy status tests for independent Buff, Debuff and Shield lifecycles. All 44 focused
  EditMode cases passed in `Logs/SkillSystemRedesign/audit-status-guards-verified-retry-1205/results.xml`.
  All seven saved HUD and portrait-aspect cases passed in the separate graphics-enabled batch.
- `6fabac3c9` makes the cinematic workflow compare saved prefab references with the published roster. Its 14 preflight
  regression cases pass, including rejection of a retained prefab if it is added back to the live catalog.
- `c5d6fc999` validates explicit trainer lead moves against the accepted encounter. `9a310b5c2` authored nine regional
  Divine locations and configured four Hybrid regions. The follow-up passed all 57 Unity EditMode cases for postgame
  access and form rotation, specialist teams, trainer checkpoints, party state, and campaign exploration.
  [Regional coverage](docs/postgame-divine-coverage.md)
- The read-only Unity course audit inspected all 25 Atlas-registered courses after the Divine updates.
  It reported zero saved-layout findings and 2,598 stable locations, including retained save checkpoints.
  The 25 per-world receipts are in `audit-exploration-worlds-1205/data/`. [Location inventory](docs/exploration-inventory.md)
- The graphics-enabled reference audit passed both native cases with 3,474 serialized GUIDs, zero unresolved references
  and zero missing scripts in saved scenes or prefabs. Batching imported assets avoided the D3D11 staging-memory
  failure reproduced in the earlier audit. The receipt is `Logs/BetaContinuation-20261203/audit-graphics-asset-retry-1205/results.xml`.
- `eacdc417f` fixes live battle entry when Unity reloads the scene bindings. Four initial live checks passed, including
  a portrait capture of all three status groups. After two fixture corrections, all seven follow-up cases passed,
  including attack timing, shield refresh, switching, depletion, and retreat. The final fixture commit is `2bd08cd36`.
- The live fixture rerun at `6c514406c` passed all 13 Poison and cinematic cases. The prior run passed
  its shield, saved passive, Thornbind and Poison combo cases. Its one failure used a follow-up that intentionally
  consumes Poison instead of ticking it. The corrected fixture uses Toxic Spore Rain.
- `3b1dd4558` routes Empower and Weakening items through the HP-panel stat indicators.
  The live regression first failed because Empower Tonic bound monster energy. It then passed for both
  stat items on the fix, including inventory consumption, screen restore and the Aegis item's energy
  effect. The companion batch passed attack-passive contact, Poison persistence and elemental Shield
  replacement. The ten source checks also passed again. See `audit-stat-item-live-verification-1205/`,
  `audit-stat-items-and-shield-regression-1205/` and `audit-source-final-status-1205.log`.
- The native inventory export validated all 174 active families, 522 gameplay forms, 125 published
  skills and 818 cue bindings. [Skill inventory](docs/skill-inventory.md) and [family audit](docs/skill-family-audit.md)
- The continuity rerun passed 18/18 native EditMode cases. Leafkit (seed 43), Aquafin (109), and Flampio (7) each cleared
  24 campaign chapters and three Origin gates, reopening the same save after each gate. The audit uses normal bench
  training after required Wild defeats. Leafkit took three training fights, Aquafin took none, and Flampio took six.
  Three prepared-party runs separately cleared five Origin gates each from depth 21 or 52.
  The scenario receipts are `audit-campaign-continuity-rerun-1205/results.xml` and `audit-progression-continuity-1205/results.xml`
  under `Logs/SkillSystemRedesign/`.

The extended Aquafin seed-109 run crossed all 24 campaign chapters and then cleared 21 consecutive
Origin gates on the original save. It reopened after each gate. The party won all 21 fights in 274
turns, earned 2,265 battle coins and spent no healing items. This run and 37 other focused cases
passed in `audit-secondary-fixtures-and-origin-1205/results.xml`. One older Venom Rupture learnset
assertion still assumed each Poison family learns its own opener. The follow-up checks authored
pairs and permits a teammate to prepare the combo.

The follow-up carried the same Aquafin seed-109 campaign scenario through all 53 Origin gates
and reopened at depth 54. The party won 53 consecutive fights against 43 distinct lead species
in 727 turns, earning 6,265 battle coins and spending no healing items. The native receipt is
`Logs/SkillSystemRedesign/audit-advanced-origin-and-tactical-1205/results.xml`. The Origin route
and Venom Rupture checks passed. Three older tactical assertions in the same batch needed
updates for the current activation probabilities or configured healing amount. The follow-up
passed all 42 tactical, energy, status and passive cases in
`Logs/SkillSystemRedesign/audit-tactical-and-item-followup-1205/results.xml`.

The unfiltered graphics-enabled EditMode run at the APK revision `5a2fcf995` completed
all 4,735 cases in 4,018 seconds. Its NUnit receipt reports 4,655 passes, 80 failures
and zero skips. Both saved asset-reference checks, all five recruiting campaigns,
all three campaign-to-Origin starters and the 53-gate Origin replay passed.
The receipt is `Logs/BetaContinuation-20261203/audit-candidate-full-edit-1205/results.xml`.

The run reproduced a clipped two-line requirement on locked training cards with a
passive icon. The card allocated 23.52 pixels for the two lines, below the 48-pixel
minimum. The Grass Editor playtest export also attempted to equip a retired skill.
Other failures included stale save, skill icon, particle contact and audio timing
expectations. The three encounter findings are recorded in
[gameplay balance](docs/gameplay-balance.md#december-5-candidate-campaign-balance).

The unfiltered Unity suites remain release gates for the latest APK. Physical Android
validation and observed human playtesting are deferred.

### Checkpoint follow-up

The incoming `b240c85ae` checkpoint matched GitHub `main`. The four push validation workflows completed successfully
on both `b240c85ae` and `a8d97a178`. [Hosted checkpoint run](https://github.com/curib123/godmon/actions/runs/47501319776)
· [Hosted material-fixture run](https://github.com/curib123/godmon/actions/runs/47505871454)

- The checkpoint reproduced one failure in three focused EditMode cases. The material draft test relabeled Zapgoat as
  Metal while keeping its Electric learnset, which supplied no legal native starter. Both Root Aegis cases passed.
  Commit `a8d97a178` tests the published Anvilio learnset, including native skill retention, a damaging Metal opener,
  seed repeatability, and unchanged source progression. The targeted rerun passed **76/76** EditMode cases, including
  save storage and periodic rewards.
- On `a8d97a178`, focused PlayMode passed **11/12** cases. The run restored checkpoints across ten courses, checked
  mouse and touch passages, verified purchase and battle-result retries, and reopened the shared Home/Codex detail.
  It also verified the shield and attack passive HUD behavior. The remaining case expected the old Empower Tonic
  energy buildup after the status had already reached the health-panel marks.
- `c17fb4a2f` verifies immediate battle stat marks, decrement and expiry, and the resumed snapshot after interrupting
  playback. The follow-up passed **5/5** PlayMode cases. Three 360 × 640 camera renders captured attack passive marks
  at contact, alongside Shield and Debuff marks, and after expiry. All three were inspected for framing and readability.
- All ten source checks completed at `b240c85ae`: four Windows Python and JVM checks, and six managed runners in
  the Ubuntu .NET 8 SDK container. Windows Application Control blocked the local managed assemblies. The Linux
  run passed all 22 save-storage cases, plus ad delivery, reward receipt, and picker scenarios. The local Android
  import and cinematic preflights passed for 300 monster atlas sprites, 420 UI sprites, and 125 published skills.
- Two native asset checks passed with 3,474 resolved GUIDs and zero missing serialized references or scripts.
- `311cfdf00`, `6304a85e2`, and `5264deb62` adjust three campaign roadblocks using the existing encounter budgets
  and regional roster. The native Dragonspire cache journey and the saved Eclipse and Psionic encounter checks passed.
  Aquafin seed 109 reached Origin depth 54 on the same save. The audit in `305999d3e` recorded 3,861 seconds of
  simulated recovery across the 53 gates. [Measured balance results](docs/gameplay-balance.md#eclipse-and-psionic-follow-up)

Raw results are in `C:/Users/studi/GodMonBetaStabilization/`. The focused reruns use scoped test saves and Direct3D 11.
Burst JIT compilation was disabled in those reruns after Windows Application Control rejected a generated Editor DLL.
The default Android build settings and native Burst build evidence are separate.

## What the build holds

- 25 maps: chapters 1 to 24 (boss levels 12 to 100) and the endless Origin Realm. Platformer courses are the only adventure
  travel presentation.
- 218 monster definitions, 44 of them retired and retained for save and checkpoint compatibility.
- Campaign levels, coins, populations and objective curve are data in `GameBalance`: see
  [gameplay balance](docs/gameplay-balance.md), [economy balance](docs/economy-balance.md) and
  [world progression](docs/world-progression.md). The 2026-12-02 exploration audit is recorded in
  [exploration pacing audit](docs/exploration-pacing-audit.md).

## Evidence on file

| Area | Evidence | Limit |
| --- | --- | --- |
| Full EditMode baseline | Unity 6000.5.6f1 graphics batch at `d4b3b63c7`: 4,544 cases, 4,164 passed, 372 failed, 5 inconclusive, 3 skipped. The test phase took 2,041 s. 356 non-passes match the [November 30 list](docs/known-failing-editmode-20261130.txt) and 24 are absent from it | The receipt predates candidate fixes. Local evidence in `Logs/BetaReadiness-20261202/edit-baseline.xml` and `edit-baseline-summary.json` |
| Earlier full candidate EditMode | Unity 6000.5.6f1 graphics batch, 4,561 cases in 2,836 s. 4,305 passed, 251 failed, five inconclusive and zero skipped. All 256 non-passes were already listed in November. 103 exact baseline failures and three skipped portal cases passed | Native XML and case comparison are in `Logs/BetaReadiness-20261202/candidate-full-edit-A-F.xml` and `candidate-full-edit-comparison.json` |
| Last complete EditMode baseline | Unity 6000.5.6f1, Direct3D 11, unfiltered, before the December 3 continuation. Of 4,561 unique cases, 4,483 passed and 78 failed, with zero skips or inconclusives. The test phase took 2,035 s and produced 33 portal frames. There were 178 more passes overall, including 101 matching failures that passed under the same names | All 78 failures were on the prior failed list. Results and comparison are in `Logs/BetaReadiness-20261202/edit-retreat-full.xml` and `edit-retreat-full-comparison.json` |
| Source preflights | Six of ten commands passed with Unity's bundled .NET 8 SDK on the first candidate. The current retreat and Eclipse candidate passed all four Python/JVM checks serially, including 75 picker assertions and 980 authored battles. Seventeen SFX and four world-music checks passed. Sprite audit tests passed 9/9. Android import checks passed for 300 atlas sprites and 319 UI sprites | Windows Application Control denied the refreshed host app executables (4551). A picker run concurrent with the Android build hit a three-second worker join timeout. All seven scenarios passed in the isolated rerun |
| Focused EditMode | Asset references 2/2, course bindings 132/132, save journal 21/21, companion progression 52/52, and 33 rendered portal frames. The latest Direct3D 11 batch passed all 13 recovery, capture, Venomglass and asset cases, with 3,025 serialized GUIDs and zero unresolved references. Earlier focused checks covered the Atlas and course geometry, shared balance rules and authored Terra budget | Full candidate regression remains open. A prior Direct3D 12 asset preview batch ended on a host texture allocation failure |
| Focused PlayMode | Guarded runs passed title Continue after a failed save, the 25-map Origin Atlas loop, onboarding, five saved checkpoint and chest reward cases, and a seeded solo Flampio opening through Verdant and into Terra Crown. The latest six-case run verified four retreat cases, Home HP recovery preserving skill uses, and unified Shop cancellation. The distant Wild returned grounded at the exact live position with no reopened encounter | Full current PlayMode remains open |
| Android build | Candidate `d264847ae` at `build/Android/GodMon-beta-20261203-retreat.apk`. It contains the retreat fix and the verified Eclipse lane. The 32-scene ARM64 IL2CPP build took 739 s with zero errors and five warnings. The signed, non-debuggable portrait package passed archive CRC, 16 KiB alignment, manifest checks for minimum SDK 26 and target SDK 36, and DEX checks for Unity Ads and the private save picker | Physical startup, delivery, picker behavior and device performance remain deferred |
| Android size | The retreat and Eclipse candidate is 805,224,235 bytes, up 17,836 from the previous isolated package. The older release package `e4c017d60` was 804,871,757 bytes with a different identity and source revision. [APK size](docs/android-apk-size.md) | The project has no current numeric package-size cap. The opening build attributed 92.8% of uncompressed user assets to textures |
| Balance | 2,232 independent seeded campaign battles with 1,239 wins and zero stalls. The Psionic retune gave the level-95 native party 39/64 and 45/64 wins against two required trainers and 35/64 against the Guardian. A mixed-element party won all 64 per fight. Leafkit, Aquafin and Flampio each cleared all 24 chapters in the current seed-7 recruitment audit. An earlier Aquafin replay completed seven consecutive Origin depths, saving and reopening after each gate. [Combat, Origin and chained results](docs/gameplay-balance.md) · [Saved course figure](docs/exploration-pacing-audit.md) | Additional seeds, shorter recovery schedules, later consecutive Origin tiers and human pacing remain open |
| Advertising | The saved Android release config enables live ads with Unity Ads. Mock and SDK test setup are documented in [Unity Ads integration](docs/UNITY_ADS_SETUP.md) | Device delivery, dashboard behavior and ad fill are deferred |

### December 3 continuation receipts

- At the start of the gameplay improvement cycle, the unfiltered Unity EditMode run passed 4,550 of 4,572 cases, with 19
  failures and three optional capture skips. The repaired fixtures and gameplay changes passed 213 focused EditMode cases that
  covered all 19 baseline failures. Five focused PlayMode cases passed character creation, the Verdant Guardian, the final
  campaign-to-Origin transition, Home recovery and Field Recovery Kit targeting. Full candidate suites and a matching Android
  package remain open. See `improvement-baseline-all-edit.xml`, `improvement-followup-edit.xml` and `improvement-focused-play.xml`
  in `Logs/BetaReadiness-20261202/`.
- The published skill audit checked scene catalog registrations, prefab and icon references, animation settings, learnset
  coverage and phase audio for all 107 promoted skills. It found 730 registered phase cues. The combined Origin and skill
  run passed all 14 native EditMode cases. The later waveform check passed for all 730 cues, including short individual strikes.
  The battle skill detail now uses the authored shield and support values. See `Logs/BetaContinuation-20261203/origin-skills-edit/`,
  `starter-recruitment-and-skill-audio/` and `campaign-and-dialogue/` under the same directory.
- Origin now surfaces the rotating postgame objective in its existing Journal and marker once the ordinary route reaches its
  step cap. A seeded depth-21 treasure objective survived reopening and awarded its coins once. Reducing the Champion reserve
  stat budget after rotating challenges begin increased wins from 37 to 51 across 72 matched trials. Depths 21 and 52 improved
  from five to 12 wins across 24 trials. The separate prepared party cleared depth 21 and lost at depth 22 in both measured
  trials, including the trial that used two Greater Vital Draughts bought with 90 earned coins. Both trials reopened the gate and
  accepted battle snapshots.
  [Measured Origin results](docs/gameplay-balance.md#level-capped-origin-objectives)
- Leafkit led two prepared level-32 parties through 128 wins in 128 trials at the Venomfen trainer that blocked the earlier
  campaign run. The Verdant party averaged 22.5 turns and the mixed party 8.9. A new continuous route cleared all 24 chapters
  with Leafkit after 23 captures and six training battles, and finished with 15,287 coins. Aquafin and Flampio cleared the same
  route with zero and three training battles respectively. [Measured starter results](docs/gameplay-balance.md#all-three-starters-through-campaign-completion)
- All six late campaign courses now meet their authored population targets. They add 39 Wild sites, 18 trainers and 13 chests.
  The saved course, boundary, objective and campaign checks passed 73/73, and 18 portrait camera captures show the arrival,
  retained passage and new east boundary in each course. All 355 prior map locations and 6,258 scene object IDs were retained.
  Native PlayMode walked each new trail, opened a chest, left and reopened the Atlas checkpoint, and verified the chest
  could not pay again. The source audit passed 1,037 authored battles. [Measured course pacing](docs/exploration-pacing-audit.md)
- Unity audited all 25 Atlas-registered saved courses and recorded zero findings for serialized checkpoints, actors, objectives,
  camera, controls and course bindings. It recorded 2,589 stable location IDs, including archived checkpoints. The per-world
  receipts are in `Logs/BetaContinuation-20261203/world-audit/data/`. [Location inventory](docs/exploration-inventory.md)
- A 44-case EditMode batch passed the current Atlas and climate coverage, unified Shop quantity controls at three portrait
  sizes, the shared health panel, monster sizing saves and audio routing and import checks. See
  `Logs/BetaContinuation-20261203/current-audio-and-ui/`.
- The shared catalogue gained 68 conversations while preserving every line and reference in its existing 2,729 conversations.
  The native dialogue cases passed, including catalog migration, reusable choice buttons and font atlas checks.
  See `Logs/BetaContinuation-20261203/append-dialogue-catalog/` and `campaign-and-dialogue/`.
- The two historical world-authoring commands verified the published scenes without rewriting them. All 14 focused cases
  passed, including the preserved GUIDs of the first 22 maps, prefabs and scenes. The historical foundation reset separately
  refused to change published gameplay. See `Logs/BetaContinuation-20261203/historical-course-entrypoints/` and
  `published-reset-starter-fixture/`.
- All six trail courses passed native PlayMode walks from the old passage to a new chest using the platformer motor and the
  normal tap control. Each Atlas reopen restored the grounded chest checkpoint, and a repeat collection preserved the wallet.
  Five cases isolated the terrain walk from automatic encounters before restoring them for the tap. See
  `Logs/BetaContinuation-20261203/physical-optional-trails/`.
- Unity reran the November 30 failure list by exact name on `ba64b6b5`. Of the 302 names still present, 226 passed and 76
  failed, with zero skips or inconclusives. The other 113 names were absent from this selection. The
  [reproduced failure list](docs/reproduced-editmode-failures-20261203.txt) and the XML and failure messages in
  `Logs/BetaContinuation-20261203/known-edit-cases/` support triage. The last complete unfiltered receipt remains the one above.
- The training panel now shows the levels that actually award training points. Evolution presentation uses the configured form
  thresholds independently. The change passed all 45 focused EditMode cases for the Growth and Training panels and the production
  progression rules. See `Logs/BetaContinuation-20261203/training-milestones/`.
- The level-100 growth-food change passed 107/107 focused native EditMode cases for item consumption, form persistence and
  companion progression. The gameplay and save source checks also passed. The new test covers both remaining forms of a capped
  capture, failed write recovery, repeat submission and reopening the evolution reveal. See
  `Logs/BetaContinuation-20261203/level-cap-edit/` and `level-cap-source.log`.
- The clean `8f083e5d` PlayMode baseline was interrupted after 852 seconds while progressing through scene-heavy cases so that
  focused native checks and EditMode failure triage could proceed. The batch did not produce a result XML. See
  `Logs/BetaContinuation-20261203/native-play-baseline/`.
- All 10 source checks passed at `22adfa94` in 171.54 seconds. Unity's bundled .NET 8 SDK and `UseAppHost=false`
  ran the six managed checks, including gameplay, save storage, the startup recovery lifecycle, advertising, reward receipts,
  the managed save picker and skill prototypes. The four Python and Java checks passed in the same run. The system .NET 10
  installation lacked the .NET 8 reference packs. See `Logs/BetaContinuation-20261203/source-validation.log`.
- All 10 source checks also passed in the continuation in 104.50 seconds after the trail and Origin runtime changes. See
  `Logs/BetaContinuation-20261203/source-validation-continuation.log`.
- The sprite audit passed 9 fixture tests and inventoried 1,589 images across 32 enabled build scenes. It identified 162
  assets for dependency review and 260 unresolved GUIDs in the static graph, which excludes imported package metadata.
  Neither figure establishes an unused asset or a broken imported binding. See `Logs/BetaContinuation-20261203/sprite-references/`.

The baseline includes three opt-in portal capture skips. One skill dry-run setup observed malformed temporary helper metadata when
candidate source edits landed near the end of the baseline. The helper metadata was corrected before the repair run. The baseline
log records no assembly reload after the test phase began. The dry-run case passed in the guarded follow-up.

The initial Unity batches invoked the Android module's automatic ADB server stop at shutdown. The guarded batches disable
both Android External Tools cleanup preferences before launch and restore their original values on exit. The guarded EditMode
and PlayMode receipts and the current Android build record no device-tool log activity. No phone or emulator was connected,
installed to, or launched.
[Batch setup](docs/claude-unity-setup.md)

Candidate APK SHA-256 is `9b108527bda2c2ed406fb0ef811e3c848e850230c3957338fbae91197fcfd6e2`.
In `Logs/BetaReadiness-20261202/`, the `GodMon-beta-20261203-retreat` build, launch and exit receipts and
`apk-retreat-verification/` record its provenance. The isolated package is `com.aevareth.monster.adventure.test`.
The build restored all tracked settings and removed its generated test resources. The five build warnings were two
unused fields and three large TextMeshPro methods split into separate IL2CPP compilation units. Windows Application
Control also blocked an Editor Burst JIT library during startup. The player's build receipt recorded zero errors.

Offline inspection of the Terra MapDefinition found exactly one `guardian` budget row at 85/85/90. Its array grew
by 24 bytes, and the remaining serialized gameplay data matched the opening package. The verifier found all 29 additions
in both the packaged Eclipse map and its gameplay scene. The build includes the committed legacy Guide, shared postgame
rules and distant Wild retreat fixes.
The same 100,792-byte Verdant payload differs at exactly three bytes across the initial and opening APKs, matching the approved Guardian
budget change from 100/90/90 to 85/75/85. Exact offsets are in `apk-opening-verification/verdant-serialized-budget.json`.

The cleanup removed 621 dead prefab override rows from nine saved courses, reducing their serialized size by 116,512 bytes.
Native bindings passed and a deletion-only comparison preserved every other row. The 74 cases that reuse the read-only Atlas
paths took 67.08 s in the full baseline and 17.97 s in the focused run. Editor load differed between those runs.
Four independent host checks measured 6.16 s serial versus 2.64 s with three workers, taking the median of three runs per mode.
The 95 portrait-bounds checks took 324.70 s in the full candidate run and 119.63 s in a focused run that reused authored bindings.
The earlier full baseline took 174.55 s for those cases. Host load and cache conditions differed.

In the graphics-enabled Origin Atlas PlayMode route, 25 arrivals measured 2.72 s median and 3.38 s p95. Unity allocated memory
at those samples ranged from 1.69 to 1.86 GB. This measures an Editor journey with preloaded campaign receipts on the host.

The later 25-course run passed with an opt-in warm Editor sampler. It recorded 47,808 update intervals at 640×480 in
Direct3D12, with 0.477 ms median and 0.758 ms p95. The GC counter reported 7,102 bytes per sampled frame at median and p95.
Unity allocation ranged from 1.71 to 1.89 GB. The draw-call counter was unavailable. The batch used an uncapped
frame rate and idle course samples, so these are host Editor measurements. Raw data is in
`Logs/BetaReadiness-20261202/origin-atlas-host-profile/atlas-warm-b2-233423465303.tsv`.

## Implemented fixes

| Severity | Change | Verified behavior |
| --- | --- | --- |
| Major | Commit journal recovery and title Continue | A recoverable storage failure preserves the previous save, ordinary action rejections leave Continue available, and a committed journal can be cleaned up without rolling back progress |
| Major | Legacy evolution replay and accepted Guardian fights | A saved evolution reveal survives migration. An accepted solo Guardian battle retains its team and pays once after reopening. New battles use the authored team |
| Major | Guide interaction from a legacy checkpoint | A version-22 Terra save reopened below a one-way trail. The player walked away, returned, and used the saved Guide. The normal arrival transaction granted discovery and the objective, both present after reopening the save |
| Major | Distant Wild retreat | The original Eclipse course reopened an automatic Wild at its live retreat position. The course now refreshes its actor colliders at the restored position before suppressing immediate retriggering. The same native case returned at x333.49, grounded with the overlapping trigger enabled, no encounter, and story input ready |
| Major | Verdant solo preparation | With the saved Guardian budget, actual skill-card simulations for a balanced party of one won 64/64 for Leafkit, 39/64 for Aquafin and 63/64 for Flampio. The starter can buy one draught before the fight. [Starter balance](docs/starter-balance.md) |
| Major | Terra Crown optional preparation | A narrower Guardian budget let all seven tested preparations reach Tideglass, including journeys without the early capture. A native checkpoint test preserved original accepted battle stats through reload and verified fresh stats. [Terra trial](docs/gameplay-balance.md#terra-crown-badlands-guardian-trial) |
| Major | Psionic Crystal Nexus difficulty | Lowered the two mandatory trainer stat budgets and strengthened the Guardian. Two prepared party profiles can win each required fight in seeded tests |
| Major | Isolated Android ad mode | Adventure, full-cheat, skill-test and advertising-test package IDs use test delivery, respecting the applicable network-test setting |
| Minor | Recovery framing and course fixtures | Home recovery uses the shared portrait bounds. Native tests cover both camera approaches, fullscreen loading, inventory inspection, and all authored courses |

## Release blockers

| Priority | Blocker | Required evidence or action |
| --- | --- | --- |
| P0 | Whole-candidate native regression | The latest unfiltered EditMode baseline completed with 4,655 passes and 80 failures. The earlier unfiltered PlayMode baseline stopped after reproducing a retired status fixture failure. The repaired candidate requires complete EditMode and PlayMode passes. [Verification evidence](#december-5-audit-continuation) |
| P0 | Hosted GitHub Actions | The four incoming push validation workflows passed on `b240c85ae` and `a8d97a178`. Check the final source revision after stabilization. |
| P1 | Campaign balance | Dragonspire, Eclipse, and Psionic passed their focused regressions. Additional cache-first seeds, human difficulty, and mandatory whole-candidate regression remain open. [Balance results](docs/gameplay-balance.md#december-5-candidate-campaign-balance) |
| P1 | Continuous progression and manual pacing | The current recruiting routes and 53-gate Origin replay passed. Leafkit and Flampio collected all 19 caches at seed 7. More cache-first seeds and human pacing remain open. [Chained campaign results](docs/gameplay-balance.md#december-5-candidate-campaign-balance) |
| P1 | Late course gameplay | The six expansions passed saved binding, boundary, camera, physical chest, checkpoint and reward replay checks. The new trainer actions and wild encounters still need direct course interaction receipts. [Exploration pacing audit](docs/exploration-pacing-audit.md) |

## Deferred physical Android validation

- Validate clean install, upgrade and migration, startup, touch and portrait safe areas, offline play, interruptions and resume,
  backup export and import, and restart recovery with the isolated package.
- Check native ads and save-picker behavior, actual frame and transition times, memory, thermal behavior, and long-session
  stability. The existing profile targets are p95 ≤33.3 ms on the low-end 30 Hz scenario, ≤16.7 ms on the mid-range 60 Hz
  scenario, and transition p95 within 10% of the matched baseline. [Android device profiles](docs/adventure-android-performance.md)
This session uses Unity Editor, production-formula simulations and Android packaging tools. Device installation, discovery,
runtime validation and profiler captures are deferred. The two-course residency limit bounds loaded course instances.

## Deferred human playtesting

Observe opening comprehension, campaign pacing, recovery after defeat, experimentation with team roles, and willingness
to revisit and replay. Automated journeys measure progression and resource costs. Enjoyment and retention remain unverified.

## Controlled beta handoff draft

Use this draft when the controlled test group receives a qualified build.

- **Build identification.** Use `1.0.0-beta.<sequence>` in the release notes. Record the APK's actual `versionName`,
  `versionCode`, package ID, signing certificate, source revision, and SHA-256 in every handoff. Increase the Android
  `versionCode` for each intended in-place update. The current isolated playtest builder uses
  `com.aevareth.monster.adventure.test` and the build settings' existing version values.
- **Install and update.** Open the provided APK with Android's package installer on an ARM64 device running Android 8.0
  or later. Before an update, use **Settings → Save Data → Export** and keep the export private. Update over the existing
  beta install with the same package ID and signing certificate. If Android rejects the update, keep the existing install
  and report the error so the test team can identify the build. The isolated package has its own save storage. Use a copy
  of an exported journey when testing **Import**, which replaces the active journey after confirmation.
- **Release notes.** This build line contains 24 campaign chapters and the endless Origin Realm. The current validation
  focuses on save recovery, campaign difficulty, skill and status feedback, and course return and checkpoint behavior.
  Publish the candidate-specific changes and known issues with the verified package. Device performance, input,
  physical save-picker behavior, and ad delivery remain open in this draft.
- **Report a problem.** Include the build identifier, Android version and device model, chapter and objective, steps to
  reproduce, expected and actual results, how often it recurs, and whether restarting restored progress. Include a
  screenshot or a short, redacted log excerpt when it helps. Send reports through the private channel in the test
  invitation. Share a save export only if the test team requests it privately and you agree, since it contains the player
  profile and journey. Cloud diagnostics and Unity Analytics reporting are disabled in the checked-in project settings.
- **Ads and store listing.** Core gameplay supports offline play. The isolated Android package selects Unity Ads test
  mode when network tests are enabled. Complete the app's privacy, advertising, and store disclosures before publishing
  a listing. [Advertising configuration and consent behavior](docs/UNITY_ADS_SETUP.md)
