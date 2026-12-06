"""Venom Rupture: dry spine tension, a shoulder rush and wet pressure release.

Original deterministic material arrangement. Saved sprite tracks and SkillScore's
contact hold own every beat; the optional combo replaces the normal impact on the
same voice with one additional, short pressure pop.
"""
import numpy as np
from anime_sfx import dsp, foley
from anime_sfx.score import SkillScore

SKILL_ID = 'poison-venom-rupture'


def norm(signal):
    return signal / (np.max(np.abs(signal)) + 1e-12)


def score():
    s = SkillScore(SKILL_ID)
    charge = s.cue('charge')
    n = charge.n
    charge.notes = 'Dry toxic spines flex and lock around the still-visible caster; no sustained pitched carrier.'
    tension = foley.crumple(n, 580, 89301, lo=360, hi=3600, bands=5, grain=.004)
    tension += foley.bubbles(n, 27, 89302, r_min=2.3, r_max=6.0, rise=.22) * .24
    charge.add(norm(tension) * dsp.swell(n, 0, charge.length * .62, charge.length), gain=.21,
               layer='dry toxic-spine tension')
    for frame in range(4):
        at = charge.frame('Toxin spines gather', frame)
        charge.beat('toxin spine locks ' + str(frame + 1), at, verify=frame in (0, 3))
        charge.add(norm(foley.wood_snap(n, 0, 89311 + frame, f0=430 + frame * 65, size=.4)), at, .28,
                   'short spine flex')

    release = s.cue('release')
    n = release.n
    release.notes = 'One close shoulder push leads a short low hiss; the caster travels to the target.'
    release.beat('venom shoulder launch', release.frame('Venom shoulder rush', 0))
    release.add(norm(foley.wood_snap(n, 0, 89331, f0=465, size=.72)), gain=.47, layer='spines snap forward')
    rush = dsp.sweep_band(dsp.noise(n, 89332, 'pink'), 1890, 390, .79)
    release.add(norm(rush) * dsp.swell(n, 0, .065, release.length * .92),
                gain=.49, layer='downward lunge hiss')
    release.add(norm(foley.crumple(n, 320, 89333, lo=550, hi=3400, bands=4, grain=.002)) * dsp.expdecay(n, .11),
                gain=.14, layer='spines cutting air')

    impact = s.cue('impact')
    n = impact.n
    impact.notes = 'One body puncture and wet pressure rupture; later liquid and spine scatter is decorative.'
    impact.beat('spine puncture and rupture', impact.at(s.tl.contact))
    impact.add(norm(foley.thump(n, 0, 173, 89351, drop=1.58, decay=.056, harmonics=.66, click=.12)), gain=.63,
               layer='body puncture')
    impact.add(norm(foley.wood_snap(n, 0, 89352, f0=610, size=.6)), gain=.36, layer='toxic spine crack')
    splash = foley.splash(n, 0, 89353, size=.79, droplets=8, spread=.09)
    impact.add(norm(dsp.lp(splash, 3600)) * dsp.expdecay(n, .095), .013, .57, 'wet venom pressure rupture')
    scatter = impact.at(.68)
    impact.beat('liquid and spine scatter', scatter)
    impact.add(norm(foley.knock(n, 0, 89354, f=1850, decay=.006)), scatter, .16, 'scattered spine edge')
    impact.add(norm(foley.bubbles(n, 95, 89355, r_min=.8, r_max=3.4)) * dsp.expdecay(n, .035),
               scatter, .11, 'scattered venom drops')

    block = s.cue('block')
    n = block.n
    block.notes = 'A padded shield knock and dry deflection; no successful puncture or Poison combo layer.'
    block.beat('shield catches the spines', 0)
    block.add(norm(foley.knock(n, 0, 89371, f=486, decay=.031)), gain=.63, layer='shield knock')
    block.add(norm(foley.wood_snap(n, 0, 89372, f0=770, size=.39)), .013, .32, 'deflected dry spines')
    block.add(norm(dsp.lp(foley.crumple(n, 260, 89373, lo=650, hi=3600, bands=4, grain=.002), 2800)) *
              dsp.expdecay(n, .055), gain=.16, layer='shield-side debris')

    recovery = s.cue('recovery')
    n = recovery.n
    recovery.notes = 'Spent spines loosen and dissolve as the caster returns to its exact anchor.'
    recovery.beat('spent spines dissolve', recovery.frame('Spent spines dissolve', 0))
    recovery.add(norm(foley.knock(n, 0, 89391, f=587, decay=.013)), gain=.37, layer='spines release')
    recovery.add(norm(foley.crumple(n, 420, 89392, lo=380, hi=3900, bands=5, grain=.0025)) *
                 dsp.expdecay(n, .048), gain=.28, layer='dry spine dissolution')
    recovery.add(norm(foley.whoosh(n, 0, .018, min(.17, recovery.length * .7), 89393, f_lo=250, f_hi=1300, q=.55)),
                 gain=.13, layer='spent venom exhale')

    combo = s.cue('combo-impact')
    combo.add(impact.x.copy())
    combo.beats = [dict(beat) for beat in impact.beats]
    combo.layers = list(impact.layers)
    combo.notes = 'Confirmed Poison consumption adds one short pressure pop at the existing puncture; one gameplay hit.'
    combo.add(norm(foley.thump(combo.n, 0, 155, 89411, drop=2.04, decay=.046, harmonics=.72, click=.08)),
              .033, .53, 'consumed Poison pressure pop')
    combo.add(norm(dsp.lp(foley.splash(combo.n, 0, 89412, size=.35, droplets=2, spread=.035), 2900)) *
              dsp.expdecay(combo.n, .025), gain=.18, layer='compressed venom release')
    return s


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
