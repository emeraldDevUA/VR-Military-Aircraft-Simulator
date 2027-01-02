using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Reads player input (keyboard or joystick such as the Thrustmaster HOTAS X)
/// and writes clean, normalized values into a FlightInput data holder.
/// The flight model only ever reads from 'input'.
/// </summary>
public class InputSource : MonoBehaviour
{
    public enum Mode { Keyboard, Joystick }

    public const int ButtonCount = 12; // buttons 0..11

    [Header("Output")]
    public FlightInput input = new FlightInput();

    [Header("Mode")]
    public Mode mode = Mode.Joystick;

    [Header("Joystick axis names (must exist in Edit > Project Settings > Input Manager)")]
    public string aileronAxis = "Aileron";
    public string elevatorAxis = "Elevator";
    public string rudderAxis = "Rudder";
    public string throttleAxis = "Throttle";

    public string hatXAxis = "HatX";
    public string hatYAxis = "HatY";
    public bool invertHatY = false;
    public bool logTargetSelector = false;

    private int m_hatDirection = -1;
    private float m_hatTime;

    private Vector2 ReadHatVector()
    {
        Vector2 hat = Vector2.zero;

        #if ENABLE_INPUT_SYSTEM
        // Prefer Input System's DirectInput POV hatswitch (avoids axis index drift across HOTAS modes/drivers).
        var joysticks = Joystick.all;
        if (joystickNumber > 0)
        {
            int idx = joystickNumber - 1;
            if (idx < joysticks.Count && joysticks[idx].hatswitch != null)
                hat = joysticks[idx].hatswitch.ReadValue();
        }
        else
        {
            if (Joystick.current != null && Joystick.current.hatswitch != null)
                hat = Joystick.current.hatswitch.ReadValue();

            if (hat.sqrMagnitude < 0.25f)
            {
                for (int i = 0; i < joysticks.Count; i++)
                {
                    if (joysticks[i].hatswitch == null) continue;
                    Vector2 candidate = joysticks[i].hatswitch.ReadValue();
                    if (candidate.sqrMagnitude >= 0.25f)
                    {
                        hat = candidate;
                        break;
                    }
                }
            }
        }
        #endif

        if (hat.sqrMagnitude < 0.25f)
            hat = new Vector2(SafeRawAxis(hatXAxis), SafeRawAxis(hatYAxis));

        if (invertHatY)
            hat.y = -hat.y;

        return hat;
    }

    void ReadTargetSelector()
    {
        Vector2 hat = ReadHatVector();

        // Released hat: keep the last selected slot
        if (hat.magnitude < 0.5f) { m_hatDirection = -1; m_hatTime = 0f; return; }

        // 0 = up, then clockwise in 45 degree steps up to 7 = up-left
        float angle = Mathf.Atan2(hat.x, hat.y) * Mathf.Rad2Deg;
        int direction = (Mathf.RoundToInt(angle / 45f) + 8) % 8;

        if (direction != m_hatDirection)
        {
            m_hatDirection = direction;
            m_hatTime = 0f;
        }

        // A short hold stops diagonals from flickering to a neighbor on release
        m_hatTime += Time.deltaTime;
        if (m_hatTime >= 0.1f && TargetSlot != direction)
        {
            TargetSlot = direction;
            if (logTargetSelector)
                Debug.Log($"InputSource: target slot {TargetSlot} (hat={hat})", this);
        }
    }

    [Header("Joystick tuning")]
    [Range(0f, 0.5f)] public float deadzone = 0.08f;
    public bool invertElevator = true;   // stick back = pull up (nose up) on most setups
    public bool invertThrottle = false;  // many throttles report -1 at full forward
    public bool throttleIsBipolar = true; // axis range -1..1 instead of 0..1

    [Header("Joystick buttons")]
    [Tooltip("0 = any connected joystick, 1-8 = a specific joystick")]
    [Range(0, 8)] public int joystickNumber = 0;
    public bool logButtons = false;      // prints presses to the console, handy for mapping

