using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.HighDefinition;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/*
MALE ANGLERFISH - BLINK AND REPLY

Nothing happens until the player swims into this trigger. Then:
  1. The male swims toward the player and stops "Hold Distance" away, in front of them.
  2. He blinks his light twice (or "Blink Count" times).
  3. The player's turn: they blink their light the same number of times with the knob
     (turn up, turn down = one blink). He does NOT blink again until they've done it.
  4. If the player swims away instead, he follows and stays in front of them, waiting.
  5. Once the player has copied his blinks, he swims one full circle around the player,
     then slips in behind her and disappears (he has fused with her).
  6. Her light then pulses calmly a few times (the camera gently leans in on each pulse),
     and the knob controls the light again after.

SETUP
1. A Cube with "Is Trigger" ticked and its Mesh Renderer unticked, with this script on it.
2. Drag the male anglerfish model (placed out in the dark) into "Male".
3. Optional: drag his lure tip into "Lure Tip". A blinking Point Light is added there automatically.
4. The player must be tagged "Player".
5. No ESP32 connected? Hold L to turn the light up, release to turn it down (one press = one blink).
*/
[RequireComponent(typeof(Collider))]
[DefaultExecutionOrder(100)] // runs after FirstPersonController, so it can take over the light during fusion
public class MaleAnglerfishAttraction : MonoBehaviour
{
    [Header("Trigger")]
    public string playerTag = "Player";

    [Header("Male Anglerfish")]
    [Tooltip("The male anglerfish model in the scene. He starts where you place him.")]
    public Transform male;
    [Tooltip("Keep him hidden until the player enters the trigger.")]
    public bool hideUntilTriggered = true;
    [Tooltip("If the model swims sideways or backwards, adjust this (e.g. Y = 90, -90 or 180).")]
    public Vector3 modelRotationOffset = Vector3.zero;
    [Tooltip("Optional: the tip of his lure, where the glow sits. Uses the male himself if empty.")]
    public Transform lureTip;

    [Header("Lure Light")]
    [Tooltip("Optional: your own Point Light on the male. Leave empty and one is created automatically.")]
    public Light lureLight;
    [Tooltip("His light at full blink, compared to the player's light at full (0.3 = 30%).")]
    [Range(0f, 1f)] public float brightnessVsPlayer = 0.3f;
    [Tooltip("Or set his light's brightness yourself, in candela. 0 = use 'Brightness Vs Player'.")]
    public float lureCandela = 0f;
    [Tooltip("How far his light reaches (metres).")]
    public float lureLightRange = 10f;
    public Color lureLightColor = new Color(0.3f, 0.9f, 0.9f);

    [Header("Body Glow")]
    [Tooltip("Make his body itself glow and flash. Works with any material and any exposure.")]
    public bool bodyGlows = true;
    [Tooltip("How bright his body glows at full blink.")]
    public float bodyGlowStrength = 8f;

    [Header("Movement")]
    public float swimSpeed = 2f;
    [Tooltip("How far in front of the player he stops to signal.")]
    public float holdDistance = 4f;
    [Tooltip("How close he comes once the player has replied.")]
    public float closeDistance = 1.5f;
    public float turnSpeed = 3f;

    [Header("His Blinks")]
    [Tooltip("How many times he blinks (and the player has to blink back).")]
    [Range(1, 5)] public int blinkCount = 2;
    [Tooltip("Seconds his light stays on for each blink.")]
    public float blinkOnTime = 0.4f;
    [Tooltip("Seconds of darkness between blinks.")]
    public float blinkOffTime = 0.5f;
    [Tooltip("Blink the controller's LED with him, so the pattern is in the player's hand too.")]
    public bool blinkControllerLed = true;

    [Header("Player's Reply")]
    [Tooltip("The light has to go above this (0-1) to count as 'on'.")]
    [Range(0f, 1f)] public float onAbove = 0.6f;
    [Tooltip("...and back below this (0-1) to count as 'off'. One on + off = one blink.")]
    [Range(0f, 1f)] public float offBelow = 0.3f;
    [Tooltip("If the player pauses longer than this between blinks, their count starts over.")]
    public float maxGapBetweenBlinks = 4f;
    [Tooltip("If the player hasn't replied after this many seconds, he blinks his pattern again (when he's on screen). 0 = never repeat.")]
    public float repeatAfter = 7f;

