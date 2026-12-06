# World progression

`RealmAdventureCatalog.asset` holds the ordered `Worlds` list for the Atlas and campaign. A world's position in that list determines its chapter number. Each campaign map uses its existing `GuardianChallengeNodeId` to identify the world boss. The last entry declares itself endless.

| Entry | Phase | World | Element |
| --- | --- | --- | --- |
| 1 | Elemental Foundations | Verdant Reach | Grass |
| 2 | Elemental Foundations | Terra Crown Badlands | Land |
| 3 | Elemental Foundations | Tideglass Coast | Water |
| 4 | Elemental Foundations | Emberfall Peaks | Fire |
| 5 | Elemental Foundations | Zephyr Heights | Air |
| 6 | Elemental Specialization | Cedarheart Grove | Wood |
| 7 | Elemental Specialization | Frostveil Expanse | Ice |
| 8 | Elemental Specialization | Stormforge Reach | Electric |
| 9 | Elemental Specialization | Venomfen Marsh | Poison |
| 10 | Advanced Elements | Steelcrest Citadel | Metal |
| 11 | Advanced Elements | Clearpane Terraces | Glass |
| 12 | Advanced Elements | Sapphire Spires | Crystal |
| 13 | Advanced Elements | Neonvault Sanctum | Tech |
| 14 | Supernatural Forces | Dawnspire Sanctuary | Light |
| 15 | Supernatural Forces | Umbral Hollow | Dark |
| 16 | Supernatural Forces | Astral Reverie | Psychic |
| 17 | Ancient Powers | Dragonspire Aerie | Dragonic |
| 18 | Ancient Powers | Mythveil Gardens | Mythic |
| 19 | Elemental Fusion | Emberfrost Rift | Hybrid |
| 20 | Elemental Fusion | Prismtide Lagoon | Hybrid |
| 21 | Elemental Fusion | Stormroot Wilds | Hybrid |
| 22 | Elemental Fusion | Twinfold Confluence | Hybrid |
| 23 | Greater Elemental Convergence | Psionic Crystal Nexus | Advanced Hybrid · Psychic + Crystal |
| 24 | Greater Elemental Convergence | Eclipse Eternum | Advanced Hybrid · Light + Dark |
| Endless World | Endless Convergence | Aevareth: Origin Realm | All 18 individual elements |

## Campaign level curve

The production balance and all 24 campaign maps use the Atlas order above. For
one-based chapter `c`, the boss level is `12 + round(88 * (c - 1) / 23)` with
half-up rounding. The first boss is level 12; the final boss reaches level 100.
The old ten-element ordering no longer sets campaign levels or clamps later
worlds to the tenth entry.

| Chapter | 1 | 6 | 10 | 12 | 16 | 18 | 23 | 24 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Boss level | 12 | 31 | 46 | 54 | 69 | 77 | 96 | 100 |

Ordinary habitats start eight levels below the boss and stop at least three
levels below it. Ordinary trainer teams stop one level below the boss; explicitly
elite trainers can reach two levels above it, with an absolute cap of 100.
Named story encounters occupy positions within the chapter range. Verdant's
required tutorial wild is explicitly level 3. Its later
ordinary wilds and trainer reserves retain their authored levels. Optional
legacy postgame challenges, fixed Divine policies and Origin
Realm retain their separate encounter rules.

Ordinary wilds across the campaign use full level-scaled stats: the ten older
maps no longer apply their legacy HP caps and offence reductions. Enemy
training distributes each new point without removing earlier allocations, so
HP cannot fall when the same opponent levels up. The opening allowance is
limited to Verdant's required `gameplay-wild-006`. Its first victory grants one
bounded EXP pool toward level 11, shared through the existing battle rules.
See [starter balance](starter-balance.md) for the current route and the limits
of first-world preparation.

`GameBalance.CampaignBossLevel`, `CampaignEncounterLevel` and `CampaignCoins`
take one-based chapters. The retained `CampaignMinimum` and `CampaignMaximum`
methods take zero-based world indices. `CampaignLevels.Apply` is the explicit,
idempotent authoring pass for saved nodes, trainer member levels, valid reserved
forms and ordinary coin payouts. `RealmLevelTuningBuilder` applies it across the
catalog; population and habitat generators use the same balance authority.
It preserves node IDs, routes, references, sprite metadata and encounter teams.

