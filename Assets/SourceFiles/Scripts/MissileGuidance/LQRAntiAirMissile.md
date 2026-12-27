# LQR Anti-Air Missile Adaptation

This document summarizes how the standalone `LQRAttitude` controller was adapted to steer the aerodynamic missiles under `Assets/SourceFiles/Scripts/Aircraft/AircraftWeaponary/Missiles/` (specifically the `AIM-120` anti-air missile), along with the bugs found and fixed during testing with `RigidbodyLogger` telemetry.

---

## 1. Why `LQRController` Couldn't Be Dropped In As-Is

The existing `LQRController` (`MissileGuidance/LQRController/LQRController.cs`) and the aerodynamic `Missile` classes differed in several fundamental ways:

| Aspect | `LQRController` | `Missile` / `AntiAirMissile` |
|---|---|---|
| Actuation | Direct `rb.AddTorque` + `Vector3.Slerp` on velocity | Normalized `MissileInput` (`roll`, `pitch`, `yaw` ∈ `[-1, 1]`) → `Wing.Apply` (`AddForceAtPosition`) |
| Forward axis | Local `+Z` (`transform.forward`) | Local `+X` (`Vector3.right`), `+Y` up, `+Z` left |
| Inertia model | Overwrites `rb.inertiaTensor = Vector3.one * 0.2f` | Slender cylinder (`AIM-120` 150 kg BoxCollider: `I ≈ (1.0, 167.95, 167.95) kg·m²`) |
| Roll control | None (`cross(f, d) ⊥ f`; `-K2 * ω` only damps roll rate) | Needs explicit roll stabilization toward `targetRoll` |
| Rate damping | Provided by LQR (`-K2 * ω`) | Separate `ApplyRateDamping` with huge constants (`pitch/yaw = 3e5`, `roll = 350`) |
| Axis scheduling | Simultaneous 3D torque | `AntiAirMissile` switches between one axis at a time (`Yaw`, `Pitch`, `Roll`) |

Because `LQRAttitude` itself is pure math and takes `forward` as a parameter, it could be reused directly inside a new subclass: **`LQRAntiAirMissile : AntiAirMissile`**.

---

## 2. Control Architecture (`LQRAntiAirMissile`)

```mermaid
flowchart LR
    PN["ProportionalNavigation (N=4, aMax=300 m/s²)"] --> G["Gravity Comp & AoA Mapping (thrust + mid-body wing lift)"]
    G --> PY["Pitch/Yaw LQRAttitude (I = (Iy+Iz)/2)"]
    RERR["Roll Error (targetRoll - currentRoll)"] --> RL["Roll LQRAttitude (I = Ix)"]
    PY --> FF["Zero-Deflection Trim Feedforward"]
    FF --> Q["Dynamic-Pressure Scaling (÷ q·k)"]
    RL --> Q
    Q --> PRIO["Roll Headroom Allocation (pitch/yaw priority)"]
    PRIO --> FINS["GetDeflection → Wing.Apply"]
```

### Key Design Decisions
1. **Separate `LQRAttitude` instances per axis group**
   - Reads the real `m_rigidBody.inertiaTensor` instead of overwriting it:
     - `PitchYawLqr`: `I = (inertia.y + inertia.z) / 2`, defaults `eMax = 0.08 rad`, `wMax = 2.5 rad/s`, `uMax = 3000 N·m`.
     - `RollLqr`: `I = inertia.x`, defaults `eMax = 0.35 rad`, `wMax = 3.0 rad/s`, `uMax = 50 N·m`.
   - Strips the roll component of angular velocity before calling `PitchYawLqr.ComputeTorque(forward, desiredDir, omegaPerp)` with `forward = rot * Vector3.right`.
   - Disables `Missile.rateDamping` by default so the base `3e5` damping constants do not fight or destabilize LQR's `-K2 * ω`.

2. **Discrete-time stability guard (`FixedUpdate`)**
   - Explicit-step physics oscillates if `K2 * dt / I` is too large (which previously caused `±8 rad/s` roll chatter on light `I.x = 1.0`).
   - `CapUMaxForStability(...)` caps `uMax` so `K2 * dt / I ≤ 0.45` at `Time.fixedDeltaTime`, solving the exact quadratic from Bryson's rule:
     $$u_{\text{safe}} = \frac{-b + \sqrt{b^2 + 4 a k_{2,\lim}^2}}{2 a}, \quad a = \frac{1}{\omega_{\max}^2},\; b = \frac{2I}{e_{\max}},\; k_{2,\lim} = \frac{0.45 I}{\Delta t}$$
   - For the 150 kg `AIM-120` at `dt = 0.02 s`, this keeps pitch/yaw at `k2·dt/I = 0.446` and caps roll `uMax` from `50` to `46.52 N·m` (`k2·dt/I = 0.450`).

