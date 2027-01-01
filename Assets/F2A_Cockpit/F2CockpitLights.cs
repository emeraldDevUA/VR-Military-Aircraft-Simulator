using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

// The lamps and the glowing letters of the new F-2 cockpit. The object sits below the aircraft model and works in the editor and in play mode.
// Everything runs from 0 (off) to 1 (bright). Lamps that are off are not drawn and cost nothing.
[ExecuteAlways]
[DisallowMultipleComponent]
public class F2CockpitLights : MonoBehaviour
{
    public enum Knob { PrimaryConsoles, PrimaryInstrumentPanel, DataEntryDisplay, FloodConsoles, FloodInstrumentPanel, UtilityLeft, UtilityRight }

    [Serializable]
    public class Lamp
    {
        public Light light;
        [Tooltip("Part of the model that is the glass of this lamp")]
        public string glass;
        public Knob knob;
        [Tooltip("1 = a grey surface at the distance below gets as much light as it needs to look well lit")]
        public float strength;
        public float distance;
        public float reach;
    }

    // A reading light that swings down when it is switched on.
    [Serializable]
    public class Head
    {
        public string part;
        public Knob knob;
        public Quaternion stowed;
        public float angle;
        [NonSerialized] public float swing = -1f;
    }

    [Header("Glowing letters (knobs PRIMARY on the right console)")]
    [Range(0f, 1f)] public float primaryConsoles;
    [Range(0f, 1f)] public float primaryInstrumentPanel;
    [Tooltip("Only a value to read: use it for the brightness of your own data entry display")]
    [Range(0f, 1f)] public float dataEntryDisplay;

    [Header("Lamps (knobs FLOOD on the right console)")]
    [Range(0f, 1f)] public float floodConsoles;
    [Range(0f, 1f)] public float floodInstrumentPanel;

    [Header("Reading lights on the windscreen arch")]
    [Range(0f, 1f)] public float utilityLeft;
    [Range(0f, 1f)] public float utilityRight;

    [Header("Signal lamps")]
    [Tooltip("Lights all signal lamps, like the button MAL & IND LTS on the left console")]
    public bool lampTest;
    [Tooltip("Parts that are lit, for example VR_LeftAux_WHEELS_NOSE_Lamp. From code: SetLamp")]
    public List<string> lampsOn = new List<string>();

    [Header("Look")]
    public Color colour = new Color(1f, 0.93f, 0.82f);
    [Min(0f)] public float brightness = 1f;
    [Tooltip("Lamps throw shadows. Costs time in every frame")]
    public bool shadows;
    [Tooltip("The lamps follow the fixed exposure of the scene, so that they look the same by day and by night. This value is used in scenes without a fixed exposure")]
    public float exposureIfNotFixed = 14f;

    [Header("Filled in by the cockpit package")]
    public float degreesPerClick = 15f;
    public Lamp[] lamps = new Lamp[0];
    public Head[] heads = new Head[0];
    public string[] signalLamps = new string[0];
    [Tooltip("Rotation of the five knobs at OFF, in the order of the list Knobs")]
    public Quaternion[] knobsOff = new Quaternion[0];

    private const float GreyAtZero = 3.77f; // lux that make a grey surface look grey at exposure 0
    private const float SignalGlow = 3f;
    private const float SwingSeconds = 0.6f;
    private const float SecondsBetweenLooks = 0.5f;
    private const string CopyEnding = " (lit)";

    private static readonly string[] ConsoleMaterials = { "F2_PanelsLeft", "F2_PanelsRight", "F2_Frame" };
    private static readonly string[] PanelMaterials = { "F2_PanelsFront" };
    public static readonly (string part, Knob knob, float travel)[] Knobs =
    {
        ("VR_RightConsole_Light_Primary_Consoles_Knob", Knob.PrimaryConsoles, 260f),
        ("VR_RightConsole_Light_Primary_Inst_Pnl_Knob", Knob.PrimaryInstrumentPanel, 260f),
        ("VR_RightConsole_Light_Primary_DED_Knob", Knob.DataEntryDisplay, 260f),
        ("VR_RightConsole_Light_Flood_Consoles_Knob", Knob.FloodConsoles, 300f),
        ("VR_RightConsole_Light_Flood_Inst_Pnl_Knob", Knob.FloodInstrumentPanel, 260f)
    };

