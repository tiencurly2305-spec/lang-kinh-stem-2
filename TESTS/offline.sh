#!/bin/bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
python3 -B TESTS/check.py
bash TESTS/hands.sh
(cd Tools/Gemini && python3 -B -m unittest test_adapter test_aura_router test_gemma_cloud)
(cd Tools/Cast && go test -count=1 -mod=readonly -v ./...)
