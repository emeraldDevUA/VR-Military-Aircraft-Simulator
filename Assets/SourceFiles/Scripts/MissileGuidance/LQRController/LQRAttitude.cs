using System;
using UnityEngine;

// LQR attitude control:
//   θ' = ω,  ω' = u / I            x = [θ, ω]ᵀ
//   J  = ∫ (q_e·θ² + q_ω·ω² + q_u·u²) dt
//   u  = −K·x = k1·e − k2·ω,       e = −θ (desired − current),  |u| ≤ uMax
//   k1 = √(q_e / q_u)
//   k2 = √(q_ω / q_u + 2·I·k1)

public class LQRAttitude
{
    public float Inertia { get; } // I, kg·m²
    public float EMax { get; }    // e_max, rad   → q_e = 1/e_max²
    public float WMax { get; }    // ω_max, rad/s → q_ω = 1/ω_max²
    public float UMax { get; }    // u_max, N·m   → q_u = 1/u_max², also the torque limit

    public float K1 { get; }      // angle gain
    public float K2 { get; }      // damping gain

    public LQRAttitude(float inertia = 0.2f, float eMax = 0.2f, float wMax = 5f, float uMax = 3f)
    {
        Inertia = RequirePositive(inertia, nameof(inertia));
        EMax = RequirePositive(eMax, nameof(eMax));
        WMax = RequirePositive(wMax, nameof(wMax));
        UMax = RequirePositive(uMax, nameof(uMax));

        // Bryson's rule: weight = 1 / (max allowed value)²
        float qE = 1f / (EMax * EMax);   // q_e
        float qW = 1f / (WMax * WMax);   // q_ω
        float qU = 1f / (UMax * UMax);   // q_u = R

        K1 = (float)Math.Sqrt(qE / qU);
        K2 = (float)Math.Sqrt(qW / qU + 2f * Inertia * K1);
    }

    // d = normalize(v + a·τ): direction of the velocity after τ seconds of PN acceleration a.
    public static Vector3 DesiredDirection(Vector3 velocity, Vector3 acceleration, float tau, Vector3 toTarget)
    {
        Vector3 d = (velocity + acceleration * tau).normalized;
        if (d.sqrMagnitude < 0.001f)
            d = toTarget.normalized;
        return d;
    }

    // Rotation vector from f to d:
    //   e = n̂ · φ,   n̂ = (f × d) / |f × d|,   φ = atan2(|f × d|, f · d)
    public static Vector3 AttitudeError(Vector3 forward, Vector3 desiredDir)
    {
        Vector3 f = forward.normalized;
        Vector3 d = desiredDir.normalized;
        if (f.sqrMagnitude < 0.5f || d.sqrMagnitude < 0.5f)
            return Vector3.zero;

        Vector3 cross = Vector3.Cross(f, d);
        float sin = cross.magnitude;               // sin φ
        float cos = Vector3.Dot(f, d);             // cos φ
        float angle = (float)Math.Atan2(sin, cos); // φ ∈ [0, π], accurate near 0 and π

        if (sin > 1e-6f)
            return cross / sin * angle;

        if (cos > 0f)
            return Vector3.zero; // φ = 0

        // φ = π: f × d = 0, so use any axis ⟂ f
        Vector3 helper = Math.Abs(f.y) < 0.9f ? new Vector3(0f, 1f, 0f) : new Vector3(1f, 0f, 0f);
        return Vector3.Cross(f, helper).normalized * (float)Math.PI;
    }

    // u = k1·e − k2·ω,  |u| ≤ uMax  (world space, for rb.AddTorque)
    public Vector3 ComputeTorque(Vector3 forward, Vector3 desiredDir, Vector3 angularVelocity)
    {
        Vector3 error = AttitudeError(forward, desiredDir);       // e
        Vector3 torque = K1 * error - K2 * angularVelocity;       // u = k1·e − k2·ω
        return Vector3.ClampMagnitude(torque, UMax);              // keeps direction, limits length
    }

    static float RequirePositive(float value, string name)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            throw new ArgumentOutOfRangeException(name);
        return value;
    }
}
