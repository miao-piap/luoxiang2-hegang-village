#!/usr/bin/env python3
"""Build the hot-update content pack + manifest for a GitHub Release.

Usage:
    python3 make_hotupdate_zip.py --content-version 2 \
        --min-app-version 1.0 \
        --notes-en "Fixed menu art" --notes-zh "修复菜单图"

Reads every file under Tools/hotupdate/content/ (paths inside the zip
are relative to that folder, e.g. content/ui/menu_logo.png becomes
"ui/menu_logo.png", read in game via HotUpdateContent), writes
hotupdate.zip + hotupdate.json into the release output folder.
Upload both, plus the APK, as assets of one GitHub Release whose
tag is the app version, e.g. v1.0. See Docs/HOT-UPDATE-GITHUB.md.
"""
import argparse
import hashlib
import json
import pathlib
import zipfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
CONTENT_DIR = pathlib.Path(__file__).resolve().parent / "content"
DEFAULT_OUT = pathlib.Path.home() / "workspace/your_files/luoxiang2-unity3d/release"


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--content-version", type=int, required=True,
                    help="must be higher than the previous pack / built-in")
    ap.add_argument("--min-app-version", default="1.0")
    ap.add_argument("--notes-en", default="")
    ap.add_argument("--notes-zh", default="")
    ap.add_argument("--out", default=str(DEFAULT_OUT))
    args = ap.parse_args()

    files = sorted(p for p in CONTENT_DIR.rglob("*") if p.is_file())
    if not files:
        raise SystemExit(f"no files under {CONTENT_DIR}; nothing to pack")

    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    zip_path = out / "hotupdate.zip"
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in files:
            zf.write(p, p.relative_to(CONTENT_DIR).as_posix())

    data = zip_path.read_bytes()
    manifest = {
        "contentVersion": args.content_version,
        "minAppVersion": args.min_app_version,
        "zipSha256": hashlib.sha256(data).hexdigest(),
        "zipSize": len(data),
        "notesEn": args.notes_en,
        "notesZh": args.notes_zh,
    }
    (out / "hotupdate.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8")
    print(f"packed {len(files)} files -> {zip_path} ({len(data)} bytes)")
    print(json.dumps(manifest, ensure_ascii=False))


if __name__ == "__main__":
    main()