    [Header("Look")]
    [Tooltip("Glow material for his lure. Leave empty to use MaleLure_Glow.")]
    public Material glowMaterial;
    [Tooltip("Also show a soft glowing ball at his lure (on top of the Point Light).")]
    public bool showGlowSprite = true;
    public float glowSize = 1f;
    [Tooltip("How bright his lure is between blinks (0-1), so the player can still see him.")]
    [Range(0f, 1f)] public float restingGlow = 0.2f;

    [Header("Fusion - Swirl")]
    [Tooltip("How far from the player he circles.")]
    public float swirlRadius = 1.8f;
    [Tooltip("Seconds for his circle around the player.")]
    public float swirlTime = 3.5f;

    [Header("Fusion - Calm Pulse")]
    [Tooltip("How many calm pulses of her light after he joins her.")]
    [Range(1, 6)] public int calmPulses = 3;
    [Tooltip("Seconds for each pulse (higher = calmer).")]
    public float pulseTime = 2.2f;
    [Tooltip("Her light at the dim point of each pulse (0-1).")]
    [Range(0f, 1f)] public float pulseLow = 0.1f;
    [Tooltip("Her light at the bright point of each pulse (0-1). Keep it below 1 for a soft pulse.")]
    [Range(0f, 1f)] public float pulseHigh = 0.5f;
    [Tooltip("How much the camera leans in on each pulse (degrees of field of view). 0 = no zoom.")]
    public float zoomPerBeat = 4f;
    [Tooltip("Seconds to ease into the pulses and to hand the light back to the knob afterwards.")]
    public float settleTime = 1.5f;

    [Header("Fusion Sounds (optional)")]
    [Tooltip("Plays when he disappears into her.")]
    public AudioClip attachSound;
    [Tooltip("Plays on each calm pulse.")]
    public AudioClip heartbeatSound;
    [Range(0f, 1f)] public float soundVolume = 0.8f;

    [Header("Reveal After The Reply")]
    [Tooltip("Hidden at the start, shown once the player has blinked back. Leave empty to find them by the names below.")]
    public GameObject[] revealAfterReply;
    [Tooltip("Used only if 'Reveal After Reply' is empty. Found even if they're switched off in the editor.")]
    public string[] revealNames = { "Particle Guid", "final Cave", "Scene chnage trigger" };
    [Tooltip("On = they appear once the mating is finished (after his swirl and the calm pulses). Off = the moment the player has blinked back.")]
    public bool revealAfterMating = false;
    bool revealed;

    [Header("Instruction Text")]
    [Tooltip("The UI text telling the player what to do. Hidden at the start, keeps fading in and out after the trigger, " +
             "and disappears once the player has blinked back. Leave empty to find it by the name below.")]
    public GameObject instructionText;
    [Tooltip("Used only if 'Instruction Text' is empty.")]
    public string instructionTextName = "male anglerfish";
    GlowingUIText instruction;

    [Header("Events")]
    public UnityEvent onTriggered;
    [Tooltip("Runs when the player has copied his blinks.")]
    public UnityEvent onPatternMatched;
    [Tooltip("Runs when the fusion is finished and the player has the light back.")]
    public UnityEvent onFused;

    [Header("Live values (read-only, watch in Play mode)")]
    [SerializeField] string state = "Waiting for trigger";
    [SerializeField, Range(0f, 1f)] float playerLight;
    [SerializeField] int playerBlinks;

    enum Phase { Idle, Approaching, Blinking, PlayerTurn, Matched, Swirling, Fusing, Fused }
    Phase phase = Phase.Idle;

    FirstPersonController player;
    ArduinoSerial arduino;
    Transform cam;
    ParticleSystem glow;
    readonly ParticleSystem.Particle[] glowParticle = new ParticleSystem.Particle[1];

