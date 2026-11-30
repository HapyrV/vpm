using System;

namespace Hapyr.Retroma
{
    /// <summary>
    /// OKLCH to sRGB and back (Björn Ottosson's matrices), the colour space Retroma's CSS uses.
    /// No Unity types, so it can be compiled and tested outside the editor. Out-of-gamut colours lose chroma
    /// until they fit, as CSS Color 4 gamut mapping does. Channels are 0..1, hue in degrees.
    /// </summary>
    public static class Oklch
    {
        public static void FromSrgb(double r, double g, double b, out double lightness, out double chroma, out double hue)
        {
            r = ToLinear(r);
            g = ToLinear(g);
            b = ToLinear(b);
            double l = Math.Pow(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b, 1.0 / 3.0);
            double m = Math.Pow(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b, 1.0 / 3.0);
            double s = Math.Pow(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b, 1.0 / 3.0);
            lightness = 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s;
            double a = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s;
            double bb = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s;
            chroma = Math.Sqrt(a * a + bb * bb);
            hue = Normalize(Math.Atan2(bb, a) * 180.0 / Math.PI);
        }

        public static void ToSrgb(double lightness, double chroma, double hue, out double r, out double g, out double b)
        {
            if (!TryConvert(lightness, chroma, hue, out r, out g, out b))
            {
                double lo = 0.0, hi = chroma;
                for (int i = 0; i < 16; i++)
                {
                    double mid = (lo + hi) * 0.5;
                    if (TryConvert(lightness, mid, hue, out _, out _, out _))
                        lo = mid;
                    else
                        hi = mid;
                }
                TryConvert(lightness, lo, hue, out r, out g, out b);
            }
            r = FromLinear(Clamp01(r));
            g = FromLinear(Clamp01(g));
            b = FromLinear(Clamp01(b));
        }

        public static double Normalize(double degrees)
        {
            degrees %= 360.0;
            return degrees < 0.0 ? degrees + 360.0 : degrees;
        }

        // Linear-light channels; false when the colour falls outside sRGB.
        private static bool TryConvert(double lightness, double chroma, double hue, out double r, out double g, out double b)
        {
            double a = chroma * Math.Cos(hue * Math.PI / 180.0);
            double bb = chroma * Math.Sin(hue * Math.PI / 180.0);
            double l = Cube(lightness + 0.3963377774 * a + 0.2158037573 * bb);
            double m = Cube(lightness - 0.1055613458 * a - 0.0638541728 * bb);
            double s = Cube(lightness - 0.0894841775 * a - 1.2914855480 * bb);
            r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
            g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
            b = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;
            const double eps = 0.0005;
            return r >= -eps && r <= 1.0 + eps && g >= -eps && g <= 1.0 + eps && b >= -eps && b <= 1.0 + eps;
        }

        private static double Cube(double x) => x * x * x;
        private static double Clamp01(double x) => x < 0.0 ? 0.0 : x > 1.0 ? 1.0 : x;
        private static double ToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        private static double FromLinear(double c) => c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1.0 / 2.4) - 0.055;
    }
}
