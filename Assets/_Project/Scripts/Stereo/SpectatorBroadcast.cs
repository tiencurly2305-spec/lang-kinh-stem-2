using System;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace CardboardXR.Stereo
{
    // A local MJPEG stream for one spectator. The phone's VR display is independent of this camera.
    public sealed class SpectatorBroadcast : MonoBehaviour
    {
        const int Port = 8765;
        const int FrameWidth = 1920;
        const int FrameHeight = 1080;
        const int JpegQuality = 76;
        const double CaptureInterval = 1.0 / 30;
        StereoRig rig;
        Camera spectator;
        RenderTexture target;
        Texture2D pixels;
        volatile TcpListener listener;
        byte[] latestFrame;
        readonly object frameLock = new object();
        Coroutine capture;
        AsyncGPUReadbackRequest readback;
        bool readbackPending;
        bool useAsyncReadback;
        volatile bool encoding;

        string sessionKey;
        public string JoinAddress { get; private set; }
        DateTime expires;
        void Update()
        {
            if (IsBroadcasting && DateTime.UtcNow >= expires) Stop();
        }
        void OnApplicationPause(bool pause) { if (pause && IsBroadcasting) Stop(); }
        public bool IsBroadcasting => listener != null;
        public void SetRig(StereoRig stereoRig) => rig = stereoRig;
        public void Toggle()
        {
            if (IsBroadcasting) Stop();
            else StartBroadcast();
        }

        void StartBroadcast()
        {
            if (rig == null) return;
            try
            {
                var entry = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();
                IPAddress address = null;
                foreach (var device in entry)
                {
                    if (device.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    foreach (var item in device.GetIPProperties().UnicastAddresses)
                    {
                        var bytes = item.Address.GetAddressBytes();
                        if (bytes.Length != 4) continue;
                        if (bytes[0] == 10 || bytes[0] == 192 && bytes[1] == 168 ||
                            bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                        {
                            address = item.Address;
                            if (device.Name.StartsWith("wlan", StringComparison.OrdinalIgnoreCase)) break;
                        }
                    }
                    if (address != null && device.Name.StartsWith("wlan", StringComparison.OrdinalIgnoreCase)) break;
                }
                if (address == null) throw new InvalidOperationException("Không có địa chỉ Wi-Fi nội bộ.");
                if (!SystemInfo.supportsAsyncGPUReadback)
                    throw new InvalidOperationException("Thiết bị không có đọc GPU bất đồng bộ.");
                sessionKey = Guid.NewGuid().ToString("N").Substring(0, 12);
                expires = DateTime.UtcNow.AddMinutes(45);
                JoinAddress = $"{address}:{Port}/{sessionKey}";
                var session = new TcpListener(address, Port);
                listener = session;
                session.Start();
                var server = new Thread(() => Serve(session)) { IsBackground = true };
                server.Start();
                var cameraObject = new GameObject("Laptop spectator camera");
                cameraObject.transform.SetParent(rig.transform, false);
                spectator = cameraObject.AddComponent<Camera>();
                spectator.enabled = false;
                spectator.stereoTargetEye = StereoTargetEyeMask.None;
                spectator.clearFlags = CameraClearFlags.SolidColor;
                spectator.fieldOfView = 60f;
                spectator.nearClipPlane = 0.05f;
                spectator.farClipPlane = 1000f;
                spectator.cullingMask &= ~(1 << StereoRig.CompositorLayer | 1 << StereoRig.RightEyeOnlyLayer);
                spectator.depth = -2;
                target = new RenderTexture(FrameWidth, FrameHeight, 24, RenderTextureFormat.ARGB32);
                if (!target.Create())
                    throw new InvalidOperationException("Could not allocate the spectator render texture.");
                spectator.targetTexture = target;
                useAsyncReadback = SystemInfo.supportsAsyncGPUReadback;
                capture = StartCoroutine(Capture(session));
            }
            catch (Exception exception)
            {
                Debug.LogError("[Spectator] Cannot start local broadcast: " + exception);
                Stop();
            }
        }

        IEnumerator Capture(TcpListener session)
        {
            var wait = new WaitForEndOfFrame();
            var frame = new byte[FrameWidth * FrameHeight * 4];
            double nextCapture = Time.realtimeSinceStartupAsDouble;
            while (listener == session)
            {
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                if (now < nextCapture || readbackPending || (!useAsyncReadback && encoding))
                    continue;

                nextCapture = Math.Max(now, nextCapture + CaptureInterval);
                spectator.enabled = true;
                yield return wait;
                spectator.enabled = false;
                if (useAsyncReadback)
                {
                    readbackPending = true;
                    readback = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32, result =>
                    {
                        if (listener != session)
                            return;
                        readbackPending = false;
                        if (result.hasError)
                        {
                            Debug.LogWarning("[Spectator] Async GPU readback failed.");
                            return;
                        }
                        if (encoding)
                            return;

                        result.GetData<byte>().CopyTo(frame);
                        EncodeFrame(session, frame);
                    });
                    continue;
                }
                ReadFrame(frame);
                EncodeFrame(session, frame);
            }
        }

        void ReadFrame(byte[] frame)
        {
            if (pixels == null)
                pixels = new Texture2D(FrameWidth, FrameHeight, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, FrameWidth, FrameHeight), 0, 0, false);
                pixels.GetRawTextureData<byte>().CopyTo(frame);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        void EncodeFrame(TcpListener session, byte[] frame)
        {
            encoding = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var jpeg = ImageConversion.EncodeArrayToJPG(frame, GraphicsFormat.R8G8B8A8_UNorm,
                        FrameWidth, FrameHeight, 0, JpegQuality);
                    lock (frameLock)
                    {
                        if (listener == session)
                            latestFrame = jpeg;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Spectator] Could not encode frame: " + exception.Message);
                }
                finally
                {
                    encoding = false;
                }
            });
        }

        void Serve(TcpListener session)
        {
            while (listener == session)
            {
                try
                {
                    using var client = session.AcceptTcpClient();
                    client.NoDelay = true;
                    client.ReceiveTimeout = 5000;
                    client.SendTimeout = 3000;
                    using var stream = client.GetStream();
                    using var request = new System.IO.MemoryStream(512);
                    uint suffix = 0;
                    while (request.Length < 4096)
                    {
                        var value = stream.ReadByte();
                        if (value < 0) break;
                        request.WriteByte((byte)value);
                        suffix = (suffix << 8) | (byte)value;
                        if (suffix == 0x0d0a0d0a) break;
                    }
                    var line = Encoding.ASCII.GetString(request.ToArray()).Split(new[] { "\r\n" }, 2, StringSplitOptions.None)[0];
                    if (suffix != 0x0d0a0d0a ||
                        !(line == "GET /" + sessionKey + " HTTP/1.1" || line == "GET /" + sessionKey + " HTTP/1.0"))
                    {
                        var denied = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                        stream.Write(denied, 0, denied.Length);
                        continue;
                    }
                    var header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary=frame\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
                    stream.Write(header, 0, header.Length);
                    byte[] sent = null;
                    while (listener == session)
                    {
                        byte[] current;
                        lock (frameLock) current = latestFrame;
                        if (current == null || ReferenceEquals(current, sent))
                        {
                            Thread.Sleep(5);
                            continue;
                        }
                        var part = Encoding.ASCII.GetBytes("--frame\r\nContent-Type: image/jpeg\r\nContent-Length: " + current.Length + "\r\n\r\n");
                        stream.Write(part, 0, part.Length);
                        stream.Write(current, 0, current.Length);
                        stream.WriteByte(13);
                        stream.WriteByte(10);
                        sent = current;
                    }
                }
                catch (Exception exception)
                {
                    if (listener == session) Debug.LogWarning("[Spectator] Viewer disconnected: " + exception.Message);
                }
            }
        }

        void Stop()
        {
            var session = listener;
            listener = null;
            JoinAddress = null;
            session?.Stop();
            if (capture != null) StopCoroutine(capture);
            capture = null;
            if (spectator != null) Destroy(spectator.gameObject);
            spectator = null;
            if (readbackPending)
            {
                readback.WaitForCompletion();
                readbackPending = false;
            }
            if (target != null) { target.Release(); Destroy(target); }
            target = null;
            if (pixels != null) Destroy(pixels);
            pixels = null;
            lock (frameLock) latestFrame = null;
        }

        void OnDestroy() => Stop();
    }
}
