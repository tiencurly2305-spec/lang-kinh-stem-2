package vn.langkinhstem.camera;

import android.content.Context;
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

/** Camera2 inventory only. Never opens a device. Keep erased generic get(Key) calls on Java side. */
public final class StemCameraCatalog {
    private StemCameraCatalog() {}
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
                        .put("focal",focal));
                } catch (Exception unavailable) { inaccessible++; }
            }
            return new JSONObject().put("rows",rows).put("inaccessible",inaccessible).toString();
        } catch (Exception denied) { return ""; }
    }
}
