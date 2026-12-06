"""Crisp anime / air-skyfang-blitz: Wind gathers into the funnel, bursts into a dive, then a clean kick and pressure rings.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'air-skyfang-blitz'

MARKERS = {'charge': [('wind frame 1', ('Wind gathers underfoot', 0), True),
            ('wind frame 2', ('Wind gathers underfoot', 1), True),
            ('wind frame 3', ('Wind gathers underfoot', 2), True),
            ('wind frame 4', ('Wind gathers underfoot', 3), True),
            ('push-off', 0.14, True),
            ('tornado forms', ('Tornado forms around the monster', 0), True),
            ('vanish into the funnel', 0.37, False),
            ('funnel spins', ('Tornado spins', 0), False)],
 'release': [('funnel bursts', 'release', True)],
 'impact': [('kick and sonic boom', 'contact', True),
            ('boom ring 2', .769444444, True),
            ('boom ring 3', .838888889, True)],
 'block': [('kick cushioned by the ward', 'contact', True)],
 'recovery': [('wisps disperse', 'recovery', False)]}


def score():
    return crisp_score(SKILL_ID, 71000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
