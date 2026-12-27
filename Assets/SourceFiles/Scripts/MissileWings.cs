using UnityEngine;

public static class MissileWings
{
    // Cruciform set of 4 surfaces at the same longitudinal station.
    // Top/Bottom fins sit in the XY plane (normal = Z).
    // Left/Right fins sit in the XZ plane (normal = Y).
    private static void AddCruciform(
        Missile missile,
        MissileControlSurface top, MissileControlSurface bottom,
        MissileControlSurface left, MissileControlSurface right,
        float area, float span, float flapRatio,
        float xOffset, float bodyRadius, Airfoil airfoil)
    {
        float r = bodyRadius + span * 0.5f; // distance from the axis to the fin's center

        missile.AddWing(top, new Wing(area, 0f, span, flapRatio, Vector3.forward, new Vector3(xOffset, r, 0f), airfoil));
        missile.AddWing(bottom, new Wing(area, 0f, span, flapRatio, Vector3.forward, new Vector3(xOffset, -r, 0f), airfoil));
        missile.AddWing(left, new Wing(area, 0f, span, flapRatio, Vector3.up, new Vector3(xOffset, 0f, r), airfoil));
        missile.AddWing(right, new Wing(area, 0f, span, flapRatio, Vector3.up, new Vector3(xOffset, 0f, -r), airfoil));
    }

    // AIM-120 AMRAAM: 3.66 m long, 0.178 m diameter, 4 fixed mid-body lifting wings, 4 all-moving tail fins
    public static void AddAim120Wings(Missile missile, Airfoil airfoil)
    {
        const float radius = 0.089f;

        // Mid-body fixed lifting wings/strakes (span total ≈ 0.54 m, matches real AMRAAM)
        AddCruciform(missile,
            MissileControlSurface.WingTop, MissileControlSurface.WingBottom,
            MissileControlSurface.WingLeft, MissileControlSurface.WingRight,
            area: 0.08f, span: 0.18f, flapRatio: 0.0f,
            xOffset: 0.0f, bodyRadius: radius, airfoil: airfoil);

        AddCruciform(missile,
            MissileControlSurface.TailFinTop, MissileControlSurface.TailFinBottom,
            MissileControlSurface.TailFinLeft, MissileControlSurface.TailFinRight,
            area: 0.035f, span: 0.17f, flapRatio: 1.0f,   // 1.0 = whole fin moves
            xOffset: -1.6f, bodyRadius: radius, airfoil: airfoil);
    }

    // AIM-9 Sidewinder: 2.87 m long, 0.127 m diameter,
    // 4 control canards, 4 fixed tail fins, rollerons on the tail
    public static void AddAim9Wings(Missile missile, Airfoil airfoil)
    {
        const float radius = 0.0635f;

        // Control canards (forward)
        AddCruciform(missile,
            MissileControlSurface.CanardTop, MissileControlSurface.CanardBottom,
            MissileControlSurface.CanardLeft, MissileControlSurface.CanardRight,
            area: 0.012f, span: 0.14f, flapRatio: 1.0f,
            xOffset: 0.9f, bodyRadius: radius, airfoil: airfoil);

        // Tail fins (fixed, stability only)
        AddCruciform(missile,
            MissileControlSurface.TailFinTop, MissileControlSurface.TailFinBottom,
            MissileControlSurface.TailFinLeft, MissileControlSurface.TailFinRight,
            area: 0.03f, span: 0.25f, flapRatio: 0.0f,
            xOffset: -1.2f, bodyRadius: radius, airfoil: airfoil);

        // Rollerons: small roll-damping surfaces on the left/right tail fins
        float rr = radius + 0.2f;
        missile.AddWing(MissileControlSurface.RolleronLeft,
            new Wing(0.004f, 0f, 0.04f, 0f, Vector3.up, new Vector3(-1.38f, 0f, rr), airfoil));
        missile.AddWing(MissileControlSurface.RolleronRight,
            new Wing(0.004f, 0f, 0.04f, 0f, Vector3.up, new Vector3(-1.38f, 0f, -rr), airfoil));
    }
}