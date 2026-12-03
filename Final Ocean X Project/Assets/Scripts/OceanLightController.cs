using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Put this on the Player (First Person Controller).
// Point light in CANDELA.
//
// The KNOB (potentiometer) is the master dimmer in EVERY level: turning it always changes the light.
//
// Level 1 (bacteria): each bacteria collected brightens the player's light and the whole level.
//   light = knob x 2^(-dimStops x (1 - level)); no bacteria = 1/32 of the knob, all 8 = the full knob.
// Level 3 (bleached coral): each coral eaten HALVES the light (coralStopsEach = 1 stop) -- the player's
//   light, the level's own lights and the RGB LED -- and the last coral takes it to no light at all.
//   The level is remembered between levels (Level 1 bacteria -> Level 3 coral).
// Levels without them (Level 2, Level 4) are knob only, exactly like before.
//
// Bleached coral stays hidden until every bacteria in that level is collected
// (Level 3 has no bacteria, so its coral shows right away).
// Eating bleached coral: click the joystick (or Space) when one is within coralEatRange.
// Walking through coral does nothing.
public class OceanLightController : MonoBehaviour
{
    [Header("Point light (candela)")]
    public Light pointLight;
    public Color lightColor = new Color(0.3f, 0.9f, 0.9f); // light blue-teal
    public float maxIntensity = 1000000f; // candela with the knob all the way up (and full light level)

    [Header("Light level from bacteria / bleached coral")]
    [Tooltip("Light level added per bacteria, out of Max Intensity. 125000 of 1000000 = 12.5%, so 8 bacteria = 100%.")]
    public float bacteriaStep = 125000f;
    [Tooltip("Light level removed per bleached coral, out of Max Intensity. 125000 of 1000000 = 12.5%, so 8 coral = back to 0%.")]
    public float coralStep = 125000f;
    [Range(0f, 8f)]
    [Tooltip("How much darker the light is with NO bacteria light than with all of it, in camera stops (each stop = half as bright). 5 = 32x darker; each of 8 coral then takes away ~0.6 stop, which is easy to see.")]
    public float dimStops = 5f;
    [Tooltip("How fast the light level moves to its new value (same units as the steps, per second).")]
    public float easeSpeed = 600000f;

    [Header("Whole scene (bacteria/coral levels only)")]
    [Tooltip("Also dim the level's own lights (sun, area lights...) with the light level. Without this, strong scene lights hide the change.")]
    public bool dimSceneLights = true;
    [Range(0f, 8f)]
    [Tooltip("How much darker the scene's lights get with NO bacteria light, in stops (3 = 8x darker).")]
    public float sceneDimStops = 3f;

    [Header("Coral levels (Level 3): eating coral takes the light away")]
    [Tooltip("Stops of light lost per coral eaten (1 = each coral HALVES the light, 2 = each coral quarters it). The last coral takes it to no light at all. Applies to the player's light, the level's own lights and the RGB LED.")]
    public float coralStopsEach = 1f;

    [Header("Pickup")]
    public float pickupCheckRadius = 1f;
    [Tooltip("Clicking the joystick (or Space) eats the closest bleached coral within this many metres.")]
    public float coralEatRange = 2.5f;

    [Header("Testing a coral level on its own")]
    [Tooltip("If a coral level (e.g. Level 3) is started directly, without playing the bacteria level first, the light level starts here (out of Max Intensity) so the coral has something to dim.")]
    public float startLightIfPlayedAlone = 1000000f;

    private float targetIntensity;      // light level we're easing toward (0..maxIntensity)
    private float currentIntensity;     // light level right now (0..maxIntensity)
    private float knob01 = 1f;          // potentiometer, 0-1
    private static float savedBonus;    // light level, remembered between levels
    private static bool playedBacteriaLevel; // true once a bacteria level has been played this session
    private bool levelHasPickups;       // true in levels with bacteria or bleached coral
    private bool coralLevel;            // true in levels with coral but no bacteria (Level 3)
    private float lightShare = 1f;      // share of the knob's light the player gets right now (also sent to the LED)
    private int bacteriaLeft;
    private int bacteriaCollected;
    private OceanPickup[] allPickups;
    private Light[] sceneLights;         // the level's own lights, dimmed with the light level
    private float[] sceneLightBase;      // their original intensities

