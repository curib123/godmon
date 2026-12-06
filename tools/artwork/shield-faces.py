"""Prepare the registered elemental Shield faces from their transparent source artwork."""
import argparse
import importlib.util
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
ART_MANIFEST = HERE / 'sources/shield-faces.json'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('skills', nargs='*')
    args = parser.parse_args()
    jobs = {entry['skill']: entry for entry in json.loads(ART_MANIFEST.read_text(encoding='utf-8'))}
    unknown = set(args.skills).difference(jobs)
    if unknown:
        parser.error('Unknown Shield artwork: ' + ', '.join(sorted(unknown)))
    loader = importlib.util.spec_from_file_location('shield_source_art', HERE / 'moonclaw-rend.py')
    art = importlib.util.module_from_spec(loader)
    loader.loader.exec_module(art)
    for id in args.skills or jobs:
        job = jobs[id]
        art.build_shield_face(REPO / job['source'], REPO / job['asset'])
        print(id, 'created a 512 px transparent Shield face.')


if __name__ == '__main__':
    main()
