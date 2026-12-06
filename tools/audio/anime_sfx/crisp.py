"""Compose cast cues from authored gestures on the saved animation markers."""
import numpy as np

from . import dsp, foley, gestures, native_gaps
from .score import PHASES, STATUS, SkillScore


def _norm(x):
    return x / (np.max(np.abs(x)) + 1e-12)


def _noise(seconds, seed, lo, hi, decay, attack=.0008):
    n = dsp.samples(seconds)
    x = _norm(dsp.lp(dsp.hp(dsp.noise(n, seed), lo), hi))
    return dsp.fade(x * dsp.ad(n, attack, decay), .0004, .02)


def _position(cue, marker):
    if isinstance(marker, str):
        return 0.0 if marker == cue.phase else cue.at(getattr(cue.score.tl, marker))
    if isinstance(marker, tuple):
        if marker[0] == 'strike':
            return cue.at(cue.score.tl.strike_markers[marker[1]])
        return marker[1] if marker[0] == 'seconds' else cue.frame(marker[0], marker[1])
    return cue.at(marker)


def _texture(voice, n, hz, seed):
    seconds = n / dsp.SR
    if voice in ('reed', 'dart', 'air-blade', 'zip', 'jet', 'ray', 'void-edge'):
        start, end, q, color = {
            'reed': (420, 2440, 1.6, 'pink'), 'dart': (1950, 600, 1.5, 'white'),
            'air-blade': (4250, 540, 1.1, 'white'), 'zip': (3000, 470, 2.6, 'pink'),
            'jet': (780, 3230, 1.6, 'white'), 'ray': (840, 3630, 2.2, 'pink'),
            'void-edge': (1520, 255, 2.0, 'brown'),
        }[voice]
        rate = np.clip(hz / 400, .73, 1.32)
        x = dsp.sweep_band(dsp.noise(n, seed, color), start * rate, end * rate, q)
        return x * dsp.swell(n, 0, min(.049, seconds * .25), seconds * .98)
    if voice in ('feather', 'wingbeat'):
        scale = np.clip(390 / hz, .55, 1.4)
        edge = foley.flap(n, 0, seed, size=scale)
        if voice == 'feather':
            return dsp.hp(edge, 620) + foley.leaves(n, 180, seed + 1, until=.074, bright=.59) * .25
        return edge + foley.flap(n, min(.081, seconds * .38), seed + 1, size=scale * .69) * .48
    if voice in ('root-creak', 'root-split', 'earth-slide'):
        if voice == 'root-creak':
            tension = foley.creak(n, np.linspace(43, 90, n), seed, (hz, hz * 2.1, hz * 5), q=2.6, roughness=.5)
            return tension * dsp.swell(n, 0, seconds * .37, seconds * .9)
        soil = foley.gravel(n, 340, seed + 1, until=seconds * .76) * dsp.ad(n, .009, .071)
        if voice == 'earth-slide':
            return soil + dsp.bp(dsp.noise(n, seed, 'brown'), 280, .72) * dsp.ad(n, .017, .083) * .55
        return foley.wood_snap(n, 0, seed, f0=hz * 2.5, size=.95) + soil * .66
    if voice in ('charge-field', 'spark', 'arc-cut'):
        arcs = foley.crackle(n, 1040 if voice == 'arc-cut' else 415, seed,
                            lo=920 + hz * .5, hi=4800, cluster=4 if voice == 'arc-cut' else 2, ring_q=4.1)
        if voice == 'spark':
            return arcs * dsp.ad(n, .002, .034)
        if voice == 'charge-field':
            roll = dsp.sweep_band(dsp.noise(n, seed + 1, 'brown'), 190, 940, 1.45)
            return (arcs * .46 + roll) * dsp.swell(n, 0, seconds * .45, seconds * .9)
        cut = dsp.fm(np.linspace(hz * 4.8, hz * .86, n), 1.91, .8, n)
        return cut * dsp.ad(n, .0012, .022) * .65 + arcs * dsp.ad(n, .002, .051) * .49
    if voice in ('ember', 'heat', 'flare', 'fireburst', 'sear', 'ash'):
        lo, hi, decay, size = {
            'ember': (740, 3300, .037, .12), 'heat': (185, 1550, .078, .40),
            'flare': (490, 3150, .052, .58), 'fireburst': (200, 1930, .072, .95),
            'sear': (1080, 3710, .060, .24), 'ash': (590, 2480, .041, .06),
        }[voice]
        sparks = foley.crackle(n, 540, seed, lo=lo * 1.4, hi=hi * 1.25, cluster=4, ring_q=2.5)
        air = dsp.sweep_band(dsp.noise(n, seed + 1, 'pink'), hi, lo, .66)
        fuel = air * dsp.ad(n, .003 + .009 * (1 - size), decay) * size
        return fuel + sparks * dsp.expdecay(n, decay) * (.74 - .36 * size)
    if voice in ('puncture', 'wet-mass', 'spray', 'spore', 'venom-pop'):
        size, count, spread, cut = {
            'puncture': (.38, 4, .048, 4100), 'wet-mass': (.86, 7, .097, 1850),
            'spray': (.47, 12, .095, 3200), 'spore': (.24, 3, .128, 2650),
            'venom-pop': (.53, 5, .047, 2830),
        }[voice]
        splash = foley.splash(n, 0, seed, size=size, droplets=count, spread=spread)
        if voice in ('spore', 'venom-pop'):
            radius = 3260.0 / (hz * 2.1)
            splash += foley.bubble(n, .011, radius, gain=.71, rise=.22)
        return dsp.lp(splash, cut)
    if voice in ('claw-rip', 'peck', 'piston', 'gear'):
        if voice == 'claw-rip':
            slash = dsp.sweep_band(dsp.noise(n, seed), 3900, 720, 1.45) * dsp.ad(n, .005, .047)
            return slash + foley.wood_snap(n, 0, seed + 1, f0=hz * 2.25, size=.54) * .69
        if voice == 'peck':
            return foley.seed_tap(n, 0, hz * 1.14, seed) + foley.knock(n, 0, seed + 1, f=hz * 2.8, decay=.014) * .42
        if voice == 'piston':
            meat = foley.thump(n, 0, hz * .83, seed, drop=1.58, decay=.057, harmonics=.7, click=.10)
            return meat + foley.metal(n, .016, hz * 1.39, seed + 1, decay=.032) * .60
        return foley.knock(n, 0, seed, f=hz * 2.1, decay=.011) + foley.knock(n, .023, seed + 1, f=hz * 1.4, decay=.021) * .55
    if voice in ('orbit', 'spiral', 'vortex', 'lens', 'pulse', 'gravity', 'void-impact', 'prism-burst', 'petal'):
        start, end, q, decay = {
            'orbit': (.65, 2.75, 1.4, .075), 'spiral': (4.2, 1.1, 1.15, .087),
            'vortex': (3.6, .56, 1.7, .088), 'lens': (.83, 3.6, 2.45, .060),
            'pulse': (1.55, .83, 2.7, .051), 'gravity': (1.92, .62, 1.6, .073),
            'void-impact': (3.3, .49, 1.6, .067), 'prism-burst': (1.15, 3.45, 2.5, .058),
            'petal': (1.4, 2.15, 1.4, .043),
        }[voice]
        wind = dsp.sweep_band(dsp.noise(n, seed, 'pink'), hz * start, hz * end, q)
        exciter = dsp.fm(np.linspace(hz * start, hz * end, n), 1.47, .63, n)
        if voice in ('gravity', 'void-impact'):
            exciter = foley.thump(n, 0, hz * .68, seed + 1, decay=.069, drop=1.73, harmonics=.65, click=.06)
        if voice in ('prism-burst', 'petal'):
            exciter = foley.glass(n, .012, hz * 1.36, seed + 1, decay=decay * .66)
        envelope = dsp.ad(n, .004 if voice in ('gravity', 'void-impact', 'pulse') else .012, decay)
        return (_norm(wind) * .58 + exciter * .63) * envelope
    if voice.endswith('-guard') and voice != 'vault-guard':
        # The barrier catches the energy in a resonant rim. The reply is kept
        # drier and loses its travelling wash, so contact and deflection differ.
        voice = {
            'bark-guard': 'wood', 'air-guard': 'air', 'grounded-guard': 'iron',
            'heat-guard': 'sear', 'wet-guard': 'undertow', 'hide-guard': 'fiber',
            'prism-guard': 'glass', 'granite-guard': 'stone',
        }[voice]
        rim = foley.knock(n, 0, seed, f=270 + hz * .72, decay=.027)
        shell = dsp.lp(_texture(voice, n, hz * .78, seed + 1), 2950)
        return rim + _norm(shell) * .52 * dsp.expdecay(n, .066)
    return native_gaps.texture(voice, n, hz, seed)