    /// <summary>True while button i is held.</summary>
    public bool[] buttonHeld = new bool[ButtonCount];
    /// <summary>True only on the frame button i was pressed.</summary>
    public bool[] buttonPressed = new bool[ButtonCount];
    /// <summary>True only on the frame button i was released.</summary>
    public bool[] buttonReleased = new bool[ButtonCount];

    [Header("Keyboard tuning")]
    public float throttleRate = 0.5f;    // throttle change per second
    public float trimRate = 0.2f;        // trim change per second
    public KeyCode throttleUp = KeyCode.LeftShift;
    public KeyCode throttleDown = KeyCode.LeftControl;
    public KeyCode rudderLeft = KeyCode.Q;
    public KeyCode rudderRight = KeyCode.E;
    public KeyCode trimUp = KeyCode.R;
    public KeyCode trimDown = KeyCode.F;

    void Awake()
    {
        if (input == null) input = new FlightInput();
        input.Clear();
        EnsureButtonArrays();
        ClearButtons();
    }

    void Update()
    {
        switch (mode)
        {
            case Mode.Keyboard:
                ReadKeyboard();
                ClearButtons();
                break;
            case Mode.Joystick:
                ReadJoystick();
                ReadButtons();
                break;
        }

        // Safety: keep everything in range and free of NaN
        input.aileron = Sanitize(input.aileron, -1f, 1f);
        input.elevator = Sanitize(input.elevator, -1f, 1f);
        input.rudder = Sanitize(input.rudder, -1f, 1f);
        input.trim = Sanitize(input.trim, -1f, 1f);
        input.throttle = Sanitize(input.throttle, 0f, 1f);
    }

    // ---------------------------------------------------------------- Keyboard

    void ReadKeyboard()
    {
        // Read the keys directly. The built-in "Horizontal"/"Vertical" axes also read any connected
        // joystick (e.g. the HOTAS X), which would feed a constant stick offset into the flight model.
        float ailTarget = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                        - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
        float eleTarget = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f)
                        - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
        input.aileron = Mathf.MoveTowards(input.aileron, ailTarget, 4f * Time.deltaTime);
        input.elevator = Mathf.MoveTowards(input.elevator, eleTarget, 4f * Time.deltaTime);

        float rud = 0f;
        if (Input.GetKey(rudderRight)) rud += 1f;
        if (Input.GetKey(rudderLeft)) rud -= 1f;
        input.rudder = rud;

        // Throttle and trim are persistent: they stay where you leave them
        if (Input.GetKey(throttleUp)) input.throttle += throttleRate * Time.deltaTime;
        if (Input.GetKey(throttleDown)) input.throttle -= throttleRate * Time.deltaTime;

