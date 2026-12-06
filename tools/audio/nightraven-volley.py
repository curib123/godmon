"""Crisp anime / dark-nightraven-volley: A gathered feather rush, fluttering flight and three short beak-like starburst contacts.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'dark-nightraven-volley'

MARKERS = {'charge': [('sigil frame 1', ('Eclipse sigil winds up', 0), True),
            ('sigil frame 2', ('Eclipse sigil winds up', 1), True),
            ('sigil frame 3', ('Eclipse sigil winds up', 2), True),
            ('sigil frame 4', ('Eclipse sigil winds up', 3), True),
            ('ravens break out', ('Ravens break out', 0), True)],
 'release': [('breakout frame 2', ('Ravens break out', 1), False),
             ('breakout frame 3', ('Ravens break out', 2), False)],
 'impact': [('starburst 1', 'contact', True),
            ('starburst 2', .62, True),
            ('starburst 3', .66, True)],
 'block': [('raven deflected 1', 'contact', True),
           ('raven deflected 2', .62, True),
           ('raven deflected 3', .66, True)],
 'recovery': [('smoke disperses', 'recovery', False)]}


def score():
    return crisp_score(SKILL_ID, 74000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
