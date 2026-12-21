// Optional helpers for Plus. No Unity scene or Transform writes.
using UnityEngine;

namespace AuraHands {
    public static class Projection {
        // Intrinsics in pixels for the SAME upright, unmirrored image as uv.
        // cameraToWorld uses the Unity eye pose at sample time, +Z forward.
        public static Ray RayFromUv(System.Numerics.Vector2 uv, Vector2 pixels, Vector2 focal,
                                   Vector2 principal, Vector3 cameraPosition, Quaternion cameraToWorld) {
            return RayFromUv(uv, pixels, focal, principal, Vector2.right, Vector2.down,
                cameraPosition, cameraToWorld);
        }

        // Raw AR camera image axes, expressed in the Unity eye plane (+x right, +y up).
        public static Ray RayFromUv(System.Numerics.Vector2 uv, Vector2 pixels, Vector2 focal,
                                   Vector2 principal, Vector2 imageX, Vector2 imageY,
                                   Vector3 cameraPosition, Quaternion cameraToWorld) {
            if(!(focal.x>0 && focal.y>0 && pixels.x>0 && pixels.y>0))
                throw new System.ArgumentException("intrinsics");
            var across = imageX * ((uv.X*pixels.x-principal.x)/focal.x) +
                         imageY * ((uv.Y*pixels.y-principal.y)/focal.y);
            var v=new Vector3(across.x,across.y,1f);
            return new Ray(cameraPosition,cameraToWorld*v.normalized);
        }
        // Angle is absolute relative to capture. Use view rotation at capture, never accumulate.
        public static Quaternion Rotation(Intent e,Quaternion viewAtBegin,Quaternion objectAtBegin) {
            if(e.kind!=Gesture.Twist && e.kind!=Gesture.Steer && e.kind!=Gesture.Tilt)
                throw new System.ArgumentException("angle gesture");
            var axis=e.kind==Gesture.Tilt?Vector3.right:Vector3.forward;
            return Quaternion.AngleAxis(e.value*Mathf.Rad2Deg,viewAtBegin*axis)*objectAtBegin;
        }
        public static float Scale(Intent e,float initial,float minimum,float maximum) {
            if(e.kind!=Gesture.Enlarge && e.kind!=Gesture.Shrink && e.kind!=Gesture.Resize)
                throw new System.ArgumentException("scale gesture");
            return Mathf.Clamp(initial*e.value,minimum,maximum);
        }
    }
}
