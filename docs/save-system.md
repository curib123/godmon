# Save system: autosave, New Game, Load Game and portable saves

GodMon Monsters of the Gods saves offline. Nothing in this system needs a
network or broad Android storage permissions.

## Ownership

| Concern | Owner |
| --- | --- |
| Character, starter, onboarding stage and tutorial progress | `JourneyProfileStore` (`journey-profile.json`, schema 6) via `AppRoot` |
| World, party, monsters, skills, inventory, quests, pending battle | `WorldSession` / `WorldProgress` (`world-progress.json`) |
| Storage location, `AEVARETH_TEST_SESSION` isolation | `JourneySavePaths` |
| Portable export/import, New Game, backups, crash recovery | `PortableJourneySaves` (Core) |
| Native/Editor file dialog | `SaveFilePicker` (`ISaveFileDialog`), `SaveFileFlow` |
| Title UI | `OnboardingScreen` + authored `SaveDialog` in the Onboarding scene |
| Settings UI | `SharedSettingsView` → `SaveDataSection` + authored `SaveDialog` in `CommerceShell.prefab` |

There is no second persistence system. Portable saves copy the two canonical
documents byte-for-byte; the world document's schema is versioned by `WorldSession.CurrentSaveVersion`.

Both GodMon title versions use the original `aevareth_monster` directory for
desktop journey documents and backups. On Windows, a missing presentation setting
is carried forward from the most recent prior Unity preference location that
contains it. Android keeps the `com.DefaultCompany.aevareth_monster` package and
its app data directory.

## Autosave

Every `WorldSession` command that changes progress commits through its
transactional `TrySave` (temporary file, fsync, atomic replace, retained
backup). Profile changes commit through `JourneyProfileStore.Save`. Both run
after a successful state change, never per frame, so there is no extra
background writer and no application-pause flush is required: nothing
important is held only in memory. Settings shows an autosave indicator
("Autosave on - saved Nov 9, 14:03", or a warning if saved data needs
attention). Rejected gameplay actions leave the indicator healthy. A failed
world write keeps its warning until a successful save, and the title screen
can still continue a readable journey. There is deliberately no manual Save button.

Routine world and profile saves keep three previous committed documents in named
`.backup-autosave-1`, `-2` and `-3` slots beside each live document. Slot 1 is the
most recent previous value. Three copies allow recovery from recent mistakes while
keeping routine storage bounded, even when movement or recovery saves happen often.
Rotation copies through flushed temporary files and atomic replacement; a failed
backup rejects the save before replacing the live document.

World battle and recovery checkpoints retain their existing single `.battle-backup`
and `.recovery-backup` slots. Before a schema or EXP-curve migration is first saved,
the old document is also retained as `.backup-migration-*`; an unreadable profile
replaced through the profile store is retained as `.backup-corrupt-*`. These and
explicit portable-operation backups are outside routine rotation. Previously created
timestamped backups are left untouched: there is no automatic sweep of legacy files.

## Title screen

* **New Game** – with no save, goes straight to character creation. With any
  save it shows a confirmation; confirming backs up both documents to
  `SaveBackups/before-new-*` and then starts a fresh journey.
* **Load Game** – dialog with **Continue Autosave** (disabled when no save
  exists) and **Load Save File**. Picking a file shows a preview (adventurer,
  world, export date) and asks before replacing progress.
* Escape / Android Back dismisses the dialog (Input System).

## `.aevsave` format (format 1)

A JSON package: `format`, `createdUtc`, `testSession`, `appVersion`,
`profileVersion`, `worldVersion`, `characterName`, `worldId`, base64 `profile`
and `world` documents, and a SHA-256 `digest` over both. Metadata is
informational; the preview shown to players is derived from the validated
documents. New optional fields may be added without changing `format`; a higher
`format` is rejected as "made by a newer version".

Validation order (nothing live is touched until all pass): file exists, size
<= 8 MB, is JSON, supported format, matching environment, base64, checksum,
`JourneyProfileStore` accepts the profile (all legacy versions), `WorldSession`
accepts the world document (versions 1 through `WorldSession.CurrentSaveVersion`).
Failures are classified (`SaveProblem`) with path-free messages.

## Transactions and recovery

Import, New Game and backup restore share one transaction:

1. Read both original documents, then copy them atomically to
   `SaveBackups/<kind>-<time>-<id>`. Write `backup.complete` last; its manifest records
   which documents existed and the SHA-256 digest of the pair. A preparation failure
   leaves both live documents and the running session unchanged.
2. Persist a format-1 `SaveBackups/pending-transaction.json` with the backup name,
   intended digest and prepared state. An empty installation also gets a journal,
   explicitly recording that its original state contained neither document.
3. Replace the two live documents atomically one at a time, then reload the session.
   The transaction owns this reload while the journal remains prepared.
4. On a write, reload or commit-marker failure, validate the complete backup before
   restoring either document, restore the original pair, and reload again. Only a
   completed rollback removes its journal. An incomplete backup is never restored.
