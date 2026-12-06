"""Prepare the supplied art of one code-ready pipeline skill through the canonical transparent-atlas workflow.

    python tools/artwork/pipeline-skill.py fire-cinder-brand

Supply, in tools/artwork/sources/<slug>/ (the folder whose source.json holds the prompts and the 16-frame contract):
  atlas-source.png   4 x 4 transparent frames, read left to right, top to bottom, following source.json
  rune-source.png    a round rune on a transparent square
  master-source.png optional separate transparent master for an individual Shield orbit
The script writes the 2048 x 2048 atlas and both rune sizes at the spec's paths (the same cleanup, edge-colour bleed
and premultiplied resampling every produced skill uses), then validates the 16 cells. See docs/skill-production-pipeline.md.
For an elemental Shield, --legacy-atlas exports the archived atlas to Builds without changing the game assets.
"""
import argparse
import importlib.util
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
SPECS = REPO / 'Assets/_Aevareth_Monster_Realm/Data/Adventure/Skills/Pipeline/skill-production-specs.json'


def main(skill_id, legacy_atlas=False):
    specs = {s['productionId']: s for s in json.loads(SPECS.read_text(encoding='utf-8'))['skills']}
    if skill_id not in specs:
        raise SystemExit('Unknown pipeline skill ' + skill_id)
    s = specs[skill_id]
    modern_shield = s['category'] == 'Shield' and not s.get('shieldMaster') and (REPO / 'Assets/_Aevareth_Monster_Realm/Data/Adventure/Skills/ElementalShields'
                                                  / (s['element'] + '.asset')).is_file()
    if legacy_atlas and not modern_shield:
        raise SystemExit('--legacy-atlas applies only to migrated elemental Shields.')
    if modern_shield and not legacy_atlas:
        raise SystemExit('This Shield uses an elemental master. Use --legacy-atlas to export the historical atlas outside Assets.')
    sources = REPO / s['artSource']
    required = ('atlas-source.png',) if legacy_atlas else ('atlas-source.png', 'rune-source.png')
    for name in required:
        if not (sources / name).exists():
            raise SystemExit('Supply ' + str(sources / name) + ' (prompts: ' + str(sources / 'source.json') + ')')
    module = importlib.util.spec_from_file_location('skill_art', HERE / 'moonclaw-rend.py')
    art = importlib.util.module_from_spec(module)
    module.loader.exec_module(art)
    art.SOURCES = str(sources)
    art.SHEET_SOURCE = str(sources / 'atlas-source.png')
    art.RUNE_SOURCE = str(sources / 'rune-source.png')
    art.FINAL_FRAME_ALPHA_GAIN = s.get('finalFrameAlphaGain', 1.0)
    art.ATLAS, art.ICON, art.ICON_SMALL = (str(REPO / s[key]) for key in ('atlas', 'icon', 'smallIcon'))
    if legacy_atlas:
        art.ATLAS = str(REPO / 'Builds/LegacyShieldArt' / skill_id / Path(art.ATLAS).name)
    Path(art.ATLAS).parent.mkdir(parents=True, exist_ok=True)
    art.build_atlas()
    if not legacy_atlas:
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
    if s.get('shieldMaster'):
        master_source = sources / 'master-source.png'
        if master_source.is_file():
            rgb, coverage = art.clean(str(master_source))
            rgb, coverage = art.resize_premultiplied(rgb, coverage, 512)
            master = Image.fromarray((np.dstack([art.bleed(rgb, coverage), coverage]) * 255 + .5).astype("uint8"), "RGBA")
        else:
            # The settled third row contains the clear, fully formed orbit silhouette.
            master = atlas.crop((1024, 1024, 1536, 1536))
        master.save(REPO / s['shieldMaster'], optimize=True)
    print('Validated sixteen transparent ' + s['name'] + ' frames'
          + (f' at {art.ATLAS}.' if legacy_atlas else ' and two rune sizes.'))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('skill_id')
    parser.add_argument('--legacy-atlas', action='store_true', help='Export the previous atlas for a migrated Shield outside Unity Assets.')
    args = parser.parse_args()
    main(args.skill_id, args.legacy_atlas)
