"""Original five-phase (plus status) cues for every code-ready pipeline skill, composed from its production spec.

The spec (Data/Adventure/Skills/Pipeline/skill-production-specs.json) names the element, category, motion and
phase accents that PipelineSkillProduction.cs authors into the prefab. Before the prefab exists the score uses a
timeline rebuilt from the spec with the same track timings (bootstrap); afterwards the regular renderer reads the saved
prefab, so the cues stay locked to whatever the designer tunes in the Inspector. Each skill gets its own seeds,
beats and material blend: no skill reuses another skill's sequence.
"""
import json
import os
import zlib

from . import crisp, native_gaps
from .score import SkillScore
from .unity_yaml import REPO, ROOT

SPECS = os.path.join(ROOT, 'Data', 'Adventure', 'Skills', 'Pipeline', 'skill-production-specs.json')
KINDS = {'Ranged': 0, 'Direct': 1, 'Buff': 2, 'Shield': 3, 'Debuff': 4}
VOLLEY_STAGGER = {'furnace-gates': .097, 'stormsmith-chain': .105, 'venom-garden': .112, 'magnetic-siege': .102}


def specs():
    with open(SPECS, encoding='utf-8') as handle:
        return {s['productionId']: s for s in json.load(handle)['skills']}


def spec(skill_id):
    found = specs().get(skill_id)
    if found is None:
        raise KeyError(skill_id + ' is not a pipeline skill')
    return found


def track_windows(s):
    """(start, end, frames) per cast sprite track, mirroring PipelineSkillProduction.cs."""
    r, c, v, p = s['release'], s['contact'], s['recovery'], s['preparation']
    category = s['category']
    if s['motion'] == 'heartwood-cadence':
        return [(p, r, 4), (r, v, 13), (v, .98, 4)]
    if s['motion'] == 'clearvault-ward':
        return [(p, r, 3), (r, v, 10), (v, .98, 2)]
    if s['motion'] == 'world-tree':
        return [(p, r, 4), (r, r + (c - r) * .72, 4), (c, v, 4)]
    if s['motion'] == 'godspeed':
        last = s['strikeMarkers'][-1]
        return [(.03, r, 4), (r, last + .035, 4), (c, v, 4), (v, .98, 4)]
    if s['motion'] in ('zenith-ray', 'pressure-beam', 'heliograph'):
        return [(p, r, 4), (r, v, 4), ((p + r) * .5, c, 4), (v, .98, 4)]
    if s['motion'] in VOLLEY_STAGGER:
        return [(.02, r, 4), (r, c, 4), (c, v, s['hits'])]
    if s['motion'] in ('briar-labyrinth', 'tidal-grave', 'blue-shelf', 'unspoken-sentence',
                       'four-fangs', 'fable-concertina', 'world-geode', 'silent-frequency'):
        return [(p, r, 4), (r, min(v, c + .12 / s['duration']), 8), (v, .985, 4)]
    if s['productionId'] in native_gaps.STORM_SCORES:
        last = (s.get('strikeMarkers') or [c])[-1]
        return [(p, r, 4), (r, min(v, last + .12 / s['duration']), 8), (v, .985, 4)]
    if s['motion'] in ('ground-crown', 'mirror-bloom', 'grid-shear', 'undertow-collapse', 'wyrmcoil', 'alloy-reforge'):
        return [(.03, r, 4), (r, c, 4), (v, .98, 4)]
    if category == 'Ranged':
        if s['motion'] == 'falling':
            return [(.04, r, 4), (r, c, 8), (c, v, 1)]
        if s['productionId'] == 'metal-ferric-salvo':
            return [(.02, r, 4), (r, c, 4), (c, v, s['hits'])]
        return [(.02, r, 4), (r, c, 4), (c, .76, 4), (.76, .98, 4)]
    if category == 'Direct':
        return [(.03, r, 4), (r, c, 4), (c, .70, 4), (v, .98, 4)]
    if category == 'Debuff':
        return [(.02, r, 4), (r, c, 4), (c, .95, 4)]
    return [(p, r, 4), (r, c, 4), (c, .92, 4)]