5. After a successful reload, atomically mark the journal committed, then delete it.
   Failure to delete a committed journal cannot undo the completed operation.

Before activating saved progress, `AppRoot.Awake` and ordinary reloads call
`RecoverInterruptedTransaction`. A prepared format-1 journal always restores its
original pair, even if both intended documents reached disk before the interruption.
A committed journal needs cleanup only; subsequent autosaves remain authoritative.
Legacy journals retain their original intended-digest recovery rule, and completed
legacy timestamp-marker backups remain readable.

An unresolved, invalid or unreadable journal keeps both profile and world data
inactive and autosave paused until recovery can finish. Cached world sessions also
check the recovery guard before writing; replacing the active journey invalidates
previously cached sessions. A later reload or restart retries recovery. A valid
committed journal awaiting cleanup permits normal loading and autosaving. The
next portable save transaction retries that cleanup before backing up the latest
documents. A legacy journal relies on the live documents matching its digest.
If cleanup fails, writes stay paused so later changes cannot cause a rollback of
already committed progress.

Export checks the same recovery state before reading either document. An unresolved,
invalid or unreadable journal cannot be packaged into a seemingly valid portable
save, even when each individual document is valid. Settings disables Export while
recovery is pending and rechecks at the action boundary if its displayed state is
out of date. A committed journal awaiting cleanup remains exportable; export does
not change the source documents, retained backups or recovery journal.

`WorldSession.CanReadPersistedProgress` identifies a successfully loaded, current
journey for decisions based on persisted claims or receipts. It rejects blocked and
obsolete sessions, including the empty fallback after a failed load. New journeys
and committed cleanup remain readable; ordinary rejected gameplay actions do not
change this authority.

Explicit portable-operation backups are never deleted automatically.
`PortableJourneySaves.ListBackups/RestoreBackup` expose them (no UI yet).

## Scenario progress and EXP curve (world schema 17)

`world-progress.json` now includes the scenario quest cursors/statuses, exact completed steps,
choices, counters, player EXP, explicit world milestones, encounter outcomes, achievements,
capture opportunities and exclusive ending selections. Permanent reward source claims continue
to use the existing commerce claim collection. The same transaction commits effects, rewards,
claims and quest progression; failed writes do not publish the candidate state.

The saved `experienceCurve` identifies the coefficients used to interpret cumulative monster
EXP. Existing versions retain their legacy migration path; later curve changes preserve earned
level and fractional progress, including pending growth receipts. Finish a pending battle under
its saved curve before switching profiles. Opening an old document does not overwrite it.
For compatibility with existing fixture writers, an omitted schema-17 `experienceCurve` means
the pinned version-1 coefficients (`34, 7, 1, 168`), regardless of the active balance profile.
The reader migrates from that source if needed; every new write includes the current snapshot.
Explicitly supplied invalid profiles remain rejected.

Disabling exploration content never clears progress. The reader derives permanent reward claims
from surviving pre-17 completion evidence and recognizes the earlier exploration-reset cohort
without inventing erased story choices or paying retired rewards again. See
`docs/scenario-architecture.md` for activation, migration limits and validation requirements.

If atomic replacement is unsupported, world, profile, backup and portable-save writes fail
without falling back to an overwrite copy. The previous document remains available for retry.

## Wild and captured forms (world schema 19)

`monsterForms` saves each new wild companion's captured stage and acquired-level anchor.
`wildEncounterGenerations` saves the resolved-individual count for each world/node. These
collections participate in the existing candidate-state copy, atomic write and portable save
flows. A failed capture/result save publishes neither the form nor the next generation.
Versions 1–18 continue to derive companion forms from level unless a new capture adds an
anchor. Pending battle snapshots add explicit forms under `formVersion = 1`; legacy snapshots
retain level-derived compatibility. See [wild evolution stages](wild-evolution-stages.md) for
generation, progression, validation and the native test gate.

## Three-stage evolution and retired Guardians (world schema 22)

Old Stage 4 and 5 companion anchors and suspended battle forms load as Stage 3. Pending
progression keeps supported evolution and skill reveals and skips the removed forms.
Earned EXP, allocated stat points and the historical training bonuses at levels 40 and 80
carry forward for eligible families. The original save file stays in place until the next
successful save.

The loader drops the [retired evolution relics](ultimate-evolution-relics.md) from old
inventories and retains other items. Prior Guardian ownership, progression and reward claims
stay in saved data for compatibility. The active roster excludes the retired species, so a
party made up entirely of retired Guardians falls back to the starter. If a suspended fight
uses a retired Guardian, the game clears that fight through an atomic save and lets the player
retry the same node with its current opponents. Completed boss nodes and travel checkpoints
retain their saved progress. See [Guardian retirement](guardian-companion-rewards.md).

## Gameplay balance and capture protection (world schema 27)

