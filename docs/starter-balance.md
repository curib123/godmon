# Starter level and the Verdant opening

The chosen first bond (Leafkit, Aquafin or Flampio) begins its journey at
`GameBalance.StarterLevel`, currently 5. Tune it in the Inspector on
`Resources/Aevareth/Adventure/GameBalance.asset`. It must be below
`EvolutionTwo`, so the starter keeps its first form.

Onboarding applies the spawn level through `WorldSession.EnsureStarterLevel`.
The existing growth rules supply the starting stats and skills. Atlas entry
and Home refresh retain the historical level-3 floor for returning starters.
Healthy starters stay at full HP, and injured starters keep their current HP.

The three starter species have the same base HP and Critical Chance. Each
trades a different amount of Offence for Defence.

| Starter | Role | Base Offence | Base Defence | Level 5 Offence | Level 5 Defence |
| --- | --- | ---: | ---: | ---: | ---: |
| Fenna | Balanced | 12 | 6 | 13 | 7 |
| Rillo | Defensive | 11 | 7 | 12 | 8 |
| Flaro | Offensive | 13 | 5 | 15 | 6 |

## Current gameplay opening

The active Verdant route is Trail Guide at the starting blocker, the wild just beyond it
`gameplay-wild-006`, then the level-12 Guardian. The required wild is a level-3
Vinelo (`bramblekin`). Only this configured encounter receives the opening allowance from
`GameBalance.OpeningEnemyMapId` and `OpeningEnemyNodeId`. Other ordinary wilds
use their species, level, strategy and training budget without the former
map-wide HP cap or offence reduction.

The required wild's first victory retains its EXP budget for catching up from
level 3 to level 5. New level-5 starters earn the ordinary battle EXP. Parties
share rewards through the normal battle contribution rules. Exploration,
retreats and repeated victories cannot grant the one-time budget. Reloading a
completed result preserves its receipt and previously accepted battles retain
their saved opponent stats.

The first level-up lesson uses the Victory card's own stat buttons. The guide
suggests Offense for damage, explains what the other stats do, and lets the
player spend any point or keep it for the companion's Growth tab at Home.

Enemy training now assigns additional points cumulatively. Increasing the same
enemy's level or training budget cannot remove HP, offence, defence or critical
points. Species, strategy, element matchups and player training still matter.
The previous requirement that a level-3 starter defeat every ordinary habitat
in two hits has been replaced with level-growth and actual opening-route
regressions.

The current physical Verdant course has finite preparation: its six ordinary
wild locations use `Revisit`, and the Trail Trainer is `Once`. Returning Home
does not create a repeatable training loop. Preparation checks must use the
companions and battles actually available before the Guardian, rather than the
retired story's practice reserves.

### December 6 solo starter calibration before the stat split

Reducing the opening reward alone left all three balanced level-5 solo starters at 0/64 against the previous Guardian
budget. The level-12 Tuskroot Guardian now uses 65% HP, 45% offence and 60% defence, yielding 80 HP, 9 offence and
7 defence for fresh encounters. A seeded native comparison used the earned points, the first chest, normal recovery
and one purchased draught. The tests checked both balanced and offence allocations using the equipped cards.

| Starter | Opening wins | Guardian wins, balanced | Guardian wins, offence | Balanced Guardian median turns |
| --- | ---: | ---: | ---: | ---: |
| Fenna | 12/12 | 64/64 | 64/64 | 22 |
| Rillo | 12/12 | 64/64 | 64/64 | 14 |
| Flaro | 12/12 | 58/64 | 64/64 | 14 |

The opening medians were 8, 9 and 9 turns respectively. The optional Trail Trainer's first win can take a level-5
starter to level 7. The Guardian's first win has a fixed level-6-to-10 budget to prepare the party for Terra Crown.
The accepted-battle regression preserves the prior Guardian stats and intent on reload.

### Earlier level-11 preparation trials

A seeded native PlayMode journey cleared Verdant with Flampio alone. It won the first Wild in nine turns through the
equipped card, allocated the earned points, opened the chest, recovered at Home, bought and used one draught, and won
the Guardian in twelve turns. The live unlock persisted and its passage opened Terra Crown. The test fixed both combat
seeds to 1 after accepting the real battle invitations. The receipt is
`Logs/BetaReadiness-20261202/play-seeded-solo-verdant.xml`. This is one prepared route.

The level-12 Tuskroot Guardian used a named 85% HP, 75% offence and 85% defence budget. Fights resolved to
105 HP, 15 offence and 10 defence. Level, tier, skill loadout, rewards and capture rules stay with the original encounter.
An already accepted fight keeps its frozen stats and turn state.

