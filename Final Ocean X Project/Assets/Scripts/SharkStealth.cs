using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/*
SHARK STEALTH - move slowly past the sharks, or they'll notice you.

Like prey in the deep sea, the player has to creep past the circling sharks.
Sharks sense movement in the water, so swimming too fast near them is dangerous:

  - The joystick is on/off, so what counts is the player's AVERAGE speed over the last few seconds.
    Swim in short bursts and pause in between ("swim, freeze, swim") and you stay safe.
    Hold the stick the whole time and the sharks notice.
  - Inside the danger zone, an average faster than "Safe Speed" fills a warning.
    A red vignette pulses at the edges of the screen - stronger and faster as it fills.
    Slow down and it calms and fades.
  - If the warning fills up, a shark breaks out of the circle and rams the player.
    Hits 1 and 2: knock-back and camera shake. Hit 3: a hard hit, the blood overlay
    splashes, and the level restarts.
  - The sharks react as the warning builds: they slow down, turn their heads toward the player,
    and the nearest one drifts closer. When the player pauses, they relax and keep circling.
  - Creep slowly and the sharks never strike - reach the scene change trigger to escape.

SETUP
1. Add this to the "Shark Spiral" object (or any object) in Level 3.
2. "Shark Spiral" is found automatically. Select the object to see the danger zone (red sphere).
3. Drag your blood overlay into "Blood Overlay" - a prefab, or one already in the scene.
*/
public class SharkStealth : MonoBehaviour
{
    [Header("Sharks")]
    [Tooltip("The circling sharks. Found automatically if left empty.")]
    public SharkSpiral sharkSpiral;
    [Tooltip("Centre of the danger zone. Leave empty to use the shark spiral's centre.")]
    public Transform zoneCentre;
    [Tooltip("How far from the centre the sharks can sense the player.")]
    public float dangerRadius = 15f;

    [Header("Moving Too Fast")]
    [Tooltip("Average speed (m/s) the sharks tolerate. 0 = half the player's swim speed, so swimming about half the time is safe.")]
    public float safeSpeed = 0f;
    [Tooltip("Seconds the speed is averaged over. Longer = the player can swim longer bursts, but must pause longer too.")]
    public float averageOver = 3f;
    [Tooltip("Seconds of fast swimming before the warning is full (less if they swim even faster).")]
    public float secondsToFill = 3f;
    [Tooltip("How quickly the warning calms down when the player slows down (per second, 0-1).")]
    public float calmRate = 0.25f;

    [Header("Shark Attack")]
    [Tooltip("How many hits kill the player.")]
    [Range(1, 5)] public int hitsToDie = 3;
    [Tooltip("How fast a shark lunges at the player (m/s).")]
    public float lungeSpeed = 14f;
    [Tooltip("Shark this close to the player = a hit.")]
    public float hitDistance = 2.5f;
    public float knockForce = 8f;
    public float knockUp = 1.5f;
    [Range(0f, 1f)] public float shake = 0.6f;
    [Tooltip("Knock and shake for the last, deadly hit.")]
    public float finalKnockForce = 14f;
    [Range(0f, 1f)] public float finalShake = 1f;
    [Tooltip("After a hit, the warning drops to this (0-1), giving the player a chance to slow down.")]
    [Range(0f, 1f)] public float warningAfterHit = 0.4f;

    [Header("Sharks Reacting")]
    [Tooltip("Sharks visibly notice the player as the warning builds.")]
    public bool sharksReact = true;
    [Tooltip("How slow they circle at full warning (0.35 = 35% of normal speed), like they're stalking.")]
    [Range(0.05f, 1f)] public float slowDownTo = 0.35f;
    [Tooltip("How much they turn their heads toward the player at full warning (0-1).")]
    [Range(0f, 1f)] public float maxLookAtPlayer = 0.8f;
    [Tooltip("How far (metres) the nearest shark drifts toward the player at full warning.")]
    public float driftCloser = 4f;

    [Header("Going Easy After Dying")]
    [Tooltip("After the level has restarted this many times from shark deaths, the sharks are switched off " +
             "so the player can reach the next level. 0 = never.")]
    public int turnOffSharksAfterRestarts = 3;

