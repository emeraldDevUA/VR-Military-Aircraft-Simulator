using System;

public static class Units
{
    public const double MpsToKts       = 1.0 / 0.514444;
    public const double MToFt          = 1.0 / 0.3048;
    public const double MpsToFpm       = 196.850394;     // m/s -> ft/min
    public const double KgToLbs        = 2.20462262;
    public const double KgPerSToLbsPerHr = 2.20462262 * 3600.0;
    public const double PaToPsi        = 1.0 / 6894.757;

    public static double RadToDeg(double r) => r * 180.0 / Math.PI;
    public static double DegToRad(double d) => d * Math.PI / 180.0;
    public static double KelvinToCelsius(double k) => k - 273.15;


    public const double kN = 1000;
}