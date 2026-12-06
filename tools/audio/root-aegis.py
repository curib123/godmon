"""Crisp anime / grass-root-aegis: Bark plates interlock into a solid wooden barrier; short absorbed-hit knocks.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'grass-root-aegis'

MARKERS = {'charge': [('bark plate 1', 'preparation', True),
            ('bark plate 2', ('Interlocking bark plates', 1), True),
            ('bark plate 3', ('Interlocking bark plates', 2), True),
            ('bark plate 4', ('Interlocking bark plates', 3), True),
            ('bark plate 5', ('Interlocking bark plates', 4), True)],
 'release': [('bark plate 6', ('Interlocking bark plates', 5), True),
             ('bark plate 7', ('Interlocking bark plates', 6), True),
             ('bark plate 8', ('Interlocking bark plates', 7), True)],
 'impact': [('amber seal', 'contact', True)],
 'block': [('bark knock', 'contact', True)],
 'recovery': [('bark settles', 'recovery', False)],
 'status-hit': [('shield absorbs', ('seconds', 0.0), True)],
 'status-exit': [('bark cracks 1', ('seconds', 0.05), True),
                 ('bark cracks 2', ('seconds', 0.16), False),
                 ('bark cracks 3', ('seconds', 0.27), False)]}


def score():
    return crisp_score(SKILL_ID, 66000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
