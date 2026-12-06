"""Crisp anime / grass-leaf-dart: Dry leaf flicks, a quick throw, a fine fibrous thwack and falling chips.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'grass-leaf-dart'

MARKERS = {'charge': [('leaf 1 gathers', ('Six leaves gathering', 0), True),
            ('leaf 2 gathers', ('Six leaves gathering', 1), True),
            ('leaf 3 gathers', ('Six leaves gathering', 2), True),
            ('leaf sharpened', 0.373, True)],
 'release': [('dart thrown', 'release', True),
             ('dart tips into its dive', 0.627, True),
             ('crest', 0.535, False)],
 'impact': [('leaf thwack', 'contact', True)],
 'block': [('leaf glances off the ward', 'contact', True)],
 'recovery': [('chip 1', 'recovery', True),
              ('chip 2', ('seconds', .1), False),
              ('chip 3', ('seconds', .2), False),
              ('chip 4', ('seconds', .3), False)]}


def score():
    return crisp_score(SKILL_ID, 63000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
