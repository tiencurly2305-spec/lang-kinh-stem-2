using UnityEngine;

namespace CardboardXR.Demos
{
    public static class MrWindowPlacement
    {
        // Use the actual headset orientation, including pitch. A yaw-only origin can leave
        // the whole first-run menu below the phone's display when it is lying face up.
        public static Pose InView(Pose head, float distance, float pitchOffset)
        {
            var rotation = head.rotation * Quaternion.Euler(-pitchOffset, 0, 0);
            return new Pose(head.position + rotation * (Vector3.forward * distance), rotation);
        }
    }
}
