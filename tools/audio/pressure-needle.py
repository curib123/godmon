"""Crisp anime / water-pressure-needle: Water gathers without whistles, a narrow jet launches, a sharp wet slap disperses.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'water-pressure-needle'

MARKERS = {'charge': [('needle forms', ('Pressure needle', 0), True)],
 'release': [('jet fires', 'release', True)],
 'impact': [('precision splash', 'contact', True)],
 'block': [('needle bursts on the ward', 'contact', True)],
 'recovery': [('settles', 0.965, False)]}


def score():
    return crisp_score(SKILL_ID, 69000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
