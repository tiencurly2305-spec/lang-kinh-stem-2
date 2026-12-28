# AURA 0.2 self-test · #2

Base is Grap `ec30799` on PR #26 `d70efaa`. The former AURA checkpoint is superseded on this base. The shared gallery conflict is resolved by retaining Grap's K03 mobile LOD handling and checking the named CAST visual root for active mesh.

The LAN regression reproduced a late response from an old pairing. The AURA client now checks that its pairing is still current after the HTTP response and after reading the body. Superseded replies use the saved card and retry message. Local cancellation still discards the reply entirely. A new pairing accepts its own response. The HTTP request format, certificate checks and API 0.2 are unchanged.

Host checks passed for no-AR virtual commands and 6DoF rejection without anchors, room change and stale focus, 96 command cases in each C# profile, 25 Python relay cases with fake providers, Android speech lifecycle fixture and Java API compilation. The 16 local Q&A records match relay topics, and the 448 offline Ogg keys and Git tree match the previous checkpoint. Local lookup p95 was 3.63–4.43 µs on this host.

Unity EditMode/PlayMode and HONOR lacking ARCore are NOT RUN. There is no Unity executable in this workspace. A future independently approved on-device run should verify one dock orb, language permission and offline answers, replace or disconnect a paired AURA relay during a question and make a new request. Keep the APK hold. See the publication handoff for the reviewed branch and current verification status.
