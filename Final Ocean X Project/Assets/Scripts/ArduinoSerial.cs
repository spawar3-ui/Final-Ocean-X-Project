using System;
using System.Collections.Concurrent;
using System.IO.Ports;
using System.Threading;
using UnityEngine;

/// <summary>
/// Reads Victoria's ESP32-S3 controller over serial (115200 baud, one text line per message):
///   B:0-255                           potentiometer -> light brightness
///   J1:x,y  (-100..100)               facing stick: y = rise/dive, x = turn   (old: J1:UP/DOWN/LEFT/RIGHT/CENTER)
///   J2:x,y  (-100..100)               movement stick: y = forward, x = strafe (old: J2:UP/DOWN/LEFT/RIGHT/CENTER)
///   Joystick Speed / Joystick Curve below make movement slower and gentler.
///   EAT                                joystick 2 click
/// Replies "EATEN" immediately on every click so the hardware's plain LED blinks.
/// NEW: sends "L:0-255" (share of the knob's light) whenever it changes, so the real RGB LED
///      gets brighter with bacteria and dimmer with each bleached coral (L:-1 = knob only).
///      Needs the oceanxfinalcode sketch on the ESP32.
///
/// Put this on ONE GameObject in the scene (e.g. an empty called "ESP32", or the Player).
/// Reading happens on a background thread so the game never freezes.
/// Requires: Edit > Project Settings > Player > Api Compatibility Level = .NET Framework.
///
/// Kept the class name ArduinoSerial (even though this is the ESP32, not the old Uno) so
/// PlayerEat.cs doesn't need any changes -- it already reads ClickedThisFrame from this class.
/// </summary>
[DefaultExecutionOrder(-100)]
public class ArduinoSerial : MonoBehaviour
{
    [Header("Connection")]
    [Tooltip("Check Arduino IDE (bottom status bar, or Tools > Port) for the exact name.")]
    public string portName = "/dev/cu.usbserial-0001";
    public int baudRate = 115200;

    [Header("One Connection For The Whole Game")]
    [Tooltip("Keep this connection open when the level changes. The next level's ArduinoSerial then removes itself, so the cable is never opened twice.")]
    public bool keepAcrossScenes = true;

    [Header("Reconnecting")]
    [Tooltip("If the port can't be opened (e.g. the previous level still has it during a scene change), try again this often (seconds).")]
    public float retryInterval = 1f;

    [Header("Joysticks")]
    [Range(0.05f, 1f)]
    [Tooltip("Scales ALL joystick movement and turning. 1 = full speed, 0.5 = half speed. The ESP32 sends how far each stick is tilted, so small tilts are slower still.")]
    public float joystickSpeed = 0.5f;
    [Range(1f, 3f)]
    [Tooltip("1 = speed grows evenly with tilt. 2 = small tilts are extra gentle (finer control), full tilt still reaches Joystick Speed.")]
    public float joystickCurve = 2f;

    [Header("Debug")]
    [Tooltip("Logs every line from the ESP32.")]
    public bool logRawLines = false;

    [Header("Live values (read-only, watch these in Play mode)")]
    [SerializeField] bool connected;
    [SerializeField] Vector2 joystick1;
    [SerializeField] Vector2 joystick2;
    [SerializeField] float brightness01;
    [SerializeField] string lastLine = "";

    /// <summary>True while the serial port is open.</summary>
    public bool IsConnected => connected;
    /// <summary>Facing stick: x = turn left(-1)/right(+1), y = dive(-1)/rise(+1). Zero when centered.</summary>
    public Vector2 Joystick1 => joystick1;
    /// <summary>Movement stick: x = strafe left(-1)/right(+1), y = forward(+1)/back(unused). Zero when centered.</summary>
    public Vector2 Joystick2 => joystick2;
    /// <summary>Potentiometer, 0-1.</summary>
    public float Brightness01 => brightness01;
    /// <summary>True for exactly one frame after joystick 2 is clicked.</summary>
    public bool ClickedThisFrame => eatFrame == Time.frameCount;