    float lureLevel;     // 0-1, how bright his lure is right now
    float blinkClock;
    bool lightWasOn;     // player's light state, for counting blinks
    bool needsOffFirst;  // player's light was already on when their turn started
    float lastBlinkTime;
    float testLight;
    FishSpineAnimator spine;   // optional: makes a rigged male wiggle like a fish
    float lightCandela;
    float bodyRadius = 0.5f;
    Material[] bodyMaterials = new Material[0];

    // Fusion
    Camera camComponent;
    AudioSource audioSource;
    float fuseClock;
    float baseFov;
    float knobAtFuse;
    float forcedPlayerLight = -1f; // >= 0 while the fusion is driving the player's light
    int lastBeat = -1;
    bool maleHidden;
    float swirlClock, swirlStartAngle, swirlSweep, swirlStartRadius;

    void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void Start()
    {
        player = FindAnyObjectByType<FirstPersonController>();
        arduino = FindAnyObjectByType<ArduinoSerial>();
        cam = Camera.main != null ? Camera.main.transform : (player != null ? player.transform : null);
        camComponent = cam != null ? cam.GetComponent<Camera>() : null;
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        HideRevealObjects();
        SetUpInstruction();

        if (male == null)
        {
            Debug.LogWarning("MaleAnglerfishAttraction: drag the male anglerfish into 'Male'.", this);
            return;
        }
        if (lureTip == null) lureTip = male;
        spine = male.GetComponentInChildren<FishSpineAnimator>(true);
        MeasureBody();
        if (hideUntilTriggered) male.gameObject.SetActive(false);
        SetUpLight();
        if (showGlowSprite) BuildGlow();
    }

    void OnTriggerEnter(Collider other)
    {
        if (phase != Phase.Idle || male == null || !other.CompareTag(playerTag)) return;
        male.gameObject.SetActive(true);
        if (instruction != null) instruction.StartLoop();
        testLight = 0f;
        SetPhase(Phase.Approaching);
        onTriggered?.Invoke();
    }

    void SetPhase(Phase p)
    {
        phase = p;
        state = p switch
        {
            Phase.Approaching => "Swimming to the player",
            Phase.Blinking => "Blinking",
            Phase.PlayerTurn => "Waiting for the player to blink back",
            Phase.Matched => "Player replied - he's coming",
            Phase.Swirling => "Circling the player",
            Phase.Fusing => "Calm pulses",
            Phase.Fused => "Joined",
            _ => "Waiting for trigger",
        };
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (arduino == null) arduino = ArduinoSerial.Active; // the controller may come from the previous level
        playerLight = ReadPlayerLight(dt);
        if (phase == Phase.Idle || male == null || cam == null) return;

        switch (phase)
        {
            case Phase.Approaching:
                lureLevel = Mathf.MoveTowards(lureLevel, restingGlow, dt);
                // Get in front of the player, and only start once the player can see him.
                if (SwimTo(FrontOfPlayer(holdDistance), dt) && OnScreen())
                {
                    blinkClock = 0f;
                    SetPhase(Phase.Blinking);
                }
                break;

            case Phase.Blinking:
                SwimTo(FrontOfPlayer(holdDistance), dt * 0.5f);
                Blink(dt);
                break;

            case Phase.PlayerTurn:
                lureLevel = Mathf.MoveTowards(lureLevel, restingGlow, dt * 3f);
                // He waits in front of the player. If they swim off, he follows and gets back in front.
                SwimTo(FrontOfPlayer(holdDistance), dt);
                ListenForReply();
                break;

            case Phase.Matched:
                // He swims in toward the player with his soft glow (no flash), then starts circling.
                lureLevel = Mathf.MoveTowards(lureLevel, restingGlow, dt);
                if (Vector3.Distance(male.position, cam.position) <= swirlRadius + 0.5f) StartSwirl();
                else SwimTo(cam.position, dt * 1.5f);
                break;

            case Phase.Swirling:
                lureLevel = Mathf.MoveTowards(lureLevel, restingGlow, dt);
                Swirl(dt);
                break;

            case Phase.Fusing:
                Fuse(dt);
                break;
        }

        if (phase <= Phase.Matched) FacePlayer(dt);

        // A rigged male keeps wiggling like a fish even while he hovers to blink and wait.
        if (spine != null)
        {
            float activity = phase == Phase.Blinking ? 0.6f
                           : phase == Phase.PlayerTurn ? 0.35f
                           : phase == Phase.Approaching || phase == Phase.Matched ? 0.2f
                           : 0f;
            spine.ExtraActivity = Mathf.MoveTowards(spine.ExtraActivity, activity, dt * 2f);
        }
        UpdateGlow();
    }

