"""Crisp anime / electric-lightning-dash: Sparse arcs, a rushing dash and one tight electrical crack with body.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'electric-lightning-dash'

MARKERS = {'charge': [('charge frame 1', ('Lightning charge', 0), True),
            ('charge frame 2', ('Lightning charge', 1), True),
            ('charge frame 3', ('Lightning charge', 2), True),
            ('charge frame 4', ('Lightning charge', 3), True),
            ('crouch', 0.2, True)],
 'release': [('thunder-crack launch', 'release', True)],
 'impact': [('thunderburst', 'contact', True)],
 'block': [('dash meets the ward', 'contact', True)],
 'recovery': [('static fades', 'recovery', False)]}


def score():
    return crisp_score(SKILL_ID, 64000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
