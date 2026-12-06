"""Prepare the registered elemental Shield faces from their transparent source artwork."""
import argparse
import importlib.util
import json
import shutil
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
ART_MANIFEST = HERE / 'sources/shield-faces.json'
ICONS = REPO / 'Assets/_Aevareth_Monster_Realm/Art/UI/Generated/Icons/Skills'


def load_jobs():
    return {entry['skill']: entry for entry in json.loads(ART_MANIFEST.read_text(encoding='utf-8'))}


def build(job, art):
    master = REPO / job['asset']
    art.build_shield_face(REPO / job['source'], master)
    rune = ICONS / f"rune_{job['skill']}.png"
    small = ICONS / f"rune_{job['skill']}-small.png"
    shutil.copyfile(master, rune)
    if small.with_suffix('.png.meta').is_file():
        art.RUNE_SOURCE = str(master)
        art.ICON_SMALL = str(small)
        art.build_icons(include_large=False)
    print(job['skill'], 'created its Shield face and skill artwork.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('skills', nargs='*')
    args = parser.parse_args()
    jobs = load_jobs()
    unknown = set(args.skills).difference(jobs)
    if unknown:
        parser.error('Unknown Shield artwork: ' + ', '.join(sorted(unknown)))
    loader = importlib.util.spec_from_file_location('shield_source_art', HERE / 'moonclaw-rend.py')
    art = importlib.util.module_from_spec(loader)
    loader.loader.exec_module(art)
    for skill_id in args.skills or jobs:
        build(jobs[skill_id], art)


if __name__ == '__main__':
    main()