3. **Dynamic-pressure scheduling (`Torque → Fin Deflection`)**
   - Fin torque scales with dynamic pressure $q = \frac{1}{2}\rho v^2$. Dividing local torque by `max(q * TorquePerPa, 1)` keeps loop gain consistent across airspeed and altitude (defaults match `AIM-120` tail fins + `NASA_AMES_63A108_MOD_Re1e6.csv`, `MaxCl ≈ 1.4808`):
     - `PitchYawTorquePerPa = 2 × 1.6 × 0.035 × 1.4808 = 0.16585 N·m/Pa`
     - `RollTorquePerPa = 4 × 0.174 × 0.035 × 1.4808 = 0.03607 N·m/Pa`

4. **Aerodynamic trim feedforward**
   - Tail fins behind the center of mass create a weathercock restoring moment that pushes the nose back toward velocity. Without compensation, LQR must hold a steady-state angle error just to stay at AoA.
   - `ComputeZeroDeflectionAeroTorqueLocal(...)` sums the `ControlInput = 0` torque across all registered wings and subtracts it from the commanded pitch/yaw torque.

5. **Pitch/yaw priority roll allocation**
   - During high-G maneuvers, unconstrained roll commands eat the tail-fin deflection budget and halve pitch/yaw authority.
   - `internalInput.roll` is clamped to the remaining headroom: `±max(0, 1 - max(|yaw|, |pitch|))`.

6. **Fixed tail-fin roll sign**
   - In `Missile.GetDeflection`, `TailFinLeft`/`TailFinRight` had the opposite roll sign to `TailFinTop`/`TailFinBottom`, so roll torque cancelled to zero on tail-fin-only layouts like `AIM-120`.
   - `LQRAntiAirMissile.GetDeflection` flips the roll sign on `TailFinLeft` (`-pitch - roll`) and `TailFinRight` (`-pitch + roll`) so all four tail fins work together.

7. **Thrust + lift-matched AoA mapping & gravity compensation**
   - Subtracts perpendicular gravity from the PN acceleration command when `useGravity` is enabled.
   - Converts commanded lateral acceleration `a_cmd` into a desired nose angle `alphaDes` using both thrust acceleration and mid-body wing lift:
     $$\frac{a_{\text{lat}}}{\alpha} \approx \frac{|T|}{m} + \frac{2 q S_{\text{mid}} C_{L,\alpha}}{m}$$
     with `MaxAoADegrees = 15°` to stay below airfoil stall (`±18°` table limit). Falls back to `LQRAttitude.DesiredDirection(...)` after burnout.

---

## 3. Issues Found & Fixed During Unity Testing