    // ---------- His blinks ----------

    void Blink(float dt)
    {
        float cycle = blinkOnTime + blinkOffTime;
        float before = blinkClock;
        blinkClock += dt;

        int index = Mathf.FloorToInt(blinkClock / cycle);
        float inCycle = blinkClock - index * cycle;
        bool on = index < blinkCount && inCycle < blinkOnTime;
        lureLevel = on ? 1f : 0.05f;

        // Controller LED blinks at the start of each of his blinks.
        int prevIndex = Mathf.FloorToInt(before / cycle);
        bool newBlink = index < blinkCount && (before == 0f || index != prevIndex);
        if (newBlink && blinkControllerLed && arduino != null && arduino.IsConnected)
            arduino.Send("EATEN");

        // Done: a short pause, then it's the player's turn.
        if (blinkClock >= blinkCount * cycle + 0.3f)
        {
            playerBlinks = 0;
            lightWasOn = playerLight > onAbove;
            needsOffFirst = lightWasOn;
            lastBlinkTime = Time.time;
            SetPhase(Phase.PlayerTurn);
        }
    }

    // ---------- Hidden until the reply ----------

    /// <summary>Hides the guide trail, cave and scene change until the player has replied, so they can't leave early.</summary>
    void HideRevealObjects()
    {
        if (revealAfterReply == null || revealAfterReply.Length == 0)
        {
            var found = new System.Collections.Generic.List<GameObject>();
            // Includes switched-off objects (GameObject.Find can't see those).
            Transform[] all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (string n in revealNames)
            {
                GameObject g = null;
                foreach (Transform t in all)
                    if (t.name == n && t.gameObject.scene == gameObject.scene) { g = t.gameObject; break; }
                if (g != null) found.Add(g);
                else Debug.LogWarning($"MaleAnglerfishAttraction: couldn't find an object named '{n}' to hide.", this);
            }
            revealAfterReply = found.ToArray();
        }
        foreach (GameObject g in revealAfterReply) if (g != null) g.SetActive(false);
    }

    /// <summary>Finds the instruction text, gives it the glowing look, and hides it until the trigger.</summary>
    void SetUpInstruction()
    {
        if (instructionText == null && !string.IsNullOrEmpty(instructionTextName))
        {
            foreach (TMPro.TMP_Text t in FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.gameObject.scene == gameObject.scene &&
                    t.name.Trim().Equals(instructionTextName.Trim(), System.StringComparison.OrdinalIgnoreCase))
                { instructionText = t.gameObject; break; }
            if (instructionText == null)
                Debug.LogWarning($"MaleAnglerfishAttraction: couldn't find the instruction text '{instructionTextName}'.", this);
        }
        if (instructionText == null) return;

        instructionText.SetActive(true); // GlowingUIText keeps it invisible until the trigger
        instruction = instructionText.GetComponent<GlowingUIText>();
        if (instruction == null) instruction = instructionText.AddComponent<GlowingUIText>();
    }

    void Reveal()
    {
        if (revealed) return;
        revealed = true;
        foreach (GameObject g in revealAfterReply) if (g != null) g.SetActive(true);
    }

    // ---------- Fusion ----------

    // Angle 0 = in front of the player, 90 = right, 180 = behind (measured around the player, level).
    Vector3 AroundPlayer(float angleDeg, float radius)
    {
        Vector3 fwd = cam.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        float a = angleDeg * Mathf.Deg2Rad;
        return cam.position + (fwd * Mathf.Cos(a) + right * Mathf.Sin(a)) * radius;
    }

