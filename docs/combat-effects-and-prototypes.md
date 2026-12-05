# Modular combat effects, elemental combos and the prototype skill catalog

`BattleState` remains the single authority for valid actions, uses, damage, critical hits, shields, durations, victory and
defeat. The additions below only change how that resolver calculates one confirmed turn. Animations represent confirmed
results; particles never deal damage.

## Published rules

`BattleSkills.All` is the playable catalog. Some definitions use the standard cast path and others install conditions,
resolve several contacts, reflect shield damage, recover HP or disrupt skill uses through `SkillEffects`. Venom Rupture was
the first published skill with modular effects. Its single contact still gains its finisher at or below 35% target HP and
can consume Poison.

A `proto-` record belongs to the Editor-only `BattleLab`. The generated `BattleSkillPipeline.All` table holds code-ready
production definitions. The explicit authoring workflow publishes them into `BattleSkills.All` under separate stable IDs
after their saved presentation passes the production checks. [Skill production pipeline](skill-production-pipeline.md)

## Modular effects (`SkillEffects`)

Immutable, validated values attached to a `BattleSkill` and resolved inside the same turn:

| Effect | Range | Rule |
| --- | --- | --- |
| Hits | 1-4 | Power splits evenly; one critical roll covers the cast; the cast is **one qualifying hit** for hit-based durations; each hit meets shields separately |
| Pierce | 0-100% | Extra share of defence ignored (on top of Piercing) |
| Break shield | on/off | Removes the target's shield before damage |
| Shield pierce | 0-50% | Share of each hit that passes straight through a shield |
| Lifesteal | 0–50% | Of HP damage dealt, including the 20% contributed by legacy Drain when combined. Curse halves the result and healing is limited by missing HP. |
| Critical bonus | 0-30 points | The overall 75% ceiling still applies |
| Finisher | threshold 0-60%, bonus 0-60% | Bonus power when the target is at or below the threshold |
| Applies | condition, 1–4 rounds or incoming attacks | Installed after a landed hit on a living target, or by a non-damaging Debuff when its application succeeds. |
| Exploits | condition, bonus 0-60% | Combo bonus when the target carries it; may consume it |
| Consumes Poison | on/off | +12% per remaining Poison charge (at most three), then the Poison ends |
| Self-heal | 0-30% max HP | Controlled recovery on a Buff or Shield cast; a Curse halves it |
| Cleanse self | on/off | Removes Weaken, Poison, Sunder and the condition before the support installs |
| Reflect | 0-40% | Shields only: absorbed damage is reflected **once**, directly to HP; reflection never chains or triggers effects |
| Disrupt | 0-1 | Removes one use from the opponent's planned (or just-used) skill, never its last use |

All power bonuses of one cast combine and are capped at **+60%**. Reapplication refreshes the effect in its shared slot.
Validation requires a damaging cast for damage-only effects, a Buff or Shield for modular self-healing and cleansing, and
a Shield for reflection. A Debuff may install a status or a condition.

## Elemental conditions

A monster has one persistent effect slot shared by buffs, shields, debuff statuses and elemental conditions. Each
successful installation replaces the current effect. A heal with no installed status uses no slot. A shield blocks a
non-damaging hostile effect and blocks an attached condition or debuff if it absorbs the entire cast. Partial absorption
can allow an effect through. Damaging Ranged or Direct casts apply their authored condition when those rules permit it.
Debuff casts also check their configured chance, reduced to 75% of that chance and rounded down against resistant elements.

| Condition | Element | Effect |
| --- | --- | --- |
| Burn | Fire | Loses 5% max HP at the end of each round (before durations decay; knockouts use the normal rules) |
| Soaked | Water | Takes +30% from Electric skills and -20% from Fire skills |
| Shock | Electric | Its critical chance drops by 15 points |
| Frostbite | Ice | The Piercing behavior ignores all of its defence instead of half. Modular defence piercing still applies its own configured percentage. |
| Rooted | Grass and Wood | Direct skills treat its defence as 30% lower |
| Curse | Dark | Healing it receives from skills and passives is halved |
| Mark | Psychic | The next confirmed damaging cast against it gains 25 critical points, subject to the 75% cap. A hit processed through shields or HP spends it. |

Empower, Focus and Weaken count attacks made by the affected monster. Guard, Sunder and Poison count attacks received.
Poison deals 5% maximum HP on a later qualifying hit, once per cast. Shield protection spends one qualifying charge
when it absorbs damage and can also end when its capacity runs out. Round-based effects decay after the end-of-round Burn
tick. Waterlogged Drag and Hollow Curse use hit-based condition duration, so an otherwise idle round spends neither.
On older checkpoints with several effect categories present, the loader keeps the shield first, then a buff, then harmful state.

