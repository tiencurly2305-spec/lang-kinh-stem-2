#!/bin/bash
set -euo pipefail
case "${1:-}" in
  01) branch=business01/aura;;
  10) branch=business10/interaction;;
  08) branch=business08/cast;;
  grap) branch=grap/models;;
  gemini) branch=gemini/mr01;;
  plus) branch=codex/integration;;
  qa) branch=qa/acceptance;;
  *) echo '01 | 10 | 08 | grap | gemini | plus | qa'; exit 2;;
esac
cd "$(git rev-parse --show-toplevel)"
git fetch origin
dest=$(git worktree list --porcelain | awk -v ref="refs/heads/$branch" '/^worktree /{p=substr($0,10)} $1=="branch" && $2==ref {print p}')
if [[ -z "$dest" ]]; then
    dest="$PWD/../stem-team-$1"
    if git show-ref --verify --quiet "refs/heads/$branch"; then
        git worktree add "$dest" "$branch"
    else
        git worktree add --track -b "$branch" "$dest" "origin/$branch"
    fi
fi
git -C "$dest" status -sb
test -z "$(git -C "$dest" status --porcelain)" || { echo "STOP: $dest has local changes"; exit 1; }
git -C "$dest" merge --ff-only "origin/$branch"
git -C "$dest" rev-parse HEAD
printf 'cd %q\n' "$dest"
