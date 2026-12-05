# Family skill audit

The [family audit CSV](skill-family-audit.csv) reads the published monster manifest, saved `MonsterDefinition` assets and the production skill registry. It records each active family's stats, passive, evolution forms, authored and resolved skill unlocks, attack options, support, charge budgets, condition pairs, progression gaps and sampled bonus moves.

## December 5 roster

The current CSV covers 174 active families, 522 playable forms and 131 retained form entries.
All 1,671 authored grants resolve to the current playable catalog. The export found no
missing starter attack, invalid move ID, duplicate grant, or invalid milestone array.

The audit lists 34 off-element starters and 35 families without a primary-element majority.
It also lists 71 families that can learn a payoff requiring an external setup and 22 with
at least one payoff available before its setup. These are review flags under the mixed-element
rules. A partner can set up a payoff, and the attacks remain usable on their own.

All 109 flagged payoff grants have base attack power and charges. The 34 off-element opening families learn their
first native attack at level 20. Light Prismwyr opens with a native attack and has four Light moves in an eight-move
library. The 71 families account for 87 external-setup grants. Before the Frostbite change, 52 grants had a partner
available at the same or an earlier unlock level whose condition could survive a switch.

### Frostbite through a party switch

Seven Glacier Needle families lack an authored Frostbite setup of their own. They learn the payoff at level 5,
and the earliest Rimeshard Volley partner learns the setup at level 10. Rimeshard Volley now applies Frostbite for
three rounds, leaving one round for Glacier Needle after the setup turn and one voluntary switch. Frostbite Fang
applies two rounds.

The source-domain probe matched 64 seeds. Frostbite survived the switch in zero of 64 two-round trials and all 64
three-round trials. Mean payoff damage rose from 49 to 95, with mean damage received at 159 in both groups.
Each cast cost one move charge and switching took one turn. All 57 cases in the focused Unity EditMode batch passed,
including the published pair with legal equipment on two Ice companions. The receipts are `frostbite-probe/results-lab.log`
under `GodMonBetaStabilization/full-d92bccc72/` and `GodMonBetaStabilization/focused-frostbite-edit/results.xml`.

## Reference roster

The reference is `9c9a531895d7670f17825e1b87f8fae60d3c0528`. It has 218 family definitions. The active roster contains 122 Wild and 52 Divine families. The other 44 definitions retain their saved identities. The 32 active Hybrid families use Hybrid for elemental matchups and learn individual-element moves.

All 1,590 active authored grants in the reference resolve to the 138 published skills. The 174 active families have ordered, unique skill IDs and matching explicit milestones. Each starts at level 1 with a 25-use ranged attack. Their saved learnsets span 7–15 moves. All 174 support three gameplay forms and 66 retain additional named artwork forms.

Metal, Crystal, Glass, Tech and Wood account for 34 families with legacy off-element starters. Each first learns a native attack at level 20. This reflects the original assignments and provides a concrete starting point for future family variety. Each family already has a distinct pool. Seven pairs share at least 85% of their move IDs. The longest interval between authored milestones or the level cap is 20–30 levels, depending on the family.

Every family has a Buff, Shield or Debuff option. Shield skills are available to 111 families and skill healing or lifesteal to 85. Direct attacks are available to 169 families. These counts describe the authored library across levels 1–100. Actual availability at a given level is recorded per move.

## Reference condition coverage

These counts use authored family grants and the published effects. Some families learn the setup after the payoff. A setup must land and remain active until the payoff hits. Switching companions can extend the accessible pairings. Round-based conditions need enough turns to survive the switch, and an intervening replacement effect can clear the condition.

Flarecaster Salvo's Burn, Chainspark Lash's Shock and Acorn Knock's Rooted start at three rounds, leaving one round after the setup turn and one switch. Rimeshard Volley, Frostbite Fang and Bramblequake Stomp start at two rounds, so that sequence spends their full duration. Waterlogged Drag's Soaked and Venomglass Dart's Poison are hit-based and can survive a switch while their charges remain.