The December 2 native audit used the actual level-3 first battle, earned level-11 training points, the first chest,
normal recovery and one Greater Vital Draught bought from those proceeds. Visible cards alone won the opening Wild
12/12 with Leafkit, 12/12 with Aquafin and 11/12 with Flampio. Their median winning turns were 8, 9 and 9.

Each Guardian row used 64 paired seeds per configuration. Damage prioritizes the highest shown damage. Support can
also use a legal recovery, Empower or Weaken card according to the visible fight state. One draught is available.

| Starter and allocation | Prior budget, support | December 2 budget, damage | December 2 budget, support | Support median turns |
| --- | ---: | ---: | ---: | ---: |
| Leafkit, balanced | 64/64 | 64/64 | 64/64 | 8 |
| Aquafin, balanced | 0/64 | 14/64 | 39/64 | 19 |
| Flampio, balanced | 1/64 | 47/64 | 63/64 | 11 |
| Leafkit, offence | 64/64 | 64/64 | 64/64 | 7 |
| Aquafin, offence | 0/64 | 26/64 | 53/64 | 16 |
| Flampio, offence | 18/64 | 64/64 | 64/64 | 8 |

Aquafin benefited most from support and offence allocation. A second 80/70/85 trial lowered balanced Aquafin support
wins to 32/64, so the December 2 build kept 85/75/85. None of the 2,304 trials exhausted damaging cards or reached the
turn cap. The draft model also measured 768 fights with Basic Strike. The saved battle UI exposes skill cards, so the
player-facing assessment uses the native card-only audit. These figures measure automated decisions and authored rewards.
Native receipt: `Logs/BetaReadiness-20261202/edit-visible-balance-and-exploration.xml`.

See [level scaling and objective guidance](level-scaling-objective-guidance.md)
for the repair's validation status and the explicit Unity authoring step.

## Historical Falling Star opening

The following measurements describe the earlier route and stat reductions.
They are retained as historical evidence, not acceptance criteria for the
current gameplay opening.

The three starters enter Verdant at level 3. A neutral Basic Strike gives each starter a way through Land encounters. Leafkit opens with Leaf Dart, Aquafin with Pressure Needle and Flampio with Cinder Brand. The latter two moves meet Land resistance. A weakened Common can be caught through the existing Prism lesson.

The saved map's `CommonWildBaseHpCap` and `CommonWildOffencePercent` set the pace for ordinary Balanced, tier-zero Common wilds. The HP cap grows along the attack curve. An encounter snapshot freezes the opponent's actual stats when the battle starts. Captured companions use their normal species stats, and the saved map's named challenge budgets apply to the members of that particular trainer or Guardian team.

A solo starter enters Emerald Falls at level 3. Its first win prepares it for level-12 Oakwarden with the first-clear battle EXP budget. Shops, optional battles and growth items provide additional ways to prepare. Story activities and camps leave EXP unchanged.

In seeded EditMode battles across ordinary Verdant habitats, Leafkit finished **880 of 896** neutral encounters in two actions. Aquafin and Flampio each finished **434 of 448** in two neutral Basic Strikes. The resisted openers took two actions for Aquafin and two to three for Flampio. The test covers the saved species pools and levels, critical hits, enemy turns, status and recovery.

Before the battle-only EXP update, the 18 November 2026 seeded first-clear simulation tested all three starters over 32 seeds with and without stat training. It carries HP forward from the meadow, uses the existing tactical move policy and declines purchases, items, repeat battles and optional quests. All **192 first-clear attempts** defeated the level-12 Oakwarden.

| Starter | Median turns with unspent points | Median turns with balanced training |
| --- | ---: | ---: |
| Leafkit | 8 | 6 |
| Aquafin | 9 | 7 |
| Flampio | 8 | 6 |

Oakwarden uses the existing Adaptive strategy at tier 1, with 59% HP, 40% offence and 60% defence. All six median fights lasted six to nine player turns. A telegraphed attack landed in all 192 fights, and Oakwarden cast its announced Root Aegis shield in 182. Against regional three-companion parties it used Chainspark Lash and Root Aegis. A battle accepted under its older Guardian strategy resumes with the original opponent, moves, stats and turn intent.

The preceding 18 November calibration at `efc81eb1` used the Guardian strategy and 10% defence. Its six medians were 9/7, 9/7 and 8/5 turns for Leafkit, Aquafin and Flampio respectively.

