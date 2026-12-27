"""Render authored Vietnamese cards locally, without recordings or a network service."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
from pathlib import Path
import re
import subprocess
import tempfile
import uuid

from tests.audio import render

ROOT = Path(__file__).resolve().parents[2]
AURA = ROOT / "Assets/_Project/Resources/AURA"
NAMESPACE = uuid.UUID("212a21a9-955f-43d9-8bcb-cd2f537c62bb")
AUDIO_IMPORTER = """AudioImporter:
  externalObjects: {}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 1
    sampleRateSetting: 0
    sampleRateOverride: 22050
    compressionFormat: 1
    quality: 0.35
    conversionMode: 0
    preloadAudioData: 0
  platformSettingOverrides: {}
  forceToMono: 1
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 0
  userData:
  assetBundleName:
  assetBundleVariant:
"""


def authored_text():
    rows = (AURA / "questions.vi.draft.txt").read_text(encoding="utf-8").splitlines()
    text = {value for row in rows for value in row.split("|", 2)[1:]}
    cards = (ROOT / "Assets/_Project/Scripts/Demos/AuraCards.cs").read_text(encoding="utf-8")
    entries = re.findall(r'^\s+new\((".*")\),?$', cards, re.M)
    if len(rows) != 208 or len(entries) != 16:
        raise ValueError("Revise coverage checks when changing the draft or base cards")
    for entry in entries:
        _, question, answer = json.loads("[" + entry + "]")
        text.update((question, answer))
    return {hashlib.sha256(value.encode("utf-8")).hexdigest(): value for value in text}


def verify(folder, text):
    if {p.stem for p in folder.glob("*.ogg")} != text.keys():
        raise ValueError("Pack differs from the exact text of the curated questions and answers")
    if any(not (folder / (key + ".ogg.meta")).is_file() for key in text):
        raise ValueError("Missing Unity importer metadata")
    size = sum((folder / (key + ".ogg")).stat().st_size for key in text)
    print(f"PASS authored offline voice: {len(text)} unique clips, {size:,} bytes")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--verify", action="store_true", help="Validate existing exact-text coverage without eSpeak")
    args = parser.parse_args()
    folder = AURA / "Voice"
    text = authored_text()
    if not args.verify:
        folder.mkdir(exist_ok=True)
        with tempfile.TemporaryDirectory(dir=ROOT.parent) as work, ThreadPoolExecutor(max_workers=4) as pool:
            def build(entry):
                key, value = entry
                wav = Path(work) / (key + ".wav")
                output = Path(work) / (key + ".ogg")
                duration = render(value, wav)
                subprocess.run(
                    ["ffmpeg", "-v", "error", "-nostdin", "-y", "-i", str(wav), "-ac", "1", "-ar", "22050",
                     "-c:a", "libvorbis", "-q:a", "0", "-map_metadata", "-1", str(output)],
                    check=True, timeout=10,
                )
                output.replace(folder / output.name)
                (folder / (output.name + ".meta")).write_text(
                    "fileFormatVersion: 2\nguid: " + uuid.uuid5(NAMESPACE, key).hex + "\n" + AUDIO_IMPORTER,
                    encoding="utf-8",
                )
                wav.unlink()
                return duration
            durations = list(pool.map(build, text.items()))
            print(f"PASS synthetic Vietnamese mono narration {min(durations):.2f}–{max(durations):.2f} s")
        folder.with_suffix(".meta").write_text(
            "fileFormatVersion: 2\nguid: " + uuid.uuid5(NAMESPACE, "Voice").hex + "\nfolderAsset: yes\n",
            encoding="utf-8",
        )
    verify(folder, text)


if __name__ == "__main__":
    main()