| Payoff | Matching setup in the same family | Families with setup / families learning payoff |
| --- | --- | ---: |
| Emberwake Gale | Flarecaster Salvo | 2 / 8 |
| Pyreclaw Swipe | Flarecaster Salvo | 15 / 18 |
| Tidecall Arc | Waterlogged Drag | 0 / 22 |
| Voltstride Knee | Chainspark Lash | 2 / 5 |
| Glacier Needle | Rimeshard Volley or Frostbite Fang | 18 / 24 |
| Rootbind Crush | Bramblequake Stomp or Acorn Knock | 12 / 15 |
| Bough Lever | Acorn Knock or Bramblequake Stomp | 7 / 7 |
| Venom Rupture | Venomglass Dart | 3 / 4 |
| Miasma Bloom | Venomglass Dart | 3 / 14 |

Curse limits the target's healing while it lasts. Mark increases the next damaging cast's critical chance within the existing ceiling. The family CSV shows all authored Mark follow-ups and the release inventory records Curse sources. [Published effects](skill-catalog-inventory.csv)

## Published family changes

The 147-skill release audit records 1,627 authored grants across 174 active families. The native storm release reports 1,671 grants and 157 playable skills. All 44 retired definitions stay outside the active assignments.

### Rillip's Soaked pairing

Rillip (`rillkit`) already learns Waterlogged Drag at level 15 and now learns Tidecall Arc at level 20, the first available milestone at or above the setup and payoff requirements. This gives the pair a single-family acquisition path. Rillip keeps seven native Water moves out of ten authored moves, which meets the existing 70% native-arsenal check. The reviewed Unity authoring operation preserved all 218 prior authored learnsets and added one grant.

The setup applies Soaked to a surviving target when the condition roll succeeds. Tidecall Arc gains its existing 35% exploit power and Soaked's 30% Electric damage modifier, then spends the condition on contact. Each cast spends its normal charge. Both moves retain their original art, timings, mechanics and cards.

Unity EditMode passed the Rillip regression, all 18 skill-assignment cases, all six then-current elemental-learnset cases and all four skill-progression checkpoint cases. The Rillip test exercises the level-20 player loadout and Controller enemy loadout, both casts and their charge spending, and a save with four fixed slots and an existing bonus skill at level 20. The saved bonus and fixed equipment survive the new grant. The raw test receipt is `Logs/SkillSystem20261204/focused-edit.xml`.

### Ferric Salvo

All five active Metal families gain Ferric Salvo at level 50, the first free milestone at or above its nominal level 35. The same-grant check compares each old skill ID and its level with the reference and verifies the five additions. Pre-existing stats, evolution fields, sprite references and family asset GUIDs retain their original bytes. [Ferric Salvo specification](metal-skill-expansion.md)

### Geode Eruption and Shatter Bloom

Gembo, Opaloo, Pebgem and Amepip learn Geode Eruption at level 50. Glissel and Glasskit learn Shatter Bloom at level 50 and already know Sliver Step by then. The existing milestones for all 218 definitions were retained. The sampled bonus rolls use the expanded pool for new companions. Existing companions retain their recorded bonus unlocks. [Target-centered skill expansion](target-centered-skill-expansion.md)

### Grid Shear and Undertow Collapse