Save schema 27 preserves earned companion forms and accepted battle snapshots
from the previous balance. New encounters use the updated authored levels;
resuming an accepted encounter keeps its saved level, form, team and combat
state. These numbers are a starting balance, not a claim of device playtesting.
`CampaignBalanceTests` checks production assets and authoring idempotence;
`tools/tests/gameplay-domain/ProgressionDomainChecks.cs` exercises the domain
curve and migration without a Unity renderer.

Reproduce the serialized-source checks with
`python tools/tests/validate_gameplay_assets.py --baseline 1d22d9c5e4b58d876f2a7036282814c175df70f4`.
The pinned baseline is the commit before the balance pass. The check reads all
maps and verifies unchanged IDs, GUIDs, routes and unrelated fields, as well as
the new level, form and coin bounds. Omit `--baseline` to validate only the
current authored balance. Run the data-only C# checks with
`dotnet run --project tools/tests/gameplay-domain/GameplayDomain.csproj` using
.NET 8. Neither command claims a Unity import, native test run or device playtest.

## Campaign and travel

Verdant Reach opens on a fresh save. A battle victory at the chapter's boss and completion of its main gameplay objectives unlock its successor. The Atlas and forward passage read the same unlock rule. The existing course checkpoints and passages handle travel.

All 25 Atlas entries have independent saved platformer courses. The bosses of Twinfold Confluence, Psionic Crystal Nexus and Eclipse Eternum govern the final three unlocks. The Nexus Heart and Eclipse Seal are course checkpoints. Back passages land beside the preceding world's forward passage.

[The Awakening of the Divine](main-story.md) supplies chapter dialogue through the existing boss invitation and contextual guides. The dialogue catalog can be edited independently of the requirements, rewards, encounter bindings, and passages documented here.

Save version 23 retains earlier completion receipts and the access they earned. Old visits and checkpoints retain access to the worlds already reached. The migration leaves battle payouts and completion rewards to their original receipts. The retired campaign's postgame records remain separate from the Eclipse Eternum milestone.

A recorded boss victory and world completion claim preserve earned access when
the map's objectives change later. New objective rewards still require their
own actions and claims.

## Gameplay objectives

Add objectives to the existing `RealmWorldStory.GameplayObjectives` array, with
`GameplayProgressionVersion` set to 1. Give each objective a stable ID within
its world, a short title and a kind. Main objectives count toward chapter
completion. Optional and hidden objectives use the same automatic evaluation.
Use `PrerequisiteIds` for sequential objectives and leave it empty for parallel
objectives. The existing `ScenarioRequirements` supports `All`, `Any` and
`None` clauses.

The condition selector includes species defeat, capture or either outcome,
distinct wild locations resolved, victory at a battle location, chest opening,
location discovery and another objective's completion. Use one victory clause
per required trainer, grouped under `All` or `Any`. Use the existing item-count
condition for collection objectives. An already acquired companion satisfies a
capture objective. Each wild location contributes one distinct credit across
replays. Retreats and defeats contribute no battle credit.

Assign an existing reward bundle by ID. Objective rewards, their permanent
claims and the triggering action share one save transaction. `Tools / Aevareth /
Validation / Scenario Content` validates gameplay objectives even when
scenarios are disabled.

Standalone gameplay nodes bind to the existing saved course actors and
interaction points. Mark new wilds, trainers, bosses and chests with
`StandaloneGameplay`. Existing standalone wilds and the configured world boss
also remain available. Story dialogue or a scenario encounter can use an
explicit binding at a separate location.

### Objective curve

`GameBalance.CampaignObjectiveTargets` sets each world's HUD steps, counting its
Guardian. Chapter 1 has three (the first-world tutorial); later chapters are
interpolated between the anchors like the population table (default chapter 1 = 3,
5 = 5, 10 = 7, 16 = 8, 24 = 10). `MapDefinition.ObjectiveStepsOverride` replaces the
curve for one world. `ObjectiveStepKinds` lists the kinds of the steps before the
Guardian, repeating (default Guide, Wild, Trainer). `BackwardStepPercent` is the
share of steps that double back, so the guide arrow flips between right and left.
`MaxStepLegUnits` is the longest planned walk between two steps (walking speed is 3
units per second) and how far behind arrival new sites are placed.

