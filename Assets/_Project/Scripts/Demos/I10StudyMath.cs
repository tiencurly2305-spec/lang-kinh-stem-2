using System;

namespace CardboardXR.Demos
{
    // SI units except where the name indicates km. Plot scaling is separate.
    internal static class I10StudyMath
    {
        internal static double Height(double a, double b, double c, double x, double z = 0) =>
            a * (x * x + z * z) + b * x + c;

        // Ordered intersection of x+y+z=k with the unit cube, 0<k<3.
        internal static (double x,double y,double z)[] CubeSection(double k)
        {
            if (!(k>0 && k<3)) return Array.Empty<(double,double,double)>();
            if (k<=1) return new[]{(k,0d,0d),(0d,k,0d),(0d,0d,k)};
            if (k>=2) return new[]{(k-2,1d,1d),(1d,k-2,1d),(1d,1d,k-2)};
            double t=k-1;
            return new[]{(1d,t,0d),(t,1d,0d),(0d,1d,t),(0d,t,1d),(t,0d,1d),(1d,0d,t)};
        }

        internal static double DiagramLength(double length) => .095 * length;
        internal static double LensScale(double distance, double image) =>
            .12 / Math.Max(distance, double.IsInfinity(image) ? distance : Math.Abs(image));
        internal static double SecondaryVoltage(double scale) =>
            220.0 * Math.Max(50, Math.Round(250 * scale)) / 500;
        internal static double PeakTorque(double scale) => 120 * .45 * (2 * scale) * .008;

        internal static double Pendulum(double length, double t) =>
            .15 * Math.Cos(t * Math.Sqrt(9.81 / length));

        internal static double PulleyAcceleration(double m1, double m2) => 9.81 * (m2 - m1) / (m1 + m2);

        internal static double InclineForce(double mass, double angleRad) => 9.81 * mass * Math.Sin(angleRad);

        internal static double ImageDistance(double focal, double distance) =>
            Math.Abs(distance - focal) < 1e-7 ? double.PositiveInfinity : focal * distance / (distance - focal);

        // Ideal, uniform flux through N turns. Phi(t) = A B cos(wt).
        internal static double Emf(double turns, double area, double field, double omega, double t) =>
            turns * area * field * omega * Math.Sin(omega * t);

        internal static (double left, double right) AfterImpact(double m1, double m2, double u, double v) =>
            (((m1 - m2) * u + 2 * m2 * v) / (m1 + m2), ((m2 - m1) * v + 2 * m1 * u) / (m1 + m2));

        internal static (double p, double s) Seismic(double km, double depthKm)
        {
            double d = Math.Sqrt(km * km + depthKm * depthKm);
            return (d / 6, d / 3.5);
        }

        internal static int Ways(int sum) => Math.Max(0, 6 - Math.Abs(7 - sum));

        // Positive local Y, X, Z show 1, 2, 3. Opposite faces sum to seven.
        internal static int UpFace(float x, float y, float z)
        {
            if (Math.Abs(y) >= Math.Max(Math.Abs(x), Math.Abs(z))) return y >= 0 ? 1 : 6;
            if (Math.Abs(x) > Math.Abs(z)) return x >= 0 ? 2 : 5;
            return z >= 0 ? 3 : 4;
        }
    }
}