    SerialPort port;
    Thread readThread;
    volatile bool running;
    readonly ConcurrentQueue<string> lines = new ConcurrentQueue<string>();
    int eatFrame = -1;
    float nextRetryTime;
    int failedAttempts;
    float nextRebindTime;
    bool isDuplicate;

    // NEW: the bacteria/coral light, sent to the ESP32's RGB LED
    OceanLightController oceanLight;   // this level's light, found again after each level loads
    int lastSentLight = -2;            // last L: value sent (-2 = nothing sent yet), so we only send when it changes

    /// <summary>The one ArduinoSerial that owns the port.</summary>
    static ArduinoSerial active;
    /// <summary>The controller connection in use (survives level changes).</summary>
    public static ArduinoSerial Active => active;

    void Awake()
    {
        if (active != null && active != this)
        {
            // Another level already has the controller connected: use that one, remove this copy.
            isDuplicate = true;
            active.PointPlayerHere();
            Destroy(this);
            return;
        }

        active = this;
        if (keepAcrossScenes)
        {
            transform.SetParent(null);       // only root objects can be kept between scenes
            DontDestroyOnLoad(gameObject);
        }
    }

    void OnDestroy()
    {
        if (active == this) active = null;
    }

    void OnEnable()
    {
        if (isDuplicate) return;
        failedAttempts = 0;
        TryOpen();
    }

    // Runs after every object's Awake, so the player has already looked for a controller.
    void Start()
    {
        if (isDuplicate) return;
        PointPlayerHere();
    }

    /// <summary>
    /// Tries to open the port. During a scene change the new level loads while the old one is still
    /// running and still holding the port, so this can fail at first; Update() keeps retrying.
    /// </summary>
    void TryOpen()
    {
        nextRetryTime = Time.unscaledTime + retryInterval;
        try
        {
            port = new SerialPort(portName, baudRate)
            {
                NewLine = "\n",
                ReadTimeout = 100,
                WriteTimeout = 100,
            };
            port.Open();
        }
        catch (Exception e)
        {
            failedAttempts++;
            // The first failure is usually just the previous level still holding the port, so stay quiet;
            // only complain if it keeps failing.
            if (failedAttempts == 5 || failedAttempts % 30 == 0)
                Debug.LogError($"[ArduinoSerial] Could not open {portName} after {failedAttempts} tries: {e.Message}\n" +
                               "Check the port name (Arduino IDE > Tools > Port), close the Arduino Serial Monitor, " +
                               "and make sure Api Compatibility Level is .NET Framework. Still retrying...");
            try { port?.Dispose(); } catch { }
            port = null;
            return;
        }

        running = true;
        readThread = new Thread(ReadLoop) { IsBackground = true };
        readThread.Start();
        connected = true;
        Debug.Log($"[ArduinoSerial] Opened {portName} at {baudRate} (ESP32 protocol)" +
                  (failedAttempts > 0 ? $" after {failedAttempts} retries" : ""));
        failedAttempts = 0;
        PointPlayerHere();
    }

