using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Attach to a GameObject that has a Rigidbody. Streams its full state to disk (CSV or JSON Lines)
/// from FixedUpdate. Nothing is accumulated in RAM: each sample is formatted into one reused
/// StringBuilder and written straight to a buffered StreamWriter.
///
/// Files are named after the GameObject and overwritten each time logging starts.
/// Optionally logs collision enter/exit events to a second file and splits files by size.
///
/// Units: SI (meters, seconds, kg, radians). Angles named *_euler are degrees.
/// Files go to Application.persistentDataPath/RigidbodyLogs unless you override the directory.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class RigidbodyLogger : MonoBehaviour
{
    public enum LogFormat { Csv, JsonLines }
    enum Mode { Header, Csv, Json }

    [Header("File streaming")]
    public bool logToFile = true;
    public LogFormat format = LogFormat.Csv;
    [Tooltip("Leave empty to use Application.persistentDataPath/RigidbodyLogs")]
    public string directoryOverride = "";
    [Min(1)] public int sampleEveryNFixedUpdates = 1;
    [Min(0.1f)] public float flushIntervalSeconds = 1f;
    [Tooltip("Start a new file part after this many MB. 0 = never rotate.")]
    [Min(0)] public float maxFileSizeMB = 100f;
    public bool logCollisions = true;

    public string CurrentSampleFilePath { get; private set; }
    public string CurrentEventFilePath { get; private set; }
    public bool IsLogging => sampleWriter != null;

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Names in use right now, so two objects called "Cube" don't write to the same file.
    static readonly HashSet<string> namesInUse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    Rigidbody rb;
    readonly StringBuilder sb = new StringBuilder(2048);
    Mode mode;
    bool first;

    // file state
    StreamWriter sampleWriter, eventWriter;
    string logDirectory, baseName;
    int part;
    long bytesInSampleFile;
    float lastFlush;
    int stepCounter;

    // derived values
    Vector3 prevVel, prevAngVel, accel, angAccel;
    bool hasPrev;
    int colliderCount;
    int activeContacts;

    // cached enum names (avoids per-sample string garbage)
    RigidbodyConstraints lastConstraints = (RigidbodyConstraints)(-1); string constraintsStr = "";
    RigidbodyInterpolation lastInterp = (RigidbodyInterpolation)(-1); string interpStr = "";
    CollisionDetectionMode lastCdm = (CollisionDetectionMode)(-1); string cdmStr = "";

    // ---------------------------------------------------------------- lifecycle

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        colliderCount = GetComponentsInChildren<Collider>().Length;
    }

    void OnEnable()
    {
        hasPrev = false;
        if (logToFile) StartLogging();
    }

    void OnDisable() => StopLogging();
    void OnApplicationPause(bool paused) { if (paused) FlushAll(); }

    void FixedUpdate()
    {
        // Acceleration is not exposed by Unity, so derive it from the change in velocity per physics step.
        Vector3 v = LinVel, w = rb.angularVelocity;
        if (hasPrev)
        {
            float dt = Time.fixedDeltaTime;
            accel = (v - prevVel) / dt;
            angAccel = (w - prevAngVel) / dt;
        }
        prevVel = v; prevAngVel = w; hasPrev = true;

        if (sampleWriter == null) return;
        if (++stepCounter % sampleEveryNFixedUpdates != 0) return;

        Begin(format == LogFormat.Csv ? Mode.Csv : Mode.Json);
        Build();
        End();

        try
        {
            sampleWriter.Write(sb);
            bytesInSampleFile += sb.Length;

            if (maxFileSizeMB > 0 && bytesInSampleFile >= (long)(maxFileSizeMB * 1048576f))
            {
                CloseWriter(ref sampleWriter);
                part++;
                OpenSampleFile();
            }
            if (Time.unscaledTime - lastFlush >= flushIntervalSeconds) FlushAll();
        }
        catch (Exception e)
        {
            Debug.LogError($"[RigidbodyLogger] Write failed, logging stopped: {e.Message}", this);
            StopLogging();
        }
    }

    void OnCollisionEnter(Collision c)
    {
        activeContacts++;
        if (logCollisions) LogEvent("enter", c);
    }

    void OnCollisionExit(Collision c)
    {
        activeContacts = Mathf.Max(0, activeContacts - 1);
        if (logCollisions) LogEvent("exit", c);
    }

    // ---------------------------------------------------------------- public control

    public void StartLogging()
    {
        if (sampleWriter != null) return;
        try
        {
            logDirectory = string.IsNullOrWhiteSpace(directoryOverride)
                ? Path.Combine(Application.persistentDataPath, "RigidbodyLogs")
                : directoryOverride;
            Directory.CreateDirectory(logDirectory);
            ClaimName();
            DeleteOldFiles();
            CurrentEventFilePath = null;
            part = 0;
            stepCounter = 0;
            OpenSampleFile();
            lastFlush = Time.unscaledTime;
            Debug.Log($"[RigidbodyLogger] Logging to {CurrentSampleFilePath}", this);
        }
        catch (Exception e)
        {
            Debug.LogError($"[RigidbodyLogger] Could not start logging: {e.Message}", this);
            StopLogging();
        }
    }

    public void StopLogging()
    {
        CloseWriter(ref sampleWriter);
        CloseWriter(ref eventWriter);
        if (baseName != null)
        {
            namesInUse.Remove(Path.Combine(logDirectory, baseName));
            baseName = null;
        }
    }

    // ---------------------------------------------------------------- file handling

    string Ext => format == LogFormat.Csv ? "csv" : "jsonl";

    void ClaimName()
    {
        string objectName = SanitizeName(gameObject.name);
        string candidate = objectName;
        for (int i = 2; !namesInUse.Add(Path.Combine(logDirectory, candidate)); i++)
            candidate = $"{objectName}_{i}";
        baseName = candidate;
    }

    string SamplePath(int p) =>
        Path.Combine(logDirectory, p == 0 ? $"{baseName}.{Ext}" : $"{baseName}_part{p:000}.{Ext}");

    string EventPath => Path.Combine(logDirectory, $"{baseName}_collisions.{Ext}");

    // Removes leftovers that this run might not overwrite.
    void DeleteOldFiles()
    {
        File.Delete(EventPath);   // no error if it doesn't exist
        for (int p = 1; File.Exists(SamplePath(p)); p++) File.Delete(SamplePath(p));
    }

    void OpenSampleFile()
    {
        CurrentSampleFilePath = SamplePath(part);
        sampleWriter = CreateWriter(CurrentSampleFilePath);
        bytesInSampleFile = 0;

        if (format == LogFormat.Csv)
        {
            Begin(Mode.Header);
            Build();
            End();
            sampleWriter.Write(sb);
            bytesInSampleFile += sb.Length;
        }
    }

    void OpenEventFile()
    {
        CurrentEventFilePath = EventPath;
        eventWriter = CreateWriter(CurrentEventFilePath);

        if (format == LogFormat.Csv)
        {
            Begin(Mode.Header);
            BuildEvent(null, null);
            End();
            eventWriter.Write(sb);
        }
    }

    static StreamWriter CreateWriter(string path)
    {
        // FileMode.Create overwrites an existing file.
        var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 64 * 1024);
        return new StreamWriter(fs, new UTF8Encoding(false), 64 * 1024);
    }

    void FlushAll()
    {
        try { sampleWriter?.Flush(); eventWriter?.Flush(); } catch { /* handled on next write */ }
        lastFlush = Time.unscaledTime;
    }

    static void CloseWriter(ref StreamWriter w)
    {
        if (w == null) return;
        try { w.Flush(); w.Dispose(); } catch { }
        w = null;
    }

    static string SanitizeName(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Replace(' ', '_');
    }

    void LogEvent(string kind, Collision c)
    {
        if (sampleWriter == null) return;   // only log events while logging is active
        try
        {
            if (eventWriter == null) OpenEventFile();
            Begin(format == LogFormat.Csv ? Mode.Csv : Mode.Json);
            BuildEvent(kind, c);
            End();
            eventWriter.Write(sb);
        }
        catch (Exception e)
        {
            Debug.LogError($"[RigidbodyLogger] Event write failed: {e.Message}", this);
            CloseWriter(ref eventWriter);
        }
    }

    // ---------------------------------------------------------------- record definition
    // One definition drives the CSV header, CSV rows and JSON rows.

    Vector3 LinVel
    {
        get
        {
#if UNITY_6000_0_OR_NEWER
            return rb.linearVelocity;
#else
            return rb.velocity;
#endif
        }
    }

    void Build()
    {
        Vector3 v = LinVel;
        Vector3 w = rb.angularVelocity;
        Quaternion rot = rb.rotation;
        float mass = rb.mass;

        // rotational kinetic energy computed in the principal-axes frame of the inertia tensor
        Vector3 wl = Quaternion.Inverse(rot * rb.inertiaTensorRotation) * w;
        Vector3 I = rb.inertiaTensor;
        float rotKE = 0.5f * (I.x * wl.x * wl.x + I.y * wl.y * wl.y + I.z * wl.z * wl.z);

        // time
        F("time", Time.timeAsDouble);
        F("fixed_time", Time.fixedTimeAsDouble);
        F("frame", Time.frameCount);

        // pose
        F("position", rb.position);
        F("rotation", rot);
        F("rotation_euler", rot.eulerAngles);

        // linear motion
        F("velocity", v);
        F("speed", v.magnitude);
        F("local_velocity", transform.InverseTransformDirection(v));
        F("acceleration", accel);
        F("momentum", v * mass);

        // angular motion
        F("angular_velocity", w);
        F("angular_speed", w.magnitude);
        F("angular_acceleration", angAccel);

        // energy
        F("kinetic_energy_linear", 0.5f * mass * v.sqrMagnitude);
        F("kinetic_energy_angular", rotKE);

        // mass properties
        F("mass", mass);
        F("center_of_mass", rb.centerOfMass);
        F("world_center_of_mass", rb.worldCenterOfMass);
        F("inertia_tensor", I);
        F("inertia_tensor_rotation_euler", rb.inertiaTensorRotation.eulerAngles);
        F("auto_center_of_mass", rb.automaticCenterOfMass);
        F("auto_inertia_tensor", rb.automaticInertiaTensor);

        // damping
#if UNITY_6000_0_OR_NEWER
        F("linear_damping", rb.linearDamping);
        F("angular_damping", rb.angularDamping);
#else
        F("linear_damping", rb.drag);
        F("angular_damping", rb.angularDrag);
#endif

        // flags & settings
        F("use_gravity", rb.useGravity);
        F("is_kinematic", rb.isKinematic);
        F("detect_collisions", rb.detectCollisions);
        F("freeze_rotation", rb.freezeRotation);
        F("is_sleeping", rb.IsSleeping());
        F("constraints", ConstraintsName());
        F("interpolation", InterpName());
        F("collision_detection", CdmName());

        // solver / limits
        F("max_angular_velocity", rb.maxAngularVelocity);
#if UNITY_2022_2_OR_NEWER
        F("max_linear_velocity", rb.maxLinearVelocity);
#endif
        F("max_depenetration_velocity", rb.maxDepenetrationVelocity);
        F("sleep_threshold", rb.sleepThreshold);
        F("solver_iterations", rb.solverIterations);
        F("solver_velocity_iterations", rb.solverVelocityIterations);

        // scene
        F("layer", gameObject.layer);
#if UNITY_2022_2_OR_NEWER
        F("include_layers", rb.includeLayers.value);
        F("exclude_layers", rb.excludeLayers.value);
#endif
        F("collider_count", colliderCount);
        F("active_collisions", activeContacts);
    }

    void BuildEvent(string kind, Collision c)
    {
        bool has = c != null;
        Vector3 impulse = has ? c.impulse : default;
        Vector3 relVel = has ? c.relativeVelocity : default;
        int contacts = has ? c.contactCount : 0;
        Vector3 point = default, normal = default;
        if (contacts > 0)
        {
            ContactPoint cp = c.GetContact(0);
            point = cp.point;
            normal = cp.normal;
        }

        F("time", Time.timeAsDouble);
        F("frame", Time.frameCount);
        F("event", kind ?? "");
        F("other", has && c.collider != null ? c.collider.name : "");
        F("impulse", impulse);
        F("impulse_magnitude", impulse.magnitude);
        F("relative_velocity", relVel);
        F("contact_count", contacts);
        F("first_contact_point", point);
        F("first_contact_normal", normal);
        F("active_collisions", activeContacts);
    }

    string ConstraintsName()
    {
        if (rb.constraints != lastConstraints) { lastConstraints = rb.constraints; constraintsStr = lastConstraints.ToString(); }
        return constraintsStr;
    }
    string InterpName()
    {
        if (rb.interpolation != lastInterp) { lastInterp = rb.interpolation; interpStr = lastInterp.ToString(); }
        return interpStr;
    }
    string CdmName()
    {
        if (rb.collisionDetectionMode != lastCdm) { lastCdm = rb.collisionDetectionMode; cdmStr = lastCdm.ToString(); }
        return cdmStr;
    }

    // ---------------------------------------------------------------- tiny serializer

    void Begin(Mode m)
    {
        mode = m;
        first = true;
        sb.Clear();
        if (m == Mode.Json) sb.Append('{');
    }

    void End()
    {
        if (mode == Mode.Json) sb.Append('}');
        sb.Append('\n');
    }

    // Emits the separator/name for a field. Returns false in Header mode (value must not be written).
    bool Key(string n, string suffix = null)
    {
        if (!first) sb.Append(',');
        first = false;
        switch (mode)
        {
            case Mode.Header:
                sb.Append(n); if (suffix != null) sb.Append(suffix);
                return false;
            case Mode.Json:
                sb.Append('"').Append(n); if (suffix != null) sb.Append(suffix); sb.Append("\":");
                return true;
            default:
                return true;
        }
    }

    void Num(float v)
    {
        if (float.IsNaN(v) || float.IsInfinity(v)) { sb.Append(mode == Mode.Json ? "null" : "NaN"); return; }
        sb.Append(v.ToString("G9", Inv));
    }

    void Num(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) { sb.Append(mode == Mode.Json ? "null" : "NaN"); return; }
        sb.Append(v.ToString("G15", Inv));
    }

    void F(string n, float v) { if (Key(n)) Num(v); }
    void F(string n, double v) { if (Key(n)) Num(v); }
    void F(string n, int v) { if (Key(n)) sb.Append(v.ToString(Inv)); }
    void F(string n, bool v) { if (Key(n)) sb.Append(v ? "true" : "false"); }

    void F(string n, string v)
    {
        if (!Key(n)) return;
        if (mode == Mode.Csv) sb.Append('"').Append(v.Replace("\"", "\"\"")).Append('"');
        else sb.Append('"').Append(v.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
    }

    void F(string n, Vector3 v)
    {
        if (Key(n, "_x")) Num(v.x);
        if (Key(n, "_y")) Num(v.y);
        if (Key(n, "_z")) Num(v.z);
    }

    void F(string n, Quaternion q)
    {
        if (Key(n, "_x")) Num(q.x);
        if (Key(n, "_y")) Num(q.y);
        if (Key(n, "_z")) Num(q.z);
        if (Key(n, "_w")) Num(q.w);
    }
}