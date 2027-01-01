#!/usr/bin/env python3
"""Bundled content stays out of the player, checked without Unity or a licence.

An asset with a bundle name in its .meta - a song, its audio, the song library -
is loaded out of its bundle by name. If a scene in the build, or anything under a
Resources folder, still references it, Unity builds a second copy into the player:
the APK carries the song after all, memory holds it twice, and nothing on screen
looks wrong. One drag in the Inspector is enough.

The small data is meant to be in both: operators, items, stories and banners stay
under Resources for an APK with no release, and carry the bundle name of that same
folder, so a release brings newer ones. Those are loaded by name too. A reference to
one from outside its own bundle would go on showing the APK's copy, so that fails.

This follows references by GUID from every scene in the build settings and every
asset under Resources, through prefabs, materials and ScriptableObjects, and fails
when the walk reaches a bundled asset. It prints how it got there.

Exit 0 when clean, 1 otherwise. The fix is to load the asset by its bundle name
(Asset.Load, SongLibrary, BundleAudio) and clear the reference.
"""

import pathlib
import re
import sys
from collections import deque

ROOT = pathlib.Path(__file__).resolve().parent.parent
ASSETS = ROOT / "Assets"
BUILD_SETTINGS = ROOT / "ProjectSettings" / "EditorBuildSettings.asset"

# Serialized as text, so they can reference another asset. Everything else is a leaf.
TEXT = {".unity", ".prefab", ".asset", ".mat", ".controller", ".overridecontroller", ".anim",
        ".playable", ".mixer", ".spriteatlasv2", ".spriteatlas", ".mask", ".preset", ".shadervariants"}

GUID = re.compile(r"guid: ([0-9a-f]{32})")
META_GUID = re.compile(r"^guid: ([0-9a-f]{32})", re.M)
BUNDLE = re.compile(r"^  assetBundleName: ?(\S.*?)\s*$", re.M)
SCENE = re.compile(r"- enabled: (\d)\s+path: (.*?)\s*$", re.M)


def rel(path):
    return path.relative_to(ROOT).as_posix()


def bundle_of(asset, bundles):
    """Its own bundle name, or that of the nearest folder above it: Unity applies a folder's to all in it."""
    while asset != ASSETS and asset != ROOT:
        if asset in bundles:
            return bundles[asset]
        asset = asset.parent
    return None


def is_overlay(asset, bundle):
    """In the APK on purpose: under Resources, with its own Resources path as its bundle name."""
    parts = asset.relative_to(ASSETS).parts[:-1]
    return bundle is not None and "Resources" in parts and \
        "/".join(parts[parts.index("Resources") + 1:]).lower() == bundle.lower()


def main():
    by_guid, bundles = {}, {}

    for meta in ASSETS.rglob("*.meta"):
        text = meta.read_text(encoding="utf-8", errors="replace")
        guid = META_GUID.search(text)
        if not guid:
            continue
        asset = meta.with_suffix("")
        by_guid[guid.group(1)] = asset
        bundle = BUNDLE.search(text)
        if bundle:
            bundles[asset] = bundle.group(1)

    scenes = [ROOT / path for enabled, path in SCENE.findall(BUILD_SETTINGS.read_text(encoding="utf-8"))
              if enabled == "1"]
    if not scenes:
        print("ERROR: no enabled scene found in ProjectSettings/EditorBuildSettings.asset")
        return 1

    roots = scenes + sorted(a for a in by_guid.values() if a.is_file()
                            and "Resources" in a.relative_to(ASSETS).parts[:-1])

    # Which asset led to each one, for the message.
    came_from = {root: None for root in roots}
    queue, problems, stale = deque(roots), [], []

    while queue:
        asset = queue.popleft()

        bundle = bundle_of(asset, bundles)
        if bundle and not is_overlay(asset, bundle):
            path, step = [], asset
            while step is not None:
                path.append(rel(step))
                step = came_from[step]
            problems.append((bundle, list(reversed(path))))
            continue

        if asset.suffix.lower() not in TEXT or not asset.is_file():
            continue

        for guid in set(GUID.findall(asset.read_text(encoding="utf-8", errors="replace"))):
            target = by_guid.get(guid)
            if target is not None:
                theirs = bundle_of(target, bundles)
                if theirs and theirs != bundle and is_overlay(target, theirs):
                    stale.append((theirs, rel(asset), rel(target)))
            if target is not None and target not in came_from:
                came_from[target] = asset
                queue.append(target)

    print(f"Followed {len(scenes)} scene(s) and {len(roots) - len(scenes)} Resources asset(s) "
          f"to {len(came_from)}; {len(bundles)} asset(s) are bundled")

    for bundle, path in sorted(problems):
        print(f"ERROR: bundle '{bundle}' would also be built into the player:")
        print("  " + "\n    -> ".join(path))

    for bundle, source, target in sorted(stale):
        print(f"ERROR: {source} references {target}, which a release replaces through bundle '{bundle}': "
              "the reference keeps the APK's copy. Load it by name.")

    if problems or stale:
        return 1

    print("OK: no bundled asset is built into the player, but the small data that is meant to be")
    return 0


if __name__ == "__main__":
    sys.exit(main())
