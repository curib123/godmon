"""Crisp anime / grass-seed-lance: Heartwood tension, a narrow shaft launch, a firm puncture and light husk fragments.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'grass-seed-lance'

MARKERS = {'charge': [('seed 1 aligns', ('Seeds align tip to tail', 0), True),
            ('seed 2 aligns', ('Seeds align tip to tail', 1), True),
            ('seed 3 aligns', ('Seeds align tip to tail', 2), True),
            ('seed 4 aligns', ('Seeds align tip to tail', 3), True)],
 'release': [('heartwood launch', 'release', True), ('string thrums', ('Taut heartwood launch', 1), True)],
 'impact': [('puncture', 'contact', True)],
 'block': [('ricochet', 'contact', True)],
 'recovery': [('husk 1', 'recovery', True),
              ('husk 2', .879537786, True),
              ('husk 3', .939720742, True)]}


def score():
    return crisp_score(SKILL_ID, 68000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
