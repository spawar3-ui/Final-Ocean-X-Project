using UnityEngine;

/// <summary>
/// First person swim controller driven entirely by Victoria's ESP32 hardware
/// (two joysticks + a potentiometer) -- no keyboard/mouse/gamepad input.
///   Joystick 1 (facing): up/down = rise/dive, left/right = turn.
///   Joystick 2 (movement): up = swim forward (in the direction you're facing),
///                           left/right = strafe, down = nothing.
///   Potentiometer: brightness of the OceanLightController's point light (the lure) --
///   full master, same as pointLight/orb/pickup-glow all being driven by the hand you turn.
///
/// Keeps the class name FirstPersonController and the public Knock() method so
/// SharkChase.cs, SharkTrigger.cs, and MessageTrigger.cs keep working unchanged --
/// they only need this type and a Knock(Vector3, float) method to exist.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The Main Camera, which must be a child of this object.")]
    public Transform cameraTransform;
    [Tooltip("Found automatically if left empty.")]
    public ArduinoSerial arduino;
    [Tooltip("Found automatically if left empty. The potentiometer drives its point light directly.")]
    public OceanLightController lightController;

    [Header("Swimming")]
    public float swimSpeed = 3f;
    public float riseDiveSpeed = 2.5f;
    public float turnSpeed = 90f; // degrees/sec
    [Tooltip("Higher = snappier, lower = floatier.")]
    public float swimAcceleration = 3f;

    [Tooltip("Light level while no ESP32 is connected (handy for testing). 0-1.")]
    public float brightnessWhenDisconnected = 1f;

    [Header("Knockback / Camera Shake")]
    [Tooltip("Higher = the shove fades faster.")]
    public float knockDamping = 4f;
    [Tooltip("Max camera rotation (degrees) at full shake.")]
    public float maxShakeAngle = 6f;
    public float shakeFrequency = 25f;
    [Tooltip("Higher = the shake settles faster.")]
    public float shakeDecay = 1.8f;
    [Tooltip("Degrees the camera snaps upward when hit.")]
    public float hitKickAngle = 8f;

    [Header("Getting Unstuck")]
    [Tooltip("If the player ends up inside a wall (e.g. a cave's mesh collider), ease them back to where they were free - the side they came from.")]
    public bool pushOutOfWalls = true;
    [Tooltip("If the player pushes the stick but hasn't moved for this long (seconds), nudge them back and up. 0 = off.")]
    public float unstickAfter = 1f;
    [Tooltip("How far the nudge moves them (metres).")]
    public float unstickDistance = 0.4f;
    [Tooltip("Fastest the player is pushed out of a wall (m/s), so it's always gentle.")]
    public float maxPushOutSpeed = 1.5f;

    CharacterController controller;
    CapsuleCollider probe;          // invisible copy of the player's capsule, used to measure overlaps
    static readonly Collider[] overlapBuffer = new Collider[24];
    float stuckTimer;
    Vector3 lastFreePosition;
    bool hasFreePosition;
    Vector3 swimVelocity;
    Vector3 knockVelocity;
    float trauma;
    float kick;

    void Awake()
    {
        controller = GetComponent<CharacterController>();

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        if (arduino == null)
            arduino = FindAnyObjectByType<ArduinoSerial>();

        if (lightController == null)
            lightController = GetComponent<OceanLightController>();
    }

    void Update()
    {
        // the knock-back shove fades out smoothly
        knockVelocity = Vector3.Lerp(knockVelocity, Vector3.zero, 1f - Mathf.Exp(-knockDamping * Time.deltaTime));

        HandleTurn();
        HandleSwim();
        ApplyCameraShake();
    }

    // Runs after every script's Update() (including OceanLightController's own), so this
    // always wins -- the potentiometer is the single source of truth for the light.
    void LateUpdate()
    {
        if (lightController == null) return;
        bool connected = arduino != null && arduino.IsConnected;
        float level = connected ? arduino.Brightness01 : brightnessWhenDisconnected;
        lightController.SetHardwareBrightness01(level);
    }

    /// <summary>
    /// Shove the player and shake the camera. Called by the shark.
    /// shake is 0 to 1 (1 = strongest).
    /// </summary>
    public void Knock(Vector3 impulse, float shake = 0.8f)
    {
        knockVelocity += impulse;
        trauma = Mathf.Clamp01(Mathf.Max(trauma, shake));
        kick = hitKickAngle * Mathf.Clamp01(shake);
    }

    void HandleTurn()
    {
        if (arduino == null || !arduino.IsConnected) return;
        transform.Rotate(Vector3.up * arduino.Joystick1.x * turnSpeed * Time.deltaTime);
    }

    void HandleSwim()
    {
        Vector3 target = Vector3.zero;

        if (arduino != null && arduino.IsConnected)
        {
            // joystick 2: forward relative to facing, and strafe sideways
            target += transform.forward * arduino.Joystick2.y * swimSpeed;
            target += transform.right * arduino.Joystick2.x * swimSpeed;

            // joystick 1 up/down: rise/dive
            target += Vector3.up * arduino.Joystick1.y * riseDiveSpeed;
        }

        // smooth acceleration gives the floaty underwater feel
        float t = 1f - Mathf.Exp(-swimAcceleration * Time.deltaTime);
        swimVelocity = Vector3.Lerp(swimVelocity, target, t);

        Vector3 before = transform.position;
        Vector3 wanted = (swimVelocity + knockVelocity) * Time.deltaTime;
        controller.Move(wanted);

        if (pushOutOfWalls) PushOutOfWalls();
        CheckStuck(before, target, wanted);
    }

    // ---------- Getting unstuck ----------

    /// <summary>
    /// A CharacterController can't free itself once it's overlapping a mesh collider (e.g. a cave wall).
    /// This remembers the last spot where the player was free and, if they end up inside a wall,
    /// eases them back toward that spot - the side they came from - so they never pop out the other side.
    /// </summary>
    void PushOutOfWalls()
    {
        if (controller == null || !controller.enabled) return;
        if (probe == null) BuildProbe();

        if (!OverlappingWall())
        {
            lastFreePosition = transform.position;
            hasFreePosition = true;
            return;
        }
        if (!hasFreePosition) return;

        // Ease back toward the last free spot, gently.
        Vector3 next = Vector3.MoveTowards(transform.position, lastFreePosition, maxPushOutSpeed * Time.deltaTime + 0.005f);
        controller.enabled = false;
        transform.position = next;
        controller.enabled = true;
        swimVelocity = Vector3.zero;
    }

    /// <summary>Is the player's capsule inside a solid wall? (Ignores triggers, fog/blur volumes and the player itself.)</summary>
    bool OverlappingWall()
    {
        // Slightly smaller than the real capsule, so just touching a wall doesn't count.
        float r = controller.radius * 0.85f;
        float half = Mathf.Max(0f, controller.height * 0.5f - controller.radius);
        Vector3 c = transform.TransformPoint(controller.center);
        Vector3 up = transform.up;
        int n = Physics.OverlapCapsuleNonAlloc(c + up * half, c - up * half, r, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider other = overlapBuffer[i];
            if (other == null || other == controller || other == probe || other.transform.IsChildOf(transform)) continue;
            if (other.GetComponentInParent<UnityEngine.Rendering.Volume>() != null) continue;
            return true;
        }
        return false;
    }

    void BuildProbe()
    {
        GameObject g = new GameObject("Overlap Probe (unstuck)");
        g.transform.SetParent(transform, false);
        g.layer = 2; // Ignore Raycast, so nothing else notices it
        probe = g.AddComponent<CapsuleCollider>();
        probe.isTrigger = true; // only used for measuring, never collides or triggers anything
        probe.direction = 1;
        probe.center = controller.center;
        probe.radius = controller.radius;
        probe.height = controller.height;
    }

    /// <summary>Pushing the stick but not moving for a while = wedged. Nudge back and slightly up.</summary>
    void CheckStuck(Vector3 before, Vector3 input, Vector3 wanted)
    {
        if (unstickAfter <= 0f || controller == null || !controller.enabled) return;

        float moved = (transform.position - before).magnitude;
        bool trying = input.sqrMagnitude > 0.25f && wanted.magnitude > 0.0005f;
        if (trying && moved < wanted.magnitude * 0.1f) stuckTimer += Time.deltaTime;
        else stuckTimer = 0f;

        if (stuckTimer < unstickAfter) return;
        stuckTimer = 0f;

        Vector3 back = -input.normalized * unstickDistance + Vector3.up * unstickDistance * 0.5f;
        controller.Move(back);
        swimVelocity = Vector3.zero;
    }

    void ApplyCameraShake()
    {
        if (cameraTransform == null) return;

        float shake = trauma * trauma;
        float t = Time.time * shakeFrequency;
        float nx = (Mathf.PerlinNoise(t, 0.1f) - 0.5f) * 2f;
        float ny = (Mathf.PerlinNoise(0.3f, t) - 0.5f) * 2f;
        float nz = (Mathf.PerlinNoise(t, 0.7f) - 0.5f) * 2f;

        cameraTransform.localRotation = Quaternion.Euler(
            -kick + nx * maxShakeAngle * shake,
            ny * maxShakeAngle * shake,
            nz * maxShakeAngle * shake);

        trauma = Mathf.MoveTowards(trauma, 0f, shakeDecay * Time.deltaTime);
        kick = Mathf.Lerp(kick, 0f, 1f - Mathf.Exp(-8f * Time.deltaTime));
    }
}