Cleansing items and skills remove conditions. Each condition has a clear setup (the skill that applies it), trigger
(the skill or rule that pays it off), limit (duration and single slot) and counterplay (cleanse, shields, timing).

| Combo | Setup | Pay-off |
| --- | --- | --- |
| Water and Electric | Waterlogged Drag uses an 85% application chance and sets Soaked for three incoming attacks. | Electric damage rises by 30%. Tidecall Arc adds 35% power and consumes Soaked. |
| Fire and Air | Flarecaster Salvo applies Burn for three rounds. | Emberwake Gale adds 40% power and consumes Burn. Pyreclaw Swipe adds 30% power and preserves the existing duration. |
| Electric | Chainspark Lash applies Shock for three rounds. | Voltstride Knee adds 30% power and consumes Shock. |
| Grass | Bramblequake Stomp applies Rooted for two rounds. | Rootbind Crush adds 30% power and consumes Rooted. |
| Wood | Acorn Knock applies Rooted for three rounds. | Bough Lever adds 20% power and consumes Rooted. |
| Ice | Rimeshard Volley applies Frostbite for three rounds. Frostbite Fang applies it for two rounds. | Glacier Needle gains Piercing's Frostbite interaction, adds 40% power and consumes it. The longer setup covers one voluntary switch. |
| Poison | Venomglass Dart has a 90% application chance and three incoming-hit charges. | Venom Rupture and Miasma Bloom gain 12% power per remaining charge, up to three, and consume Poison. |
| Dark | Hexfang Bite applies Curse for two rounds. Hollow Curse has a 95% chance and lasts three incoming attacks. | Curse halves healing. Dawnward Purge and other published cleansing effects clear it. |
| Psychic | Psyshard Sigil applies Mark for two rounds. | The next confirmed damaging cast gains 25 critical points. |

Since the 2026-11-14 trim, Quarry Dust, Shadowsip, Withering Curse and Blightdart are no longer catalog records; their
original rules live as fixtures in `ModularCombatEffectTests` so the replacement, curse and poison mechanics stay covered.

## Opponent tactics

`PlanEnemyIntent` uses the opponent's equipped skills and remaining charges. Version-1 checkpoints retain their original
chooser. Current Tier 0–1 battles use the simpler deterministic ranking. Tier 2 and above use the utility chooser when
enabled in the battle's rules. It weighs expected HP damage, shield absorption and reflection, condition setup and payoff,
recovery, resource disruption and the encounter's Balanced, Aggressive, Guardian, Controller or Adaptive strategy. The
strategy named Guardian is encounter AI metadata. `EnemyLoadouts` pairs eligible setup and payoff skills for appropriate
opponents. Both execution and previews use the same condition and damage calculations.

## Prototype skill catalog

`Data/Adventure/Skills/Prototypes/skill-prototypes.json` (outside Resources) holds the lab definitions. Each has a stable
`proto-` id, element, kind, power, uses,
unlock level, status and effect rules, combo and counterplay notes, an animation sequence, a camera specification, a
five-phase SFX timing specification and a developer placeholder. `SkillPrototypeCatalog` (Editor-only) validates and loads it.

Readiness on a lab record describes its lab milestone. Both promoted and unpublished records may be code-ready. Use the
production registry to check playability and the saved presentation catalog to check asset bindings. Keep the prototype's
`proto-` ID when a separate production definition is published.

### Promoting a prototype

Code-ready records have generated production rules and authoring specifications. Follow
the [production pipeline](skill-production-pipeline.md) from original art through saved presentation and combat validation.
The manual steps below are what that pipeline automates, and they still apply to hand-authored skills:

1. Supply the original 16-frame transparent atlas, rune icon and five SFX phases (see `docs/strict.md`).
2. Author its prefab with the existing explicit skill tools and register its presentation.
3. Add its definition to `BattleSkills` with a production id and its `SkillEffects`, add HUD feedback for any condition it
   uses, and append it to the intended monster progressions.
4. Run its gameplay, presentation, save and device checks, then mark the prototype record `Tested` and name the production
   id in its `placeholder` text. Keep the record and its `proto-` id; the lab milestone does not move the production unlock.
   Venom Rupture (`poison-venom-rupture`, Direct, unlock level 65, see `docs/battle-skills.md`) was promoted this way.

## Verification

`ModularCombatEffectTests` covers combo resolution, multi-hit counting, the shared effect slot, reflection, determinism,
bounds and older checkpoints. `SkillPrototypeCatalogTests` covers isolation and a bounded cast for each loaded lab record.
Use the [skill audit](skill-system-audit.md) for the published catalog and verification receipts.
