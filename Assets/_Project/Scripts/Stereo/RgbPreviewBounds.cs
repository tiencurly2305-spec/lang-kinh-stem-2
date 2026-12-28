using System;

namespace CardboardXR.Stereo
{
    // Bounds at a head-local depth, for the untracked RGB preview only. The eye cameras
    // have parallel forward axes but independent offsets and asymmetric projections.
    public struct RgbPreviewBounds
    {
        float halfWidth, halfHeight;

        public float Width => halfWidth * 2f;
        public float Height => halfHeight * 2f;

        public bool IncludeEye(float depth, float eyeX, float eyeY,
                               float p00, float p11, float p02, float p12)
        {
            if (!(depth > 0f && p00 > 0f && p11 > 0f)) return false;
            // x = eyeX + depth * (NDC.x + p02) / p00, with NDC in [-1,1].
            float dx = depth / p00, dy = depth / p11;
            float x = Math.Abs(eyeX + p02 * dx) + dx;
            float y = Math.Abs(eyeY + p12 * dy) + dy;
            if (!(x > 0 && x < float.PositiveInfinity && y > 0 && y < float.PositiveInfinity)) return false;
            halfWidth = Math.Max(halfWidth, x);
            halfHeight = Math.Max(halfHeight, y);
            return true;
        }

        // Return the scale BEFORE the WebCamTexture rotation. Crop equally at opposite
        // edges without stretching the sensor aspect. This is not a calibrated AR image.
        public bool TryCover(int pixelsX, int pixelsY, int degrees, out float width, out float height)
        {
            width = height = 0;
            if (pixelsX <= 0 || pixelsY <= 0 || degrees % 90 != 0 || halfWidth <= 0 || halfHeight <= 0)
                return false;
            bool swap = degrees % 180 != 0;
            float unitsPerPixel = 2f * Math.Max((swap ? halfHeight : halfWidth) / pixelsX,
                                                (swap ? halfWidth : halfHeight) / pixelsY);
            width = pixelsX * unitsPerPixel;
            height = pixelsY * unitsPerPixel;
            return width > 0 && width < float.PositiveInfinity && height > 0 && height < float.PositiveInfinity;
        }
    }
}
