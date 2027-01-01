package vn.langkinhstem.camera;

import android.content.Context;
import android.hardware.camera2.*;
import android.media.Image;
import android.media.ImageReader;
import android.os.Handler;
import android.os.HandlerThread;
import java.nio.ByteBuffer;
import android.graphics.ImageFormat;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.params.StreamConfigurationMap;
import android.os.Build;
import android.util.Size;
import android.util.SizeF;
import org.json.JSONArray;
import org.json.JSONObject;
import java.util.ArrayDeque;
import java.util.HashSet;
import java.util.Set;
import static android.hardware.camera2.CameraCharacteristics.*;

/** Camera2 inventory and separate exclusive RGB preview. Keep erased generic get(Key) calls on Java side. */
public final class StemCameraCatalog {
    private StemCameraCatalog() {}
    // Exclusive Camera2 fallback. One latest frame, never persisted. Only the Unity
    // thread consumes the front buffer; the camera thread writes the other buffer.
    public static final class Preview extends CameraDevice.StateCallback {
        private static Preview owner;
        private final HandlerThread thread = new HandlerThread("STEM-RGB");
        private final Handler handler;
        private final CameraManager manager;
        private final String id;
        private final android.app.Activity activity;
        private String physical;
        private CameraDevice device;
        private ImageReader reader;
        private volatile boolean stopped;
        private int w,h,orientation;
        private boolean realtime;
        private float span;
        private ByteBuffer front,back;
        private byte[] pixels;
        private long stamp,lastImage;
        private int angle;
        private boolean fresh;
        private static volatile String state="idle";

