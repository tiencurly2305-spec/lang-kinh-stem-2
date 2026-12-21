using UnityEngine;

namespace CardboardXR.Stereo
{
    public readonly struct SpatialPoseSample
    {
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly long TimestampNs;

        // Position in meters in a gravity-aligned Unity session space. Timestamp is the
        // associated frame, before clock alignment by HeadPoseFusion.
        public SpatialPoseSample(Vector3 position, Quaternion rotation, long timestampNs)
        {
            Position = position;
            Rotation = rotation;
            TimestampNs = timestampNs;
        }
    }

    public interface IHeadPoseProvider
    {
        string BackendId { get; }
        bool TryGetSpatialPose(out SpatialPoseSample sample);
    }

    public enum SpatialTrackingPhase
    {
        Initializing, Tracking6Dof, TrackingLimited, TrackingLost, Fallback3Dof, Relocalizing
    }

    public sealed class SpatialPoseHealth
    {
        float missing;
        float stable;
        bool seenPosition;
        bool recovering;

        public SpatialTrackingPhase Phase { get; private set; } = SpatialTrackingPhase.Fallback3Dof;
        public bool WorldAnchorsAvailable => Phase == SpatialTrackingPhase.Tracking6Dof;

        public SpatialTrackingPhase Step(bool requested, bool validTranslation, float deltaSeconds)
        {
            if (!requested)
            {
                missing = stable = 0;
                seenPosition = recovering = false;
                return Phase = SpatialTrackingPhase.Fallback3Dof;
            }

            var dt = Mathf.Clamp(deltaSeconds, 0, .25f);
            if (validTranslation)
            {
                missing = 0;
                stable += dt;
                if (recovering && stable < .15f) return Phase = SpatialTrackingPhase.Relocalizing;
                if (stable < .10f) return Phase = SpatialTrackingPhase.Initializing;
                recovering = false;
                seenPosition = true;
                return Phase = SpatialTrackingPhase.Tracking6Dof;
            }

            stable = 0;
            missing += dt;
            recovering |= seenPosition;
            if (missing >= 8f) return Phase = SpatialTrackingPhase.Fallback3Dof;
            if (!seenPosition && missing < 1.5f) return Phase = SpatialTrackingPhase.Initializing;
            return Phase = missing < .35f ? SpatialTrackingPhase.TrackingLimited : SpatialTrackingPhase.TrackingLost;
        }
    }
}