A step is one Main objective whose only prerequisite is the previous step: a Guide
(`DiscoveredLocation`), a Wild site (`ResolvedEncounter`, defeat or capture at that one
location) or a Trainer (`DefeatedEncounter`). The Guardian is always the last step. A
course with room behind arrival (the ten oldest worlds, 249 to 625 units) sends
doubling-back steps into that west wing; the other fourteen worlds are one strip and
double back to a nearer site behind the player.

`Tools/Aevareth/Platformer/Plan Objective Curve` logs each world's route (site,
position, direction, leg length, `LONG` over the budget) without writing. `Author
Objective Curve` writes it into the world stories in a closed batch Editor with
`AEVARETH_TEST_SESSION`; `AEVARETH_AUTHOR_WORLD` limits the worlds. It keeps Optional
and Hidden objectives and every existing objective ID, so saved receipts stay valid,
and it opens a world's campaign Divine site only after its last step and its Guardian.

The walk from the last step to the Guardian stays within `MaxStepLegUnits` too: the planner ranks a last-step site that
leaves more than the budget after every other. `Plan Guardian Legs` logs each world's last walk (`GUARDIAN_LEG`, `LONG` over
the budget), and `Author Guardian Legs` moves a site that is over it to the nearest free grounded spot that keeps that walk and
the walk to it within the budget. Run both like the objective curve, in a closed batch Editor with `AEVARETH_TEST_SESSION`.
Run `Author Campaign Gameplay Population` first: the route needs Guide sites and,
where the course has a west wing, sites behind arrival.

### Divine groves

Every campaign world holds exactly one Divine site. Chapters 1 to 5 keep the hidden postgame site (`postgame-divine-001`); from chapter 6
the campaign site is a gated grove (`gameplay-divine-001`, `RequiresCapture`). It opens only after the world's last route step and its
Guardian (plus the trail chest and first trainer, as before), and its Hidden objective `divine-discovery` ("Capture the Divine")
follows the same step. A world with a west wing puts its grove far behind arrival (1.25 leg budgets, so the walk stays about a minute);
a strip puts it in the lane after the Guardian. Nothing marks it: it is found by exploring, and it appears when the gate opens. A grove
site takes the Guide's tighter clearance, since it only appears once its gate opens.

No Divine family stands in two campaign worlds. Nine worlds have no Divine family of their own element (Electric, Poison, Metal, Glass,
Tech, and the Hybrids Emberfrost, Prismtide, Stormroot, Twinfold), so each borrows a spare family from the nearest elements, by this
explicit policy (`GuestDivineElements` in `PlatformerWorldSceneAuthoring.Population.cs`, first spare family by id):

| World | Guest elements |
| --- | --- |
| Stormforge Reach (Electric) | Air |
| Venomfen Marsh (Poison) | Dark |
| Steelcrest Citadel (Metal) | Fire |
| Clearpane Terraces (Glass) | Crystal |
| Neonvault Sanctum (Tech) | Psychic |
| Emberfrost Rift (Fire + Ice) | Fire, then Ice |
| Prismtide Lagoon (Crystal + Water) | Water, then Crystal |
| Stormroot Wilds (Electric + Wood) | Wood, then Electric |
| Twinfold Confluence (Water + Fire) | Mythic |

A guest keeps its id, name, art and collection identity. Twinfold's campaign grove retains its Mythic guest. The postgame
specialists use Water and Fire. The nine regions now have distinct postgame Divine locations with their own rotations and
cooldowns. [Regional rosters and authoring evidence](postgame-divine-coverage.md)

`Tools/Aevareth/Platformer/Author Campaign Gameplay Population` places a missing site, `Author Divine Groves` moves an earlier east-lane
site of a world with a wing into its grove (`Plan Divine Groves` only reports), and `Author Objective Curve` writes the gate and the Hidden
objective. `ExplorationCompletenessTests` holds all of it.

## Course population and encounters

`GameBalance` stores the population targets by Atlas chapter. The authoring tool
interpolates intermediate targets and honors a course's `GameplayPopulationOverride`
when enabled. Treat these as totals for saved, playable sites. Existing actor
bindings, the arrival checkpoint and the forward passage take precedence when
fitting new sites against the terrain. Each managed actor has its own Inspector
activation distance so a large course can keep distant actors and colliders idle.

