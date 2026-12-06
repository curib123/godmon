"""Checks for the skill score toolkit (tools/audio/anime_sfx) and the rendered cues.

Run from the repository root:  python -m unittest discover -s tools/audio -p test_anime_sfx.py
These are signal, timing and determinism checks, not a listening or phone-speaker assessment.
"""
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import sys
import tempfile
import unittest
from unittest.mock import patch

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from anime_sfx import dsp, score  # noqa: E402
from anime_sfx.unity_yaml import REPO, ROOT  # noqa: E402

spec = importlib.util.spec_from_file_location('render_skill_sfx', os.path.join(HERE, 'render-skill-sfx.py'))
runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(runner)


class Dsp(unittest.TestCase):
    def test_k_weighted_loudness_is_calibrated(self):
        # BS.1770: a full-scale 997 Hz sine in one channel reads -3.01 LUFS.
        self.assertAlmostEqual(dsp.momentary_lufs(dsp.sine(997, dsp.samples(1.0))), -3.01, delta=0.05)

    def test_frequency_shifter_moves_every_partial_and_never_folds_through_zero(self):
        n = dsp.samples(1.0)
        up = dsp.freq_shift(dsp.sine(1000, n), 150)
        spectrum = np.abs(np.fft.rfft(up * np.hanning(n)))
        self.assertAlmostEqual(np.argmax(spectrum) * dsp.SR / n, 1150, delta=2)
        down = dsp.freq_shift(dsp.sine(60, n) + dsp.sine(900, n), -100)
        spectrum = np.abs(np.fft.rfft(down * np.hanning(n)))
        low = spectrum[:int(150 * n / dsp.SR)].max()
        self.assertLess(low, spectrum.max() * 0.05, 'The 60 Hz partial must be removed, not folded to 40 Hz.')
        self.assertAlmostEqual(np.argmax(spectrum) * dsp.SR / n, 800, delta=2)

    def test_swept_filter_stays_finite_and_bounded(self):
        n = dsp.samples(1.0)
        y = dsp.svf(dsp.noise(n, 1), dsp.ramp(n, [(0, 40), (1, 20000)], 'exp'), 12.0, 'bp_norm')
        self.assertTrue(np.all(np.isfinite(y)))
        self.assertLess(np.max(np.abs(y)), 20)

    def test_limiter_holds_the_ceiling_and_leaves_quiet_material_alone(self):
        n = dsp.samples(0.5)
        loud = dsp.noise(n, 2) * 2
        self.assertLessEqual(np.max(np.abs(dsp.limit(loud, 0.69))), 0.69 + 1e-9)
        quiet = dsp.sine(440, n) * 0.3
        self.assertTrue(np.allclose(dsp.limit(quiet, 0.69), quiet))


class Onsets(unittest.TestCase):
    def test_a_transient_is_found_on_its_frame_and_a_silent_beat_is_rejected(self):
        x = dsp.noise(dsp.samples(0.5), 3) * 0.002
        x[dsp.samples(0.2):dsp.samples(0.2) + 200] += dsp.noise(200, 4) * 0.5
        rise, error = score.verify_onset(x, 0.2)
        self.assertGreater(rise, 20)
        self.assertLessEqual(abs(error), 0.002)
        rise, _ = score.verify_onset(x, 0.35)
        self.assertLess(rise, 4)


