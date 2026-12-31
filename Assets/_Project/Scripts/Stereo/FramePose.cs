using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace CardboardXR.Stereo
{
    public enum ExposureClock { Unknown, CameraSensor, ArFrame }

    // Values copied during frameReceived. No frame/Java/native pointer escapes the callback.
    public struct FrameEvidence
    {
        public string ConfigId, ActiveId, Failure;
        public long ExposureNs, FrameNs, Sequence;
        public ExposureClock ClockDomain;
        public Pose SessionPose;
        public bool Tracking;
        public XRCameraIntrinsics Intrinsics;
        public Matrix4x4 DisplayMatrix;
        public ScreenOrientation Rotation;
    }

    public struct FramePose
    {
        public int SessionId, TrackingGeneration, AnchorGeneration;
        public long Sequence, ExposureNs;
        public ExposureClock ClockDomain;
        public Pose WorldPose;
        public XRCameraIntrinsics Intrinsics;
        public Matrix4x4 DisplayMatrix;
        public Rect Crop;
        public ScreenOrientation Rotation;
        public bool MainVerified, Interpolated;
    }

    // Single producer and consumer on Unity thread. Incoming XRCpuImage timestamps
    // are doubles in seconds. Allow only conversion roundoff, never extrapolate motion.
    public sealed class FramePoseHistory
    {
        const long MaxAge = 140000000, MaxGap = 100000000;
        readonly FramePose[] ring = new FramePose[32];
        int next, count;
        public void Clear() { next = count = 0; }
        FramePose At(int back) => ring[(next + ring.Length - 1 - back) % ring.Length];
        static bool Compatible(FramePose a, FramePose b) =>
            a.SessionId == b.SessionId && a.TrackingGeneration == b.TrackingGeneration &&
            a.AnchorGeneration == b.AnchorGeneration && a.ClockDomain == b.ClockDomain &&
            a.Rotation == b.Rotation && a.Crop.Equals(b.Crop) &&
            a.Intrinsics.resolution.Equals(b.Intrinsics.resolution);

        public bool Push(FramePose value)
        {
            if (!value.MainVerified || value.ClockDomain == ExposureClock.Unknown ||
                value.ExposureNs <= 0 || value.Sequence <= 0) { Clear(); return false; }
            if (count > 0 && !Compatible(At(0), value)) Clear();
            if (count > 0 && (value.ExposureNs <= At(0).ExposureNs || value.Sequence <= At(0).Sequence))
                return false;
            ring[next] = value;
            next = (next + 1) % ring.Length;
            if (count < ring.Length) count++;
            return true;
        }

        public bool Current(FramePose value) => count > 0 && value.MainVerified &&
            Compatible(value, At(0)) && value.Sequence > 0 && value.Sequence <= At(0).Sequence &&
            value.ExposureNs > 0 && value.ExposureNs <= At(0).ExposureNs &&
            At(0).ExposureNs - value.ExposureNs <= MaxAge;

        public bool TryGet(long ns, out FramePose result)
        {
            result = default;
            if (count == 0 || ns <= 0 || ns - At(0).ExposureNs > 2 || At(0).ExposureNs - ns > MaxAge)
                return false;
            for (int i = 0; i < count; i++)
            {
                var a = At(i);
                long dt = ns - a.ExposureNs;
                if (System.Math.Abs(dt) <= 2) { result = a; return true; }
                if (dt < 0) continue;
                if (i == 0) return false;
                var b = At(i - 1);
                long span = b.ExposureNs - a.ExposureNs;
                if (span > MaxGap || !a.Intrinsics.Equals(b.Intrinsics) ||
                    !a.DisplayMatrix.Equals(b.DisplayMatrix)) return false;
                float u = (float)dt / span;
                result = a;
                result.WorldPose = new Pose(Vector3.Lerp(a.WorldPose.position, b.WorldPose.position, u),
                    Quaternion.Slerp(a.WorldPose.rotation, b.WorldPose.rotation, u));
                result.ExposureNs = ns;
                result.Interpolated = true;
                return true;
            }
            return false;
        }
    }

    public sealed class PoseLease
    {
        public long LastFrameArrivalNs { get; private set; }
        public long LastAcceptedPoseNs { get; private set; }
        double acceptedAt;
        public bool Live { get; private set; }
        public void Arrive(long ns) => LastFrameArrivalNs = ns;
        public void Accept(long ns, double now) { LastAcceptedPoseNs = ns; acceptedAt = now; Live = true; }
        public void Revoke() => Live = false;
        public bool Fresh(long ns, double now, long timeoutNs) => Live &&
            ns >= LastAcceptedPoseNs && ns - LastAcceptedPoseNs < timeoutNs &&
            now >= acceptedAt && now - acceptedAt < timeoutNs * 1e-9;
    }
}
