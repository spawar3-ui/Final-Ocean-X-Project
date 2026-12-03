using System.Collections;
using TMPro;
using UnityEngine;

/*
GLOWING UI TEXT - makes a TextMeshPro text look like glowing letters, and can fade it in and out.

  - Look: bright pale letters with a soft coloured glow around them that gently pulses.
  - StartLoop(): the text keeps fading in, staying, fading out, pausing... until StopAndHide().
  - StopAndHide(): fades out and stays hidden.

Put it on a TextMeshPro - Text (UI) object. MaleAnglerfishAttraction adds it automatically
to its instruction text, so in Level 2 there's nothing to set up.
*/
[RequireComponent(typeof(TMP_Text))]
public class GlowingUIText : MonoBehaviour
{
    [Header("Glow Look")]
    [Tooltip("Colour of the letters themselves.")]
    public Color letterColor = new Color(0.8f, 0.93f, 1f);
    [Tooltip("Colour of the glow around the letters.")]
    public Color glowColor = new Color(0.15f, 0.5f, 1f, 1f);
    [Tooltip("How far the glow spreads around the letters (0-1).")]
    [Range(0f, 1f)] public float glowSize = 0.6f;
    [Tooltip("How strong the glow is (0-1).")]
    [Range(0f, 1f)] public float glowStrength = 0.8f;
    [Tooltip("How much the glow gently pulses (0 = steady).")]
    [Range(0f, 1f)] public float glowPulse = 0.35f;
    public float glowPulseSpeed = 1.2f;

    [Header("Coming And Going")]
    public float fadeInTime = 1f;
    public float stayTime = 3f;
    public float fadeOutTime = 1f;
    [Tooltip("Seconds hidden before it comes back.")]
    public float hiddenTime = 1.5f;
    [Tooltip("Hide it when the level starts (it appears when StartLoop is called).")]
    public bool hiddenAtStart = true;

    TMP_Text text;
    CanvasGroup group;
    Material mat;
    bool useGlow;
    Coroutine routine;

    void Awake()
    {
        text = GetComponent<TMP_Text>();
        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        if (hiddenAtStart) group.alpha = 0f;
        ApplyLook();
    }

    /// <summary>Glowing letters: uses the font's Glow if the shader has it, otherwise a soft blurred underlay.</summary>
    void ApplyLook()
    {
        text.color = letterColor;
        text.extraPadding = true;      // room around the letters so the glow isn't cut off
        mat = text.fontMaterial;       // a copy for this text only

        useGlow = mat.HasProperty("_GlowColor");
        if (useGlow)
        {
            mat.EnableKeyword("GLOW_ON");
            mat.SetColor("_GlowColor", glowColor);
            mat.SetFloat("_GlowOffset", 0f);
            mat.SetFloat("_GlowInner", 0.05f);
            mat.SetFloat("_GlowOuter", glowSize);
        }
        else if (mat.HasProperty("_UnderlayColor"))
        {
            mat.EnableKeyword("UNDERLAY_ON");
            mat.SetColor("_UnderlayColor", glowColor);
            mat.SetFloat("_UnderlayOffsetX", 0f);
            mat.SetFloat("_UnderlayOffsetY", 0f);
            mat.SetFloat("_UnderlaySoftness", 1f);
            mat.SetFloat("_UnderlayDilate", glowSize);
        }

        // A thin bright-blue rim makes the letters read as lit from inside.
        if (mat.HasProperty("_OutlineWidth"))
        {
            mat.SetFloat("_OutlineWidth", 0.08f);
            mat.SetColor("_OutlineColor", Color.Lerp(glowColor, Color.white, 0.4f));
        }
        text.UpdateMeshPadding();
    }

    void Update()
    {
        if (mat == null) return;
        float pulse = 1f - glowPulse * (0.5f + 0.5f * Mathf.Sin(Time.time * glowPulseSpeed * Mathf.PI * 2f));
        if (useGlow) mat.SetFloat("_GlowPower", glowStrength * pulse);
        else if (mat.HasProperty("_UnderlayColor"))
        {
            Color c = glowColor; c.a = glowColor.a * glowStrength * pulse;
            mat.SetColor("_UnderlayColor", c);
        }
    }

    /// <summary>Keep fading in and out until StopAndHide() is called.</summary>
    public void StartLoop()
    {
        gameObject.SetActive(true);
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(Loop());
    }

    /// <summary>Fade out and stay hidden.</summary>
    public void StopAndHide()
    {
        if (!isActiveAndEnabled) return;
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(FadeTo(0f, fadeOutTime));
    }

    IEnumerator Loop()
    {
        while (true)
        {
            yield return FadeTo(1f, fadeInTime);
            yield return new WaitForSeconds(stayTime);
            yield return FadeTo(0f, fadeOutTime);
            yield return new WaitForSeconds(hiddenTime);
        }
    }

    IEnumerator FadeTo(float target, float time)
    {
        float start = group.alpha;
        float t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            group.alpha = Mathf.Lerp(start, target, Mathf.SmoothStep(0f, 1f, t / Mathf.Max(0.01f, time)));
            yield return null;
        }
        group.alpha = target;
    }
}