Use `GuaranteedWildEvolutionStage` on a fixed ordinary Wild species to reserve an
eligible form. Unreserved sites use the habitat's `WildEvolutionStageWeights` or
the global weights. Seeded individuals keep their form through retreat and reload.

`RespawnPolicy` controls an independent Wild or trainer site. `Once` removes it
after a successful result. `Revisit` resets it only after leaving its world.
`Cooldown` persists the next availability time. `RepeatableTraining` can be
replayed after a result. A retreat or a loss leaves the same encounter available.
Version 24 stores cooldowns and revisit state in the encounter generation record.
Earlier sites keep their authored behavior through `Legacy`.

Use a fixed Divine species, `RequiresCapture` and `GameplayRequirements` for a
standalone Divine challenge. An achievement, a discovery or another configured
condition can reveal it. Use revisit or cooldown for retries. A victory without
a capture grants no companion, and the location closes after acquisition. For
ordinary trainers, tune the ordered team, strategy and replay policy on the node.
An objective can require a specific trainer's victory while other trainers remain
optional. Chests can use `GameplayRequirements` and a `TreasureRewardTable`.
The saved location ID keeps its once-only loot claim across reloads.

## Endless World

Origin Realm opens after the Eclipse Eternum finale. Each convergence has
repeatable wild encounters, mixed trainer fights, treasure, and a Convergence
Champion. Defeating the Champion opens the eastern gate. The gate advances depth
and best depth and returns to arrival in one travel transaction. Home, Atlas
re-entry and the back passage preserve the current convergence. Origin Realm has
no final completion state.

The run seed, depth and stable site ID determine availability, monster forms,
opponent teams, and loot. Optional Divine sites rotate through their authored
pools. Captured families retain their existing acquisition restrictions. Depth
changes reset site availability, while the current depth's completed sites and
checkpoint survive a reload. The suspended battle keeps its original encounter
identity. Failed saves leave the run and its rewards intact.

A Convergence Guide (`origin-guide-001`) stands near arrival: a tapped Guide like the campaign's, not an endless slot, so it never
resolves. Each convergence also walks a route that guides the HUD text and the arrow: the Guide until the first visit (once, ever), then
the first sites of `MapDefinition.EndlessRoute` that the depth offers, as many as `GameBalance.EndlessObjectiveStepsFor(depth)` allows,
then the Champion and the gate. The count starts at `EndlessStartObjectiveSteps` (3, Champion included) and gains a step every
`EndlessDepthsPerObjectiveStep` convergences up to `EndlessMaxObjectiveSteps`. The route only guides: nothing gates the Champion on it.
`Author Endless Route` orders it with the campaign planner (the first sites are always offered, so the first convergence is never short);
`Plan Endless Route` only logs it.

`Author Origin Realm Gameplay` fills the registered scene with fixed interaction
slots. Tune `EndlessMinimumDepth`, `EndlessSpawnChancePercent`, base level,
strategy, and encounter pool on each marked Origin node. `GameBalance` controls
team growth, difficulty tiers, milestone reward intervals, and the upper level
bonus. Monster levels stay within the normal cap.

The Atlas foundations use distinct floating continents. Psionic Crystal Nexus has inverted crystal formations and psychic orbits. Eclipse Eternum pairs a radiant sanctuary with a shadow landscape beneath an eclipse. Origin Realm connects contrasting elemental terrains around an ancient stone ring. The three transparent sprites were generated with the built-in image tool from those briefs in the existing painted isometric Atlas style and are saved in `Art/Worlds/Atlas/Continents/`.

## Interconnected postgame

Finish all 24 campaign worlds to unlock Endless Adventure. Enter through the
Eclipse passage to Origin or choose **Enter Endless Adventure** on Origin's
Atlas card. The existing passages join adjacent worlds in both directions, and
the Atlas takes you directly to any unlocked course. **Return to Campaign** on
Origin's card restores the campaign checkpoint. Battles, pending rewards, and
travel in progress take priority over mode changes and world travel.

Save version 26 retains independent checkpoints, encounter generations and
objective receipts for each region. An unresolved site keeps its species, form, team and
challenge tier through retreats, world changes and reloads. Configure
`PostgameRegeneration` on each site to choose which visits, cooldowns, bosses,
objectives, and convergence events can refresh it. Completed objectives use their
own receipt. Encounters that refresh early still count toward those objectives.
Use `EndlessMinimumDepth` and `EndlessSpawnChancePercent` for optional habitats.
An empty roll can retry when its policy allows it. The first available roll
stays in place through reloads and further eligible visits until it is resolved.

