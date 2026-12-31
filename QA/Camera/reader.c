#include <stdint.h>
#include <stddef.h>
#include <assert.h>
struct entry { uint32_t tag; uint8_t type; uint32_t count; const void *data; };
_Static_assert(offsetof(struct entry,data)==16,"64-bit entry layout");
static int refs,mode;
static uint64_t exposure=1000000001;
static int session,frame,config,camera,meta,pose;
static struct native { int version; void *ptr; } s={1,&session}, f={1,&frame};
void* fixture(int which,int error) {mode=error; f.version=mode==1?2:1; return which?&s:&f;}
int balance(void){return refs;}
void ArFrame_getTimestamp(void*a,void*b,int64_t*out){assert(a==s.ptr && b==f.ptr);*out=1000000000;}
void ArCameraConfig_create(void*a,void**c){*c=&config;refs++;}
void ArSession_getCameraConfig(void*a,void*c){assert(c==&config);}
void ArCameraConfig_getCameraId(void*a,void*c,const char**p){*p="parent";refs++;}
void ArCameraConfig_destroy(void*c){refs--;}
void ArString_release(void*p){refs--;}
int ArFrame_acquireImageMetadata(void*a,void*b,void**m){*m=&meta;refs++;return 0;}
int ArImageMetadata_getConstEntry(void*a,void*m,uint32_t tag,struct entry *e){
    assert(m==&meta);
    if(tag==0x1a0002){if(mode==2)return -1;*e=(struct entry){tag,0,6,"child"};}
    else {assert(tag==0xe0010);*e=(struct entry){tag,3,1,&exposure};}
    return 0;
}
void ArImageMetadata_release(void*m){refs--;}
void ArFrame_acquireCamera(void*a,void*b,void**c){*c=&camera;refs++;}
void ArCamera_getTrackingState(void*a,void*c,int*state){*state=mode==3;}
void ArCamera_release(void*c){refs--;}
void ArPose_create(void*a,void*r,void**p){*p=&pose;refs++;}
void ArCamera_getDisplayOrientedPose(void*a,void*c,void*p){assert(p==&pose && c==&camera);}
void ArPose_getPoseRaw(void*a,void*p,float*data){for(int i=0;i<7;i++) data[i]=i<3?0:i-2;}
void ArPose_destroy(void*p){refs--;}