def _hit(cue, name, at, lead, reply, hz, delay, seed, gain, length):
    phase = cue.phase
    n = dsp.samples(length)
    blocked = phase == 'block'
    contact = phase == 'impact'
    settling = phase in ('recovery', 'status-exit')
    closing = phase == 'charge' or settling
    cutoff = 3270 if blocked else 4750 + min(850, hz * 1.2)
    body = _norm(dsp.lp(_texture(lead, n, hz, seed + 2), cutoff))
    tail = np.zeros(n)
    response = _norm(dsp.lp(_texture(reply, n, hz * 1.13, seed + 3), cutoff - 360))
    dsp.place(tail, response, delay * (.66 if blocked else 1), gain=.39 if contact else .31)
    if contact and cue.score.attacking:
        # The impact body fills the midrange beneath the material, audible on
        # a small speaker even for low pitches. The material still leads.
        press = foley.thump(n, 0, 91 + hz * .24, seed + 5, decay=.038 + delay * .49,
                            drop=1.32, harmonics=.74, click=.045)
        grit = _noise(length, seed + 6, 310 + hz * .31, 1730 + hz, .052 + delay * .28, .003)
        body = body * .84 + _norm(press) * .39 + grit * .51
    if closing:
        body *= dsp.expdecay(n, .038 if settling else .019)
        tail *= dsp.expdecay(n, .061 if settling else .038)
    if blocked:
        body *= .78
        tail *= .58
    # A single short early reflection gives the reply depth without masking the next strike.
    relief = .013 + delay * .36
    if contact or phase == 'release':
        dsp.place(tail, dsp.lp(body, 2450), relief, gain=.13 if contact else .09)
    attack = _noise(length, seed, 340 + hz * 1.13, cutoff, .005 + delay * .07)
    cue.hit(name, at, attack * (.57 if contact else .69), body, tail, gain=gain)