    /// <summary>
    /// Makes sure the player uses THIS controller. During a scene change the player can grab the
    /// old level's ArduinoSerial, which is destroyed a moment later, leaving the joystick dead.
    /// </summary>
    void PointPlayerHere()
    {
        foreach (FirstPersonController fpc in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
            if (fpc.arduino != this) fpc.arduino = this;
        foreach (PlayerEat eat in FindObjectsByType<PlayerEat>(FindObjectsSortMode.None))
            if (eat.arduino != this) eat.arduino = this;
    }

    void ReadLoop()
    {
        while (running)
        {
            try
            {
                string line = port.ReadLine().Trim();
                if (line.Length > 0) lines.Enqueue(line);
            }
            catch (TimeoutException) { }
            catch (System.IO.IOException e) when (e.Message.Contains("temporarily unavailable"))
            {
                Thread.Sleep(10); // nothing to read right now; not a real error
            }
            catch (Exception e)
            {
                if (running) Debug.LogWarning($"[ArduinoSerial] Read error: {e.Message}");
                break;
            }
        }
    }

    void Update()
    {
        while (lines.TryDequeue(out string line))
        {
            if (logRawLines) Debug.Log($"[ESP32] {line}");
            lastLine = line;
            Handle(line);
        }

        if (connected && (port == null || !port.IsOpen))
            Close(); // lost the connection: clean up so the retry below can reopen it

        // Every half second, make sure the player (e.g. in a newly loaded level) uses this controller.
        if (Time.unscaledTime >= nextRebindTime)
        {
            nextRebindTime = Time.unscaledTime + 0.5f;
            PointPlayerHere();
        }

        // NEW: send the bacteria/coral light to the ESP32 so the real RGB LED follows it.
        // L:0-255 in levels with bacteria/coral (LED = knob x this share),
        // L:-1 in levels without them (LED = knob only, like before).
        if (oceanLight == null) oceanLight = FindAnyObjectByType<OceanLightController>();
        if (!connected) lastSentLight = -2; // resend after reconnecting
        else if (oceanLight != null)
        {
            int level = oceanLight.HasBacteriaOrCoral ? Mathf.RoundToInt(oceanLight.GameBonus01 * 255f) : -1;
            if (level != lastSentLight)
            {
                Send("L:" + level);
                lastSentLight = level;
            }
        }

        // Not connected (port was busy, or the cable was unplugged): keep trying.
        if (!connected && port == null && Time.unscaledTime >= nextRetryTime)
            TryOpen();
    }

    void Handle(string line)
    {
        if (line.StartsWith("B:"))
        {
            if (int.TryParse(line.Substring(2), out int val))
                brightness01 = Mathf.Clamp01(val / 255f);
        }
        else if (line.StartsWith("J1:"))
        {
            joystick1 = ParseStick(line.Substring(3));
        }
        else if (line.StartsWith("J2:"))
        {
            joystick2 = ParseStick(line.Substring(3));
        }
        else if (line == "EAT")
        {
            eatFrame = Time.frameCount;
            Send("EATEN"); // confirms the click so the hardware's plain LED blinks
        }
    }

    // New sketch: "x,y" numbers from -100 to 100 (how far the stick is tilted).
    // Old sketch: words (UP/DOWN/LEFT/RIGHT/CENTER), still understood.
    // Both are scaled by joystickSpeed, and small tilts are softened by joystickCurve.
    Vector2 ParseStick(string data)
    {
        Vector2 v;
        int comma = data.IndexOf(',');
        if (comma > 0
            && int.TryParse(data.Substring(0, comma), out int x)
            && int.TryParse(data.Substring(comma + 1), out int y))
            v = new Vector2(Mathf.Clamp(x, -100, 100) / 100f, Mathf.Clamp(y, -100, 100) / 100f);
        else
            v = DirectionToVector(data);

        v.x = Mathf.Sign(v.x) * Mathf.Pow(Mathf.Abs(v.x), joystickCurve);
        v.y = Mathf.Sign(v.y) * Mathf.Pow(Mathf.Abs(v.y), joystickCurve);
        return v * joystickSpeed;
    }

    static Vector2 DirectionToVector(string dir)
    {
        switch (dir)
        {
            case "UP": return new Vector2(0f, 1f);
            case "DOWN": return new Vector2(0f, -1f);
            case "LEFT": return new Vector2(-1f, 0f);
            case "RIGHT": return new Vector2(1f, 0f);
            default: return Vector2.zero; // CENTER
        }
    }

    /// <summary>Sends one text line to the ESP32.</summary>
    public void Send(string command)
    {
        if (port == null || !port.IsOpen) return;
        try { port.Write(command + "\n"); }
        catch (Exception e) { Debug.LogWarning($"[ArduinoSerial] Write error: {e.Message}"); }
    }

    void OnDisable() => Close();
    void OnApplicationQuit() => Close();

    void Close()
    {
        running = false;
        if (readThread != null && readThread.IsAlive) readThread.Join(500);
        readThread = null;
        if (port != null)
        {
            try { if (port.IsOpen) port.Close(); } catch { }
            port = null;
        }
        connected = false;
        joystick1 = Vector2.zero;
        joystick2 = Vector2.zero;
    }
}