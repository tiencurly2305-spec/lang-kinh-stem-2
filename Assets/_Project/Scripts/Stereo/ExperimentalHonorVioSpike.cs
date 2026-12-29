#if EXP_HONOR_VIO_SPIKE
using UnityEngine;

namespace CardboardXR.Stereo.Experimental
{
    /// <summary>
    /// Isolated experimental contract for non-ARCore Monocular VIO / MagicOS AREngine research on HONOR Magic6 Pro.
    /// Compiled ONLY when EXP_HONOR_VIO_SPIKE is explicitly defined on grap/exp-honor-vio-slam-spike.
    /// Never claims 6DoF unless metric scale, hardware SENSOR_TIMESTAMP sync (<2ms), and covariance (<0.03m) pass.
    /// </summary>
    public interface IExperimentalSixDofPoseProvider
    {
        string ProviderName { get; }
        bool IsRunning { get; }
        bool HasMetricScaleConfirmed { get; }
        float PositionStdDevMeters { get; }
        float TimestampSyncErrorMs { get; }
        bool TryGetCameraWorldPose(out Pose worldPose);
    }
}
#endif