"""Crisp anime / dark-moonclaw-rend: Low shadow air, a pounce, three close claw rips and a weightier final slam.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'dark-moonclaw-rend'

MARKERS = {'charge': [('wolf frame 1', ('Shadow wolf gathers', 0), True),
            ('wolf frame 2', ('Shadow wolf gathers', 1), True),
            ('wolf frame 3', ('Shadow wolf gathers', 2), True),
            ('wolf frame 4', ('Shadow wolf gathers', 3), True)],
 'release': [('pounce', 'release', True), ('paws land', .5, True)],
 'impact': [('rend', 'contact', True), ('rend', 0.565, True), ('rend', 0.61, True), ('slam', 0.645, True)],
 'block': [('guarded rend 1', 'contact', True),
           ('guarded rend 2', 0.565, True),
           ('guarded rend 3', 0.61, True),
           ('guarded slam', 0.645, True)],
 'recovery': [('reformed', 0.95, True)]}


def score():
    return crisp_score(SKILL_ID, 72000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
