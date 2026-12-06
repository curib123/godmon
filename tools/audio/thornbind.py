"""Crisp anime / grass-thornbind: Fibres whip and clasp, followed by a tight thorn-knot snap and restrained recoil.

Frame references are read from the saved prefab; SkillScore applies the real impact hold.
"""
from anime_sfx.crisp import score as crisp_score

SKILL_ID = 'grass-thornbind'

MARKERS = {'charge': [('briars creep 1', 'preparation', True),
            ('briars creep 2', ('Creeping ground briars', 1), True),
            ('briars creep 3', ('Creeping ground briars', 2), True),
            ('briars creep 4', ('Creeping ground briars', 3), True)],
 'release': [('clasp 1', 'release', True),
             ('clasp 2', ('Asymmetric thorn clasp', 1), True),
             ('clasp 3', ('Asymmetric thorn clasp', 2), True),
             ('clasp 4', ('Asymmetric thorn clasp', 3), True)],
 'impact': [('thorn knot cinches', 'contact', True), ('knot tightens', .744642857, True)],
 'block': [('thorns grate on the ward', 'contact', True)],
 'recovery': [('grip settles', 'recovery', False)]}


def score():
    return crisp_score(SKILL_ID, 67000, MARKERS)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [os.path.basename(__file__)[:-3]]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
