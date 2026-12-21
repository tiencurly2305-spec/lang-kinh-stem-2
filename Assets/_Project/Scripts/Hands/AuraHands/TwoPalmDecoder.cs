using CardboardXR.Hands;
using UnityEngine;
using System;

namespace AuraHands
{
    // Two greedy passes. Rank raw finite logits as in PalmDecoder.TryDecodeBest.
    // Ties keep the lower anchor index. Only returned slots are valid.
    public static class TwoPalmDecoder
    {
        public const int MaxPalms = 2;
        const int N = PalmDecoder.AnchorCount;
        const int K = PalmDecoder.ValuesPerAnchor;
        const int Pixels = PalmDecoder.InputSize;
        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static bool Finite(Vector2 v) => Finite(v.x) && Finite(v.y);
        static bool Unit(float v) => v >= 0f && v <= 1f;

        public static int Decode(float[] boxes, float[] scores, Vector2[] anchors,
            float minScore, float iouThreshold, Palm[] output)
        {
            if (output == null || output.Length < MaxPalms) return 0;
            output[0] = output[1] = default;
            if (boxes == null || scores == null || anchors == null ||
                boxes.Length < N*K || scores.Length < N || anchors.Length < N ||
                !Unit(minScore) || !Unit(iouThreshold)) return 0;

            int first = -1;
            for (int pass = 0; pass < MaxPalms; pass++)
            {
                int best = -1;
                Palm winner = default;
                for (int i = 0; i < N; i++)
                {
                    if (i == first || !Finite(scores[i]) ||
                        (best >= 0 && scores[i] <= scores[best])) continue;
                    if (!TryRead(boxes, i*K, anchors[i], out Palm p)) continue;
                    if (pass == 1 && IoU(output[0], p) > iouThreshold) continue;
                    best = i;
                    winner = p;
                }
                if (best < 0) return pass;
                // Sigmoid is monotone. Only the winning logit needs conversion.
                winner.score = PalmDecoder.Sigmoid(scores[best]);
                if (winner.score < minScore) return pass;
                output[pass] = winner;
                if (pass == 0) first = best;
            }
            return MaxPalms;
        }

        static bool TryRead(float[] b, int o, Vector2 a, out Palm p)
        {
            p = default;
            if (!Finite(a) || !(b[o+2] > 0f && b[o+3] > 0f)) return false;
            for (int j = 0; j < K; j++) if (!Finite(b[o+j])) return false;
            p.size = new Vector2(b[o+2], b[o+3]) / Pixels;
            p.center = a + new Vector2(b[o], b[o+1]) / Pixels;
            p.wrist = a + new Vector2(b[o+4], b[o+5]) / Pixels;
            p.middleKnuckle = a + new Vector2(b[o+8], b[o+9]) / Pixels;
            return p.size.x > 0 && p.size.y > 0 && Finite(p.center)
                && Finite(p.wrist) && Finite(p.middleKnuckle);
        }

        // Work in double before adding widths or multiplying areas.
        static double Overlap(double x, double w, double y, double h) =>
            Math.Max(0d, Math.Min(Math.Min(w,h), (w+h)*0.5d - Math.Abs(x-y)));

        static double IoU(Palm a, Palm b)
        {
            double area = Overlap(a.center.x,a.size.x,b.center.x,b.size.x)
                        * Overlap(a.center.y,a.size.y,b.center.y,b.size.y);
            double union = (double)a.size.x*a.size.y + (double)b.size.x*b.size.y - area;
            return union > 0d ? area / union : 0d;
        }
    }
}

