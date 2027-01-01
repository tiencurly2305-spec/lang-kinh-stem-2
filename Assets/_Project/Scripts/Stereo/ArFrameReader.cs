#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace CardboardXR.Stereo
{
    // ARCore XR 6.7.1 UnityXRNativePtrs.h v1. Borrow the session/frame only in
    // frameReceived. No ArSession_update, additional capture or external texture.
    internal sealed class ArFrameReader
    {
        const string Lib = "arcore_sdk_c";
        const uint ActivePhysicalId = (26u << 16) + 2, SensorTime = (14u << 16) + 16;
        [StructLayout(LayoutKind.Sequential)]
        struct Entry { public uint tag; public byte type; public uint count; public IntPtr data; }
        [StructLayout(LayoutKind.Sequential)]
        struct Raw { public float qx, qy, qz, qw, x, y, z; }
        [DllImport(Lib)] static extern void ArFrame_getTimestamp(IntPtr s, IntPtr f, out long ns);
        [DllImport(Lib)] static extern int ArFrame_acquireImageMetadata(IntPtr s, IntPtr f, out IntPtr m);
        [DllImport(Lib)] static extern int ArImageMetadata_getConstEntry(IntPtr s, IntPtr m, uint tag, out Entry e);
        [DllImport(Lib)] static extern void ArImageMetadata_release(IntPtr m);
        [DllImport(Lib)] static extern void ArCameraConfig_create(IntPtr s, out IntPtr c);
        [DllImport(Lib)] static extern void ArSession_getCameraConfig(IntPtr s, IntPtr c);
        [DllImport(Lib)] static extern void ArCameraConfig_getCameraId(IntPtr s, IntPtr c, out IntPtr id);
        [DllImport(Lib)] static extern void ArString_release(IntPtr id);
        [DllImport(Lib)] static extern void ArCameraConfig_destroy(IntPtr c);
        [DllImport(Lib)] static extern void ArFrame_acquireCamera(IntPtr s, IntPtr f, out IntPtr c);
        [DllImport(Lib)] static extern void ArCamera_getTrackingState(IntPtr s, IntPtr c, out int state);
        [DllImport(Lib)] static extern void ArCamera_release(IntPtr c);
        [DllImport(Lib)] static extern void ArPose_create(IntPtr s, IntPtr raw, out IntPtr p);
        [DllImport(Lib)] static extern void ArCamera_getDisplayOrientedPose(IntPtr s, IntPtr c, IntPtr p);
        [DllImport(Lib)] static extern void ArPose_getPoseRaw(IntPtr s, IntPtr p, out Raw data);
        [DllImport(Lib)] static extern void ArPose_destroy(IntPtr p);

        string lastActive;
        bool unavailable;
        static IntPtr Unwrap(IntPtr p) => p != IntPtr.Zero && Marshal.ReadInt32(p) == 1
            ? Marshal.ReadIntPtr(p, IntPtr.Size) : IntPtr.Zero;

        static string Configuration(IntPtr s)
        {
            IntPtr id = IntPtr.Zero;
            ArCameraConfig_create(s, out var config);
            if (config == IntPtr.Zero) return null;
            try
            {
                ArSession_getCameraConfig(s, config);
                ArCameraConfig_getCameraId(s, config, out id);
                return Marshal.PtrToStringAnsi(id);
            }
            finally
            {
                if (id != IntPtr.Zero) ArString_release(id);
                ArCameraConfig_destroy(config);
            }
        }

        string ReadId(Entry e)
        {
            if (e.type != 0 || e.data == IntPtr.Zero || e.count == 0 || e.count > 64) return null;
            int n = (int)e.count;
            if (Marshal.ReadByte(e.data, n - 1) == 0) n--;
            if (n == 0) return null;
            bool same = lastActive != null && lastActive.Length == n;
            for (int i = 0; same && i < n; i++) same = Marshal.ReadByte(e.data, i) == lastActive[i];
            if (!same) lastActive = Marshal.PtrToStringAnsi(e.data, n);
            return lastActive;
        }

        public string Read(ARSession session, ARCameraManager manager, Camera cam, ref FrameEvidence value)
        {
            if (unavailable) return "ARCORE_NATIVE_ABI";
            if (!session || session.subsystem == null || !session.subsystem.running || !cam ||
                manager.subsystem == null || !manager.subsystem.running ||
                session.subsystem.GetType().FullName != "UnityEngine.XR.ARCore.ARCoreSessionSubsystem" ||
                manager.subsystem.GetType().FullName != "UnityEngine.XR.ARCore.ARCoreCameraSubsystem")
                return "ARCORE_PROVIDER";
            try
            {
                var parameters = new XRCameraParams { zNear = cam.nearClipPlane, zFar = cam.farClipPlane,
                    screenWidth = Screen.width, screenHeight = Screen.height, screenOrientation = value.Rotation };
                if (!manager.subsystem.TryGetLatestFrame(parameters, out var frame)) return "NO_NATIVE_FRAME";
                var s = Unwrap(session.subsystem.nativePtr);
                var f = Unwrap(frame.nativePtr);
                if (s == IntPtr.Zero || f == IntPtr.Zero) return "NATIVE_PTR_VERSION";
                ArFrame_getTimestamp(s, f, out long stamp);
                if (stamp <= 0 || stamp != value.FrameNs) return "FRAME_TIMESTAMP_MISMATCH";
                ArFrame_acquireCamera(s, f, out var camera);
                if (camera == IntPtr.Zero) return "NO_NATIVE_CAMERA";
                IntPtr p = IntPtr.Zero;
                try
                {
                    ArCamera_getTrackingState(s, camera, out int state);
                    if (state == 0)
                    {
                    ArPose_create(s, IntPtr.Zero, out p);
                    if (p == IntPtr.Zero) return "NO_NATIVE_POSE";
                    ArCamera_getDisplayOrientedPose(s, camera, p);
                    ArPose_getPoseRaw(s, p, out var r);
                    value.SessionPose = new Pose(new Vector3(r.x, r.y, -r.z),
                        new Quaternion(-r.qx, -r.qy, r.qz, r.qw));
                    value.Tracking = true;
                    }
                }
                finally
                {
                    if (p != IntPtr.Zero) ArPose_destroy(p);
                    ArCamera_release(camera);
                }
                // A session can retain its address across a camera reconfiguration.
                string config = Configuration(s);
                value.ConfigId = config;
                if (string.IsNullOrEmpty(config)) return "ARCORE_CONFIG_ID_MISSING";
                value.ExposureNs = stamp;
                value.ClockDomain = ExposureClock.ArFrame;
                if (ArFrame_acquireImageMetadata(s, f, out var m) == 0 && m != IntPtr.Zero)
                {
                    // The ARCore API returns metadata FOR this already timestamp-matched ArFrame.
                    // Its Android SENSOR_TIMESTAMP is a separate clock/sampling instant, not
                    // necessarily the ArFrame timestamp or XRCpuImage timestamp.
                    value.NativeMetadataForFrame = true;
                    try
                    {
                        if (ArImageMetadata_getConstEntry(s, m, ActivePhysicalId, out var id) == 0)
                            value.ActiveId = ReadId(id);
                        // ANDROID_LENS_FOCAL_LENGTH is a result, never a request.
                        if (ArImageMetadata_getConstEntry(s, m, 0x80002u, out var lens) == 0 &&
                            lens.type == 2 && lens.count == 1 && lens.data != IntPtr.Zero)
                            value.ResultFocalMm = Marshal.PtrToStructure<float>(lens.data);
                        if (ArImageMetadata_getConstEntry(s, m, SensorTime, out var ts) == 0 &&
                            ts.type == 3 && ts.count == 1 && ts.data != IntPtr.Zero)
                        {
                            value.SensorTimestampNs = Marshal.ReadInt64(ts.data);
                            if (value.SensorTimestampNs <= 0) return "INVALID_SENSOR_TIMESTAMP";
                        }
                    }
                    finally { ArImageMetadata_release(m); }
                }
                return null;
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException ||
                e is BadImageFormatException)
            {
                unavailable = true;
                return "ARCORE_NATIVE_ABI";
            }
        }
    }
}
#endif