Bytelo, Bunbit, Neono, Pulso and Neopurr's families learn Grid Shear at level 50. Raybi and Brinelo's families learn Undertow Collapse at level 45, after Waterlogged Drag. The reviewed plan retains every prior skill and level and uses the existing first free milestones. [Target-centered skill expansion](target-centered-skill-expansion.md#grid-shear-undertow-collapse-and-thornbind)

### Wyrmcoil Judgment and Alloy Reforge

Skyfoal, Jadilo and Silkin's families learn Wyrmcoil Judgment at level 50. Anvilio, Bronziko, Coggo, Rivilo and Rivetty's families learn Alloy Reforge at level 55. All eight additions use available milestones in the existing authored arrays. [Target-centered skill expansion](target-centered-skill-expansion.md#larger-formations-and-support)

### Heartwood Cadence and Clearvault Ward

Sapado, Twigo, Cedarpaw, Mossalo and Hoppilo learn Heartwood Cadence at level 65. Vitrilo, Shimil and Glintik learn Clearvault Ward at level 50. Glissel and Glasskit learn it at level 55, after Shatter Bloom. All ten grants use the first free milestone at or above the skill's reviewed level. [Target-centered skill expansion](target-centered-skill-expansion.md#heartwood-cadence-and-clearvault-ward)

### Thunder, storm, and heavy formation grants

The reviewed plan selects one new native skill for each of 44 families. These levels use the first free authored milestone at or above the move's nominal level. Two families learn each Ice move. Hurricane Eye can spend Soaked supplied by a teammate. Raybi and Brinelo learn Breakwater Tsunami after Undertow Collapse, and Rillip learns it after Tidecall Arc. [Combat rules and cast times](target-centered-skill-expansion.md#thunder-storms-and-heavy-formations)

| Skill | Families and levels |
| --- | --- |
| Thunderhead Verdict | Zapfin at 50. Joltip, Zapgoat, Zapling, and Zappeep at 55. |
| Hurricane Eye | Mistkin, Bluepip, Zippee, and Silkiro at 45. |
| Spirewind Tornado | Skylet, Coppa, Dimlet, Ambi, Orkip, Breelet, and Iriwing at 50. |
| Molten Fault | Sootcalf, Blazepip, Seari, Flaro, and Flintkit at 50. Emberpip at 55. |
| Gravewake Phantom | Shadee, Duskmew, Bonni, Helmi, and Duskbat at 45. |
| Breakwater Tsunami | Rillo, Tibbi, Raybi, and Brinelo at 50. Rillip and Crabli at 55. |
| Iceberg Rise | Snowfawn and Chillpip at 45. |
| Whitecrag Avalanche | Snowbru at 50. Snowcalf at 55. |
| Needlestorm Rain | Froslet at 50. Chillcat at 55. |
| Meteor Crown | Aurali, Rosafawn, Puffel, Viofawn, and Rosiro at 50. |

## Reading the CSV

- `skillProgression` and `skillUnlockLevels` preserve the serialized arrays in order. `resolvedUnlocks` records the actual eligible `skill@level` entries. `assetGuid` identifies the existing family asset.
- `nativeSkills` uses the monster's element. `primaryElementSkills` follows `ElementalLearnsets.PrimaryLearnsetElement`, including the primary individual-element arsenal selected for Hybrid families.
- `playableForms` follows `MonsterDefinition.HasEvolutionStage`. `retainedForms` records other named forms still referenced by the asset.
- `attackSkills` uses `BattleSkill.DealsDamage`. `supportSkills` uses the existing Buff, Debuff and Shield types. A damaging debuff appears in both. `combatProfile` counts functional categories and `usesBySkill` records each move's maximum charge budget.
- `setupAndPayoff` records explicit condition exploitation and Poison consumption. `intrinsicPayoffs` lists Electric into Soaked, Piercing into Frostbite, Direct into Rooted and damage into Mark. An `@level` on a pair is the earliest co-eligible family milestone. Actual condition application still depends on combat resolution.
- `missingFamilySetups` identifies payoff grants that depend on a second companion or an instance bonus for their explicit interaction. `payoffsBeforeSetups` identifies payoffs whose family setup becomes available later. Many of these attacks retain ordinary damage and utility before the combination becomes available.
- `sampledInstanceAdditions` is the union of bonus IDs and levels returned by `ElementalLearnsets.ForInstance` over seeds 1–16. This is a reproducible sample of new rolls. Saved instance records remain the authority for existing companions.
- `matchingLearnsets` lists other families sharing at least 85% of the union of their authored IDs. These entries and the tactical flags are review candidates. Family-specific comparisons use the published [skill inventory](skill-catalog-inventory.csv) for exact powers, effects and usage limits.

## Progression and save baseline

The reference commit preserves all 218 original arrays and asset GUIDs. Compare the exact published family data against it with `git diff 9c9a531895d7670f17825e1b87f8fae60d3c0528 -- Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters`. Check new grants by skill ID and level so insertion at a free milestone cannot hide a shift in later unlocks.

Save schema 27 records explicit instance unlocks, fixed equipment, learned IDs and pending progression receipts. Legacy aliases resolve through `BattleSkills.MigrateRetiredId`. `SkillLearning.UnlockLevel` takes the earlier of an authored and saved instance milestone when both refer to the same attack, and the instance cap applies independently of a later authored expansion. Accepted battle checkpoints also retain equipped IDs and remaining uses. [Skill learning and evolution](skill-learning-and-evolution.md)

Regenerate the CSV with the explicit Unity method `Aevareth.Editor.CompletedSkillBaselineAudit.ExportFamilySkillAudit`, or run `ExportSkillAudit` on the same class to export it alongside the playable inventory. Use a closed batch Editor and a fresh `AEVARETH_TEST_SESSION` for the repository validation workflow. `AEVARETH_SKILL_INVENTORY_DIRECTORY` directs the outputs to a chosen directory outside `Assets`.
