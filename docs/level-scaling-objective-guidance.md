# Level scaling and objective guidance

## Balance contract

`GameBalance` remains the combat-stat authority. Additional enemy training
points are assigned to the largest cumulative strategy deficit, keeping every
previous allocation when the budget increases. For a fixed species, strategy
and difficulty tier, increasing the level cannot reduce HP, offence, defence
or critical chance. Different species, elemental matchups, learned skills and
player training still affect the outcome.

All campaign maps now leave ordinary wild HP uncapped and offence at 100%.
This removes the severe reduction in the ten older maps without changing the
24-world level curve. The one opening allowance is addressed explicitly by
`OpeningEnemyMapId` and `OpeningEnemyNodeId`: Verdant's required level-3
`gameplay-wild-006`. Captured companions retain normal species stats.

The first victory at that location retains the configured catch-up EXP
milestone from level 3 to 5. New starters begin at level 5 and earn ordinary
battle EXP there.
Multiple party members share one fixed pool through normal contribution
rules. Unconfigured encounters keep ordinary rewards. The existing completion
receipt prevents the milestone from being paid again after a reload, repeat
encounter or regional regeneration. No exploration or retreat EXP is added.

Verdant's level-12 Guardian uses 65% HP, 45% offence and 60% defence. Its effective stats are 80 HP,
9 offence and 7 defence. The optional Trail Trainer uses 70% HP, 60% offence and 65% defence. After Vinelo,
the Trainer and Guardian can award their own first-clear EXP budgets. A level-5 solo starter can prepare
through the earned training points, authored chest, recovery and one purchased draught.
[Starter trials](starter-balance.md)

World, monster, node, objective and skill identifiers, evolution rules and save
formats are unchanged. Battles accepted before retuning keep their original
saved opponent stats, team and turn state.

## Guidance ownership and repair

The course's saved `PlatformerQuestGuide` drives the overhead quest marker.
The objective resolver chooses the active main target and the onward passage.

The explicit editor command is:

```text
Aevareth.Editor.PlatformerWayfarerGuideAuthoring.RestoreAllCourseGuidance
```

It reads the world catalog and the saved World Map course registry, preflights
all 25 prefab/scene pairs, then repairs their saved presentation references.
It also repairs scene-specific null overrides that would otherwise hide the
restored prefab components. It never runs during import, startup or Play Mode.

The golden exclamation sprite sits above the target's artwork and shakes
briefly at regular intervals. Reduced Motion holds it still. Pause and
disabling the guide clear the marker. The saved course assets hide world-space
actor, passage and landmark titles and the HUD arrow.

## Validation status

Source-only validation covers cumulative allocation, combat growth, campaign
asset tuning, all three starters' required opening battle, fixed EXP sharing,
reload/retry protection, capture/checkpoint behavior and save recovery. The
headless harness uses production gameplay sources and small host adapters;
its dependency repair includes the existing advertising transaction contracts.

Observed source-check results on 2026-12-02:

| Check | Result |
| --- | --- |
| EXP, utility, scaling and opening/Guardian route | 9,242 assertions passed |
| Combat transactions and interactions | 182 and 158 assertions passed |
| Capture, encounter and checkpoint behavior | 10,661 assertions passed |
| Collection and recovery | 66 assertions passed |
| Save recovery | 20 checks and 5 AppRoot lifecycle scenarios passed |
| Advertising reward receipts | 92 assertions, no failed scenarios |
| Skill prototype harness | 132 assertions; 107 production skills unchanged |
| Serialized campaign assets | 24 chapter curves, 956 battles, 698 ordinary wilds and 654 trainer members passed |
| C# 9 syntax | 19 changed source files parsed without syntax errors; no Unity API/type check |

The prepared Guardian simulation uses a healthy, trained level-11 starter with
the following companions, all placed before the Guardian in the saved course:

| Starter | Recruited companions | Pre-Guardian locations |
| --- | --- | --- |
| Leafkit | Bramblekin, level 6 | `gameplay-wild-002` |
| Aquafin | Leafkit, level 7; Barkskip, level 5 | `gameplay-wild-003`, `gameplay-wild-001` |
| Flampio | Leafkit, level 7; Barkskip, level 5 | `gameplay-wild-003`, `gameplay-wild-001` |

The starter leads, earned points are allocated, unlocked skills have full uses,
and the policy uses legal skills, basic strikes and forced replacements. It
spends at most one Greater Vital Draught. The first chest's guaranteed 35 coins
plus the tutorial's 12 coins cover its 45-coin price. Across 64 seeds per
starter, each party wins all 64 samples at the 90% offensive/defensive budget.
These are prepared battle fixtures, not a native first-playthrough or a
guarantee for every skill policy; recovering HP and skill uses is a separate
preparation step.

