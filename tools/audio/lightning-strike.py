"""Crisp anime / electric-lightning-strike: Charged air, a descending bolt, a bright crack and a compact thunder body.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'electric-lightning-strike'

MARKERS = {'charge': [('storm frame 1', ('Electric buildup overhead', 0), True),
            ('storm frame 2', ('Electric buildup overhead', 1), True),
            ('storm frame 3', ('Electric buildup overhead', 2), True),
            ('storm frame 4', ('Electric buildup overhead', 3), True),
            ('storm frame 5', ('Electric buildup overhead', 4), True),
            ('storm frame 6', ('Electric buildup overhead', 5), True)],
 'release': [('bolt forms', 'release', True)],
 'impact': [('lightning strike', 'contact', True)],
 'block': [('bolt meets the ward', 'contact', True)],
 'recovery': [('static fades', 'recovery', False)]}


def score():
    return crisp_score(SKILL_ID, 70000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
