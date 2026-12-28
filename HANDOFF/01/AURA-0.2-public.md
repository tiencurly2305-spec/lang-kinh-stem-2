# P0.6 AURA 0.2 · V25.1

PR #27 at `ec30799a5e98da8664e9634a345916aee450adeb` is the integration base. The source under test is `d34f97bf22079838cda627532d86bb15bf1d552f`. Publication preserved the source and test trees from the internal checkpoints and used the Business 01 project identity for the outgoing commits. The LAN fix from `f434acf` is `dba167c`. The evidence checkpoint from `9286a1d` is `623d936`.

- AURA verifies the destination for five room routes and drops stale focus confirmations. Virtual-object commands are available without ARCore when their target is valid. Real-anchor actions remain gated.
- A relay reply from a superseded LAN pairing falls back to the saved answer. New pairings accept their own replies. Host tests exercise Gemma → Ollama → local card with mock providers.
- Authored AURA lobby and lesson windows now register with the existing MR-01 mount callback, which attaches the shared G26 resize corners. The host replays the G26 capture logic. The dedicated Unity regression covers the lesson mount, two-corner resize and pin cancellation.
- The offline voice tree stays at `d7bf2c61a941423884509ab0b196ac9db9c744a3` with all 448 clips. API 0.2 and Unity IDs 0–15 are preserved.

Run `bash TESTS/offline.sh`, `bash Tools/Gemini/tests/panel.sh`, `bash Tools/Gemini/tests/voice.sh`, `bash QA/Hands/capture.sh` and `python3 Tools/Gemini/render_aura_voice.py --verify` from the repository root. The evidence log identifies host and simulated checks.

After the review branch is assembled, Grap should record the actual Unity version and Git SHA and run EditMode, PlayMode and MR smoke across the five rooms. Exercise lobby and lesson AURA with Gesture 26, pin/unpin and repeated reopen. Verify local dialogue, room changes and no-ARCore virtual movement, and reject real-anchor requests when their prerequisites are absent. Request independent QA for the seven P0 items and five rooms on that same SHA. Unity, HONOR, live providers and the exact unavailable Gemini `0b4bec0` are NOT RUN. HOLD APK.