    void StartSwirl()
    {
        Vector3 fwd = cam.forward; fwd.y = 0f; fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        Vector3 d = male.position - cam.position;
        swirlStartAngle = Mathf.Atan2(Vector3.Dot(d, right), Vector3.Dot(d, fwd)) * Mathf.Rad2Deg;
        swirlStartRadius = new Vector3(d.x, 0f, d.z).magnitude;

        // One full circle (at least 300 degrees), finishing behind the player so he vanishes out of view.
        float end = 180f;
        while (end - swirlStartAngle < 300f) end += 360f;
        swirlSweep = end - swirlStartAngle;

        swirlClock = 0f;
        SetPhase(Phase.Swirling);
    }

    /// <summary>He circles the player once, then curls in behind her and disappears.</summary>
    void Swirl(float dt)
    {
        swirlClock += dt;
        float k = Mathf.Clamp01(swirlClock / Mathf.Max(0.1f, swirlTime));
        float angle = swirlStartAngle + swirlSweep * Mathf.SmoothStep(0f, 1f, k);

        // Ease out to the circle, then tighten in behind her at the end.
        float radius = swirlRadius;
        if (k < 0.15f) radius = Mathf.Lerp(swirlStartRadius, swirlRadius, k / 0.15f);
        if (k > 0.75f) radius = Mathf.Lerp(swirlRadius, 0.2f, (k - 0.75f) / 0.25f);

        Vector3 pos = AroundPlayer(angle, radius);
        pos.y = cam.position.y - 0.2f + Mathf.Sin(k * Mathf.PI * 2f) * 0.25f; // a gentle up-and-down wave
        Vector3 move = pos - male.position;
        male.position = pos;

        // Face the way he's swimming.
        if (move.sqrMagnitude > 0.00001f)
        {
            Quaternion look = Quaternion.LookRotation(move) * Quaternion.Euler(modelRotationOffset);
            male.rotation = Quaternion.Slerp(male.rotation, look, dt * 8f);
        }

        if (k >= 1f) Disappear();
    }

    void Disappear()
    {
        male.gameObject.SetActive(false); // he's part of her now (his light goes with him)
        maleHidden = true;
        lureLevel = 0f;
        PlaySound(attachSound);

        fuseClock = 0f;
        lastBeat = -1;
        baseFov = camComponent != null ? camComponent.fieldOfView : 60f;
        knobAtFuse = playerLight;
        SetPhase(Phase.Fusing);
    }

    /// <summary>Her light eases into a few calm pulses, then goes back to the knob.</summary>
    void Fuse(float dt)
    {
        fuseClock += dt;
        float t = fuseClock;
        float pulsesLength = calmPulses * pulseTime;
        float zoom = 0f;

        if (t < settleTime)
        {
            // Ease from wherever the knob is down to the start of the pulse.
            forcedPlayerLight = Mathf.Lerp(knobAtFuse, pulseLow, Mathf.SmoothStep(0f, 1f, t / settleTime));
        }
        else if (t < settleTime + pulsesLength)
        {
            // Smooth, slow breathing: dim -> soft bright -> dim.
            float tp = t - settleTime;
            int beat = Mathf.FloorToInt(tp / pulseTime);
            float p = (tp - beat * pulseTime) / pulseTime;
            float wave = 0.5f - 0.5f * Mathf.Cos(p * Mathf.PI * 2f);
            forcedPlayerLight = Mathf.Lerp(pulseLow, pulseHigh, wave);
            zoom = zoomPerBeat * wave;

            if (beat != lastBeat) { lastBeat = beat; PlaySound(heartbeatSound); }
        }
        else if (t < settleTime * 2f + pulsesLength)
        {
            // Hand the light back to the knob.
            float k = Mathf.SmoothStep(0f, 1f, (t - settleTime - pulsesLength) / settleTime);
            forcedPlayerLight = Mathf.Lerp(pulseLow, KnobValue(), k);
        }
        else
        {
            forcedPlayerLight = -1f;
            if (camComponent != null) camComponent.fieldOfView = baseFov;
            SetPhase(Phase.Fused);
            Reveal(); // (does nothing if they already appeared after the reply)
            onFused?.Invoke();
            return;
        }

        if (camComponent != null) camComponent.fieldOfView = baseFov - zoom;
    }