class Timeline(unittest.TestCase):
    def test_saved_and_bootstrapped_volley_use_the_same_strike_markers(self):
        from anime_sfx import crisp, pipeline

        skill_id = 'grass-leafsplit-volley'
        saved = score.SkillScore(skill_id)
        spec = pipeline.spec(skill_id)
        bootstrap = pipeline.SpecTimeline(spec)
        self.assertEqual(len(saved.tl.strike_markers), spec['hits'])
        for i, time in enumerate(saved.tl.strike_markers):
            self.assertAlmostEqual(time, bootstrap.strike_markers[i], places=6)
            for phase in ('impact', 'block'):
                self.assertEqual(crisp._position(saved.cue(phase), ('strike', i)), saved.offset(phase, time))

    def test_heartwood_cadence_preserves_three_nonuniform_contact_beats(self):
        skill_id = 'wood-heartwood-cadence'
        saved = runner.pipeline.score(skill_id, bootstrap=False)
        bootstrap = runner.pipeline.score(skill_id, bootstrap=True)
        for phase in ('impact', 'block'):
            beats = saved.cues[phase].beats
            self.assertEqual(beats, bootstrap.cues[phase].beats)
            self.assertEqual(len(beats), 3)
            self.assertEqual([beat['seconds'] for beat in beats], [0.0, .355, .655])
            self.assertEqual(saved.cues[phase].segment_boundaries, (.355, .655))

    def test_storm_strikes_follow_saved_contacts_through_block_and_impact(self):
        offsets = {
            'air-spirewind-tornado': (0, .355, .675),
            'ice-whitecrag-avalanche': (0, .565),
            'ice-needlestorm-rain': (0, .315, .565, .815),
        }
        for skill_id, expected in offsets.items():
            with self.subTest(skill=skill_id):
                saved = runner.pipeline.score(skill_id, bootstrap=False)
                bootstrap = runner.pipeline.score(skill_id, bootstrap=True)
                for phase in ('impact', 'block'):
                    cue = saved.cues[phase]
                    self.assertEqual(cue.beats, bootstrap.cues[phase].beats)
                    self.assertEqual(tuple(beat['seconds'] for beat in cue.beats), expected)
                    self.assertEqual(cue.segment_boundaries, expected[1:])

    def test_prefab_timing_and_hold_aware_offsets(self):
        s = score.SkillScore('dark-moonclaw-rend')
        self.assertEqual(s.tl.duration, 2.6)
        self.assertAlmostEqual(s.tl.contact, 0.53)
        self.assertTrue(s.attacking)
        # The second rend (recoil key 0.565) is heard 0.065 s hold + 0.091 s after the contact cue starts.
        self.assertAlmostEqual(s.offset('impact', 0.565), score.IMPACT_HOLD + 0.035 * 2.6, places=6)
        self.assertAlmostEqual(s.normalized('impact', s.offset('impact', 0.645)), 0.645, places=6)
        self.assertAlmostEqual(s.window('recovery'), 0.2 * 2.6, places=6)

    def test_support_skills_have_no_hold(self):
        self.assertEqual(score.SkillScore('grass-grovebark-bulwark').hold, 0.0)

    def test_optional_combo_impact_shares_the_contact_clock_and_mastering(self):
        skill_id = 'dark-moonclaw-rend'
        original = score.SkillScore(skill_id)
        self.assertNotIn('combo-impact', original.paths, 'Older skills keep their five cast cues.')
        with open(os.path.join(ROOT, 'Prefabs', 'Skills', skill_id + '.prefab'), encoding='utf8') as handle:
            prefab = handle.read()
        reference = '{fileID: 8300000, guid: ' + original.tl.cue_guids[2] + ', type: 3}'
        if re.search(r'^  _comboImpactCue:', prefab, flags=re.MULTILINE):
            prefab = re.sub(r'^  _comboImpactCue:.*$', '  _comboImpactCue: ' + reference, prefab, flags=re.MULTILINE)
        else:
            prefab = re.sub(r'(^  _recoveryCue:.*$)', r'\1\n  _comboImpactCue: ' + reference, prefab, flags=re.MULTILINE)
        with tempfile.TemporaryDirectory() as folder:
            with open(os.path.join(folder, skill_id + '.prefab'), 'w', encoding='utf8') as handle:
                handle.write(prefab)
            with patch('anime_sfx.unity_yaml.PREFABS', folder):
                designed = score.SkillScore(skill_id)
        self.assertIn('combo-impact', designed.paths, 'The optional saved combo cue must join the score.')
        self.assertEqual(designed.paths['combo-impact'], designed.paths['impact'])
        self.assertEqual(designed.trigger('combo-impact'), designed.trigger('impact'))
        self.assertEqual(designed.window('combo-impact'), designed.window('impact'))
        for normalized in (designed.tl.contact, .645):
            seconds = designed.offset('combo-impact', normalized)
            self.assertEqual(seconds, designed.offset('impact', normalized))
            self.assertAlmostEqual(designed.normalized('combo-impact', seconds), normalized)
        for phase in score.PHASES:
            cue = designed.cue(phase)
            cue.add(dsp.noise(cue.n, 17) * dsp.expdecay(cue.n, .02))
            cue.beat('contact', 0)
        with self.assertRaisesRegex(RuntimeError, 'did not score combo-impact'):
            designed.finish(write=False)
        combo = designed.cue('combo-impact')
        combo.add(designed.cues['impact'].x.copy())
        combo.beat('contact', 0)
        self.assertTrue(np.array_equal(combo.master(), designed.cues['impact'].master()))
        report = designed.finish(write=False)
        self.assertEqual(report['cues']['combo-impact']['window'], report['cues']['impact']['window'])
        self.assertIn('combo-impact', [cue['phase'] for cue in runner.fixture([report])['skills'][0]['cues']])


