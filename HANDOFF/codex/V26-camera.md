# Codex · Core #19 / #3 · 2026-12-30
Base 61bb9eac5724118484014e3a1c8cd24734f37996, branch codex/v26-camera. Head and review link in #19. HOLD APK.

- MrCamera / CoreServices / HeadPoseFusion: remove RGB recovery and 3DoF selection, preserve hand request, cancel duplicate resume, stop AR source on camera OFF. Provider generation and fresh frames gate intrinsics verification.
- CameraClock / ArPoseSource / PassthroughController: reject missing, zero, repeated and regressing timestamps for freshness. Statistics reset cannot drop a live stream. A new exposure with unchanged pose still advances the timestamp.
- CoreP0TrackingAndRayTests: new EditMode regression for stale frames. No new Assets, dependencies, permission changes, API 0.2 or ID changes.

## Evidence
Python 3, QA/Camera/check_v26_session.py copied onto base 1/12, patched 12/12. Source assertions only, not Unity gates. git diff --check with cr-at-eol clean.
NOT RUN Unity 6000.6.8f1, IL2CPP, HONOR + SC-G15, LAN. ActivePhysicalCameraId still derives from expected Camera2 metadata + intrinsics, not proof of actual capture ID. Strict timestamps require a monotonic ARCore stream. Test permission denial, delayed grant and revoke, pause/resume, provider restart, timeout, static phone, two held objects and 10 background toggles. Camera OFF must stop AR, background OFF must keep session. Recheck H09 with #3 and real sensor identity before acceptance. Roll back by reverting this branch commit on a test branch.
