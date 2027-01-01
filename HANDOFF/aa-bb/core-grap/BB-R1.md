# BB-R1 • CORE/GRAP • review #1 #49
AA reference d2747c723cbd008171d8c5cf828afd4235abd16b (docs only). Independent BB dbcf4170e4ed223011f1caf57297dbed332b7115 → e4f27396ffa7a66a62005940c8655d350c8b0b22, handoff/aa-bb/core-grap in private bundle. MAIN review required.
 
- STEM-NEXT-BB-R1-CoreGrap-e4f2739.zip SHA256 8764da366f42d076a68d84eef3d32c9d69f2fe6c5d3ea364ad90750adbfde4b2
- CoreR1.bundle SHA256 c4f30511eab2afdd8cefe10e1508391eb59eb0091da492d56127934e00bfb10d
- Original prototype only, no AA runtime imports. Paths relative to BB Handoff/CoreR1 and UnityProject/Assets/StemNext/Core/BBR1. See MANIFEST.json and SOURCES.md within package.
- Clean clone host PASS 24 synthetic C# checks, Java Optics fixture, 70 ideal rows / 7 formula checks. P01–04 procedural models. P05–07 data only.
- NOT RUN Unity/Android, HONOR G15, vivo X300, detector and reviewers. MAIN must wire ARCore dependency, permissions and scene. Missing physical tag on logical multi-camera blocks image. Operator must validate floor. No G15 calibration or real drift/FPS/thermal result.

```csv
role,id,source,artifact,license,evidence,blocker
CORE,C01,#1,Android/Optics.java,MIT,synthetic,ARCore metadata
CORE,C02,#1,Android/SingleAr.java,MIT,syntax only,Android SDK
CORE,T01,#1,Spatial.cs,MIT,host state machine,real pose and floor
CORE,T02,#1,CorePilot.cs,MIT,UI only,independent IMU absent
CORE,S01,#1,CorePilot.cs,MIT,fit arithmetic,G15 alignment
CORE,L01,#49,LabBench.cs + physics.csv,MIT,formula only,Unity and lessons
CORE,Q01,#7,metrics.csv,MIT,NOT RUN,device
CORE,H01/H02,#3,contract.json,MIT,draft,10 review
CORE,A01,#2,contract.json,MIT,draft,01 review
CORE,U01/U02/N01,#4,contract.json,MIT,draft,08 review
```
## Draft for 10 / 08 / 01
```json
{
  "contract":"BB-R1/core/1.0-draft",
  "authority":"MAIN",
  "auraApi":"0.2",
  "frame":{"key":["Session","Frame","SensorNs","ArrivalNs","Generation","Room"],"time":{"SensorNs":"sensor nanoseconds, one session only","ArrivalNs":"Unity realtime ns mapped by elapsedRealtime delta after acquisition; excludes unobserved capture delay","maxTransportNs":150000000,"maxSensorDifferenceNs":1000000},"SensorK":["fx_px","fy_px","cx_px","cy_px"],"RawSize":["raw_width","raw_height"],"Clockwise":[0,90,180,270],"Rgba":"CPU full image, no crop, display rotated, bottom left origin, borrowed until next poll","Pose":"camera to Unity world, m, xyzw, display oriented","PoseValid":"raw provider tracking, Gate.Permit additionally required","consumers":["10","MAIN"]},
  "10":{"requires":["originalKey","trackingId","side","confidence","worldRay","intentSeq"],"rightAim":"CorePilot.RightRay(key,ray,true) on deliberate acquisition only","cancel":["trackingIdChange","Revoked","expiry","roomChange","lostHands"]},
  "08":{"show":["ticket","Room","Generation"],"commands":["Confirm(ticket)","Cancel()","ExitRoom()"],"previewMaxMs":4000,"cast":"mono lessons only; never Frame, SBS or debug overlay"},
  "01":{"requires":["requestId","session","generation","room","targetId","contextRevision","actionId"],"ack":["applied","stale","busy","unsupported"],"policy":"allowlist topic 0..15; deduplicate requestId; never synthesize a hand ray or spatial authorization"},
  "measurement":{"drift_m":"relative to placement or last reset; not external error","angle_deg":"anchor delta only","fps":"5 s intervals","p95_ms":"5 s, integer bins clipped at 500","thermal":"Android thermal status enum; -1 unknown"}
}
```
