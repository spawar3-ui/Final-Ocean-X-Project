using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Put this on a cube with a Box Collider (Is Trigger = ON) at the start of level 4.
/// When the player enters it:
///   1. STUMBLE   - the player lurches backward and the camera shakes.
///   2. FALL BACK - the camera tips up until the player is staring at the sky/surface.
///   3. FLOAT UP  - the player drifts up, slowly speeding up, then eases to a stop
///                  just under the water surface.
/// Player controls are switched off during the sequence.
/// Hook up "On Surfaced" to fade the screen, load a scene, show text, etc.
///
/// NEW: while floating up, eyelids (black bars from top and bottom) close, open slowly,
/// close again, open a little, then close for the last time and stay fully black.
/// </summary>
[RequireComponent(typeof(Collider))]
public class LevelFourAscent : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Found automatically from the player that enters the trigger if left empty.")]
    public FirstPersonController player;
    [Tooltip("The player's camera. Found automatically if left empty.")]
    public Transform cameraTransform;
    [Tooltip("Drag your HDRP Water Surface object here. Its Y position is the surface height.")]
    public Transform waterSurface;
    [Tooltip("Used only if no Water Surface object is assigned.")]
    public float fallbackWaterY = 0f;
    public string playerTag = "Player";

    [Header("1. Stumble")]
    public float stumbleTime = 0.9f;
    [Tooltip("How far the player is knocked backward.")]
    public float stumbleBackDistance = 1.5f;
    [Tooltip("Degrees the camera tips FORWARD at the start of the stumble.")]
    public float stumbleLurchAngle = 12f;
    [Tooltip("Max camera tilt (degrees) while stumbling.")]
    public float stumbleRoll = 8f;

    [Header("2. Fall Back")]
    public float fallTime = 1.8f;
    [Tooltip("Camera pitch when looking up. Negative = up in Unity. -80 is almost straight up.")]
    public float lookUpAngle = -80f;
    public float fallDriftBack = 1.0f;
    public float fallSink = 0.5f;

    [Header("3. Float Up")]
    public float startRiseSpeed = 0.4f;
    public float maxRiseSpeed = 3f;
    [Tooltip("How quickly the rise speeds up.")]
    public float riseAcceleration = 1f;
    [Tooltip("Gentle sideways drifting while rising.")]
    public float swayAmount = 0.3f;
    public float swaySpeed = 0.8f;
    [Tooltip("How far BELOW the surface the camera stops. Keep it positive so the camera stays underwater.")]
    public float stopBelowSurface = 0.4f;

    [Header("Death Blinks (eyelids)")]
    [Tooltip("Turn the eyelid blink / blackout effect on or off.")]
    public bool useDeathBlinks = true;
    [Tooltip("Seconds after the float-up starts before the first eye closes.")]
    public float blinkStartDelay = 1.0f;
    [Tooltip("Blink 1: how long the eyes take to shut.")]
    public float firstCloseTime = 0.9f;
    [Tooltip("Blink 1: how long the eyes stay shut (black).")]
    public float firstHoldClosed = 0.6f;
    [Tooltip("How long the eyes take to open slowly.")]
    public float slowOpenTime = 2.5f;
    [Tooltip("How long they stay open before closing again.")]
    public float openHold = 0.8f;
    [Tooltip("Blink 2: how long the eyes take to shut.")]
    public float secondCloseTime = 0.6f;
    [Tooltip("Blink 2: how long the eyes stay shut.")]
    public float secondHoldClosed = 0.7f;
    [Tooltip("The eyes open again but only partway (0 = shut, 1 = fully open). Weaker = dying.")]
    [Range(0f, 1f)] public float lastOpenAmount = 0.45f;
    public float lastOpenTime = 2f;
    public float lastOpenHold = 0.6f;
    [Tooltip("The final shut. After this the screen stays completely black.")]
    public float finalCloseTime = 2.2f;
    [Tooltip("Colour of the eyelids.")]
    public Color eyelidColor = Color.black;
    [Tooltip("How blurry/soft the edge of the eyelids is (fraction of screen height). 0 = sharp line.")]
    [Range(0f, 0.5f)] public float eyelidSoftness = 0.15f;

    [Header("Vision Fading (black vignette)")]
    [Tooltip("A black vignette closes in from the edges of the screen while floating up, as her vision fails.")]
    public bool useVisionVignette = true;
    [Tooltip("How much is darkened at the start (lower = barely visible edges).")]
    [Range(0.3f, 1.5f)] public float vignetteStart = 0.6f;
    [Tooltip("How far it has closed in by the final blink (higher = only a small circle left in the middle).")]
    [Range(0.8f, 3f)] public float vignetteEnd = 2.2f;
    [Tooltip("Seconds for the vignette to close in. 0 = match the whole eyelid blink sequence.")]
    public float vignetteDuration = 0f;
    [Tooltip("How much it gently throbs while closing in (0 = steady).")]
    [Range(0f, 0.3f)] public float vignettePulse = 0.08f;
    [Tooltip("Throbs per second.")]
    public float vignettePulseSpeed = 0.8f;
    public Color vignetteColor = Color.black;

    [Header("Dying Words (text while floating up)")]
    [Tooltip("Show these lines one at a time while she floats up and her eyes blink.")]
    public bool showDyingWords = true;
    [TextArea(1, 3)]
    public string[] dyingWords =
    {
        "The water grew warmer.",
        "Less oxygen. Less food. The cold dark she knew was shrinking.",
        "She rose, searching for the deep that used to hold her."
    };
    [Tooltip("Seconds to wait after the float-up starts before the first line.")]
    public float wordsStartDelay = 0.8f;
    [Tooltip("Seconds for all the lines together. 0 = spread them over the whole eyelid blink sequence.")]
    public float wordsTotalTime = 0f;
    [Tooltip("Seconds each line takes to fade in (and out).")]
    public float wordsFadeTime = 1.2f;
    public float wordsFontSize = 42f;
    [Tooltip("Height of the text on screen (0 = bottom, 1 = top).")]
    [Range(0f, 1f)] public float wordsHeight = 0.28f;

    [Header("After")]
    [Tooltip("Give the player their controls back once they reach the surface.")]
    public bool restoreControlAtEnd = false;
    public UnityEvent onSurfaced;
    [Tooltip("Invoked when the final shut finishes and the screen is fully black.")]
    public UnityEvent onBlackout;

    bool started;
    bool running;

    // used to keep the potentiometer light alive while the controller is off
    OceanLightController lightController;
    ArduinoSerial arduino;

    // eyelid overlay (built at runtime, no setup needed)
    RectTransform topLid;
    RectTransform bottomLid;
    GameObject overlayRoot;
    RawImage vignette;

    void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (started || !other.CompareTag(playerTag)) return;

        if (player == null)
            player = other.GetComponentInParent<FirstPersonController>();
        if (player == null)
        {
            Debug.LogWarning("LevelFourAscent: no FirstPersonController found on the player.");
            return;
        }

        started = true;
        StartCoroutine(Sequence());
    }

    /// <summary>Can also be called from another script or a UnityEvent.</summary>
    public void BeginAscent()
    {
        if (started || player == null) return;
        started = true;
        StartCoroutine(Sequence());
    }

    IEnumerator Sequence()
    {
        running = true;

        Transform p = player.transform;
        CharacterController cc = player.GetComponent<CharacterController>();

        Transform cam = cameraTransform != null ? cameraTransform
                      : player.cameraTransform != null ? player.cameraTransform
                      : (Camera.main != null ? Camera.main.transform : null);

        lightController = player.lightController;
        arduino = player.arduino;

        // take over: stop the swim controls and the controller's camera shake
        player.enabled = false;
        if (cc != null) cc.enabled = false;

        // direction "backward" is opposite to where the player was facing (kept flat)
        Vector3 flatForward = Vector3.ProjectOnPlane(p.forward, Vector3.up).normalized;
        if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
        Vector3 back = -flatForward;

        float startPitch = cam != null ? NormalizeAngle(cam.localEulerAngles.x) : 0f;

        // ---------- 1. STUMBLE ----------
        Vector3 stumbleStart = p.position;
        float stumbleEndPitch = startPitch;
        float t = 0f;
        while (t < stumbleTime)
        {
            float k = Mathf.Clamp01(t / stumbleTime);
            float ease = 1f - (1f - k) * (1f - k);

            p.position = stumbleStart + back * stumbleBackDistance * ease;

            if (cam != null)
            {
                // quick lurch forward, then the camera tips back; wobbling roll the whole time
                float lurch = Mathf.Sin(k * Mathf.PI) * stumbleLurchAngle;
                float roll = (Mathf.PerlinNoise(Time.time * 12f, 0.5f) - 0.5f) * 2f * stumbleRoll * (1f - k * 0.5f);
                stumbleEndPitch = startPitch + lurch;
                cam.localRotation = Quaternion.Euler(stumbleEndPitch, 0f, roll);
            }

            t += Time.deltaTime;
            yield return null;
        }

        // ---------- 2. FALL BACK (camera tips up) ----------
        Vector3 fallStart = p.position;
        float fallStartPitch = cam != null ? NormalizeAngle(cam.localEulerAngles.x) : 0f;
        t = 0f;
        while (t < fallTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / fallTime);

            p.position = fallStart + back * fallDriftBack * k + Vector3.down * fallSink * k;

            if (cam != null)
            {
                float pitch = Mathf.Lerp(fallStartPitch, lookUpAngle, k);
                float roll = Mathf.Sin(k * Mathf.PI) * stumbleRoll * 0.6f; // wobble that settles to level
                cam.localRotation = Quaternion.Euler(pitch, 0f, roll);
            }

            t += Time.deltaTime;
            yield return null;
        }

        if (cam != null)
            cam.localRotation = Quaternion.Euler(lookUpAngle, 0f, 0f);

        // ---------- 3. FLOAT UP ----------
        // the eyelid blinks run alongside the rise
        if (useDeathBlinks)
            StartCoroutine(DeathBlinks());
        if (useVisionVignette)
            StartCoroutine(VisionFade());
        if (showDyingWords && dyingWords != null && dyingWords.Length > 0)
            StartCoroutine(DyingWords());

        float surfaceY = waterSurface != null ? waterSurface.position.y : fallbackWaterY;
        float targetY = surfaceY - Mathf.Abs(stopBelowSurface);
        float riseSpeed = startRiseSpeed;
        float swayClock = 0f;

        while (true)
        {
            float currentY = cam != null ? cam.position.y : p.position.y;
            float remaining = targetY - currentY;
            if (remaining <= 0.02f) break;

            riseSpeed = Mathf.Min(maxRiseSpeed, riseSpeed + riseAcceleration * Time.deltaTime);
            // ease to a stop near the surface instead of hitting it at full speed
            float speed = Mathf.Min(riseSpeed, Mathf.Max(0.15f, remaining * 1.5f));

            swayClock += Time.deltaTime * swaySpeed;
            Vector3 sway = p.right * Mathf.Sin(swayClock) * swayAmount;

            Vector3 move = Vector3.up * speed + sway;
            // never overshoot the target height in a single frame
            float stepUp = Mathf.Min(move.y * Time.deltaTime, remaining);
            p.position += new Vector3(move.x * Time.deltaTime, stepUp, move.z * Time.deltaTime);

            yield return null;
        }

        running = false;
        onSurfaced?.Invoke();

        if (restoreControlAtEnd)
        {
            if (cc != null) cc.enabled = true;
            player.enabled = true;
        }
    }

    // ---------- DEATH BLINKS ----------
    // 0 = eyes fully open, 1 = eyes fully shut.
    IEnumerator DeathBlinks()
    {
        BuildEyelids();
        SetClosure(0f);

        yield return new WaitForSeconds(blinkStartDelay);

        // shut
        yield return MoveLids(0f, 1f, firstCloseTime);
        yield return new WaitForSeconds(firstHoldClosed);

        // open slowly
        yield return MoveLids(1f, 0f, slowOpenTime);
        yield return new WaitForSeconds(openHold);

        // shut again
        yield return MoveLids(0f, 1f, secondCloseTime);
        yield return new WaitForSeconds(secondHoldClosed);

        // open a little, weaker this time
        float openClosure = 1f - lastOpenAmount;
        yield return MoveLids(1f, openClosure, lastOpenTime);
        yield return new WaitForSeconds(lastOpenHold);

        // final shut, stays black
        yield return MoveLids(openClosure, 1f, finalCloseTime);
        SetClosure(1f);
        onBlackout?.Invoke();
    }

    // ---------- VISION FADING ----------
    // A black vignette closes in from the edges over the whole float-up, throbbing gently.
    IEnumerator VisionFade()
    {
        BuildEyelids();
        if (vignette == null) yield break;

        float duration = vignetteDuration > 0f ? vignetteDuration : BlinkSequenceLength();
        float t = 0f;
        while (true)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.1f, duration)));
            // the throb gets a little stronger as she weakens
            float pulse = Mathf.Sin(t * vignettePulseSpeed * Mathf.PI * 2f) * vignettePulse * (0.3f + 0.7f * k);
            SetVignette(Mathf.Lerp(vignetteStart, vignetteEnd, k) + pulse, Mathf.Clamp01(t / 1.5f));
            yield return null;
        }
    }

    // ---------- DYING WORDS ----------
    // The lines fade in and out one after another, spread over the float-up.
    GameObject wordsRoot;

    IEnumerator DyingWords()
    {
        TMPro.TextMeshProUGUI label = BuildWords();
        if (label == null) yield break;
        CanvasGroup group = label.GetComponent<CanvasGroup>();

        yield return new WaitForSeconds(wordsStartDelay);

        float total = wordsTotalTime > 0f ? wordsTotalTime : Mathf.Max(3f, BlinkSequenceLength() - wordsStartDelay - 0.5f);
        float perLine = total / dyingWords.Length;
        float fade = Mathf.Min(wordsFadeTime, perLine * 0.3f);
        float hold = Mathf.Max(0.3f, perLine - fade * 2f - 0.3f);

        foreach (string line in dyingWords)
        {
            label.text = line;
            yield return FadeGroup(group, 0f, 1f, fade);
            yield return new WaitForSeconds(hold);
            yield return FadeGroup(group, 1f, 0f, fade);
            yield return new WaitForSeconds(0.3f);
        }
    }

    IEnumerator FadeGroup(CanvasGroup g, float from, float to, float time)
    {
        float t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            g.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / Mathf.Max(0.01f, time)));
            yield return null;
        }
        g.alpha = to;
    }

    /// <summary>A text on its own canvas above the eyelids, styled as glowing blue letters.</summary>
    TMPro.TextMeshProUGUI BuildWords()
    {
        if (wordsRoot != null) Destroy(wordsRoot);
        wordsRoot = new GameObject("DyingWords");
        Canvas canvas = wordsRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000; // above the eyelids, so it's readable even with her eyes closed
        CanvasScaler scaler = wordsRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        GameObject go = new GameObject("Line");
        go.transform.SetParent(wordsRoot.transform, false);
        TMPro.TextMeshProUGUI label = go.AddComponent<TMPro.TextMeshProUGUI>();
        if (label.font == null && TMPro.TMP_Settings.defaultFontAsset != null) label.font = TMPro.TMP_Settings.defaultFontAsset;
        if (label.font == null)
        {
            Debug.LogWarning("LevelFourAscent: no TextMeshPro font found for the dying words.", this);
            Destroy(wordsRoot);
            return null;
        }
        label.fontSize = wordsFontSize;
        label.alignment = TMPro.TextAlignmentOptions.Center;
        label.textWrappingMode = TMPro.TextWrappingModes.Normal;
        label.raycastTarget = false;
        label.text = "";

        RectTransform rt = label.rectTransform;
        rt.anchorMin = new Vector2(0.12f, wordsHeight - 0.08f);
        rt.anchorMax = new Vector2(0.88f, wordsHeight + 0.08f);
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        // Same glowing blue letters as the Level 2 instructions. It also adds the CanvasGroup used for fading.
        GlowingUIText glow = go.AddComponent<GlowingUIText>();
        glow.hiddenAtStart = true;
        CanvasGroup g = go.GetComponent<CanvasGroup>();
        if (g == null) g = go.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        return label;
    }

    float BlinkSequenceLength()
    {
        return blinkStartDelay + firstCloseTime + firstHoldClosed + slowOpenTime + openHold
             + secondCloseTime + secondHoldClosed + lastOpenTime + lastOpenHold + finalCloseTime;
    }

    /// <summary>size: how far the dark has closed in (bigger = smaller clear circle). fadeIn: 0-1 overall opacity.</summary>
    void SetVignette(float size, float fadeIn)
    {
        if (vignette == null) return;
        // Zooming the texture's UVs out shows more of its dark outer edge (it clamps to solid black).
        size = Mathf.Max(0.1f, size);
        vignette.uvRect = new Rect(0.5f - size * 0.5f, 0.5f - size * 0.5f, size, size);
        Color c = vignetteColor;
        c.a = fadeIn;
        vignette.color = c;
    }

    RawImage CreateVignette(Transform parent)
    {
        GameObject go = new GameObject("VisionVignette");
        go.transform.SetParent(parent, false);
        RawImage img = go.AddComponent<RawImage>();
        img.raycastTarget = false;

        // Clear in the middle, soft fade, solid at the edges. Clamped, so zooming out = more black.
        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f;
                float v = (y + 0.5f) / size - 0.5f;
                float d = Mathf.Sqrt(u * u + v * v);          // 0 centre, 0.5 edge
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.48f, d));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        // make the very border fully solid so clamping gives pure black beyond it
        for (int i = 0; i < size; i++)
        {
            tex.SetPixel(i, 0, Color.white); tex.SetPixel(i, size - 1, Color.white);
            tex.SetPixel(0, i, Color.white); tex.SetPixel(size - 1, i, Color.white);
        }
        tex.Apply();
        img.texture = tex;

        RectTransform rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return img;
    }

    IEnumerator MoveLids(float from, float to, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            SetClosure(Mathf.Lerp(from, to, k));
            t += Time.deltaTime;
            yield return null;
        }
        SetClosure(to);
    }

    void SetClosure(float c)
    {
        if (topLid == null || bottomLid == null) return;
        // Each lid is one fixed-size sprite: solid black with a soft (feathered) edge on its inner side.
        // It slides in from off-screen; at c = 1 the solid parts meet exactly in the middle.
        c = Mathf.Clamp01(c);
        float h = 0.5f + eyelidSoftness;       // lid height as a fraction of the screen
        float travel = c * h;

        topLid.anchorMin = new Vector2(0f, 1f - travel);
        topLid.anchorMax = new Vector2(1f, 1f - travel + h);
        bottomLid.anchorMin = new Vector2(0f, travel - h);
        bottomLid.anchorMax = new Vector2(1f, travel);
        topLid.offsetMin = topLid.offsetMax = Vector2.zero;
        bottomLid.offsetMin = bottomLid.offsetMax = Vector2.zero;
    }

    void BuildEyelids()
    {
        if (overlayRoot != null) return;

        overlayRoot = new GameObject("DeathBlinkOverlay");
        Canvas canvas = overlayRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 999; // above everything else
        overlayRoot.AddComponent<CanvasScaler>();

        // the vignette goes first so the eyelids close over it
        if (useVisionVignette)
        {
            vignette = CreateVignette(overlayRoot.transform);
            SetVignette(vignetteStart, 0f);
        }

        topLid = CreateLid("TopLid", overlayRoot.transform, true);
        bottomLid = CreateLid("BottomLid", overlayRoot.transform, false);
        SetClosure(0f); // eyes open (lids off screen) until the blinks start
    }

    RectTransform CreateLid(string lidName, Transform parent, bool isTop)
    {
        GameObject go = new GameObject(lidName);
        go.transform.SetParent(parent, false);
        Image img = go.AddComponent<Image>();
        img.sprite = MakeSoftEdgeSprite(isTop);
        img.type = Image.Type.Simple;
        img.color = eyelidColor;
        img.raycastTarget = false;
        return go.GetComponent<RectTransform>();
    }

    // 1-pixel-wide vertical gradient: solid on the outer side, fading to transparent at the inner edge.
    Sprite MakeSoftEdgeSprite(bool isTop)
    {
        const int height = 256;
        float h = 0.5f + eyelidSoftness;
        float featherFraction = eyelidSoftness / h;   // portion of the lid that is the soft edge

        Texture2D tex = new Texture2D(1, height, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        for (int y = 0; y < height; y++)
        {
            // d = 0 at the inner (soft) edge, 1 at the outer edge
            float d = isTop ? y / (height - 1f) : 1f - y / (height - 1f);
            float a = featherFraction <= 0.0001f ? 1f : Mathf.SmoothStep(0f, 1f, d / featherFraction);
            tex.SetPixel(0, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();

        return Sprite.Create(tex, new Rect(0, 0, 1, height), new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>Removes the black overlay (e.g. when restarting the level).</summary>
    public void ClearBlackout()
    {
        if (overlayRoot != null) Destroy(overlayRoot);
        overlayRoot = null;
        if (wordsRoot != null) Destroy(wordsRoot);
        wordsRoot = null;
        topLid = bottomLid = null;
        vignette = null;
    }

    // The player's controller normally sets the light from the potentiometer. It is switched off
    // during the sequence, so do the same here so the light doesn't freeze.
    void LateUpdate()
    {
        if (!running || lightController == null || arduino == null) return;
        if (arduino.IsConnected)
            lightController.SetHardwareBrightness01(arduino.Brightness01);
    }

    static float NormalizeAngle(float a)
    {
        return a > 180f ? a - 360f : a;
    }
}