The first sparring trainer takes a median of three landed Basic Strikes or five landed actions using the tactical policy. The optional four-opponent Root Warden takes five or four per opponent respectively. Both figures held over 24 seeds with a solo starter and with a four-companion party. Returning Light, Poison and Psychic companions at native catch levels 62, 82 and 92 each finished an unresolved Verdant meadow encounter in one advantaged action across 32 samples.

The earlier Falling Star calibration at revision `f4b12018` on 18 November 2026 produced trained Oakwarden medians of seven, nine and six turns. Untrained win counts were 32, 28 and 31 per 32 attempts for Leafkit, Aquafin and Flampio. The following historical sections record the retired route and its earlier move sets from 9 November 2026.

## Historical campaign strategy evidence

This audit followed the earlier chapter activities and practice reserves. Its
retry routes do not describe the current automatic gameplay objective chain.

`RealmCampaignStrategyAudit` starts with an empty seeded journey and follows
the saved chapter and prerequisite order through `WorldSession`. It uses the
normal training, camp, battle, Prism, item and reward transactions. Each
strategy can equip earned Guardians when it has an open party slot.

| Strategy | Optional activity |
| --- | --- |
| Main story | Follows the chapter objective and rests at authored camps. |
| Balanced | Makes time for one box, a finite roaming encounter and a regional trainer per world when available. |
| Optional quests | Completes local jobs and available regional investigations, including the two Medicine Landing encounters. |
| Practice | Clears the prerequisite for each practice reserve and attempts three encounters at the signed reserve. |

Battle EXP goes only to companions that fight, so captured companions do not level on the bench. When any strategy
loses a required duel or Guardian, the journey trains its strongest benched companions before retrying, up to five
attempts. They lead the replayable practice reserve in the highest unlocked world they can handle, after winning that
world's `wild-ruins` if needed. Each retry adds a trainee and raises the target by six levels, starting two levels
above the failed team's strongest support monster. Training uses no items. Receipts record training battles, wins and
EXP separately from the per-world battle list.

On 20 November 2026 the four seeded runs (Main story Leafkit 7, Balanced Aquafin 43, Optional quests Flampio 109 and
Practice Leafkit 43) all finished the campaign. They needed 133, 226, 75 and 429 training battles. These were
concentrated in Emberfall, Stormforge, Dawnspire, Venomfen and Astral, whose chapter duels field two to four
opponents. This is a grinding requirement for a solo lead, not an optional bonus.

Run the focused `RealmBalanceSimulationTests` in a closed batch Editor with a
fresh `AEVARETH_TEST_SESSION`. Its JSON receipts are recorded in the native
test XML. The larger matched starter and seed
matrix is available through `Aevareth.Editor.RealmCampaignStrategyAudit.Run`.
It writes `realm-campaign-strategies.json` to `AEVARETH_REALM_OUTPUT` or
`Logs/RealmBalance`.

Each receipt records party and opponent levels, attempts, outcomes, turns,
move uses, consumed Prisms and healing, battle XP (quest and catch-up XP stay recorded and must be zero),
coins, crystals and the remaining inventory. The seeded trials exercise
combat and campaign transactions. The course physics, touch interactions and
camera evidence are documented separately in
[Platformer worlds](platformer-worlds.md).

## Earlier opening moves

Verdant Reach's natives are all Grass (Land). In the element chart, Land is
strong against Fire and Water. Every monster knows one move until level 5.
With Leaf Dart or Pressure Needle as their only move, Flampio and Aquafin lost
every seeded solo battle against the level-2 roaming wild, at level 1 and at
level 3. Their first two progression entries are now swapped:

| Starter | Opener (level 1) | Level 5 |
| --- | --- | --- |
| Leafkit | Leaf Dart | Lightning Dash (unchanged) |
| Aquafin | Lightning Strike | Pressure Needle |
| Flampio | Lightning Dash | Leaf Dart |

Each starter still knows the same moves from level 5 on. Neither species
appears in Verdant below level 5, so wild and trainer encounters are
unaffected.

## Earlier Verdant encounter levels

The saved course places Act II's second trial and both Act III trials
before most of the world's wild battles (see `VerdantCoursePrefabTests`).
Those trials sat above the levels a starter can reach there. They now follow
the course order. Teams keep the authored size rule: one monster at level 5
or below; two from level 6, with the reserve at 75% of the lead's level.
Willow Refuge trial B is now a single Tuskroot, so it drops its former
Leafkit reserve.