class Catalog(unittest.TestCase):
    def test_production_skills_have_distinct_material_arrangements(self):
        from anime_sfx import gestures, native_gaps

        handmade = {'poison-venomglass-dart', 'poison-venom-rupture'}
        self.assertFalse(gestures.SCORES.keys() & native_gaps.SCORES.keys())
        profiles = gestures.SCORES | native_gaps.SCORES
        phases = [profiles[skill_id][2] for skill_id in runner.SKILLS if skill_id not in handmade]
        self.assertEqual(len(phases), len(set(phases)), 'Changing the random seed alone is not a new skill score.')

    def test_rendering_one_skill_preserves_the_other_sync_fixture_entries(self):
        retained = {'skill': 'grass-thornbind', 'cues': [{'phase': 'impact', 'path': 'kept.wav',
                     'beats': [{'name': 'unchanged', 'seconds': .12, 'normalized': .5}]}]}
        report = {'skill': 'dark-moonclaw-rend', 'cues': {'combo-impact': {
            'path': 'combo.wav', 'beats': [{'name': 'pressure pop', 'normalized': .53, 'seconds': 0, 'verify': True}]}}}
        with tempfile.TemporaryDirectory() as folder:
            path = os.path.join(folder, 'sync.json')
            with open(path, 'w', encoding='utf8') as handle:
                json.dump({'skills': [retained]}, handle)
            self.assertTrue(callable(getattr(runner, 'update_fixture', None)),
                            'A single-skill render must refresh its timing fixture without re-rendering older WAVs.')
            runner.update_fixture([report], path)
            with open(path, encoding='utf8') as handle:
                result = json.load(handle)
        self.assertEqual(result['skills'][0], retained)
        self.assertEqual(result['skills'][1], runner.fixture([report])['skills'][0])

    def test_the_runner_scores_exactly_the_production_catalog(self):
        source = Path(ROOT, 'Runtime', 'Adventure', 'Combat', 'BattleSkill.cs').read_text(encoding='utf8')
        active = source[source.index('var active = new[]'):source.index('All=Array.AsReadOnly(active)')]
        ids = re.findall(r'new BattleSkill\("([a-z-]+)"', active)
        self.assertEqual(sorted(ids + runner.promoted_pipeline_skills()), sorted(runner.SKILLS))
        for skill_id in runner.SKILLS:
            if skill_id in ids:
                self.assertTrue(os.path.exists(os.path.join(HERE, runner.module_name(skill_id) + '.py')), skill_id)
            else:
                self.assertIn(skill_id, runner.pipeline.specs())

    def test_abyssal_orb_original_score_is_synchronized_and_keeps_impact_body(self):
        designed = runner.load('dark-abyssal-orb').score()
        self.assertAlmostEqual(designed.tl.duration * designed.tl.release, 1.7, places=5)
        self.assertAlmostEqual(designed.tl.duration * designed.tl.contact, 2.1, places=5)
        self.assertEqual(set(designed.cues), set(score.PHASES))
        self.assertEqual(runner.check(designed.finish(write=False)), [])
        self.assertGreater(dsp.momentary_lufs(designed.cues['impact'].master(), .15), -19.5)