    // Counted across restarts of this level (static survives the scene reload).
    static int restartsFromDeath;
    static bool restartingFromDeath;

    // Fresh every time Play is pressed in the editor.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCounts() { restartsFromDeath = 0; restartingFromDeath = false; }

    [Header("Death")]
    [Tooltip("Your blood overlay UI: a prefab, or one already in the scene (e.g. 'New blood').")]
    public GameObject bloodOverlay;
    [Tooltip("Seconds between the final hit and the fade-out.")]
    public float deathDelay = 1.8f;
    [Tooltip("Seconds for the fade to black before the level restarts.")]
    public float fadeTime = 1.2f;

    [Header("Warning Vignette")]
    public Color vignetteColor = new Color(0.85f, 0.05f, 0.05f);
    [Tooltip("How strong the red gets at full warning (0-1).")]
    [Range(0f, 1f)] public float maxVignette = 0.85f;
    [Tooltip("Pulses per second at low and at full warning.")]
    public Vector2 pulseSpeed = new Vector2(0.8f, 2.5f);

    [Header("Sounds (optional)")]
    public AudioClip hitSound;
    public AudioClip deathSound;
    [Range(0f, 1f)] public float volume = 0.9f;

    [Header("Live values (read-only)")]
    [SerializeField] bool inDangerZone;
    [SerializeField] float playerSpeed;
    [SerializeField] float averageSpeed;
    [SerializeField, Range(0f, 1f)] float warning;
    [SerializeField] int hits;

    FirstPersonController player;
    Transform playerT;
    Vector3 lastPos;
    float ignoreSpeedUntil;
    bool attacking, dead;
    AudioSource audioSource;

    // Speed history for the average (sampled 20 times a second).
    const float SampleRate = 20f;
    readonly Queue<float> speedSamples = new Queue<float>();
    float sampleSum, sampleTimer;

    RawImage vignette;
    float pulseClock;
    float alert; // smoothed warning, drives how the sharks react

    void Start()
    {
        // Entering the level normally (not by dying) starts the count again.
        if (!restartingFromDeath) restartsFromDeath = 0;
        restartingFromDeath = false;

        if (sharkSpiral == null) sharkSpiral = GetComponent<SharkSpiral>();
        if (sharkSpiral == null) sharkSpiral = FindAnyObjectByType<SharkSpiral>();
        player = FindAnyObjectByType<FirstPersonController>();
        playerT = player != null ? player.transform : null;
        if (playerT != null) lastPos = playerT.position;
        if (safeSpeed <= 0f) safeSpeed = player != null ? player.swimSpeed * 0.5f : 0.75f;

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        BuildVignette();

        // Died too many times: switch the sharks off so the player can get through.
        if (turnOffSharksAfterRestarts > 0 && restartsFromDeath >= turnOffSharksAfterRestarts)
        {
            Debug.Log($"SharkStealth: {restartsFromDeath} restarts from shark deaths - turning the sharks off.", this);
            if (sharkSpiral != null) sharkSpiral.gameObject.SetActive(false);
            enabled = false;
            if (vignette != null) vignette.gameObject.SetActive(false);
        }
    }

    Vector3 Centre
    {
        get
        {
            if (zoneCentre != null) return zoneCentre.position;
            if (sharkSpiral != null)
                return sharkSpiral.center != null ? sharkSpiral.center.position : sharkSpiral.transform.position;
            return transform.position;
        }
    }

