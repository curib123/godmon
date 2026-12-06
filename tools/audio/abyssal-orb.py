"""Original layered anime dark charge, compressed launch/travel, contact, guard and recovery; existing score/mastering."""
from pathlib import Path
from types import SimpleNamespace

from anime_sfx.crisp import score as crisp_score
from anime_sfx.score import SkillScore

SKILL_ID = 'dark-abyssal-orb'
MARKERS = {
    'charge': [('vortex opens', .03, True), ('energy concentrates', .30, False), ('orb seals', 1.5 / 2.7, True)],
    'release': [('abyssal launch', 'release', True), ('accelerating shadow wake', 1.87 / 2.7, False)],
    'impact': [('orb contact', 'contact', True)],
    'block': [('orb absorbed by guard', 'contact', True)],
    'recovery': [('shadow disperses', 'recovery', True)],
}


def score():
    prefab = Path('Assets/_Aevareth_Monster_Realm/Prefabs/Skills') / (SKILL_ID + '.prefab')
    if prefab.exists():
        designed = SkillScore(SKILL_ID)
    else:
        timeline = SimpleNamespace(kind=0, duration=2.7, preparation=.04, release=1.7 / 2.7,
                                   contact=2.1 / 2.7, recovery=2.5 / 2.7)
        prefix = Path('Assets/_Aevareth_Monster_Realm/Audio/Skills/V2')
        designed = SkillScore(SKILL_ID, timeline, {p: str(prefix / (SKILL_ID + '-' + p + '.wav')) for p in MARKERS})
    return crisp_score(SKILL_ID, 91623, MARKERS, s=designed)


if __name__ == '__main__':
    import os, runpy, sys
    sys.argv[1:1] = [SKILL_ID]
    runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render-skill-sfx.py'), run_name='__main__')
