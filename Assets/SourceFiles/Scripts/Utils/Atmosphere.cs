using UnityEngine;

public class AtmosphereUtils
{


    private const float MaxAlt = 11000f;
    private const float Step = 100f;
    private const float InvStep = 1f / Step;
    private const int TableSize = (int)(MaxAlt / Step) + 1;   // 111 entries

    private static float[] s_density;
    private static float[] s_speedOfSound;


    public static void Atmosphere(float altM, out float speedOfSound, out float density)
    {
        float h = Mathf.Clamp(altM, 0f, 11000f);                 // troposphere only
        float T = 288.15f - 0.0065f * h;
        speedOfSound = Mathf.Sqrt(1.4f * 287.05f * T);
        density = 1.225f * Mathf.Pow(T / 288.15f, 4.2559f);
    }


    public static void computeLookUpTable()
    {
        s_density = new float[TableSize];
        s_speedOfSound = new float[TableSize];

        for (int i = 0; i < TableSize; i++)
        {
            // Uses the exact function, so the table can never drift from it
            Atmosphere(i * Step, out s_speedOfSound[i], out s_density[i]);
        }
    }

    public static void sampleAtmosphereCached(float altM, out float speedOfSound, out float density)
    {
        if (s_density == null)
            computeLookUpTable();

        float f = Mathf.Clamp(altM, 0f, MaxAlt) * InvStep;
        int i = (int)f;
        if (i > TableSize - 2) i = TableSize - 2;   // altitude exactly at the top of the table
        float t = f - i;

        density = Mathf.Lerp(s_density[i], s_density[i + 1], t);
        speedOfSound = Mathf.Lerp(s_speedOfSound[i], s_speedOfSound[i + 1], t);
    }

}