def score(skill_id, seed, arrangement, s=None):
    s = s if s is not None else SkillScore(skill_id)
    profile = gestures.SCORES.get(skill_id) or native_gaps.SCORES[skill_id]
    base_hz, reply_delay, pairs = profile
    for phase, events in arrangement.items():
        cue = s.cue(phase)
        index = (PHASES + STATUS).index(phase)
        lead, reply = pairs[index].split()
        phase_seed = seed + index * 137
        charge = phase == 'charge'
        release = phase == 'release'
        settling = phase in ('recovery', 'status-exit')
        contact = phase == 'impact'
        block = phase == 'block'

        if charge:
            tension = _norm(_texture(lead, cue.n, base_hz * .81, phase_seed + 91))
            grains = foley.crumple(cue.n, 215 + base_hz, phase_seed + 93,
                                   lo=580 + base_hz * .7, hi=2900 + base_hz * 1.2,
                                   bands=5, grain=.0025)
            breath = foley.whoosh(cue.n, 0, cue.length * .65, cue.length, phase_seed + 92,
                                 f_lo=175 + base_hz, f_hi=1100 + base_hz * 2.1, q=.72,
                                 flutter=.22, flutter_rate=9 + base_hz / 37)
            buildup = (tension * .035 + _norm(grains) * .13) * dsp.swell(cue.n, 0, cue.length * .60, cue.length)
            cue.add(buildup, layer=lead + ' tension')
            cue.add(_norm(breath), gain=.078, layer='moving air under ' + lead)

        beats = [(name, _position(cue, marker), verified) for name, marker, verified in events]
        if release and not any(verified and abs(at) < .00001 for _, at, verified in beats):
            beats.insert(0, ('release', 0.0, True))
        if not any(verified for _, _, verified in beats):
            n = dsp.samples(min(.19, cue.length))
            farewell = _norm(_texture(lead, n, base_hz, phase_seed))
            cue.add(farewell * dsp.ad(n, .014, .039), layer=lead + ' settles')
        length = .17 if charge or settling or block else .268 + reply_delay * .50
        if release:
            length = min(.56, cue.length)
        if contact and not s.attacking:
            cue.trim = -1.6
        for beat, (name, at, verified) in enumerate(beats):
            if not verified:
                cue.beat(name, at, verify=False)
                continue
            at = 0.0 if abs(at) < .00001 else at
            pitch = (1.0, 1.14, .91, 1.22)[beat % 4]
            if lead in ('heartwood-break', 'snow-crush', 'thunder-snap', 'piston'):
                pitch = (1.12, 1.0, .86, .77)[beat % 4]
            hz = base_hz * pitch * (.78 if block else .89 if settling else 1)
            gain = .62 if charge else .48 if settling else .82 if release else 1.0
            if contact or block:
                gain *= (1, .87, 1.08, 1.13)[beat % 4]
            if any(edge in name for edge in ('boom ring', 'rings collapse', 'husk', 'chip 1')):
                gain *= .46
            # The next visual beat must have space for its own attack.
            gap = min((later - at for _, later, verified in beats if verified and later > at + .001), default=length)
            event_length = max(.016, min(length, gap + .012, cue.length - at))
            _hit(cue, name, at, lead, reply, hz, reply_delay, phase_seed + beat * 23, gain, event_length)
        cue.tail_fade = .025 if charge or release else .065
        cue.notes = lead + ' with ' + reply + ' response, synchronized to ' + phase
    return s