        private Preview(android.app.Activity a,String parent,String child){
            activity=a; id=parent; physical=child;
            manager=(CameraManager)a.getSystemService(Context.CAMERA_SERVICE);
            thread.start();handler=new Handler(thread.getLooper());
        }
        public static synchronized boolean start(android.app.Activity a,String parent,String child){
            if(owner!=null)return false;
            owner=new Preview(a,parent,child);
            state="opening";
            owner.handler.post(owner::open);
            return true;
        }
        public static synchronized void stop(){
            Preview p=owner;
            if(p!=null){p.stopped=true;p.handler.post(p::close);}
        }
        public static synchronized boolean idle(){return owner==null;}
        public static String status(){return state;}
        private static final long[] info=new long[7];
        public static synchronized long[] details(){return info.clone();}
        public static synchronized ByteBuffer poll(){
            Preview p=owner;
            if(p==null||p.stopped)return null;
            synchronized(p){
                if(!p.fresh)return null;
                p.fresh=false;
                ByteBuffer tmp=p.front;p.front=p.back;p.back=tmp;
                info[0]=p.stamp;info[1]=p.w;info[2]=p.h;info[3]=p.angle;
                info[4]=(long)(p.span*100000);info[5]=android.os.SystemClock.elapsedRealtimeNanos();info[6]=p.realtime?1:0;
                return p.front;
            }
        }
        private void open(){
            try{
                if(stopped){finish();return;}
                CameraCharacteristics c=manager.getCameraCharacteristics(id);
                if(!Integer.valueOf(LENS_FACING_BACK).equals(c.get(LENS_FACING)))throw new IllegalArgumentException();
                orientation=c.get(SENSOR_ORIENTATION);
                realtime=Integer.valueOf(SENSOR_INFO_TIMESTAMP_SOURCE_REALTIME).equals(c.get(SENSOR_INFO_TIMESTAMP_SOURCE));
                if(Build.VERSION.SDK_INT<28 || !c.getPhysicalCameraIds().contains(physical))physical="";
                android.util.Size best=null;
                for(android.util.Size s:c.get(SCALER_STREAM_CONFIGURATION_MAP).getOutputSizes(ImageFormat.YUV_420_888)){
                    int width=s.getWidth(),height=s.getHeight();
                    if(width<320||width>960||height>720)continue;
                    if(best==null||Math.abs(width-640)+Math.abs(height-480)<Math.abs(best.getWidth()-640)+Math.abs(best.getHeight()-480))best=s;
                }
                if(best==null)throw new IllegalStateException();
                w=best.getWidth();h=best.getHeight();
                front=ByteBuffer.allocateDirect(w*h*4);back=ByteBuffer.allocateDirect(w*h*4);
                pixels=new byte[w*h*4];
                reader=ImageReader.newInstance(w,h,ImageFormat.YUV_420_888,3);
                reader.setOnImageAvailableListener(this::image,handler);
                manager.openCamera(id,this,handler);
            }catch(Exception e){state="open:"+e.getClass().getSimpleName();finish();}
        }
        @Override public void onOpened(CameraDevice d){device=d;if(stopped)close();else configure();}
        @Override public void onDisconnected(CameraDevice d){state="disconnected";device=d;close();}
        @Override public void onError(CameraDevice d,int n){state="device:"+n;device=d;close();}
        @Override public void onClosed(CameraDevice d){finish();}
        private void close(){stopped=true;if(device!=null)device.close();}
        private void finish(){
            stopped=true;if(reader!=null)reader.close();
            synchronized(Preview.class){if(owner==this)owner=null;}
            thread.quitSafely();
        }
        private void retry(){
            if(!physical.isEmpty()&&!stopped){physical="";configure();}
            else {state="configure-failed";close();}
        }
        private void configure(){
            try{
                CameraCharacteristics c=manager.getCameraCharacteristics(physical.isEmpty()?id:physical);
                android.util.SizeF sensor=c.get(SENSOR_INFO_PHYSICAL_SIZE);
                float f=c.get(LENS_INFO_AVAILABLE_FOCAL_LENGTHS)[0];
                span=Math.min(sensor.getWidth(),sensor.getHeight()*w/h)/f;
                if(!(span>0.5f&&span<2f))throw new IllegalArgumentException();
                CameraCaptureSession.StateCallback cb=new CameraCaptureSession.StateCallback(){
                    @Override public void onConfigured(CameraCaptureSession session){
                        if(stopped){session.close();return;}
                        try{
                            CaptureRequest.Builder b=device.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW);
                            b.addTarget(reader.getSurface());
                            if(Build.VERSION.SDK_INT>=30)b.set(CaptureRequest.CONTROL_ZOOM_RATIO,1f);
                            session.setRepeatingRequest(b.build(),null,handler);
                            state=physical.isEmpty()?"logical-unverified":"physical-output:"+physical;
                        }catch(Exception ex){state="request:"+ex.getClass().getSimpleName();close();}
                    }
                    @Override public void onConfigureFailed(CameraCaptureSession session){session.close();retry();}
                };
                if(!physical.isEmpty()&&Build.VERSION.SDK_INT>=28){
                    android.hardware.camera2.params.OutputConfiguration o=new android.hardware.camera2.params.OutputConfiguration(reader.getSurface());
                    o.setPhysicalCameraId(physical);
                    device.createCaptureSessionByOutputConfigurations(java.util.Collections.singletonList(o),cb,handler);
                }else device.createCaptureSession(java.util.Collections.singletonList(reader.getSurface()),cb,handler);
            }catch(Exception ex){retry();}
        }
        private static byte clamp(int n){return (byte)Math.max(0,Math.min(255,n>>8));}
        private void image(ImageReader src){
            try(Image im=src.acquireLatestImage()){
                if(stopped||im==null||im.getTimestamp()<=lastImage || im.getWidth()!=w || im.getHeight()!=h)return;
                lastImage=im.getTimestamp();
                long now=android.os.SystemClock.elapsedRealtimeNanos();
                if(realtime){
                    if(lastImage>now||now-lastImage>=180000000L)return;
                    now=lastImage;
                }
                Image.Plane[] p=im.getPlanes();
                ByteBuffer y=p[0].getBuffer(),u=p[1].getBuffer(),v=p[2].getBuffer();
                int ys=p[0].getRowStride(),us=p[1].getRowStride(),vs=p[2].getRowStride();
                int up=p[1].getPixelStride(),vp=p[2].getPixelStride();
                int rot=(orientation+360-90*activity.getWindowManager().getDefaultDisplay().getRotation())%360;
                for(int j=0;j<h;j++)for(int i=0;i<w;i++){
                    int l=298*((y.get(j*ys+i)&255)-16);
                    int a=(u.get((j/2)*us+(i/2)*up)&255)-128,b=(v.get((j/2)*vs+(i/2)*vp)&255)-128;
                    int k=4*(rot==90?i*h+h-1-j:rot==270?(w-1-i)*h+j:rot==180?w*h-1-j*w-i:j*w+i);
                    pixels[k]=clamp(l+409*b+128);pixels[k+1]=clamp(l-100*a-208*b+128);
                    pixels[k+2]=clamp(l+516*a+128);pixels[k+3]=(byte)255;
                }
                synchronized(this){back.clear();back.put(pixels);back.rewind();angle=rot;stamp=now;fresh=true;}
            }catch(Exception ex){if(!stopped)state="image:"+ex.getClass().getSimpleName();}
        }
    }

    private static boolean has(int[] caps, int key) {
        if (caps != null) for (int value : caps) if (value == key) return true;
        return false;
    }

    public static String query(Context context) {
        try {
            CameraManager service=(CameraManager)context.getSystemService(Context.CAMERA_SERVICE);
            if (service==null) return "";
            ArrayDeque<String> pending=new ArrayDeque<>();
            Set<String> seen=new HashSet<>();
            for (String id:service.getCameraIdList()) pending.add(id);
            JSONArray rows=new JSONArray();
            int inaccessible=0;
            while (!pending.isEmpty()) {
                String id=pending.remove();
                if (!seen.add(id)) continue;
                try {
                    CameraCharacteristics c=service.getCameraCharacteristics(id);
                    int[] caps=c.get(REQUEST_AVAILABLE_CAPABILITIES);
                    boolean logical=has(caps,REQUEST_AVAILABLE_CAPABILITIES_LOGICAL_MULTI_CAMERA);
                    JSONArray children=new JSONArray();
                    if (Build.VERSION.SDK_INT>=28) {
                        try {
                            for (String child:c.getPhysicalCameraIds()) {
                                children.put(child);
                                pending.add(child);
                            }
                        } catch (RuntimeException blocked) { inaccessible++; logical=true; }
                    }
                    boolean rgb=has(caps,REQUEST_AVAILABLE_CAPABILITIES_BACKWARD_COMPATIBLE);
                    // Hidden physical children may not advertise a separate stream table.
                    boolean mono=has(caps,REQUEST_AVAILABLE_CAPABILITIES_MONOCHROME);
                    boolean depth=has(caps,REQUEST_AVAILABLE_CAPABILITIES_DEPTH_OUTPUT) && !rgb;
                    Integer facing=c.get(LENS_FACING);
                    SizeF sensor=c.get(SENSOR_INFO_PHYSICAL_SIZE);
                    Size pixels=c.get(SENSOR_INFO_PIXEL_ARRAY_SIZE);
                    float[] lenses=c.get(LENS_INFO_AVAILABLE_FOCAL_LENGTHS);
                    float focal=lenses!=null && lenses.length>0 ? lenses[0] : 0;
                    if (!rgb && !mono && !depth) {
                        // A hidden raw Bayer child may omit both BACKWARD_COMPATIBLE and
                        // stream tables. Its visible parent must still offer RGB output.
                        Integer cfa=c.get(SENSOR_INFO_COLOR_FILTER_ARRANGEMENT);
                        rgb=cfa!=null && (cfa==SENSOR_INFO_COLOR_FILTER_ARRANGEMENT_RGGB ||
                            cfa==SENSOR_INFO_COLOR_FILTER_ARRANGEMENT_GRBG ||
                            cfa==SENSOR_INFO_COLOR_FILTER_ARRANGEMENT_GBRG ||
                            cfa==SENSOR_INFO_COLOR_FILTER_ARRANGEMENT_BGGR);
                        if (!rgb) {
                            StreamConfigurationMap map=c.get(SCALER_STREAM_CONFIGURATION_MAP);
                            rgb=map!=null && map.getOutputSizes(ImageFormat.YUV_420_888)!=null;
                        }
                    }
                    rows.put(new JSONObject().put("id",id).put("back",facing!=null && facing==LENS_FACING_BACK)
                        .put("rgb",rgb && !mono).put("depth",depth || mono)
                        .put("logical",logical || children.length()>0).put("children",children)
                        .put("widthMm",sensor==null?0:sensor.getWidth()).put("heightMm",sensor==null?0:sensor.getHeight())
                        .put("width",pixels==null?0:pixels.getWidth()).put("height",pixels==null?0:pixels.getHeight())
                        .put("focal",focal).put("singleFocal",lenses!=null && lenses.length==1));
                } catch (Exception unavailable) { inaccessible++; }
            }
            return new JSONObject().put("rows",rows).put("inaccessible",inaccessible).toString();
        } catch (Exception denied) { return ""; }
    }
}
