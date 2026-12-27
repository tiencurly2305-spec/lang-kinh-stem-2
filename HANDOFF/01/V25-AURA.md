# V25 AURA · Issue #19 · PR #9

Code for Grap `b2cafb4fde74541dbaa588a17801e84f3b715fc5`. API 0.2 and 16 lesson IDs are unchanged.

- `077bc31` retains listening and saved replies after a hand leaves or model focus changes. A model action still rejects a changed target, parent, lesson, or hand session, including target A → B → A.
- `ac12efe` displays the orb and speech state. Enable the mic, grant Android permission, then tap **Nói với AURA** to listen. Startup only prepares on-device ASR and TTS. Keyboard and study cards work with the mic disabled.
- `722fe44` keeps the offline answer during a relay timeout, lost Wi-Fi, or an expired session. Paired, eligible users can choose **Hỏi thêm** for an approved topic. The fallback order is Gemma → Ollama → saved card. Default provider limits are 7s and 8s, with an 18s client cap. Audio and raw transcripts stay local.
- `6af213b` and `b2cafb4` connect the real G14.7 runtime binder and retry Core discovery when the binder starts first. AURA can select available Bio models and Hóa tools in context and invoke CAST preview or stop. The existing CAST Share confirmation controls streaming. The 208 draft pairs remain available offline across five subjects.

## Apply to Grap's integration worktree

Bring in PR #9 and Gemini G14.7 `aa835f1f09813fd7f983d2ef8b4b9e4ce3387ba9`. Inspect and apply [the patch](V25-Gemini-AURA.patch) there.

```sh
git apply --unidiff-zero --check HANDOFF/01/V25-Gemini-AURA.patch
git apply --unidiff-zero HANDOFF/01/V25-Gemini-AURA.patch
bash Tools/Gemini/tests/panel.sh
bash Tools/Gemini/tests/voice.sh
```

In the Editor, verify that the existing G14.7 panel adapter references the AURA prefab and contains **SubtitleText**. If approved 3D rooms for Toán or Địa lý are available, assign the room roots in the binder. Otherwise use the built-in offline study view. PDF needs an approved asset or URL and a viewer callback. AURA displays unavailability until supplied. Keep the Grap version of `DESIGN-SYSTEM/models.json` if the coordination manifest conflicts.

## HONOR acceptance

1. Open AURA after startup and after returning to the app. Check the orb, subtitle, and sound. Deny mic permission and check keyboard/study cards. Grant it, tap **Nói với AURA**, then disable the mic during capture to verify cancellation. Keep device Vietnamese speech resources available.
2. Ask a saved Tim question in airplane mode. Move the hand out of frame and change model focus during the question. The saved answer and narration must complete. Change lesson during a second pending question and verify that the reply stays in the original context. For completed L10 object proposals, change the target before confirmation and verify no host ACK or scene effect.
3. Open material in each of the five subjects. Select a Bio model and a Hóa tool, check the target label and confirm placement via the existing UI. Preview CAST and check the preview indicator and explicit share control. Stop from AURA.
4. With an eligible paired session, use **Hỏi thêm**. Verify Gemma, then Ollama with Gemma unavailable. Drop Wi-Fi and expire a session during a request. The saved answer remains available within the client cap. Review stages using `adb logcat -s Unity STEM-AURA` and retain only AURA stage lines. Exclude audio, phrases and credentials.

[Host evidence](V25-AURA-tests.txt). Unity Editor, APK, HONOR, native Vietnamese ASR/TTS, live CAST and actual Gemma/Ollama remain **NOT TESTED**. Grap performs the Editor/build gate and routes the APK to QA. Revert the reviewed V25 commits and the integration patch together if rollback is required.