The interconnected mode uses `PostgameLevelBands` in `GameBalance` to choose
enemy levels. Trainer roles, generated stages, team growth and strategy use
the existing battle path and level cap. The ordinary native roster is read from
`EncounterPool`. Optional compatible families in `PostgameRoster` can appear
during invasions at the configured `PostgameInvasionCycles` interval.
`PostgameDivineRoster` is reserved for hidden encounters and Divine Challengers.
Active regional Divine sites rotate through their eligible families and forms
while respecting normal ownership and collection rules.

`PostgameObjectiveRotation` sets regional challenge targets and rewards. A map can
override the defaults. Coin, Crystal and treasure grants use the existing save
transaction for the encounter or objective that earns them. Set the regional
reward amounts on the individual site. `PostgameCoinsPerDifficultyTier` caps its
scaling at five bonus steps, and `EndlessMilestoneDepths` sets the interval for
the Origin Champion's milestone reward.

Run `Plan Interconnected Postgame Content` in a scoped batch Editor to check
saved passages, proposed sites and Divine coverage. `Author Interconnected
Postgame Content` publishes the postgame settings and missing hidden sites on the
registered courses. Tune the resulting sites on their map assets and in their
saved scenes. Use `PostgameAdventureCoverageTests` and
`InterconnectedPersistenceTests` to check generated populations and persistence.

### Validation

The scoped Unity 6000.5.6f1 EditMode run passed 292 checks. The regional Divine
replay resolved battles across all 15 campaign regions with Divine sites and
reached all 156 family and form combinations across periodic save reloads.
Persistence checks covered unresolved encounters, absent optional rolls,
cooldowns, independent checkpoints, and saved battles after encounter retuning.

Native PlayMode verified grounded Atlas arrivals and saved checkpoints in all
25 worlds, the final campaign passages into Origin, the Champion gate, and
Home continuation. Twelve focused campaign regressions passed across two final
runs, including both directions of the Verdant–Terra passage, interrupted travel,
and the unlock reveal and its save acknowledgments. Camera checks passed at
9:16, 9:20 and 9:24 on the three convergence courses. The 25 Atlas arrivals took
2.26 to 7.72 seconds in the Windows Editor, including input and transition time.
Unity reported 1.55 to 1.83 GiB allocated during those samples. Android device
performance remains unverified because no device was connected.

## Adventure Map Atlas

The baseline spread 25 islands over five aligned rows of five. The opening view
mixed chapters 1 and 2 with chapters 9 and 10, clipped the eastern islands, and
hid locked terrain behind black silhouettes. Verdant and Terra overlapped at
their visible edges. The saved trail objects emitted no strokes. The new route
winds upward through five regions and retains the painted island artwork.

Tune centers, visible island widths, region labels, mist, route styling, margin,
and clearance in `Assets/_Aevareth_Monster_Realm/Data/Adventure/AtlasLayout.asset`.
The authoring tool preserves each sprite's aspect ratio and lays out its visible
alpha bounds. It reserves space for marker hit areas and nameplates, then checks
board boundaries, spacing, region labels, and path samples near unrelated islands.
The published layout leaves at least 32.5 design units between the reserved
island areas. The overview uses a side legend for regions and reveals full world
names as the player zooms in.
`World Map.unity` owns the saved islands, map controls, guide, and atmosphere.
Tune zoom and motion on `WorldSelectionView` in the Inspector.

Drag to pan and zoom with the mouse wheel or a two-finger pinch. Zoom out to
fit the full route, then tap any island to focus it. Tap the Adventure icon in
the dock to refocus the current world. Select an island to inspect its status,
levels, and discoveries, then use **Enter World** to travel. In Endless
Adventure, **Origin** focuses the hub. The preview's **Activities** control
cycles through **Encounters**, **Challenges**, and **Rewards**. Origin's card
offers **Resume Origin** and **Return to Campaign**.
The catalog defines the world order, and `WorldSession` owns unlocks, passages,
travel eligibility, and the activity details shown in the guide.