        if (Input.GetKey(trimUp)) input.trim += trimRate * Time.deltaTime;
        if (Input.GetKey(trimDown)) input.trim -= trimRate * Time.deltaTime;
    }

    // ---------------------------------------------------------------- Joystick
    [Header("Target selector")]
    [Tooltip("Raw axis value of each selector position, in order")]
    public float[] targetPositions = { -1f, -0.714f, -0.429f, -0.143f, 0.143f, 0.429f, 0.714f, 1f };

    public const int TargetSlotCount = 8;

    /// <summary>Selected slot 0..7, or -1 if the selector hasn't reported a position.</summary>
    public int TargetSlot { get; private set; } = -1;

    void ReadJoystick()
    {
        input.aileron = ApplyDeadzone(SafeAxis(aileronAxis));
        input.rudder = ApplyDeadzone(SafeAxis(rudderAxis));

        float elev = ApplyDeadzone(SafeAxis(elevatorAxis));
        input.elevator = invertElevator ? -elev : elev;

        float thr = SafeAxis(throttleAxis);
        if (invertThrottle) thr = -thr;
        input.throttle = throttleIsBipolar ? (thr + 1f) * 0.5f : thr;

        // Trim still via keyboard so you can tune out any residual drift
        if (Input.GetKey(trimUp)) input.trim += trimRate * Time.deltaTime;
        if (Input.GetKey(trimDown)) input.trim -= trimRate * Time.deltaTime;

        ReadTargetSelector();
    }

    /// <summary>Reads joystick buttons 0..11 into held / pressed / released arrays.</summary>
    void ReadButtons()
    {
        EnsureButtonArrays();

        for (int i = 0; i < ButtonCount; i++)
        {
            KeyCode key = ButtonKey(i);
            buttonHeld[i] = Input.GetKey(key);
            buttonPressed[i] = Input.GetKeyDown(key);
            buttonReleased[i] = Input.GetKeyUp(key);

            if (logButtons && buttonPressed[i])
                Debug.Log($"InputSource: joystick button {i} pressed", this);
        }
    }

    /// <summary>Maps a button index to the matching Unity KeyCode.</summary>
    KeyCode ButtonKey(int index)
    {
        if (joystickNumber <= 0)
            return (KeyCode)((int)KeyCode.JoystickButton0 + index);                       // any joystick

        // Joystick1Button0 = 350, Joystick2Button0 = 370, ... (20 codes per joystick)
        return (KeyCode)((int)KeyCode.Joystick1Button0 + (joystickNumber - 1) * 20 + index);
    }

    // ----------------------------------------------------------------- Helpers

    /// <summary>Safe accessors so other scripts don't have to range-check.</summary>
    public bool GetButton(int i) => i >= 0 && i < ButtonCount && buttonHeld[i];
    public bool GetButtonDown(int i) => i >= 0 && i < ButtonCount && buttonPressed[i];
    public bool GetButtonUp(int i) => i >= 0 && i < ButtonCount && buttonReleased[i];

    void EnsureButtonArrays()
    {
        if (buttonHeld == null || buttonHeld.Length != ButtonCount) buttonHeld = new bool[ButtonCount];
        if (buttonPressed == null || buttonPressed.Length != ButtonCount) buttonPressed = new bool[ButtonCount];
        if (buttonReleased == null || buttonReleased.Length != ButtonCount) buttonReleased = new bool[ButtonCount];
    }

    void ClearButtons()
    {
        EnsureButtonArrays();
        for (int i = 0; i < ButtonCount; i++)
        {
            buttonHeld[i] = false;
            buttonPressed[i] = false;
            buttonReleased[i] = false;
        }
    }

    /// <summary>Returns 0 instead of throwing if the axis is not defined in the Input Manager.</summary>
    float SafeAxis(string axisName)
    {
        if (string.IsNullOrEmpty(axisName)) return 0f;
        try { return Input.GetAxis(axisName); }
        catch (System.ArgumentException)
        {
            Debug.LogWarning($"InputSource: axis '{axisName}' is not defined in the Input Manager.", this);
            return 0f;
        }
    }

    /// <summary>Unfiltered axis read for digital hat switches so directions snap without smoothing lag.</summary>
    float SafeRawAxis(string axisName)
    {
        if (string.IsNullOrEmpty(axisName)) return 0f;
        try { return Input.GetAxisRaw(axisName); }
        catch (System.ArgumentException)
        {
            Debug.LogWarning($"InputSource: axis '{axisName}' is not defined in the Input Manager.", this);
            return 0f;
        }
    }

    /// <summary>Removes small stick offsets and rescales so output still reaches +/-1.</summary>
    float ApplyDeadzone(float v)
    {
        float a = Mathf.Abs(v);
        if (a < deadzone) return 0f;
        return Mathf.Sign(v) * (a - deadzone) / (1f - deadzone);
    }

    static float Sanitize(float v, float min, float max)
    {
        if (float.IsNaN(v)) return 0f;
        return Mathf.Clamp(v, min, max);
    }

    void OnDisable()
    {
        // Don't leave stale input behind if this component gets disabled
        if (input != null) input.Clear();
        ClearButtons();
    }


    [Header("Debug")]
    public bool showOnScreen = true;

    void OnGUI()
    {
        if (!showOnScreen) return;

        string held = "";
        for (int i = 0; i < ButtonCount; i++)
            if (buttonHeld[i]) held += i + " ";

        string text = "Buttons held: " + (held == "" ? "none" : held);

        const float width = 300f;
        const float height = 25f;
        const float margin = 10f;

        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight };

        GUI.Label(new Rect(Screen.width - width - margin, margin, width, height), text, style);
    }
}