"""Optional desktop Vietnamese TTS check. Never record a microphone or commit WAVs."""
import array
from pathlib import Path
import subprocess
import sys
import tempfile
import wave


def render(text, path):
    subprocess.run(["espeak-ng", "-v", "vi", "-b", "1", "--stdin", "-w", str(path)],
                   input=text.encode("utf-8"), check=True, timeout=10)
    with wave.open(str(path), "rb") as stream:
        if stream.getnchannels() != 1 or stream.getsampwidth() != 2:
            raise ValueError("Expected mono PCM16")
        size = stream.getnframes()
        samples = array.array("h", stream.readframes(size))
        if sys.byteorder != "little":
            samples.byteswap()
        duration = size / stream.getframerate()
        if len(samples) != size or not 0.2 <= duration <= 25 or max(map(abs, samples)) < 150:
            raise ValueError("Missing, silent or truncated speech")
        return duration


def main():
    rows = (Path(__file__).resolve().parents[3] / "Assets/_Project/Resources/AURA/questions.vi.draft.txt").read_text(encoding="utf-8")
    durations = []
    with tempfile.TemporaryDirectory() as folder:
        for row in rows.splitlines():
            _, question, answer = row.split("|")
            for text in (question, answer):
                durations.append(render(text, Path(folder) / f"{len(durations)}.wav"))
    if len(durations) != 416:
        raise ValueError("Check draft coverage")
    print(f"PASS desktop synthetic vi TTS, {len(durations)} PCM clips, "
          f"{min(durations):.2f}–{max(durations):.2f} s, temporary files removed")


if __name__ == "__main__":
    main()
