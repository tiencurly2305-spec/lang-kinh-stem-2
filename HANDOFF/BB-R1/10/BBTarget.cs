#if UNITY_5_3_OR_NEWER
using UnityEngine;
using UnityEngine.Events;
using V=System.Numerics.Vector3;

namespace BB10 {
// Attach to a movable root. Child colliders inherit the same identity.
public sealed class BBTarget : MonoBehaviour {
    public bool ui, panel, lens, socket, canTilt, movable=true;
    public Vector3 localPullAxis=Vector3.right;
    public UnityEvent onTap, onDouble, onRelease;
    public readonly Item State=new Item();
    Vector3 size;
    Quaternion initial;
    Rigidbody body;
    public static V ToV(Vector3 p)=>new V(p.x,p.y,p.z);
    static Vector3 From(V p)=>new Vector3(p.X,p.Y,p.Z);

    void Awake() {
        size=transform.localScale; initial=transform.rotation;
        body=GetComponent<Rigidbody>();
        State.Home=State.Position=ToV(transform.position);
        State.Axis=ToV(transform.TransformDirection(localPullAxis));
        State.UI=ui; State.Panel=panel; State.Lens=lens; State.Socket=socket;
        State.CanTilt=canTilt; State.Movable=movable;
        if(body!=null && !body.isKinematic) {
            State.Movable=false;
            Debug.LogWarning("BB10 requires kinematic targets. Dynamic motion belongs to the physics host.",this);
        }
    }
    void OnEnable()=>State.Enabled=true;
    void OnDisable()=>State.Enabled=false;
    public void Apply(G gesture) {
        if(!isActiveAndEnabled) return;
        if(gesture==G.Tap) {onTap?.Invoke();return;}
        if(gesture==G.DoubleTap) {onDouble?.Invoke();return;}
        if(gesture==G.Release || gesture==G.Drop) {onRelease?.Invoke();return;}
        if(gesture!=G.Drag && gesture!=G.Twist && gesture!=G.Tilt && gesture!=G.Steer &&
           gesture!=G.Resize && gesture!=G.Enlarge && gesture!=G.Shrink && gesture!=G.Transform &&
           gesture!=G.Restore && gesture!=G.Assemble) return;
        if(body!=null && !body.isKinematic) return;
        var rotation=initial*Quaternion.Euler(State.Pitch,0,State.Roll);
        if(body!=null) {body.position=From(State.Position);body.rotation=rotation;}
        else transform.SetPositionAndRotation(From(State.Position),rotation);
        transform.localScale=size*State.Scale;
    }
}
}
#endif
