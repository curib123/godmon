# Adventure Android device profiles

The Atlas stores checkpoint IDs and loads the chosen course scene on demand. After editing checkpoint bindings in a
course prefab, run **Tools → Aevareth → Project → Refresh Atlas Course Checkpoints**. The course scene bindings still
validate the actual checkpoint when the player arrives.

A paired Windows Unity run of the full 25-world Atlas route reduced the first Atlas scene load from **13.82 s to
4.10 s**, median Atlas travel from **4.68 s to 2.70 s**, and median per-world Unity allocated memory from **1,623 MiB to
1,410 MiB**. Both runs used Direct3D 12 at 640 × 480 with the same quality preset and game route. The steady course
update p95 was similar. Use the device procedure below to measure Android frame pacing and thermal behavior.
[Baseline](../Logs/GameplayOptimization/baseline.xml) · [Candidate](../Logs/GameplayOptimization/candidate.xml)

With the legacy full-cheat backup imported into scoped Windows Unity storage, 20 steady recovery checks took
561.5 ms before the fix and 40.6 ms after it. The world save shrank from 1,387,665 bytes to 128,678 bytes after saving.
The test player grants the library from the published catalog and only tracks actual spent skill charges. The
legacy backup test checks all 25 worlds and all 174 companions, including each companion's equipped moves.
[Legacy save run](../Logs/GameplayOptimization/cheat-baseline.xml) · [Optimized save run](../Logs/GameplayOptimization/cheat-candidate.xml)

The isolated adventure APK uses `com.aevareth.monster.adventure.test`. A profile requires an instrumented build, an explicit launch label and a physical phone. Ordinary builds exclude the sampler. Playtest APKs started from their launcher do not collect a profile.

## Build and identify the pair

Use the project's clean batch Editor and a distinct test-session token for each build. Set `AEVARETH_PLAYTEST_APK` and `AEVARETH_PLAYTEST_RECEIPT` to new file paths. Set `AEVARETH_ADVENTURE_PROFILE=1` and run `-buildTarget Android -executeMethod Aevareth.Editor.AndroidPlaytestBuild.Build`. This builds the non-development ARM64 adventure APK with frame timing enabled. Record the Git revision and retain its APK and receipt. The receipt contains the package identity and version read from the APK manifest.

Build the baseline game revision with the same isolated build settings and sampler. Keep its gameplay and art at the baseline revision. A historical APK built without the sampler cannot supply matching internal frame, save or scene measurements. Check the APK hashes against the test records. Use a release-equivalent isolated build for visual checks where the sampler's memory reservation would affect absolute budgets.

## Run a paired route

1. Use Python 3.10 or newer and Android SDK platform-tools on the host. Choose one low-range and one mid-range Android phone. Use the same phone for both revisions of each pair. Record device tier, room temperature, physical orientation, power mode, quality setting, refresh rate and checkpoint. Use a dedicated test save and match its starting inventory, roster, quest state and course position across the pair. Restore the isolated test journey between runs using the game's backup/import interface if necessary.
2. Install the chosen isolated APK. The capture command restarts the isolated app, watches the selected phone and backgrounds it when finished. It leaves installed packages and save files in place. Set the scenario and revision to meaningful values. The example uses PowerShell.

```powershell
python tools/unity/adventure_android_profile.py capture --serial DEVICE --tier low --revision BASELINE_REV --variant baseline --scenario battle-return-x10 --target-hz 30 --warmup-seconds 60 --out Logs/baseline-low-returns
python tools/unity/adventure_android_profile.py capture --serial DEVICE --tier low --revision CANDIDATE_REV --variant candidate --scenario battle-return-x10 --target-hz 30 --warmup-seconds 60 --out Logs/candidate-low-returns
python tools/unity/adventure_android_profile.py compare Logs/baseline-low-returns/summary.json Logs/candidate-low-returns/summary.json
```

3. Finish the route on the phone, then press Enter on the host to end recording. Optional `--seconds N` ends recording automatically. Optional `--adb PATH` selects the SDK's ADB executable. Keep the game in the foreground until the route ends. A pause or application switch finalizes the current capture. Use a new output directory for each run. Inspect the saved thermal snapshots before accepting comparisons.
4. Repeat for the busiest district, largest restoration, sustained travel and ten completed course → battle → same course trips. One repetition of a unique transition gives a duration only. Repeat the scenario enough times to assess the tails. For an initial Verdant journey, start before Lira at Arrival and continue through the first successful World Passage. Use a first-time player to measure novice pacing.

## Read the measurements

| Output | Interpretation |
| --- | --- |
| Frame metrics | Nearest-rank p50/p95/p99 game update intervals, Unity CPU/GPU frame timings, draw calls and GC bytes. Check the sample count for each field. Unsupported or silent counters appear as `null`. A 64 KiB allocation during the first frames checks availability of the GC counter. Those calibration frames are excluded from GC percentiles. |
| Save and transition events | World save duration, errors and frequency, profile save attempts, scene entry through disappearance of the loading cover, additive course load, restoration duration and confirmed activity events. Warm-up exclusion uses the start of each timed operation. |
| Memory | The host queries Android process PSS and RSS approximately every five seconds. Some devices expose only PSS. Sampled peaks can miss brief spikes. Each observed same-course battle return includes Unity allocated bytes. Host memory timestamps begin after the launch command returns. Unity timestamps begin when the in-game sampler starts. Inspect both trajectories across all ten returns. |
| Economy and pacing | Wallet and summed roster-experience changes between first and last recorded journey events. Newly acquired monsters can contribute their starting XP. The first-passage entry requires Verdant Arrival before Lira and the canonical World Passage during the same uninterrupted run. The timer includes dialogue, travel and battles. |
| Graphics evidence | Use a device GPU frame capture at the same camera position to inspect overdraw. Use allocation call stacks in a separate profiling session to attribute changes specifically to movers and markers. Aggregate GC and draw-call counters alone cannot supply either measurement. |

Check p95 against 33.3 ms on the low-end 30 Hz run, and 16.7 ms on the mid-range run when the game is configured for 60 Hz. Compare transition p95 to the corresponding baseline with a 10% tolerance. Review budget comparisons alongside the actual game frame target, display refresh, valid sample counts and thermal state. An unmeasured counter, a truncated capture or a missing ten-return run leaves its device gate open.

The host retains the raw TSV, installed package dump, thermal readings and summary JSON. Captures reserve up to 108,000 frames and 4,096 events, then flush once when gameplay pauses. Unfinished captures do not publish a final TSV. A measurement series with a full buffer must be repeated with a shorter route.