    private static readonly Knob[] AllKnobs = (Knob[])Enum.GetValues(typeof(Knob));

    private static readonly int EmissiveColor = Shader.PropertyToID("_EmissiveColor");
    private static readonly int EmissiveMap = Shader.PropertyToID("_EmissiveColorMap");
    private static readonly int EmissiveExposureWeight = Shader.PropertyToID("_EmissiveExposureWeight");
    private static readonly int BaseMap = Shader.PropertyToID("_BaseColorMap");

    private readonly Dictionary<string, Transform> parts = new Dictionary<string, Transform>();
    private readonly List<(Renderer renderer, int index, Knob knob)> letters = new List<(Renderer, int, Knob)>();
    private readonly Dictionary<Material, (Material copy, Knob knob)> copies = new Dictionary<Material, (Material, Knob)>();
    private MaterialPropertyBlock block;
    private float exposure;
    private float nextLook;
    private int shown;

    public IReadOnlyList<string> SignalLamps => signalLamps;

    public bool IsLampOn(string part) => lampTest || lampsOn.Contains(part);

    public void SetLamp(string part, bool on)
    {
        if (!on)
            lampsOn.Remove(part);
        else if (!lampsOn.Contains(part))
            lampsOn.Add(part);
    }

    public void SetAll(float value)
    {
        primaryConsoles = primaryInstrumentPanel = dataEntryDisplay = floodConsoles = floodInstrumentPanel = value;
        utilityLeft = utilityRight = 0f;
    }

    // Called by the knobs of the lighting panel: +1 = one click clockwise.
    public void TurnPrimaryConsoles(int clicks) => Turn(Knob.PrimaryConsoles, ref primaryConsoles, clicks);
    public void TurnPrimaryInstrumentPanel(int clicks) => Turn(Knob.PrimaryInstrumentPanel, ref primaryInstrumentPanel, clicks);
    public void TurnDataEntryDisplay(int clicks) => Turn(Knob.DataEntryDisplay, ref dataEntryDisplay, clicks);
    public void TurnFloodConsoles(int clicks) => Turn(Knob.FloodConsoles, ref floodConsoles, clicks);
    public void TurnFloodInstrumentPanel(int clicks) => Turn(Knob.FloodInstrumentPanel, ref floodInstrumentPanel, clicks);

    private void Turn(Knob knob, ref float value, int clicks)
    {
        value = Mathf.Clamp01(value + clicks * degreesPerClick / Knobs.First(k => k.knob == knob).travel);
        if (value < 0.001f)
            value = 0f; // rounding can leave 0.000000007 at OFF, and the lamps would stay switched on
        TurnKnobs(); // also when nothing changes: this stops the knob at its end
    }

    private float Value(Knob knob) => knob switch
    {
        Knob.PrimaryConsoles => primaryConsoles,
        Knob.PrimaryInstrumentPanel => primaryInstrumentPanel,
        Knob.DataEntryDisplay => dataEntryDisplay,
        Knob.FloodConsoles => floodConsoles,
        Knob.FloodInstrumentPanel => floodInstrumentPanel,
        Knob.UtilityLeft => utilityLeft,
        _ => utilityRight
    };

    private void OnEnable()
    {
        FindParts();
        if (Application.isPlaying && copies.Count == 0)
            CopyLetterMaterials();
        nextLook = 0f;
        shown = 0;
    }