class SpecTimeline:
    """The subset of unity_yaml.SkillTimeline that SkillScore and Cue use, rebuilt from a spec."""

    def __init__(self, s):
        self.skill_id = s['productionId']
        self.kind = KINDS[s['category']]
        self.duration = float(s['duration'])
        self.preparation, self.release = float(s['preparation']), float(s['release'])
        self.contact, self.recovery = float(s['contact']), float(s['recovery'])
        self.sprites = []
        windows = track_windows(s)
        for name, (start, end, frames) in zip(s['tracks'], windows[:2]):
            fps = frames / max(.05, (end - start) * self.duration)
            self.sprites.append({'name': name, 'start': start, 'end': end, 'fps': fps, 'frames': frames,
                                 'suppressed': False, 'end_at_contact': False, 'anchor': 0, 'loop': False})
        start, end, beats = windows[2]
        hits = int(s['hits'])
        if hits > beats:
            end, beats = self.recovery, hits
        self.strike_markers = s.get('strikeMarkers') or (
            [start + i * (end - start) / beats for i in range(hits)] if hits > 1 else [])

    def frame_time(self, track, frame):
        return track['start'] + frame / (track['fps'] * self.duration)

    def sprite(self, fragment):
        for track in self.sprites:
            if fragment.lower() in track['name'].lower():
                return track
        raise KeyError(self.skill_id + ' has no sprite track named like ' + fragment)


def _paths(s):
    prefix = os.path.join(REPO, *s['audioPrefix'].split('/'))
    return {phase: prefix + phase + '.wav' for phase in s['phases']}


def arrangement(s):
    t = s['tracks']
    attack = s['category'] in ('Ranged', 'Direct') or s['category'] == 'Debuff'
    block_name = {
        'metal-alloy-reforge': 'plates meet resistance',
        'glass-clearvault-ward': 'vault damps the blow',
    }.get(s['productionId'], 'shield catches ' + s['name'].lower())
    charge_peak = track_windows(s)[0][2] - 1
    events = {
        'charge': [(t[0] + ' begins', (t[0], 0), True), (t[0] + ' peaks', (t[0], charge_peak), True)],
        'release': [(t[1], 'release', True)],
        'impact': [(t[2], 'impact', True)],
        'block': [(block_name, 'block', True)],
        'recovery': [(t[3] if attack or s['motion'] in ('alloy-reforge', 'clearvault-ward') else t[2] + ' settles', 'recovery', True)],
    }
    if s['category'] == 'Direct':
        travel = (s['release'] + s['contact']) / 2 if s['motion'] == 'godspeed' else (t[1], 2)
        events['release'].append((t[1] + ' travel', travel, False))
    if s['productionId'] == 'metal-ferric-salvo' or s['motion'] in VOLLEY_STAGGER:
        stagger = VOLLEY_STAGGER.get(s['motion'], .065)
        for index in range(1, s['hits']):
            name = 'Wedge' if s['productionId'] == 'metal-ferric-salvo' else t[1]
            events['release'].append((f'{name} {index + 1} releases', s['release'] + index * stagger, True))
    for hit in range(1, max(1, int(s['hits']))):
        events['impact'].append((t[2] + ' hit ' + str(hit + 1), ('strike', hit), True))
        events['block'].append(('shield catches ' + s['name'].lower() + ' hit ' + str(hit + 1), ('strike', hit), True))
    if s['persistent']:
        events['status-hit'] = [(t[3] + ' reacts', 'status-hit', True)]
        events['status-exit'] = [(t[3] + ' fades', 'status-exit', True)]
    return events


def score(skill_id, bootstrap=None):
    """Compose the skill's cues. `bootstrap` (default: when the prefab does not exist yet) times them from the spec."""
    s = spec(skill_id)
    if bootstrap is None:
        bootstrap = not os.path.exists(os.path.join(REPO, *s['prefab'].split('/')))
    seed = 40000 + zlib.crc32(skill_id.encode('utf-8')) % 50000
    designed = SkillScore(skill_id, SpecTimeline(s), _paths(s)) if bootstrap else SkillScore(skill_id)
    events = arrangement(s)
    composed = crisp.score(skill_id, seed, events, s=designed)
    if int(s['hits']) > 1:
        for phase in ('impact', 'block'):
            cue = composed.cues[phase]
            cue.segment_boundaries = tuple(b['seconds'] for b in cue.beats if b['verify'] and b['seconds'] > 0)
    return composed


class Module:
    """Duck-typed stand-in for a tools/audio/<skill>.py module, used by render-skill-sfx.py."""

    def __init__(self, skill_id):
        self.SKILL_ID = skill_id

    def score(self):
        return score(self.SKILL_ID)
