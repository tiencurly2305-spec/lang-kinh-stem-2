"""Run the supplied H09 replay with the actual worktree sources and a focused ROI regression."""
import argparse
from pathlib import Path
import os
import shutil
import subprocess

parser = argparse.ArgumentParser()
parser.add_argument("reference", type=Path, help="Original verified I10/Hands directory")
parser.add_argument("scratch", type=Path, help="New directory outside the Unity project")
parser.add_argument("--baseline", help="Read H09 files from this Git ref to reproduce the regression")
args = parser.parse_args()
worktree = Path(__file__).resolve().parents[2]
source = Path("Assets/_Project/Scripts/Hands/AuraHands")
reference = args.reference.resolve(strict=True)
scratch = args.scratch.resolve()
if scratch.exists():
    raise SystemExit("Scratch directory must be new")
if worktree in scratch.parents:
    raise SystemExit("Keep replay outputs outside the Unity worktree")
env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
for name in ("src", "Replay", "tests"):
    shutil.copytree(reference / name, scratch / name, ignore=shutil.ignore_patterns("bin", "obj", "__pycache__"))
for filename in ("profile.json",):
    shutil.copy2(reference / filename, scratch / filename)

for folder in ("Core", "Unity"):
    for file in (scratch / "src" / folder).glob("*.cs"):
        relative = source / file.name
        if args.baseline:
            file.write_bytes(subprocess.check_output(
                ["git", "-C", str(worktree), "show", f"{args.baseline}:{relative.as_posix()}"]))
        else:
            shutil.copy2(worktree / relative, file)

for project in scratch.rglob("*.csproj"):
    text = project.read_text(encoding="utf-8-sig")
    project.write_text(text.replace("<TargetFramework>net8.0", "<TargetFramework>net11.0"), encoding="utf-8")
rgb = scratch / "tests/Rgb"
shutil.copy2(Path(__file__).with_name("RegionAgeRegression.cs"), rgb)
program = rgb / "Program.cs"
entry = program.read_text(encoding="utf-8-sig")
anchor = "        await QueueTests.Check();"
assert entry.count(anchor) == 1
program.write_text(entry.replace(anchor, anchor + "\n        await RegionAgeRegression.Run();"), encoding="utf-8")

subprocess.run(["dotnet", "run", "--project", str(rgb / "Rgb.csproj"), "-c", "Release"],
               cwd=scratch, check=True, env=env)
subprocess.run(["dotnet", "run", "--project", str(scratch / "Replay/Replay.csproj"), "-c", "Release",
                "--", str(scratch / "results")], cwd=scratch, check=True, env=env)