class Render(unittest.TestCase):
    def test_venom_rupture_combo_is_a_short_contact_layer_over_the_normal_impact(self):
        path = os.path.join(HERE, 'venom-rupture.py')
        self.assertTrue(os.path.exists(path), 'Venom Rupture needs its original six-cue arrangement.')
        designed = runner.load('poison-venom-rupture').score()
        normal, combo = designed.cues['impact'], designed.cues['combo-impact']
        self.assertEqual(combo.n, normal.n)
        self.assertEqual(combo.beats, normal.beats)
        difference = combo.x - normal.x
        self.assertGreater(float(np.sum(difference ** 2)), 1e-6)
        self.assertLess(float(np.sum(difference[dsp.samples(.22):] ** 2) / np.sum(difference ** 2)), .001,
                        'The confirmed combo adds one short pressure pop at the existing contact.')
        self.assertEqual(runner.check(designed.finish(write=False)), [])

    def test_crisp_charges_avoid_sustained_pitched_whines(self):
        # A narrow carrier dominating several frames reads as a whistle/beep instead of gathering energy.
        for skill_id in runner.SKILLS:
            with self.subTest(skill=skill_id):
                designed = runner.load(skill_id).score()
                x = designed.cues['charge'].master()
                size = 4096
                prominence = []
                for start in range(0, len(x) - size, size // 2):
                    power = np.abs(np.fft.rfft(x[start:start + size] * np.hanning(size))) ** 2
                    band = power[int(650 * size / dsp.SR):int(6500 * size / dsp.SR)]
                    prominence.append(np.convolve(band, np.ones(3), 'same').max() / (band.sum() + 1e-12))
                self.assertLess(float(np.median(prominence)), .12, skill_id + ' has a sustained narrow pitched carrier')

    def test_crisp_impacts_decay_after_the_last_authored_strike(self):
        for skill_id in runner.SKILLS:
            with self.subTest(skill=skill_id):
                designed = runner.load(skill_id).score()
                cue = designed.cues['impact']
                x = cue.master()
                last = max(b['seconds'] for b in cue.beats if b['verify'])
                after = x[dsp.samples(last + .36):]
                self.assertLess(float(np.sum(after ** 2) / (np.sum(x ** 2) + 1e-12)), .03,
                                skill_id + ' leaves too much impact wash behind the animation')

    def test_crisp_attacks_keep_audible_body_under_the_transient(self):
        for skill_id in runner.SKILLS:
            designed = runner.load(skill_id).score()
            if not designed.attacking:
                continue
            with self.subTest(skill=skill_id):
                self.assertGreater(dsp.momentary_lufs(designed.cues['impact'].master(), .15), -19.5,
                                   skill_id + ' is a thin click instead of a satisfying hit')

    def test_rendering_is_deterministic_and_matches_the_shipped_clips(self):
        with tempfile.TemporaryDirectory() as folder:
            for skill_id in ('grass-thornbind', 'wood-heartwood-cadence', 'glass-clearvault-ward',
                             'electric-thunderhead-verdict', 'water-breakwater-tsunami', 'ice-needlestorm-rain'):
                with self.subTest(skill=skill_id):
                    rendered = Path(folder, skill_id)
                    rendered.mkdir()
                    designed = runner.load(skill_id).score()
                    report = designed.finish(out_dir=rendered)
                    self.assertEqual(runner.check(report), [])
                    for path in rendered.glob('*.wav'):
                        shipped = Path(REPO, report['cues']['impact']['path']).with_name(path.name)
                        digest = lambda wav: hashlib.sha256(wav.read_bytes()).hexdigest()
                        self.assertEqual(digest(path), digest(shipped), path.name + ' differs from the shipped clip')


if __name__ == '__main__':
    unittest.main()
