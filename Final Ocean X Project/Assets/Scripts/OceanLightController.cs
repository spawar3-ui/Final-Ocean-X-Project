using UnityEngine;

// Put this on the Player (First Person Controller).
// Point light in CANDELA:
//   - the knob (potentiometer) controls the light in EVERY level, like before
//   - in levels with bacteria/coral, the bacteria/coral light is added on top of the knob:
//       each bacteria collected -> brighter (bacteriaStep)
//       each bleached coral eaten -> dimmer (coralStep)
//   - the bacteria/coral light is remembered between levels (Level 1 bacteria -> Level 3 coral)
//   - levels with no bacteria/coral (Level 2, Level 4) are knob-only, so the knob keeps its full range
// Bleached coral stays hidden until every bacteria in that level is collected
// (Level 3 has no bacteria, so its coral shows right away).
public class OceanLightController : MonoBehaviour
{
    [Header("Point light (candela)")]
    public Light pointLight;
    public Color lightColor = new Color(0.3f, 0.9f, 0.9f); // light blue-teal
    public float bacteriaStep = 2000f;  // candela added per bacteria
    public float coralStep = 2000f;     // candela removed per bleached coral
    public float maxIntensity = 20000f; // candela at full brightness
    public float easeSpeed = 12000f;    // candela per second the light moves toward its target

    [Header("Pickup")]
    public float pickupCheckRadius = 1f;

    private float targetIntensity;      // bacteria/coral light we're easing toward
    private float currentIntensity;     // bacteria/coral light right now
    private float knobIntensity;        // potentiometer part
    private static float savedBonus;    // bacteria/coral light, remembered between levels
    private bool levelHasPickups;       // true in levels with bacteria or bleached coral
    private int bacteriaLeft;
    private int bacteriaCollected;
    private OceanPickup[] allPickups;

    /// <summary>The bacteria/coral light only (0-1), e.g. for the ESP32's RGB LED. 0 in knob-only levels.</summary>
    public float GameBonus01 => levelHasPickups ? Mathf.Clamp01(currentIntensity / maxIntensity) : 0f;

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

        // The bacteria level is the start, so it starts dark.
        // Later levels carry on from the brightness you left with.
        if (bacteriaLeft > 0) savedBonus = 0f;
        targetIntensity = currentIntensity = savedBonus;
        ApplyLight();

        // Coral only appears once the bacteria are gone.
        SetCoralVisible(bacteriaLeft <= 0);
    }

    void Update()
    {
        // walking into bacteria / bleached coral collects it
        // (speck clouds are soaked up gradually by their SpeckAbsorber instead)
        Collider[] nearby = Physics.OverlapSphere(transform.position, pickupCheckRadius);
        foreach (var col in nearby)
        {
            var pickup = col.GetComponentInParent<OceanPickup>();
            if (pickup != null && pickup.GetComponent<SpeckAbsorber>() == null) Collect(pickup);
        }

        currentIntensity = Mathf.MoveTowards(currentIntensity, targetIntensity, easeSpeed * Time.deltaTime);
        savedBonus = targetIntensity;
        ApplyLight();
    }

    // light = knob + bacteria/coral light (only in levels that have bacteria/coral), capped at max
    private void ApplyLight()
    {
        if (pointLight == null) return;
        float bonus = levelHasPickups ? currentIntensity : 0f;
        pointLight.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
        pointLight.intensity = Mathf.Min(knobIntensity + bonus, maxIntensity);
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

    // The knob. Called every frame by FirstPersonController (all levels), LevelFourAscent (Level 4)
    // and MaleAnglerfishAttraction (Level 2 fusion). Works exactly like before.
    public void SetHardwareBrightness01(float t)
    {
        knobIntensity = Mathf.Clamp01(t) * maxIntensity;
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