The loader anchors forms earned under the earlier level-10/20 evolution curve
before new encounters use level 15/40. Captured-form anchors, released companions'
retained records, EXP and allocated or unspent training points survive migration.
An accepted earlier battle carries `legacyCampaignBalance` until it ends, retaining
its saved trainer levels, species order, forms, strategy, skill uses and RNG even
after another schema-27 checkpoint. Inferred legacy wild previews and restoration
use the same stage helper. Old rule snapshots leave the new utility-AI and Divine
capture-protection flags false; newly created battles enable them.

`divineCaptureFailures` stores bounded, unique per-family counters. A Prism attempt
changes the counter in the same transaction as its inventory deduction, receipt
and battle checkpoint. Successful capture clears it, failed writes publish no
change, and retries reuse the accepted receipt. Resume checks the battle's frozen
counter against progress. Invalid counter records protect the source document
from overwrite. Endless challenge identity and already adjusted stats are frozen
in the battle snapshot; restoration never applies the modifier a second time.

The production-source .NET harness exercises these transactions with a field-based
JSON adapter. It does not replace native Unity `JsonUtility`, EditMode, PlayMode or
portable-save validation; see [gameplay balance](gameplay-balance.md).

## Home tutorial progress

The interactive Home tutorial stores `homeTutorialStatus` and `homeTutorialStep` in the journey profile
(schema 4), so it is covered by autosave, New Game, Load Game and `.aevsave` packages without any new file.
Versions 1-3 load unchanged: already-complete journeys become `NotOffered` (Replay only). See
`docs/home-tutorial.md`.

## Test isolation

* `SaveLocation.Default` follows `JourneySavePaths`, so a session started with
  `AEVARETH_TEST_SESSION` reads and writes only `Temp/AevarethTests/<token>`.
* Packages carry `testSession`; production refuses test packages and vice
  versa. Test exports are named `Aevareth_TestSave_*`.
* `AndroidCheatTestBootstrap` is compiled only with `AEVARETH_ANDROID_CHEAT_TEST`
  and seeds the isolated full-cheat APK on its first launch. The batch
  workflow at `Aevareth.Editor.AndroidFullCheatTestBuild.Build` also exports
  a matching test-scoped `.aevsave` next to the APK. In the test app, use
  **Load Game → Load Save File** to restore that fixture after testing.
* EditMode tests use `SaveLocation` objects on OS temp folders and never touch the
  player's saves.

## Android

`Assets/Plugins/Android/AevarethSavePicker.androidlib` is a Gradle library with
`SavePickerActivity`, using `ACTION_OPEN_DOCUMENT` / `ACTION_CREATE_DOCUMENT`
(Storage Access Framework). No storage permission is declared; selected files
are streamed (8 MB cap) between the document URI and the app's private cache,
which `SaveFileFlow` deletes afterwards. Errors never include file paths.

Provider opening and file copying run on a worker thread; the main thread owns
the final callback and Activity completion. Each request carries a unique ID,
so an obsolete Activity result cannot complete a newer import or export. Unity
passes the exact private-cache directory to Java; validation and cleanup use
that same path rather than assuming Android and Unity cache APIs return identical
paths.

Failed, oversized, canceled and undeliverable imports delete their partial
temporary files. Back or Activity destruction cancels the provider request,
closes the active descriptor and interrupts the worker. A recreated Activity
keeps a still-open SAF request; recreation during a copy cancels that copy so
the player can retry. C# retains at most eight completed import previews,
preserves owned files on duplicate callbacks, removes obsolete results and
cleans abandoned picker files when its owner is created. Cleanup is restricted
to picker-named files in the supplied private-cache directory.

## Re-authoring

Menu: *Tools > Aevareth > Save Data*. Both commands are explicit, additive and
idempotent, and are meant for a closed batch Editor with
`AEVARETH_TEST_SESSION`:

    Unity -batchmode -nographics -quit -projectPath . \
      -executeMethod Aevareth.Editor.SaveDataUiAuthoring.AuthorAllBatch

## Tests

* EditMode `PortableJourneySavesTests`, `SaveStorageRegressionTests`, `SaveDataUiBindingTests`
* PlayMode `StartupFlowTests.SaveLoad.cs` (title and Settings flows on the real
  saved scenes)
* Dependency-free .NET source checks:
  `dotnet run --project tools/tests/save-domain/SaveDomain.csproj --no-launch-profile`
  from the repository root. These run the shared storage regression fixture with real
  temporary file I/O, fault injection and bounded-retention checks, plus actual
  `AppRoot` startup/reload authority with adapted Unity lifecycle methods. See the
  [save-domain README](../tools/tests/save-domain/README.md) for scope and limitations.
* Actual-source picker checks:
  `dotnet run --project tools/tests/save-picker-domain/SavePickerDomain.csproj --no-launch-profile`
  and `python tools/tests/android-save-picker/run_tests.py`. The C# bridge runs with
  Unity/JNI adapters, and the Java Activity runs with Android/Unity host adapters;
  both use real temporary file I/O. They cover correlation, ownership, asynchronous
  transfer, cancellation and cleanup, without claiming native Android execution.

Not covered by automation: the Android Storage Access Framework dialogs
(requires a device), and visual review on physical screens.
