using UnityEngine;

public class AtmosphereUtils{

    public static void Atmosphere(float altM, out float speedOfSound, out float density)
    {
        float h = Mathf.Clamp(altM, 0f, 11000f);                 // troposphere only
        float T = 288.15f - 0.0065f * h;
        speedOfSound = Mathf.Sqrt(1.4f * 287.05f * T);
        density = 1.225f * Mathf.Pow(T / 288.15f, 4.2559f);
    }

}