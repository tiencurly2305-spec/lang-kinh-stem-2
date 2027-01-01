# R4.2 unified integration (code36)

One shared base for all contributors; no independent app version or direct main/develop merge. Start from the exact HEAD of this branch. Fetch and rebase after each accepted change. Create small, non-overlapping patches or PRs targeting this branch only; report exact file/class, test, and remaining blocker. Do not commit secrets, keystores, logs containing device identifiers or learner recordings.

Unity 6000.6.8f1, Android ARM64 IL2CPP, AURA API 0.2, Unity IDs 0–15, H09 28 behaviours, MR-01 63 IDs / 62 active / U04 disabled. HONOR Magic6 Pro CN + SC-G15. Preserve existing optical geometry; one physical main 1× camera, ARCore 6DoF preferred, clearly-labelled 3DoF fallback, no markers.

Evidence on the exact local integrated source: Unity EditMode 352/352, PlayMode 10/10. Android source compilation passed before final integration; final Android player build/IL2CPP and HONOR code36 not yet run. CAST separate 18/18 helper tests, receiver 54/54 Node tests; Windows EXE new build not run. AURA contains 448 offline clips, bundled Vosk Vietnamese ASR; PC ASR exists but 0/7 short synthetic commands matched unrestricted (5/7 with unshipped grammar), therefore recognition quality FAIL, not HONOR-tested. No Gemma runtime/model installed. No photos/mic recordings collected.

## Tasks (all based on this branch)
- 01: improve Vietnamese offline ASR accuracy, local commands and natural voice; verify model/Android ABI/license. Preserve 448 clips and API. No paid APIs or laptop dependency. Check Gemma fallback; no fake PASS.
- 10: H09 two hands and 28 interactions; review short-loss suspension and no stale pose/lease, instrument visible hand count; fix simultaneous per-bottle pour and biological tool/grab physics. Don't change camera/pose authority or global shell without coordination.
- 08: rebuild Windows CAST+AURA desktop from Tools/Cast, verify hotspot, explicit approval, reconnect, LAN/QR max3, no transmission before approval. Current Android path JPEG; WebRTC/H264/2K NOT VERIFIED. No insecure TLS or ports.
- Gemini: MR-01 navigation/readability, lesson models and assets. Full skeleton candidate Écorché (CC BY-SA 4.0) 198 separated bones verified; missing specific small bones, do not claim 206. Preserve attribution, no DRM or arbitrary external app embedding claim. Chemistry real visuals preserve physics and LOD.
- Integration owner: camera, 6DoF, shared SBS geometry, actual Unity and one HONOR ADB tester; no overlapping builds or ADB access. Device testing uses one version/commit and sanitized aggregate evidence. Only owner can approve APK export/install. No hidden recording.

Acceptance: real main camera visible in SBS, genuine translation + stable floor anchor, 2 hands independently and together, no intermittent reset/jitter upon 20–30cm movement, navigation/physics, AURA offline, CAST hotspot and sustained thermal/power test. Separate PASS / FAIL / NOT RUN; a simulated test is not device evidence.

