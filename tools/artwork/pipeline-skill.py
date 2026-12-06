"""Prepare the supplied art of one code-ready pipeline skill through the canonical transparent-atlas workflow.

    python tools/artwork/pipeline-skill.py fire-cinder-brand

Supply, in tools/artwork/sources/<slug>/ (the folder whose source.json holds the prompts and the 16-frame contract):
  atlas-source.png   4 x 4 transparent frames, read left to right, top to bottom, following source.json
  rune-source.png    a round rune on a transparent square
For a published Shield, the registered face replaces rune-source.png and supplies the orbit and both runes.
The script writes the 2048 x 2048 atlas and both rune sizes at the spec's paths (the same cleanup, edge-colour bleed
and premultiplied resampling every produced skill uses), then validates the 16 cells. See docs/skill-production-pipeline.md.
"""
import argparse
import importlib.util
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
SPECS = REPO / 'Assets/_Aevareth_Monster_Realm/Data/Adventure/Skills/Pipeline/skill-production-specs.json'


def load_builder(name):
    loader = importlib.util.spec_from_file_location(name, HERE / (name + '.py'))
    module = importlib.util.module_from_spec(loader)
    loader.loader.exec_module(module)
    return module


def main(skill_id):
    specs = {s['productionId']: s for s in json.loads(SPECS.read_text(encoding='utf-8'))['skills']}
    shield_faces = load_builder('shield-faces')
    shield_face = shield_faces.load_jobs().get(skill_id)
    s = specs.get(skill_id)
    if s is None and shield_face is None:
        raise SystemExit('Unknown pipeline skill ' + skill_id)
    art = load_builder('moonclaw-rend')
    if shield_face and (s is None or not s.get('shieldMaster')):
        shield_faces.build(shield_face, art)
        return

    sources = REPO / s['artSource']
    required = ('atlas-source.png',) if shield_face else ('atlas-source.png', 'rune-source.png')
    for name in required:
        if not (sources / name).exists():
            raise SystemExit('Supply ' + str(sources / name) + ' (prompts: ' + str(sources / 'source.json') + ')')
    art.SOURCES = str(sources)
    art.SHEET_SOURCE = str(sources / 'atlas-source.png')
    art.RUNE_SOURCE = str(sources / 'rune-source.png')
    art.FINAL_FRAME_ALPHA_GAIN = s.get('finalFrameAlphaGain', 1.0)
    art.ATLAS, art.ICON, art.ICON_SMALL = (str(REPO / s[key]) for key in ('atlas', 'icon', 'smallIcon'))
    Path(art.ATLAS).parent.mkdir(parents=True, exist_ok=True)
    art.build_atlas()
    if shield_face:
        shield_faces.build(shield_face, art)
    else:
        Path(art.ICON).parent.mkdir(parents=True, exist_ok=True)
        art.build_icons()
    import numpy as np
    from PIL import Image
    atlas = Image.open(art.ATLAS)
    alpha = np.asarray(atlas)[..., 3]
    assert alpha.shape == (2048, 2048), alpha.shape
    assert ((alpha > 0) & (alpha <= 25)).mean() < .12, 'too much faint haze'
    for frame in range(16):
        x, y = frame % 4 * 512, frame // 4 * 512
        cell = alpha[y:y + 512, x:x + 512]
        assert max(cell[0].max(), cell[-1].max(), cell[:, 0].max(), cell[:, -1].max()) <= 8, f'frame {frame} touches its cell edge'
        assert (cell > 100).sum() > 100, f'frame {frame} is empty'
    if s.get('shieldMaster') and shield_face is None:
        master_source = sources / 'master-source.png'
        if master_source.is_file():
            art.build_shield_face(master_source, REPO / s['shieldMaster'])
        else:
            # The settled third row contains the clear, fully formed orbit silhouette.
            atlas.crop((1024, 1024, 1536, 1536)).save(REPO / s['shieldMaster'], optimize=True)
    print('Validated sixteen transparent ' + s['name'] + ' frames and two rune sizes.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('skill_id')
    args = parser.parse_args()
    main(args.skill_id)