    private void OnDisable()
    {
        foreach (Lamp lamp in lamps)
        {
            if (lamp.light != null)
                lamp.light.enabled = false;
        }
        foreach (var (renderer, index, _) in letters)
        {
            if (renderer != null)
                renderer.SetPropertyBlock(null, index);
        }
        foreach (var (copy, _) in copies.Values)
            copy.SetColor(EmissiveColor, Color.black);
        foreach (string part in signalLamps.Concat(lamps.Select(l => l.glass)))
            Glow(part, Color.black);
    }

    // The parts get their own materials back, because the aircraft may stay when only this object is deleted.
    private void OnDestroy()
    {
        if (copies.Count == 0)
            return;
        var originals = copies.ToDictionary(c => c.Value.copy, c => c.Key);
        foreach (var (renderer, index, _) in letters)
        {
            if (renderer == null)
                continue;
            Material[] used = renderer.sharedMaterials;
            if (index < used.Length && used[index] != null && originals.TryGetValue(used[index], out Material original))
                used[index] = original;
            renderer.sharedMaterials = used;
        }
        foreach (Material copy in originals.Keys)
            Destroy(copy);
    }

    private void Update()
    {
        SwingHeads();
        if (Time.realtimeSinceStartup >= nextLook && LampsOn())
        {
            exposure = SceneExposure();
            nextLook = Time.realtimeSinceStartup + SecondsBetweenLooks;
        }
        int wanted = Settings();
        if (wanted == shown)
            return;
        shown = wanted;
        Show();
    }

    private bool LampsOn() => floodConsoles + floodInstrumentPanel + utilityLeft + utilityRight > 0f;

    private int Settings()
    {
        var hash = new HashCode();
        foreach (Knob knob in AllKnobs)
            hash.Add(Value(knob));
        foreach (string part in lampsOn)
            hash.Add(part);
        hash.Add((lampTest, shadows, brightness, colour, exposure, transform.lossyScale.x));
        return hash.ToHashCode();
    }

    private void Show()
    {
        float scale = transform.lossyScale.x;
        float grey = GreyAtZero * Mathf.Pow(2f, exposure);
        foreach (Lamp lamp in lamps)
        {
            float value = Value(lamp.knob);
            if (lamp.light != null)
            {
                float distance = lamp.distance * scale;
                lamp.light.enabled = value > 0f && brightness > 0f;
                lamp.light.intensity = value * value * lamp.strength * brightness * grey * distance * distance;
                lamp.light.range = lamp.reach * scale;
                lamp.light.color = colour;
                lamp.light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            }
        }

        if (Application.isPlaying)
        {
            foreach (var (copy, knob) in copies.Values)
                copy.SetColor(EmissiveColor, Color.white * Value(knob));
        }
        else
        {
            foreach (var (renderer, index, knob) in letters)
            {
                if (renderer != null)
                    SetBlock(renderer, index, Color.white * Value(knob), null);
            }
        }

        foreach (Lamp lamp in lamps)
            Glow(lamp.glass, colour * (2f * Value(lamp.knob)));
        foreach (string part in signalLamps)
            Glow(part, IsLampOn(part) ? Color.white * SignalGlow : Color.black);
        TurnKnobs();
    }

    // A single lamp shines in the colour of its own paint.
    private void Glow(string part, Color strength)
    {
        if (!parts.TryGetValue(part, out Transform node) || node == null || !node.TryGetComponent(out Renderer renderer))
            return;
        if (strength.maxColorComponent > 0f)
            SetBlock(renderer, 0, strength, renderer.sharedMaterial.GetTexture(BaseMap));
        else if (Application.isPlaying || !letters.Any(l => l.renderer == renderer))
            renderer.SetPropertyBlock(null, 0);
    }

    private void SetBlock(Renderer renderer, int index, Color strength, Texture map)
    {
        if (strength.maxColorComponent <= 0f)
        {
            renderer.SetPropertyBlock(null, index);
            return;
        }
        block ??= new MaterialPropertyBlock();
        block.Clear();
        block.SetColor(EmissiveColor, strength);
        block.SetFloat(EmissiveExposureWeight, 0f);
        if (map != null)
            block.SetTexture(EmissiveMap, map);
        renderer.SetPropertyBlock(block, index);
    }

