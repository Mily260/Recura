#!/usr/bin/env python3
"""Sync catalog/icons/*.svg and branding/svg/recura-mark.svg into Xcode Assets.xcassets."""

from __future__ import annotations

import argparse
import json
import shutil
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
CATALOG_ICONS_DIR = REPO_ROOT / "catalog" / "icons"
BRAND_MARK_SVG = REPO_ROOT / "branding" / "svg" / "recura-mark.svg"
ASSETS_DIR = REPO_ROOT / "ios" / "Recura" / "Resources" / "Assets.xcassets"
CATALOG_ASSETS_DIR = ASSETS_DIR / "CatalogIcons"
MARK_IMAGESET_DIR = ASSETS_DIR / "RecuraMark.imageset"


def imageset_contents(filename: str, template: bool = False) -> str:
    payload = {
        "images": [
            {
                "filename": filename,
                "idiom": "universal",
            }
        ],
        "info": {
            "author": "xcode",
            "version": 1,
        },
        "properties": {
            "preserves-vector-representation": True,
            "template-rendering-intent": "template" if template else "original",
        },
    }
    return json.dumps(payload, indent=2) + "\n"


def folder_contents() -> str:
    payload = {
        "info": {
            "author": "xcode",
            "version": 1,
        }
    }
    return json.dumps(payload, indent=2) + "\n"


def expected_files() -> dict[Path, bytes]:
    if not CATALOG_ICONS_DIR.is_dir():
        raise SystemExit(f"Missing catalog icons directory: {CATALOG_ICONS_DIR}")
    if not BRAND_MARK_SVG.is_file():
        raise SystemExit(f"Missing brand mark SVG: {BRAND_MARK_SVG}")

    files: dict[Path, bytes] = {
        CATALOG_ASSETS_DIR / "Contents.json": folder_contents().encode("utf-8"),
        MARK_IMAGESET_DIR / "Contents.json": imageset_contents("recura-mark.svg", template=True).encode("utf-8"),
        MARK_IMAGESET_DIR / "recura-mark.svg": BRAND_MARK_SVG.read_bytes(),
    }

    svgs = sorted(CATALOG_ICONS_DIR.glob("*.svg"))
    if not svgs:
        raise SystemExit(f"No SVG icons found in {CATALOG_ICONS_DIR}")

    for svg_path in svgs:
        slug = svg_path.stem.lower()
        imageset_dir = CATALOG_ASSETS_DIR / f"catalog-{slug}.imageset"
        files[imageset_dir / "Contents.json"] = imageset_contents(svg_path.name, template=False).encode("utf-8")
        files[imageset_dir / svg_path.name] = svg_path.read_bytes()

    return files


def check_sync(expected: dict[Path, bytes]) -> int:
    errors: list[str] = []

    for path, content in expected.items():
        if not path.is_file():
            errors.append(f"Missing: {path.relative_to(REPO_ROOT)}")
        elif path.read_bytes() != content:
            errors.append(f"Out of date: {path.relative_to(REPO_ROOT)}")

    for managed_root in (CATALOG_ASSETS_DIR, MARK_IMAGESET_DIR):
        if not managed_root.exists():
            continue
        for actual in sorted(managed_root.rglob("*")):
            if actual.is_file() and actual not in expected:
                errors.append(f"Extra file: {actual.relative_to(REPO_ROOT)}")

    if errors:
        print("iOS catalog icon assets are out of sync:", file=sys.stderr)
        for err in errors[:20]:
            print(f"  - {err}", file=sys.stderr)
        if len(errors) > 20:
            print(f"  ... and {len(errors) - 20} more", file=sys.stderr)
        print("Run: python3 ios/scripts/sync_catalog_icons.py", file=sys.stderr)
        return 1

    icon_count = len(list(CATALOG_ICONS_DIR.glob("*.svg")))
    print(f"OK: {icon_count} catalog icons + RecuraMark are in sync.")
    return 0


def apply_sync(expected: dict[Path, bytes]) -> int:
    for managed_root in (CATALOG_ASSETS_DIR, MARK_IMAGESET_DIR):
        if managed_root.exists():
            shutil.rmtree(managed_root)

    for path, content in expected.items():
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(content)

    icon_count = len(list(CATALOG_ICONS_DIR.glob("*.svg")))
    print(f"Synced {icon_count} catalog icons + RecuraMark into {ASSETS_DIR.relative_to(REPO_ROOT)}.")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Sync Recura SVG icons into Xcode Assets.xcassets")
    parser.add_argument("--check", action="store_true", help="Verify assets are up to date without modifying files")
    args = parser.parse_args()

    expected = expected_files()
    return check_sync(expected) if args.check else apply_sync(expected)


if __name__ == "__main__":
    raise SystemExit(main())