    /// <summary>Share of the knob's light right now (0-1), sent to the ESP32 so the RGB LED = knob x this. 0 in knob-only levels.</summary>
    public float GameBonus01 => levelHasPickups ? lightShare : 0f;
    /// <summary>True in levels with bacteria or bleached coral.</summary>
    public bool HasBacteriaOrCoral => levelHasPickups;

    // Read-only progress (kept for Shradha's LightFromBacteria script).
    public int BacteriaTotal { get; private set; }
    public int BacteriaCollected => bacteriaCollected;
    public float BacteriaAbsorbed { get; private set; }

    void Start()
    {
        if (pointLight == null) pointLight = FindAnyObjectByType<Light>();
        pointLight.color = lightColor;

        allPickups = FindObjectsByType<OceanPickup>(FindObjectsSortMode.None);
        foreach (var p in allPickups)
            if (p.kind == OceanPickup.Kind.Bacteria) bacteriaLeft++;
        BacteriaTotal = bacteriaLeft;
        levelHasPickups = allPickups.Length > 0;
        coralLevel = levelHasPickups && bacteriaLeft == 0;

        // The bacteria level is the start, so its light level starts at 0.
        // Later levels carry on from the level you left with.
        if (bacteriaLeft > 0)
        {
            savedBonus = 0f;
            playedBacteriaLevel = true;
        }
        else if (levelHasPickups && !playedBacteriaLevel)
        {
            // coral level started on its own (testing): give the coral some light to dim
            savedBonus = Mathf.Min(startLightIfPlayedAlone, maxIntensity);
        }
        targetIntensity = currentIntensity = savedBonus;

        // Remember the level's own lights (not the player's light, not the bacteria/coral glow lights).
        if (levelHasPickups && dimSceneLights)
        {
            var found = new System.Collections.Generic.List<Light>();
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l == pointLight || l.transform.IsChildOf(transform)) continue;
                if (l.GetComponentInParent<OceanPickup>() != null) continue;
                found.Add(l);
            }
            sceneLights = found.ToArray();
            sceneLightBase = new float[sceneLights.Length];
            for (int i = 0; i < sceneLights.Length; i++) sceneLightBase[i] = sceneLights[i].intensity;
        }

        ApplyLight();

        // Coral only appears once the bacteria are gone.
        SetCoralVisible(bacteriaLeft <= 0);
    }

    void Update()
    {
        // walking into a (non-speck) bacteria collects it.
        // Bleached coral is NOT eaten by walking through it -- only by clicking (below).
        // (speck clouds are soaked up gradually by their SpeckAbsorber instead)
        Collider[] nearby = Physics.OverlapSphere(transform.position, pickupCheckRadius);
        foreach (var col in nearby)
        {
            var pickup = col.GetComponentInParent<OceanPickup>();
            if (pickup != null && pickup.kind == OceanPickup.Kind.Bacteria
                && pickup.GetComponent<SpeckAbsorber>() == null) Collect(pickup);
        }

        // clicking the joystick (or Space) eats the closest bleached coral in reach
        if (EatClicked()) EatNearestCoral();

        currentIntensity = Mathf.MoveTowards(currentIntensity, targetIntensity, easeSpeed * Time.deltaTime);
        savedBonus = targetIntensity;
        ApplyLight();
    }

    // Knob-only levels (2, 4): light = knob x max.
    // Bacteria level (1): light = knob x max x 2^(-dimStops x (1 - level)); the scene lights follow with sceneDimStops.
    // Coral level (3): every coral eaten takes coralStopsEach stops away (1 = halves it) from the player's
    //   light AND the level's own lights, and when the level reaches 0 there is no light at all.
    // Stops (doubling/halving) instead of a straight percentage, because eyes and cameras see
    // light that way: halving a very bright light barely shows, but each stop down clearly does.
    private void ApplyLight()
    {
        if (pointLight == null) return;
        float share = 1f, sceneShare = 1f;
        if (levelHasPickups)
        {
            float level = Mathf.Clamp01(currentIntensity / maxIntensity);
            if (coralLevel)
            {
                float bitesEaten = (1f - level) * maxIntensity / Mathf.Max(coralStep, 1f);
                share = level <= 0.001f ? 0f : Mathf.Pow(2f, -coralStopsEach * bitesEaten);
                sceneShare = share;
            }
            else
            {
                share = Mathf.Pow(2f, -dimStops * (1f - level));
                sceneShare = Mathf.Pow(2f, -sceneDimStops * (1f - level));
            }
        }
        lightShare = share;
        pointLight.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
        pointLight.intensity = knob01 * maxIntensity * share;

        // the level's own lights follow the light level too (not the knob)
        if (sceneLights != null)
        {
            for (int i = 0; i < sceneLights.Length; i++)
            {
                var l = sceneLights[i];
                if (l == null) continue;
                if (l.lightUnit == UnityEngine.Rendering.LightUnit.Ev100)
                {
                    // EV is already in stops; switch the light off at zero
                    l.enabled = sceneShare > 0f;
                    if (sceneShare > 0f) l.intensity = sceneLightBase[i] + Mathf.Log(sceneShare, 2f);
                }
                else
                {
                    l.intensity = sceneLightBase[i] * sceneShare;
                }
            }
        }
    }

    // ArduinoSerial runs first each frame (execution order -100), so its click is ready here.
    private bool EatClicked()
    {
        var esp = ArduinoSerial.Active;
        if (esp != null && esp.ClickedThisFrame) return true;
#if ENABLE_INPUT_SYSTEM
        return (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            || (Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame);
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Space);
#else
        return false;
#endif
    }

    // Eats the closest visible bleached coral within coralEatRange (measured to the edge of its collider).
    private void EatNearestCoral()
    {
        if (allPickups == null) return;
        Vector3 me = transform.position;
        OceanPickup best = null;
        float bestDist = coralEatRange;
        foreach (var p in allPickups)
        {
            if (p == null || p.kind != OceanPickup.Kind.BleachedCoral || !p.gameObject.activeInHierarchy) continue;
            var col = p.GetComponentInChildren<Collider>();
            Vector3 point = col != null ? col.ClosestPoint(me) : p.transform.position;
            float d = Vector3.Distance(me, point);
            if (d <= bestDist) { bestDist = d; best = p; }
        }
        if (best != null) Collect(best);
    }

    private void Collect(OceanPickup pickup)
    {
        if (pickup.kind == OceanPickup.Kind.Bacteria)
        {
            AbsorbBacteria(1f);
            FinishBacteria(pickup);
        }
        else
        {
            targetIntensity = Mathf.Max(targetIntensity - coralStep, 0f); // bleached coral: dimmer
            Debug.Log($"[Coral] ate {pickup.name} -> {Mathf.RoundToInt(targetIntensity / Mathf.Max(coralStep, 1f))} bites of light left");
        }

        for (int i = 0; i < allPickups.Length; i++)
            if (allPickups[i] == pickup) allPickups[i] = null;
        Destroy(pickup.gameObject);
    }

    // Bacteria: brighter. Called by SpeckAbsorber as specks are soaked up (share = 0-1 of one bacteria).
    public void AbsorbBacteria(float share)
    {
        BacteriaAbsorbed += share;
        targetIntensity = Mathf.Min(targetIntensity + bacteriaStep * share, maxIntensity);
    }

    // Called once when a bacteria is fully collected; the coral appears after the last one.
    public void FinishBacteria(OceanPickup pickup)
    {
        bacteriaCollected++;
        bacteriaLeft--;
        if (bacteriaLeft <= 0) SetCoralVisible(true);
    }

    // The knob (0-1). Called every frame by FirstPersonController (all levels), LevelFourAscent (Level 4)
    // and MaleAnglerfishAttraction (Level 2 fusion).
    public void SetHardwareBrightness01(float t)
    {
        knob01 = Mathf.Clamp01(t);
        ApplyLight();
    }

    // Kept so SpeckAbsorber still compiles (sounds removed).
    public void PlayTick() { }

    private void SetCoralVisible(bool visible)
    {
        foreach (var p in allPickups)
            if (p != null && p.kind == OceanPickup.Kind.BleachedCoral) p.gameObject.SetActive(visible);
    }
}