    private void TurnKnobs()
    {
        if (!Application.isPlaying)
            return;
        for (int i = 0; i < Knobs.Length && i < knobsOff.Length; i++)
        {
            var (part, knob, travel) = Knobs[i];
            if (parts.TryGetValue(part, out Transform node) && node != null)
                node.localRotation = knobsOff[i] * Quaternion.AngleAxis(Value(knob) * travel, Vector3.forward);
        }
    }

    private void SwingHeads()
    {
        foreach (Head head in heads)
        {
            float target = Value(head.knob) > 0f ? 1f : 0f;
            if (head.swing == target || !parts.TryGetValue(head.part, out Transform node) || node == null)
                continue;
            head.swing = Application.isPlaying && head.swing >= 0f ? Mathf.MoveTowards(head.swing, target, Time.deltaTime / SwingSeconds) : target;
            node.localRotation = head.stowed * Quaternion.AngleAxis(head.angle * Mathf.SmoothStep(0f, 1f, head.swing), Vector3.right);
            foreach (Lamp lamp in lamps)
            {
                if (lamp.knob == head.knob && lamp.light != null && parts.TryGetValue(lamp.glass, out Transform glass))
                    lamp.light.transform.SetPositionAndRotation(glass.TransformPoint(0f, 0f, 0.0045f), glass.rotation);
            }
        }
    }

    private void FindParts()
    {
        parts.Clear();
        letters.Clear();
        if (transform.parent == null)
            return;
        foreach (Transform part in transform.parent.GetComponentsInChildren<Transform>(true))
            parts.TryAdd(part.name, part);
        foreach (Renderer renderer in transform.parent.GetComponentsInChildren<Renderer>(true))
        {
            Material[] used = renderer.sharedMaterials;
            for (int i = 0; i < used.Length; i++)
            {
                string material = used[i] != null ? used[i].name.Replace(CopyEnding, "") : "";
                if (ConsoleMaterials.Contains(material))
                    letters.Add((renderer, i, Knob.PrimaryConsoles));
                else if (PanelMaterials.Contains(material))
                    letters.Add((renderer, i, Knob.PrimaryInstrumentPanel));
            }
        }
    }

    // In play mode the letters get copies of the materials: the files of the project stay as they are, and all parts are still drawn together.
    private void CopyLetterMaterials()
    {
        foreach (var (renderer, index, knob) in letters)
        {
            Material[] used = renderer.sharedMaterials;
            if (!copies.TryGetValue(used[index], out var entry))
            {
                entry = (new Material(used[index]) { name = used[index].name.Replace(CopyEnding, "") + CopyEnding }, knob);
                entry.copy.SetFloat(EmissiveExposureWeight, 0f);
                copies.Add(used[index], entry);
            }
            used[index] = entry.copy;
            renderer.sharedMaterials = used;
        }
    }

    private float SceneExposure()
    {
        float found = exposureIfNotFixed;
        float priority = float.NegativeInfinity;
        foreach (Volume volume in VolumeManager.instance.GetVolumes(~0))
        {
            if (volume == null || !volume.isActiveAndEnabled || !volume.isGlobal || volume.weight <= 0f || volume.priority < priority)
                continue;
            VolumeProfile profile = volume.HasInstantiatedProfile() ? volume.profile : volume.sharedProfile;
            if (profile == null || !profile.TryGet(out Exposure setting) || !setting.active || !setting.mode.overrideState)
                continue;
            priority = volume.priority;
            bool isFixed = setting.mode.value == ExposureMode.Fixed && setting.fixedExposure.overrideState;
            float compensation = setting.compensation.overrideState ? setting.compensation.value : 0f;
            found = isFixed ? setting.fixedExposure.value - compensation : exposureIfNotFixed;
        }
        return found;
    }
}