| Location | Before | After |
| --- | --- | --- |
| `wild-meadow` | 2 | 5 |
| Willow Refuge trial B | 7 / 5 | 5 (single) |
| Hollow Witness trial A | 8 / 6 | 6 / 4 |
| Hollow Witness trial B | 9 / 6 | 7 / 5 |

Saved battle checkpoints retain their original encounter level.

## Earlier route simulations

`StarterOpeningCurveTests` runs each starter alone through the saved Verdant
course order, from the configured level. The run uses balanced points, full
HP per battle, the audit's tactical move policy, no items and 24 seeds.
Before each battle, the simulated player replays the latest replayable wild
until the battle is an even fight. Total grinds for a whole Verdant run, per
starter:

| Configuration | Leafkit | Aquafin | Flampio |
| --- | ---: | ---: | ---: |
| Authored, starter level 3 | 31 | first battle unwinnable | first battle unwinnable |
| Openers, retuned levels | 9 | 8 | 15 |

The test requires every starter to win its first battle at least 90% of the
time. No battle may need more than 10 grinds, and a whole run may need at
most 25. The Act III trials remain the world's main check. Leafkit
replays the meadow about 8 times before Hollow Witness trial B. Aquafin and
Flampio replay it 6–10 times before trial A. Those two-monster Grass teams
become even fights only at levels 9–10, several levels above the trainers.
This is the element chart's intended Land advantage. The run is a solo
domain simulation: real players also capture Grass companions, and the run
is not a human or device playtest.

## Starter selection: optional details and recommendation (2026-11-21)

The compact selection presentation gives the existing monster artwork, name and element most of the screen.
A small position counter and **Details** control replace the repeated selected-name and swipe instructions.
**Begin together** remains the manual commitment, with a short notice that the first companion is permanent.

**Details** opens a separate inspection state within the same screen. It shows the focused companion's current
portrait, actual starting level (`GameBalance.StarterLevel`, currently 5), starting HP, offence, defence and critical
chance, four skill runes/names/unlock levels, the first own-element skill, and the incoming first-world matchup.
The skills heading identifies the numbers as unlock levels; listing a future skill does not equip it or mark it learned.
All values still come from `MonsterStats.For`, `SkillLearning` and the element effectiveness table.

The full carousel and commitment controls are unavailable while inspecting details. **Close details**, Escape or
controller Cancel returns to the same choice and focuses Details. Inspecting does not write the save or change the
draft. There is no extra modal stack or automatic dismissal.

**Fenna is recommended.** Verdant Reach's Grass attacks deal extra damage to
Water and Fire and normal damage to Grass. Fenna is the first card, carries a
"Recommended" tab and is the default choice for a new journey. A saved or
drafted choice takes precedence. `ChoiceSelectionScreen._recommendedId` holds
the choice in the Inspector.

The existing `StarterInsightAuthoring` owns the explicit presentation migration and its data bindings. It reuses the
Victory paper, typography, rules and existing starter artwork. A rerun validates the authored contract and preserves
Inspector tuning instead of restoring the retired dense layout. The larger carousel replaces the always-visible
298-unit information panel; the same panel is reused as the optional readable details view.

Source changes alone do not migrate the saved scene. See [Starter selection UI](starter-selection-ui.md) for the
audit, activation command, focused test gates and preview workflow. No game balance, skills, starter IDs,
recommendation rules or save transactions change with this presentation work.

## Verdant trail trainer, 2026-11-30

This is the historical calibration before removing the broad wild and trainer
stat reductions. Its two-hit and level-3 trainer expectations are superseded by
the current opening-route checks above.

Wild monsters and trainers now start when touched, so the first Verdant fights cannot be skipped. Measured through the real session
path (map budgets included) with each starter at level 3 knowing only its opening skill and a seeded bot (24 seeds): the five placed
wild habitats were already easy (all wins, 82 to 99% HP left, two to three turns), but the level-7 Trail Trainer had no stat
budget and beat every starter 24 of 24, and Aquafin and Flampio could not beat it even at level 3 to 4. It is now level 5 with the
early-trial budget (HP 40, offence 72, defence 100, the same as the ranger and willow trials): every starter wins 24 of 24 with 58 to
85% HP left in about six turns. `VerdantBeginnerCurveTests` keeps this (at least 23 of 24 wins, 75% HP left against wilds, 45%
against the trainer). Wild levels, the level-12 Guardian and its 59/40/60 budget are unchanged: with only one skill the bot is not a
valid measure of the Guardian for Aquafin and Flampio, so it was not retuned.