### A. Missile immediately fell into the ground
- **Cause:** `Missile.ApplyPropulsion()` returns `-(float)m_engine.ComputePropulsionForce()` (matched to `FP-5`'s `noseAxis: {-1, 0, 0}`). `AntiAirKeyboardTestController` launches `AIM-120` via `Release(null, direction, 250f)`, which aligns **local `+X`** with velocity. The engine pushed **backward** at `-15,000 N` (`-100 m/s²`), and pitching the nose up tilted that backward thrust downward (`aY ≈ -22` to `-25 m/s²`), driving the missile into the ground in ~1 s.
- **Fix:** Overrode `ApplyPropulsion()` in `LQRAntiAirMissile.cs` to apply positive forward thrust `+(float)m_engine.ComputePropulsionForce()` along `rot * Vector3.right`.

### B. Tail-first launch flip (from `Logs/AIM-120.csv`)
- **Cause:** At `t = 2.48 s`, `Missile.Release()` set `m_rigidBody.rotation` without updating `m_rigidBody.transform.rotation`. On the next PhysX tick (`t = 2.50 s`), the body snapped back to the prefab's `(0, 180, 0)` rotation (`local_velocity_x = -247.8 m/s`). The missile spent `~1.6 s` flipping 180° at up to `9.57 rad/s`, losing `32 m/s` and drifting off-course in `Z`.
- **Fix:** Updated `Missile.Release(planeRb, launchDirection, launchSpeed)` to set both `m_rigidBody.transform.rotation` and `m_rigidBody.rotation` and call `Physics.SyncTransforms()` before setting `isKinematic = false`.

### C. `80.2 m` miss due to low maneuverability (`~4.5 g`)
- **Cause:** From `Logs/AIM-120.csv` and `Logs/FP-5.csv`, once the missile stabilized it was completely smooth (`wMag = 0.03–0.39 rad/s`), but with only 4 tiny `0.035 m²` tail fins and no mid-body wings, it saturated at `28°` AoA and pulled only `35–47 m/s²` (`3.6–4.8 g`) while PN demanded `52 → 97 → 400+ m/s²`.
- **Fix:** Added the `AIM-120`'s 4 fixed cruciform mid-body lifting wings in `MissileWings.AddAim120Wings` (`area: 0.08`, `span: 0.18`, `flapRatio: 0.0`, `xOffset: 0.0`, total span `≈ 0.54 m`, neutral point behind CoM at `-0.49 m`), raised `PnMaxAcceleration` to `300 m/s²`, included mid-body lift in `GetDesiredDirection()`, and lowered `MaxAoADegrees` to `15°`.

---

## 4. Verification (Python 6-DOF Replay)

Replayed against the recorded `Logs/FP-5.csv` telemetry and synthetic engagements using the repo's exact `NASA_AMES_63A108_MOD_Re1e6.csv` airfoil table, `Wing.ComputeForce`, `MissileWings.AddAim120Wings`, and `AIM-120` inertia (`150 kg`, `I = (1.0, 167.95, 167.95)`):

| Scenario | Result | Max AoA | Max `a_lat` |
|---|---|---|---|
| Recorded `FP-5.csv` replay | **HIT @ 6.18 s (`1.82 m`)** | `1.4°` | `42.4 m/s²` |
| Recorded `FP-5.csv` replay (45° initial roll) | **HIT @ 6.18 s (`2.11 m`)** | `1.4°` | `42.4 m/s²` |
| Head-on `FP-5` (`-250 m/s`) | **HIT @ 2.36 s (`0.08 m`)** | `14.2°` | `86.8 m/s²` |
| Crossing 2 km (`150 m/s`) | **HIT @ 4.90 s (`0.00 m`)** | `13.5°` | `91.0 m/s²` |
| Crossing 3 km (`200 m/s`) | **HIT @ 6.42 s (`0.01 m`)** | `12.3°` | `84.7 m/s²` |
| Climbing cross 3 km | **HIT @ 5.34 s (`0.66 m`)** | `13.5°` | `80.5 m/s²` |
| High off-boresight 30° (2 km) | **HIT @ 5.18 s (`2.48 m`)** | `7.9°` | `71.9 m/s²` |
| Tail chase 2 km (`+150 m/s`) | **HIT @ 5.57 s (`0.01 m`)** | `2.9°` | `23.3 m/s²` |

*(Neither `dotnet` nor Unity was available on `PATH` in the CLI environment, so C# compilation and in-editor flight are verified directly in Unity.)*

---

## 5. Files Changed

- **[LQRAntiAirMissile.cs](file:///home/enchanteddragon/Documents/Projects/VR-Military-Aircraft-Simulator/Assets/SourceFiles/Scripts/Aircraft/AircraftWeaponary/Missiles/LQRAntiAirMissile.cs)** *(new)* — LQR attitude controller, stability cap, dynamic-pressure scheduling, trim feedforward, positive-thrust `ApplyPropulsion`, tail-fin roll fix, lift-aware AoA mapping.
- **[AntiAirMissile.cs](file:///home/enchanteddragon/Documents/Projects/VR-Military-Aircraft-Simulator/Assets/SourceFiles/Scripts/Aircraft/AircraftWeaponary/Missiles/AntiAirMissile.cs#L16)** — Changed `LastPNStatus` setter from `private` to `protected`.
- **[Missile.cs](file:///home/enchanteddragon/Documents/Projects/VR-Military-Aircraft-Simulator/Assets/SourceFiles/Scripts/Aircraft/AircraftWeaponary/Missiles/Missile.cs#L498-L506)** — Synced `transform.rotation` + `Physics.SyncTransforms()` in `Release(planeRb, launchDirection, launchSpeed)`.
- **[MissileWings.cs](file:///home/enchanteddragon/Documents/Projects/VR-Military-Aircraft-Simulator/Assets/SourceFiles/Scripts/MissileWings.cs#L23-L39)** — Added 4 fixed mid-body lifting wings to `AddAim120Wings`.
- **[AntiAirKeyboardTestController.cs](file:///home/enchanteddragon/Documents/Projects/VR-Military-Aircraft-Simulator/Assets/SourceFiles/Scripts/Weaponary/AntiAirKeyboardTestController.cs)** — Added `useLqrController` Inspector toggle and `PID`/`LQR` HUD label.
- **[RigidbodyLogger.cs](file:///home/enchanteddragon/Documents/Projects/VR-Military-Aircraft-Simulator/Assets/SourceFiles/Scripts/Utils/RigidbodyLogger.cs#L145-L147)** — Changed default output folder from `Application.persistentDataPath/RigidbodyLogs` to `projectRoot/Logs`.

---

## 6. Notes for Adapting to Other Missiles (e.g., `AIM-9`)

- Set `PitchYawTorquePerPa` and `RollTorquePerPa` to match the missile's control surface area, flap ratio, lever arm, and airfoil `MaxCl`.
- Set `MidBodyWingArea` (or `0f` if the missile has no main/mid-body wings) and `MidBodyClAlphaPerRad` to match the missile's lifting surfaces.
- Make sure the prefab has realistic `m_Mass` (note: `AIM-9.prefab` and `KH555.prefab` are currently `1 kg` defaults).
- If a missile's 3D FBX model points along `-X`, rotate its child visual mesh 180° around `Y` so the visual nose aligns with the rigidbody's `+X` forward axis.