    void Update()
    {
        if (playerT == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // How fast is the player swimming? (Ignored briefly after a hit, so the knock-back doesn't count.)
        float raw = (playerT.position - lastPos).magnitude / dt;
        lastPos = playerT.position;
        playerSpeed = Mathf.Lerp(playerSpeed, raw, 1f - Mathf.Exp(-8f * dt));
        bool countSpeed = Time.time >= ignoreSpeedUntil;
        RecordSpeed(countSpeed ? playerSpeed : 0f, dt);

        inDangerZone = Vector3.Distance(playerT.position, Centre) <= dangerRadius;

        if (!dead && !attacking)
        {
            if (inDangerZone && averageSpeed > safeSpeed)
            {
                // The further over the limit, the quicker it fills.
                float over = averageSpeed / Mathf.Max(0.01f, safeSpeed);
                warning += over / Mathf.Max(0.1f, secondsToFill) * dt;
            }
            else
            {
                warning -= calmRate * dt;
            }
            warning = Mathf.Clamp01(warning);

            if (warning >= 1f) StartCoroutine(Attack());
        }

        UpdateVignette(dt);
        UpdateSharkReaction(dt);
    }

    /// <summary>Sharks slow down, look at the player and the nearest one edges closer as the warning builds.</summary>
    void UpdateSharkReaction(float dt)
    {
        if (sharkSpiral == null) return;
        if (!sharksReact)
        {
            sharkSpiral.SpeedMultiplier = 1f;
            sharkSpiral.LookWeight = 0f;
            sharkSpiral.DriftAmount = 0f;
            return;
        }

        // Ease toward the warning so their reaction is smooth, not twitchy.
        alert = Mathf.MoveTowards(alert, dead ? 1f : warning, dt * 1.2f);

        // Pick the shark that drifts closer when they first notice, and keep it until they relax.
        if (alert > 0.05f && sharkSpiral.DriftShark == null) sharkSpiral.DriftShark = NearestShark();
        if (alert <= 0.01f) sharkSpiral.DriftShark = null;

        sharkSpiral.LookTarget = playerT;
        sharkSpiral.SpeedMultiplier = Mathf.Lerp(1f, slowDownTo, alert);
        sharkSpiral.LookWeight = maxLookAtPlayer * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.8f, alert));
        sharkSpiral.DriftAmount = driftCloser * Mathf.SmoothStep(0f, 1f, alert);
    }

    /// <summary>Keeps the average speed over the last "Average Over" seconds.</summary>
    void RecordSpeed(float speed, float dt)
    {
        sampleTimer += dt;
        int maxSamples = Mathf.Max(1, Mathf.RoundToInt(averageOver * SampleRate));
        while (sampleTimer >= 1f / SampleRate)
        {
            sampleTimer -= 1f / SampleRate;
            speedSamples.Enqueue(speed);
            sampleSum += speed;
            while (speedSamples.Count > maxSamples) sampleSum -= speedSamples.Dequeue();
        }
        averageSpeed = speedSamples.Count > 0 ? Mathf.Max(0f, sampleSum / speedSamples.Count) : 0f;
    }

    // ---------- Attack ----------

    IEnumerator Attack()
    {
        attacking = true;
        Transform shark = NearestShark();

        if (shark == null)
        {
            // No shark to send: just apply the hit.
            Hit(null);
            attacking = false;
            yield break;
        }

        sharkSpiral.Hold(shark, true);
        float yaw = sharkSpiral.modelYawOffset;

        // Lunge straight at the player.
        float timeout = 6f;
        while (timeout > 0f && shark != null)
        {
            timeout -= Time.deltaTime;
            Vector3 target = playerT.position;
            Vector3 to = target - shark.position;
            if (to.magnitude <= hitDistance) break;

            shark.position = Vector3.MoveTowards(shark.position, target, lungeSpeed * Time.deltaTime);
            Quaternion look = Quaternion.LookRotation(to) * Quaternion.Euler(0f, yaw, 0f);
            shark.rotation = Quaternion.Slerp(shark.rotation, look, Time.deltaTime * 8f);
            yield return null;
        }

        Hit(shark);

        // Swim back into the circle smoothly (unless the player died).
        float back = 0f;
        while (shark != null && back < 1.5f)
        {
            back += Time.deltaTime;
            if (sharkSpiral.TryGetOrbitPose(shark, out Vector3 pos, out Quaternion rot))
            {
                float k = Mathf.SmoothStep(0f, 1f, back / 1.5f);
                shark.position = Vector3.Lerp(shark.position, pos, k);
                shark.rotation = Quaternion.Slerp(shark.rotation, rot, k);
            }
            yield return null;
        }
        if (shark != null) sharkSpiral.Hold(shark, false);

        attacking = false;
    }

    Transform NearestShark()
    {
        if (sharkSpiral == null) return null;
        Transform best = null;
        float bestSqr = float.MaxValue;
        foreach (Transform s in sharkSpiral.SharkTransforms)
        {
            float d = (s.position - playerT.position).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; best = s; }
        }
        return best;
    }

    void Hit(Transform shark)
    {
        if (dead) return;
        hits++;
        bool final = hits >= hitsToDie;

        Vector3 dir = shark != null ? (playerT.position - shark.position) : -playerT.forward;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) dir = -playerT.forward;
        dir.Normalize();

        float force = final ? finalKnockForce : knockForce;
        player.Knock(dir * force + Vector3.up * knockUp, final ? finalShake : shake);
        ignoreSpeedUntil = Time.time + 1.5f;

        if (final)
        {
            Play(deathSound != null ? deathSound : hitSound);
            StartCoroutine(Die());
        }
        else
        {
            Play(hitSound);
            warning = warningAfterHit;
        }
    }

    IEnumerator Die()
    {
        dead = true;
        warning = 1f;
        ShowBlood();

        yield return new WaitForSeconds(deathDelay);

        restartsFromDeath++;
        restartingFromDeath = true;

        // Fade to black and reload this level (uses the same fade as the scene change triggers).
        SceneTransitioner.GoToScene(SceneManager.GetActiveScene().name, SceneTransitionType.FadeBlack, fadeTime);
    }

    void ShowBlood()
    {
        if (bloodOverlay == null) return;

        GameObject overlay = bloodOverlay;
        if (!bloodOverlay.scene.IsValid())
        {
            // It's a prefab: put it on its own canvas, on top of everything.
            Canvas parent = null;
            if (bloodOverlay.GetComponentInChildren<Canvas>(true) == null)
            {
                GameObject c = new GameObject("Blood Overlay Canvas");
                parent = c.AddComponent<Canvas>();
                parent.renderMode = RenderMode.ScreenSpaceOverlay;
                parent.sortingOrder = 90;
                c.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            }
            overlay = Instantiate(bloodOverlay, parent != null ? parent.transform : null);
            if (overlay.transform is RectTransform rt && parent != null)
            {
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
            }
        }
        overlay.SetActive(true);

        BloodScreenFlash flash = overlay.GetComponentInChildren<BloodScreenFlash>(true);
        if (flash != null)
        {
            flash.fadeDuration = 0f; // stay on screen until the level restarts
            flash.Show();
        }
        else
        {
            foreach (Graphic g in overlay.GetComponentsInChildren<Graphic>(true))
            {
                Color col = g.color; col.a = 1f; g.color = col;
            }
        }
    }

    void Play(AudioClip clip)
    {
        if (clip != null) audioSource.PlayOneShot(clip, volume);
    }

    // ---------- Red warning vignette ----------

    void BuildVignette()
    {
        GameObject c = new GameObject("Shark Warning Vignette");
        c.transform.SetParent(transform, false);
        Canvas canvas = c.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;

        GameObject img = new GameObject("Vignette");
        img.transform.SetParent(c.transform, false);
        vignette = img.AddComponent<RawImage>();
        vignette.texture = MakeVignetteTexture(256);
        vignette.raycastTarget = false;
        vignette.color = new Color(vignetteColor.r, vignetteColor.g, vignetteColor.b, 0f);

        RectTransform rt = vignette.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    /// <summary>White at the edges, clear in the middle; the RawImage colour tints it red.</summary>
    static Texture2D MakeVignetteTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v) / 1.41421f;   // 0 centre, 1 corner
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d));
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    void UpdateVignette(float dt)
    {
        if (vignette == null) return;

        float speed = Mathf.Lerp(pulseSpeed.x, pulseSpeed.y, warning);
        pulseClock += dt * speed * Mathf.PI * 2f;
        float pulse = dead ? 1f : 0.65f + 0.35f * Mathf.Sin(pulseClock);

        float alpha = maxVignette * warning * pulse;
        vignette.color = new Color(vignetteColor.r, vignetteColor.g, vignetteColor.b, alpha);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.5f);
        Vector3 c = zoneCentre != null ? zoneCentre.position
            : (sharkSpiral != null && sharkSpiral.center != null ? sharkSpiral.center.position
            : (sharkSpiral != null ? sharkSpiral.transform.position : transform.position));
        Gizmos.DrawWireSphere(c, dangerRadius);
    }
}