Use a closed batch Editor with `AEVARETH_TEST_SESSION`. Run
`-executeMethod Aevareth.Editor.AtlasPresentationAuthoring.Apply` to publish the
saved layout. The command is listed under **Tools → Aevareth → Atlas → Apply
Winding Atlas Layout**. Run `-executeMethod Aevareth.Editor.AtlasPresentationPreview.Capture`
to render the saved scene at minimum, default, and maximum zoom in 540×960 and
540×1200. Set `AEVARETH_ATLAS_PREVIEW_DIR` to an output folder under `Logs`.
The default is `Logs/AtlasPresentation`. Set `AEVARETH_ATLAS_PREVIEW_REGIONS=1`
for additional views of the middle Atlas, Eclipse, and Origin. Set
`AEVARETH_ATLAS_PREVIEW_DISCOVERIES=1` for a preview with known family names.
The capture tool writes PNGs and a JSON receipt from a disposable Editor scene.
The `Logs/AtlasPresentation/Before` and `Logs/AtlasPresentation/Final` receipts
record the zoom and dimensions of each view. The baseline used simulated minimum
and maximum framing because the original Atlas shipped with fixed zoom.

The final layout passed 86 focused EditMode checks and 15 Atlas PlayMode checks.
The native PlayMode run covered wheel and pinch anchors, drag cancellation,
keyboard focus, dock recentering, Codex restoration, unlock motion and audio,
and Endless travel and checkpoint restoration across all 25 worlds. The camera
review compared nine baseline captures with ten final captures, including a
known-family preview. Three additional PlayMode checks verified keyboard access
to settings and the course journal, and Atlas entry and return during companion
training. Android device verification remains open.

## Authoring

Use `Tools/Aevareth/Atlas/Apply Story Sequence` in a closed batch Editor with an explicit `AEVARETH_TEST_SESSION`. It projects the catalog order onto the saved maps, scenes, badges, trails and passage labels. Register a new course only when its saved scene and checkpoint bindings are ready. Run `AtlasStorySequenceTests` and the relevant journey tests after changing the sequence, course availability or completion milestones.

`Tools/Aevareth/Platformer/Plan Verdant Gameplay Population` checks the effective
Verdant scene and prints each new site's type and grounded position. Use
`Tools/Aevareth/Platformer/Author Verdant Gameplay Pilot` to apply the population
and the Verdant objective curve through a closed batch Editor. The tutorial is
three steps: talk to the Trail Guide, win a wild battle in the west clearing behind
arrival, then defeat the world boss. The trainer and both chests are optional. The
same tool registers the saved scene checkpoints so a cold restart can resume there.
Check the saved bindings with `PlatformerTreasureTests` and
`PlatformerWorldSceneBindingTests`.

`Tools/Aevareth/Platformer/Preflight Campaign Gameplay Population` reports the
saved actors, requested additions, measured ground capacity, and loot availability
for each registered course. Set `AEVARETH_AUTHOR_WORLD` to a comma-separated list
of successor world IDs. `Author Selected Campaign Gameplay` applies the chosen
worlds in Atlas order. It uses the effective saved scene, reuses the saved chest
template, preserves existing actors and registers the new return checkpoints in
the Atlas. It stores a map population override when the initial target exceeds
the measured corridor. Per-world targets reflect the space each course provides.

Later trainers use larger teams and a mix of strategies. Trainer steps of the
objective curve contribute to chapter completion. Sparring Trainers can replay.
Some treasure opens after a trainer, boss, or hunt objective. An optional Divine
site can appear after the trail chest and the first trainer, and acquisition
requires a successful capture. Eclipse Eternum uses a mixed-element Vanguard
battle as its required trainer challenge alongside the existing guardian.

`Tools/Aevareth/Platformer/Author Convergence Worlds` authors the final three courses in a closed, clean batch Editor with `AEVARETH_TEST_SESSION`. It preserves the existing maps, Atlas artwork and all historical location IDs. Saved prefabs own the player, HUD, controls, checkpoints, boundaries and floating trails. Scenery combines the existing constituent worlds: psychic sky and crystal spires; sunlit sanctuary and moonlit roots; and elemental terrain districts around Origin's returning road. These courses keep the current exploration reset: no legacy quests, encounters or characters are restored. A repeat invocation verifies the saved courses, registry and backdrops without writing assets.
