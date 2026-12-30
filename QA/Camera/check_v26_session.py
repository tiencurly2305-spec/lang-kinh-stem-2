"""Static source checks only. Device and Unity tests remain required."""
from pathlib import Path
import sys

root = Path(__file__).resolve().parents[2] / "Assets/_Project/Scripts"
def read(path):
    return (root / path).read_text(encoding="utf-8-sig")

camera = read("Demos/MrCamera.cs")
services = read("Demos/CoreServices.cs")
pose = read("Stereo/ArPoseSource.cs")
fusion = read("Stereo/HeadPoseFusion.cs")
view = read("Stereo/PassthroughController.cs")
clock = read("Stereo/CameraClock.cs")
checks = {
    "no secondary capture": "new WebCamTexture(" not in camera and "StartPreview(" not in camera,
    "6DoF only": "Mode.ThreeDof" not in services and 'GetInt("dof"' not in fusion,
    "one resume owner": "CameraMode.OnResumeFromBackground(" not in services,
    "preserve request": "!core.State.Hands" not in camera and "true, true, core.HandsRequested" in camera,
    "release source": "core.Fusion.ArPose.enabled = false" in camera,
    "provider generation": "verifiedGeneration == core.Fusion.ArPose.SessionGeneration" in camera,
    "monotonic timestamps": "stamp.Value <= previous" in clock and "stamp.Value <= 0" in clock,
    "both consumers": all("CameraClock.AdvanceFrame(" in code for code in (pose, view)),
    "stats independent": "m_CameraFrames > 0" not in pose,
    "stationary pose": "m_Latest.timestampNs == m_CameraTimestampNs" in pose,
    "fresh verification": "source.HasRecentCameraFrame" in camera and "HasRecentCameraImage" in camera,
    "background independent": "SetPassthrough(" not in view.split("public void SetBackgroundDisplayVisible(",1)[1].split("public void Choose(",1)[0],
}
for name, passed in checks.items():
    print("PASS" if passed else "FAIL", name)
print("STATIC", sum(checks.values()), "/", len(checks))
sys.exit(0 if all(checks.values()) else 1)
