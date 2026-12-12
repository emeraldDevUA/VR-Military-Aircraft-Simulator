# PN and LQR Implementation

This part of the project implements the guidance (PN) and control (LQR) systems for a missile.

## Files

| file | what | math |
|---|---|---|
| `ProportionalNavigation/ProportionalNavigation.cs` | guidance | a = N · Vc · (ω × r̂), \|a\| ≤ aMax. Above 45° to the target: pursuit, turn straight at it |
| `LQRController/LQRAttitude.cs` | attitude control | double integrator ω' = u / I, u = k1·e − k2·ω, k1, k2 from the Riccati equation, weights by Bryson's rule |
| `LQRController/LQRController.cs` | Unity component | PN → d = normalize(v + a·τ) → LQR torque → velocity follows the nose |

## Unity

Add `LQRController` to an object with a Rigidbody and set `target`. Defaults: N = 4, aMax = 40 m/s², I = 0.2 kg·m², uMax = 3 N·m.

## Tests

Run `dotnet run` in `Tests~/PNTest` or `Tests~/LQRTest`. The `~` makes Unity ignore the folder, so the `UnityStubs/Vector3.cs` stub and the console test programs are not compiled into the game. All checks pass.

| folder | covers | report |
|---|---|---|
| `Tests~/PNTest` | formulas, Hit / NotClosing, clamp, pursuit, side targets 0–85° | [PNTest/TESTS.md](Tests~/PNTest/TESTS.md) |
| `Tests~/LQRTest` | gains, attitude error, torque limit, step response, PN + LQR cascade | [LQRTest/TESTS.md](Tests~/LQRTest/TESTS.md) |

Plots are in `Tests~/PNTest/img` and `Tests~/LQRTest/img`.

## Kalman filter

`LQRController` takes the exact target position. To use radar data, update the filter every `FixedUpdate` and give PN its estimate instead of `target.position` and the target's velocity in `UpdatePNCommand()`:

```csharp
kalman.Update(radarMeasurement, Time.fixedDeltaTime);
PNCommand cmd = pn.Compute(transform.position, rb.linearVelocity, kalman.Position, kalman.Velocity);
```