These fixtures start after successful captures. Capture attempts remain
probabilistic, and two successful recruitments are not guaranteed within the
initial three-Prism supply. The tests do not claim an uninterrupted first
journey with no recovery or resupply.

The saved Home Sleep control is available to an owned companion outside battle
without a world-completion gate. Its existing recovery restores 11.65% of max
HP per minute at level 11 and one missing skill charge per 20 seconds. The
fixtures assume this recovery has finished; they do not include that waiting
time. There is no assumed instant Spring control in the current saved Home.

Do not use the far-side Tuskroot or second chest to justify first-boss readiness:
both are beyond the automatic Guardian trigger. Map prerequisites alone are
insufficient evidence of physical access. The readiness regression uses only
the earlier locations, and the native scene check verifies their placement.

**The saved guidance repair has been executed in Unity.** The restore command ran as an explicit Editor tool (commit `e2ab956a`,
"Restore saved objective guidance in all 25 platformer courses"). Later commits replaced the titles and arrow with the Wayfarer
marker, set the supplied golden exclamation and reduced its scale by ten percent. Running the command again on 2026-12-02
reported `WAYFARER_GUIDANCE_AUTHORED worlds=25 prefabs_changed=0 scenes_changed=0`, so all 25 saved courses match it. That update
re-ran only the command: the focused EditMode and PlayMode checks and the Game View review below were not repeated.

The repository's `AGENTS.md` requires structural scene/prefab changes through explicit Editor tools, so source parsing or
hand-written YAML cannot substitute for this step.

## Reproduce

Run the source checks from the repository root with .NET 8 and Python:

```bash
dotnet run --project tools/tests/gameplay-domain/GameplayDomain.csproj --no-launch-profile
dotnet run --project tools/tests/save-domain/SaveDomain.csproj --no-launch-profile
dotnet run --project tools/tests/advertising-receipts/AdvertisingReceipts.csproj --no-launch-profile
python tools/tests/validate_gameplay_assets.py
```

Use a full checkout with the existing LFS artwork imported, Unity **6000.5.6f1**,
and a clean, closed Editor. Set `UNITY_EDITOR` to that executable. Each command
uses an isolated test-session token to protect real saves.

```bash
mkdir -p Logs
AEVARETH_TEST_SESSION=objective-guidance-authoring \
"$UNITY_EDITOR" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod Aevareth.Editor.PlatformerWayfarerGuideAuthoring.RestoreAllCourseGuidance \
  -logFile Logs/objective-guidance-authoring.log
```

While the saved courses are current the log reports
`WAYFARER_GUIDANCE_AUTHORED worlds=25 prefabs_changed=0 scenes_changed=0`. Any other
count means a saved course drifted: review and commit its prefab or scene diff with its existing GUIDs.

Run the focused native EditMode checks without `-quit`, allowing the test
runner to finish and write its XML:

```bash
AEVARETH_TEST_SESSION=objective-guidance-editmode \
"$UNITY_EDITOR" -batchmode -nographics -projectPath "$PWD" \
  -runTests -testPlatform EditMode \
  -testFilter 'Aevareth.Tests.EditMode.PlatformerQuestGuideAuthoringTests;Aevareth.Tests.EditMode.StarterOpeningCurveTests;Aevareth.Tests.EditMode.StarterBattleBalanceTests;Aevareth.Tests.EditMode.VerdantBeginnerCurveTests;Aevareth.Tests.EditMode.VerdantTrainerBalanceSimulationTests' \
  -testResults Logs/objective-guidance-editmode.xml \
  -logFile Logs/objective-guidance-editmode.log
```

Run the focused PlayMode checks with graphics available:

```bash
AEVARETH_TEST_SESSION=objective-guidance-playmode \
"$UNITY_EDITOR" -batchmode -projectPath "$PWD" \
  -runTests -testPlatform PlayMode \
  -testFilter 'Aevareth.Tests.PlayMode.AdventureFlowTests.SavedVerdantShowsOnlyTheShakingQuestSpriteAndHidesWithPause;Aevareth.Tests.PlayMode.AdventureFlowTests.CaptureWayfarerCourseAndPauseAtPortraitSizes;Aevareth.Tests.PlayMode.AdventureFlowTests.VerdantGameplayPilotUsesAuthoredActorsAndUnlocksThePhysicalPassage' \
  -testResults Logs/objective-guidance-playmode.xml \
  -logFile Logs/objective-guidance-playmode.log
```

These cover saved bindings, hidden titles across all 25 courses, repeated
authoring, the marker's shake, Reduced Motion, pause and the Verdant passage.
Review Game View captures at 9:16, 9:20 and 9:24 for marker legibility and
safe-area behavior.
Retain existing retreat and hidden-objective regressions. The known-failure
baseline must only change after corresponding native pass evidence exists.
