# Skill SFX

All 125 production skills use their five cast cues (charge, release, impact, block,
recovery). Persistent effects retain their hit and expiry cues. The production
roster references 666 phase cues, plus 152 separately timed strike slices.

## Sound and ownership

`tools/audio/<skill>.py` and the saved pipeline prefabs own the timing of the
animation beats. `tools/audio/anime_sfx/gestures.py` and `native_gaps.py` give
each skill its own material arrangement. `crisp.py` voices the gestures:

| Skills | Material character |
| --- | --- |
| Leaf Dart / Root Aegis | Reed flick and twig snap / bark plates interlock with a hollow knock |
| Pressure Needle / Breakwater Tsunami | Narrow jet and wet puncture / a visible swell followed by a heavy wave crash |
| Lightning Dash / Lightning Strike | Sparse zip and crack / a longer electrical snap with a thunder body |
| Glacier Needle / Needlestorm Rain | One brittle shatter / four distinct bright taps with powder behind them |
| Pyreclaw Swipe / Cinderstorm Nova | Dry burning rake / expanding combustion and heavy cinders |
| Abyssal Orb / Prism Mind Ward | Falling pressure and a hollow hit / soft glass panes and a damped barrier rim |

Each phase uses a lead gesture and a shorter response. Releases emphasize the
movement. Impacts pair a clear transient with a short midrange body. Blocks
absorb or deflect the same material through a damped barrier. Recovery and status
expiry are brief. Venomglass Dart and Venom Rupture have dedicated glass-and-liquid
arrangements.

The existing `SkillScore` / `Cue` toolkit remains the timing and mastering owner:
saved-prefab phase markers, sprite-track frames, the normal 65 ms impact hold,
pre-hit dips, dynamic de-harshing and a -3.2 dBFS sample-peak ceiling. Support
casts have no hold. Post-contact combo accents remain baked for normal play;
critical hits shift those accents 35 ms early, and reduced motion shifts them
65 ms late, because the existing runtime hold differs.

The existing player owns its three voices, authored pitch of 1, phase gains,
music ducking, mute and cancellation. The clips retain their GUIDs and existing
import settings (48 kHz mono 16-bit PCM, Decompress On Load, no preload). The
score uses original offline synthesis.

## Rendering and checking

1. Edit a canonical arrangement or its shared material palette.
2. Run `python tools/audio/render-skill-sfx.py` (or `python tools/audio/<skill>.py` for one
   skill). It overwrites the existing GUID-resolved WAVs and merges the rendered skills into
   `Tests/Fixtures/skill-sfx-sync.json`; entries for skills that were not rendered stay untouched.
3. Run `python -m unittest tools.audio.test_anime_sfx` for DSP, catalog coverage,
   deterministic rendering, charge tone prominence, impact body and tail decay.
4. In separate closed batch Editors with a fresh `AEVARETH_TEST_SESSION`, run
   EditMode `AnimeSkillSfxTests`, `SkillSoundPolishTests`, `NativeSkillAudioTests`,
   `LightningDashAudioTests`, `BattleSoundMixTests`, then PlayMode
   `SkillSfxPlaybackTests`.

EditMode checks the fixture's verified transients against the imported samples,
saved clip bindings, beat timing, phase windows, endpoints, headroom and uniqueness.
PlayMode casts the production roster and checks phase starts, block selection, music
ducking, quiet cast-end handoffs, interruption and clean recasting. Its isolated
audio scene owns an AudioListener.

These are signal and integration checks. Perceived quality on headphones and
Android speakers, device performance and Android build behavior require a
listening/device test; automated checks do not establish those results.

## Optional combo impact

A skill whose confirmed result can differ may author a sixth cue, `_comboImpactCue` on its
presentation prefab (`BattleSkillPresentation.ConfigureComboImpactCue`). At the contact marker
the player plays it in place of the normal impact when the battle result reports a combo
(`ImpactResult.Combo`, from `BattleState.LastPlayerCombo` or `LastEnemyCombo`) and the hit was
not blocked; a blocked hit always uses the block cue. It uses the existing impact voice, mixer
level, contact trigger, hold and window, so no AudioSource is added and a cancelled cast silences
it like any other cue. Older skills have no combo cue and keep their normal impact. The score
tool treats `combo-impact` as an optional phase with the impact's clock and loudness target, and
requires it to carry the impact's contact beat. Venom Rupture is the first user: its combo cue is
the normal impact plus one short pressure pop just after the puncture, mastered about 1 LU above
the normal impact so a confirmed Poison finisher is never the quieter hit.
