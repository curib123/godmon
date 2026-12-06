"""Crisp anime / psychic-orbitfall-breaker: Compressed air rings, orbital rush, precise spiral/sweep contacts and a heavy gravity smash.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'psychic-orbitfall-breaker'

MARKERS = {'charge': [('ring 1 gathers', ('Gravity rings gather', 0), True),
            ('ring 2 gathers', ('Gravity rings gather', 1), True),
            ('ring 3 gathers', ('Gravity rings gather', 2), True),
            ('ring 4 gathers', ('Gravity rings gather', 3), True)],
 'release': [('orbital launch', 'release', True), ('top of the arc', 0.4, False)],
 'impact': [('spiral strike', 'contact', True),
            ('crescent sweep', 0.635, True),
            ('gravity smash', .72, True)],
 'block': [('deflected strike 1', 'contact', True),
           ('deflected strike 2', 0.635, True),
           ('deflected strike 3', .72, True)],
 'recovery': [('rings collapse 1', 'recovery', True), ('rings collapse 2', ('Rings collapse', 1), True)]}


def score():
    return crisp_score(SKILL_ID, 73000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
