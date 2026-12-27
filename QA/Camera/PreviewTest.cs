using System;
using CardboardXR.Stereo;

static class PreviewTest
{
    static void Require(bool ok, string test) { if (!ok) throw new Exception(test); }

    static void Main()
    {
        var empty = new RgbPreviewBounds();
        Require(!empty.TryCover(1280,720,0,out _,out _), "no camera");
        Require(!empty.IncludeEye(0,0,0,1,1,0,0), "invalid depth");
        Require(!empty.IncludeEye(3,0,0,1,0,0,0), "invalid projection");
        Require(!empty.IncludeEye(3,0,0,1,1,float.NaN,0), "nonfinite projection");

        const float z=3.6f;
        float oldCoverage=3.2f / (2f*z*MathF.Tan(MathF.PI/6));
        Require(oldCoverage < .78f,"reproduce mono 60 degree underfill");
        int count=0;
        foreach (int eyes in new[] {1,2})
        foreach (float fov in new[] {30f,60f,85f,105f})
        foreach (float aspect in new[] {1f,16f/9f,20f/9f})
        foreach (float offset in new[] {-.21f,0f,.14f})
        foreach (int angle in new[] {0,90,180,270})
        foreach (int nativeWidth in new[] {960,1280})
        {
            var bounds = new RgbPreviewBounds();
            float fy=1f/MathF.Tan(fov*MathF.PI/360f), fx=fy/aspect;
            float xMax=0, yMax=0;
            for (int eye=0;eye<eyes;eye++) {
                int side=eyes==1 ? 0 : eye==0 ? -1 : 1;
                float eyeX=.032f*side;
                Require(bounds.IncludeEye(z,eyeX,0,fx,fy,side*offset,offset), "valid eye");
                // Independent inverse projection of all four corners per eye.
                foreach(int x in new[] {-1,1}) foreach(int y in new[] {-1,1}) {
                    xMax=Math.Max(xMax,Math.Abs(eyeX + z*(x+side*offset)/fx));
                    yMax=Math.Max(yMax,Math.Abs(z*(y+offset)/fy));
                }
            }
            Require(!bounds.TryCover(0,720,0,out _,out _),"invalid pixels");
            Require(!bounds.TryCover(nativeWidth,720,45,out _,out _),"invalid rotation");
            Require(bounds.TryCover(nativeWidth,720,angle,out float w,out float h),"valid cover");
            Require(Math.Abs(w/h-nativeWidth/720f)<1e-5f, "sensor aspect");
            if (angle % 180 != 0) (w,h)=(h,w);
            Require(w+1e-5f>=2*xMax && h+1e-5f>=2*yMax, "all corners covered");
            Require(Math.Min(Math.Abs(w-2*xMax),Math.Abs(h-2*yMax))<1e-5f,"minimal centered crop");
            count++;
        }
        Console.WriteLine($"Old mono vertical coverage at 60 degrees: {oldCoverage:P2}");
        Console.WriteLine($"{count} projection/rotation/aspect cases passed; geometry only, no Unity or device.");
    }
}