    // Runs after FirstPersonController has set the light from the knob, so the fusion can take over.
    void LateUpdate()
    {
        if (forcedPlayerLight < 0f || player == null || player.lightController == null) return;
        player.lightController.SetHardwareBrightness01(forcedPlayerLight);
    }

    float KnobValue()
    {
        if (arduino != null && arduino.IsConnected) return arduino.Brightness01;
        return player != null ? player.brightnessWhenDisconnected : 1f;
    }

    void PlaySound(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, soundVolume);
    }

    // ---------- Player's reply ----------

    /// <summary>Counts the player's blinks: light goes above "On Above", then back below "Off Below".</summary>
    void ListenForReply()
    {
        // No reply for a while: show the pattern again (only once the player can see him).
        // Each blink the player makes resets this wait, so he never interrupts a reply in progress.
        if (repeatAfter > 0f && Time.time - lastBlinkTime > repeatAfter && OnScreen())
        {
            playerBlinks = 0;
            blinkClock = 0f;
            SetPhase(Phase.Blinking);
            return;
        }

        // Paused too long between blinks: start counting again.
        if (playerBlinks > 0 && Time.time - lastBlinkTime > maxGapBetweenBlinks)
            playerBlinks = 0;

        if (!lightWasOn && playerLight > onAbove)
        {
            lightWasOn = true;
        }
        else if (lightWasOn && playerLight < offBelow)
        {
            lightWasOn = false;
            if (needsOffFirst) { needsOffFirst = false; return; } // was already on; that wasn't a blink
            playerBlinks++;
            lastBlinkTime = Time.time;

            if (playerBlinks >= blinkCount)
            {
                SetPhase(Phase.Matched);
                if (instruction != null) instruction.StopAndHide();
                if (!revealAfterMating) Reveal();
                onPatternMatched?.Invoke();
            }
        }
    }

    float ReadPlayerLight(float dt)
    {
        if (arduino != null && arduino.IsConnected) return arduino.Brightness01;

        // No ESP32: leave the light alone until the trigger, then let L control it for testing.
        if (phase == Phase.Idle) return player != null ? player.brightnessWhenDisconnected : 1f;

        bool held = false;
#if ENABLE_INPUT_SYSTEM
        held = Keyboard.current != null && Keyboard.current.lKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
        held = Input.GetKey(KeyCode.L);
#endif
        testLight = Mathf.MoveTowards(testLight, held ? 1f : 0f, dt * 4f);
        if (player != null) player.brightnessWhenDisconnected = testLight;
        return testLight;
    }

    // ---------- Movement ----------

    /// <summary>A point in front of where the player is looking, at the given distance.</summary>
    Vector3 FrontOfPlayer(float distance)
    {
        Vector3 forward = cam.forward;
        forward.y *= 0.3f; // stay roughly at the player's height
        if (forward.sqrMagnitude < 0.0001f) forward = cam.forward;
        Vector3 p = cam.position + forward.normalized * distance;
        p.y += Mathf.Sin(Time.time * 0.8f) * 0.1f; // gentle bob
        return p;
    }

    bool SwimTo(Vector3 target, float dt)
    {
        // Swim faster when far behind, so he can keep up when the player swims away.
        float dist = Vector3.Distance(male.position, target);
        float speed = swimSpeed * Mathf.Lerp(1f, 2.5f, Mathf.Clamp01((dist - 3f) / 10f));
        male.position = Vector3.MoveTowards(male.position, target, speed * dt);
        return dist < 0.4f;
    }

    void FacePlayer(float dt)
    {
        Vector3 toPlayer = cam.position - male.position;
        if (toPlayer.sqrMagnitude < 0.0001f) return;
        Quaternion look = Quaternion.LookRotation(toPlayer) * Quaternion.Euler(modelRotationOffset);
        male.rotation = Quaternion.Slerp(male.rotation, look, turnSpeed * dt);
    }

    bool OnScreen()
    {
        Camera c = cam.GetComponent<Camera>();
        if (c == null) return true;
        Vector3 v = c.WorldToViewportPoint(lureTip.position);
        return v.z > 0f && v.x > 0.1f && v.x < 0.9f && v.y > 0.1f && v.y < 0.9f;
    }

    // ---------- His light ----------

    /// <summary>How big he is, so the light and glow sit outside his body instead of inside it.</summary>
    void MeasureBody()
    {
        Renderer[] renderers = male.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return;

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        bodyRadius = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);

        if (!bodyGlows) return;
        var mats = new System.Collections.Generic.List<Material>();
        foreach (Renderer r in renderers) mats.AddRange(r.materials); // copies, so the original material isn't changed
        bodyMaterials = mats.ToArray();
    }

    /// <summary>Makes his body glow teal. Ignores the camera's exposure, so it shows up even next to a very bright light.</summary>
    void SetBodyGlow(float level)
    {
        Color c = lureLightColor * (level * bodyGlowStrength);
        foreach (Material m in bodyMaterials)
        {
            if (m == null) continue;
            if (m.HasProperty("_EmissiveColor"))          // HDRP
            {
                m.SetColor("_EmissiveColor", c);
                if (m.HasProperty("_EmissiveExposureWeight")) m.SetFloat("_EmissiveExposureWeight", 0f);
            }
            if (m.HasProperty("_EmissionColor"))          // other shaders
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c);
            }
        }
    }

    void SetUpLight()
    {
        if (lureLight == null)
        {
            // HDRP needs its extra light data, which also adds the Light itself.
            GameObject g = new GameObject("Male Lure Light");
            g.transform.SetParent(lureTip, false);
            g.AddComponent<HDAdditionalLightData>();
            lureLight = g.GetComponent<Light>();
            lureLight.type = LightType.Point;
            lureLight.color = lureLightColor;
            lureLight.range = lureLightRange;
            lureLight.shadows = LightShadows.None;
        }

        lightCandela = lureCandela;
        if (lightCandela <= 0f)
        {
            // A share of the player's light at full, so his blinks are easy to see next to hers.
            OceanLightController playerLight = player != null ? player.lightController : FindAnyObjectByType<OceanLightController>();
            float playerMax = playerLight != null ? playerLight.maxIntensity : 10000f;
            lightCandela = playerMax * brightnessVsPlayer;
        }

        lureLight.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
        lureLight.intensity = 0f;
    }

    // ---------- His glow ----------

    void BuildGlow()
    {
        Material mat = glowMaterial != null ? glowMaterial : Resources.Load<Material>("MaleAnglerfish/MaleLure_Glow");

        GameObject g = new GameObject("Male Lure Glow");
        g.transform.SetParent(transform, false);
        glow = g.AddComponent<ParticleSystem>();
        glow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = glow.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 1;
        main.startLifetime = 1000f;
        main.startSpeed = 0f;
        var emission = glow.emission;
        emission.enabled = false;
        var shape = glow.shape;
        shape.enabled = false;

        ParticleSystemRenderer r = g.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        if (mat != null) r.sharedMaterial = mat;
        glow.Play();
    }

    void UpdateGlow()
    {
        if (lureLight != null)
        {
            lureLight.intensity = lureLevel * lightCandela;
        }

        if (bodyGlows) SetBodyGlow(lureLevel);

        // Keep the light and glow just outside his body, on the side facing the player.
        Vector3 front = lureTip.position;
        if (cam != null)
        {
            Vector3 toPlayer = (cam.position - lureTip.position).normalized;
            float outside = lureTip == male ? bodyRadius + 0.25f : 0.15f;
            front = lureTip.position + toPlayer * outside;
        }
        if (lureLight != null) lureLight.transform.position = front;

        if (glow == null) return;
        glowParticle[0].position = front;
        glowParticle[0].startSize = maleHidden ? 0f : Mathf.Max(glowSize, bodyRadius * 2f) * Mathf.Lerp(0.15f, 1f, lureLevel);
        glowParticle[0].startColor = Color.white;
        glowParticle[0].remainingLifetime = 1000f;
        glowParticle[0].startLifetime = 1000f;
        glow.SetParticles(glowParticle, 1);
    }

    void OnDrawGizmos()
    {
        if (male == null) return;
        Gizmos.color = new Color(0.3f, 0.9f, 0.9f, 0.8f);
        Gizmos.DrawLine(transform.position, male.position);
        Gizmos.DrawWireSphere(male.position, 0.3f);
    }
}
