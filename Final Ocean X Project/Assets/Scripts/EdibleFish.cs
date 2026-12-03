using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Put this on a fish (the FishSpawner adds it automatically).
/// Registers itself so the player can find it, wanders around inside an area,
/// gets drawn slowly toward the anglerfish's light (the Lure), and can be eaten.
/// </summary>
public class EdibleFish : MonoBehaviour
{
    // Every active fish, so PlayerEat can find the nearest one without colliders.
    public static readonly List<EdibleFish> All = new List<EdibleFish>();

    // The anglerfish's light. PlayerEat sets this automatically.
    public static Transform Lure;

    // Off by default (every fish in range comes to the light, as before).
    // FishFeedingRounds (Level 1) turns it on: then only fish it has "called" come.
    public static bool RequireCalling = false;

    [HideInInspector] public bool called; // set by FishFeedingRounds

    // Set by FishFeedingRounds: called fish swim to their own spot in front of the player
    // (SlotFrame = the camera, hoverOffset = where in front of it), at CallSpeed.
    public static Transform SlotFrame;
    public static float CallSpeed = 2f;
    [HideInInspector] public Vector3 hoverOffset;

    [Header("Wander")]
    public bool wander = true;
    public float speed = 1.5f;
    public float turnSpeed = 2f;
    [Tooltip("If your fish model swims sideways or backwards, adjust this (e.g. Y = 90 or -90).")]
    public Vector3 modelRotationOffset = Vector3.zero;

    [Header("Attracted To Light")]
    public bool attractedToLure = true;
    [Tooltip("Fish farther than this from the light ignore it.")]
    public float attractRange = 15f;
    [Tooltip("Slow, hypnotised approach speed.")]
    public float attractSpeed = 0.6f;
    [Tooltip("How close to the light the fish hover (keep this smaller than PlayerEat's Eat Range).")]
    public float hoverDistance = 1.2f;
    [Tooltip("Gentle drifting while hovering near the light.")]
    public float bobAmount = 0.15f;
    public float bobSpeed = 1.5f;

    [Header("Personal Space")]
    [Tooltip("Stops fish from swimming through each other.")]
    public bool avoidOtherFish = true;
    [Tooltip("Extra gap kept between two fish, on top of their body size.")]
    public float extraGap = 0.1f;
    [Tooltip("How fast a fish slides out of another fish's way.")]
    public float avoidSpeed = 3f;
    [Tooltip("Body size used for spacing. Leave at 0 to measure it from the fish model automatically.")]
    public float bodyRadius = 0f;

    [Header("Sound")]
    public AudioClip eatSound;
    [Range(0f, 1f)] public float eatVolume = 1f;

    [Header("Events")]
    public UnityEvent onEaten; // hook up particles, score, etc.

    Vector3 heading;      // the way the fish is swimming (always forward, never backwards)
    bool hasHeading;
    Vector3 areaCenter;
    Vector3 areaSize;
    Vector3 target;
    bool hasArea;
    float bobOffset;

    void OnEnable() { All.Add(this); bobOffset = Random.value * 10f; }

    void Start()
    {
        if (bodyRadius <= 0f) bodyRadius = MeasureBodyRadius();
        EnsureHeading();
    }

    /// <summary>Starts the heading from the way the model is facing (without its rotation offset).</summary>
    void EnsureHeading()
    {
        if (hasHeading) return;
        heading = (transform.rotation * Quaternion.Inverse(Quaternion.Euler(modelRotationOffset))) * Vector3.forward;
        if (heading.sqrMagnitude < 0.0001f) heading = Vector3.forward;
        heading.Normalize();
        hasHeading = true;
    }

    /// <summary>
    /// Turns the heading smoothly toward 'wanted' and swims FORWARD along it, so the fish curves
    /// around instead of sliding sideways or backwards. Slows down while turning sharply.
    /// </summary>
    void SwimToward(Vector3 wanted, float swimSpeed)
    {
        EnsureHeading();
        if (wanted.sqrMagnitude < 0.0001f) return;
        wanted.Normalize();

        heading = Vector3.Slerp(heading, wanted, turnSpeed * Time.deltaTime).normalized;

        // Facing far away from where it wants to go: slow right down while it turns.
        float facing = Vector3.Dot(heading, wanted);              // 1 = facing it, -1 = facing away
        float speedFactor = Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(-0.2f, 0.9f, facing));

        transform.position += heading * swimSpeed * speedFactor * Time.deltaTime;
        transform.rotation = Quaternion.LookRotation(heading) * Quaternion.Euler(modelRotationOffset);
    }

    /// <summary>Half the longest side of the fish model, so fish never touch.</summary>
    float MeasureBodyRadius()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 0.3f;

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        return Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
    }
    void OnDisable() { All.Remove(this); }

    /// <summary>Called by the spawner to tell the fish where it may swim.</summary>
    public void SetArea(Vector3 center, Vector3 size)
    {
        areaCenter = center;
        areaSize = size;
        hasArea = true;
        PickTarget();
    }

    void PickTarget()
    {
        EnsureHeading();
        // Prefer spots roughly ahead, so fish swim in gentle curves instead of U-turning all the time.
        for (int i = 0; i < 8; i++)
        {
            target = areaCenter + new Vector3(
                Random.Range(-areaSize.x, areaSize.x) * 0.5f,
                Random.Range(-areaSize.y, areaSize.y) * 0.5f,
                Random.Range(-areaSize.z, areaSize.z) * 0.5f);
            Vector3 to = target - transform.position;
            if (to.magnitude > 1.5f && Vector3.Dot(heading, to.normalized) > -0.1f) return;
        }
    }

    void Update()
    {
        bool movedToLure = false;
        if (attractedToLure && Lure != null)
        {
            float distToLure = Vector3.Distance(transform.position, Lure.position);
            // Normally: any fish in range comes. With calling on: only called fish come (from any distance).
            bool comes = RequireCalling ? called : distToLure <= attractRange;
            if (comes)
            {
                MoveTowardLure(distToLure);
                movedToLure = true;
            }
        }

        if (!movedToLure) Wander();

        if (avoidOtherFish) KeepApart();
    }

    /// <summary>
    /// Pushes this fish out of any other fish it overlaps, so they slide around
    /// each other instead of passing through. Each fish moves half the overlap,
    /// so together they separate fully.
    /// </summary>
    void KeepApart()
    {
        Vector3 pos = transform.position;
        Vector3 push = Vector3.zero;

        foreach (EdibleFish other in All)
        {
            if (other == this || other == null) continue;

            float otherRadius = other.bodyRadius > 0f ? other.bodyRadius : 0.3f;
            float minDist = bodyRadius + otherRadius + extraGap;
            Vector3 offset = pos - other.transform.position;
            float dist = offset.magnitude;
            if (dist >= minDist) continue;

            Vector3 dir = dist > 0.0001f ? offset / dist : Random.onUnitSphere;
            push += dir * (minDist - dist) * 0.5f;
        }

        if (push == Vector3.zero) return;

        // Limit how far it slides in one frame so it looks smooth, not jumpy.
        float maxStep = avoidSpeed * Time.deltaTime;
        transform.position += Vector3.ClampMagnitude(push, maxStep);
    }

    void MoveTowardLure(float distToLure)
    {
        if (RequireCalling && called && SlotFrame != null) { SwimToSlot(); return; }

        Vector3 toLure = Lure.position - transform.position;

        if (distToLure > hoverDistance)
        {
            // Swim forward toward the light, slowing as it gets close so it drifts in rather than rushing.
            float slow = Mathf.Clamp01((distToLure - hoverDistance) / 2f);
            float move = attractSpeed * Mathf.Lerp(0.3f, 1f, slow);
            SwimToward(toLure, move);
        }
        else
        {
            // Hover in front of the light, turning to face it, with a small bob.
            EnsureHeading();
            if (toLure.sqrMagnitude > 0.0001f)
                heading = Vector3.Slerp(heading, toLure.normalized, turnSpeed * Time.deltaTime).normalized;
            transform.rotation = Quaternion.LookRotation(heading) * Quaternion.Euler(modelRotationOffset);

            float bob = Mathf.Sin((Time.time + bobOffset) * bobSpeed) * bobAmount;
            transform.position += Vector3.up * bob * Time.deltaTime;
        }
    }

    /// <summary>
    /// A called fish rushes to its own spot in a row in front of the player (faster when the light is
    /// brighter), then hovers there facing the light, close enough to be eaten.
    /// </summary>
    void SwimToSlot()
    {
        Vector3 slot = SlotFrame.TransformPoint(hoverOffset);
        Vector3 toSlot = slot - transform.position;
        float dist = toSlot.magnitude;

        if (dist > 0.3f)
        {
            // Fast when far, easing in over the last couple of metres.
            float move = CallSpeed * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(dist / 2.5f));
            SwimToward(toSlot, move);
        }
        else
        {
            // Settle into the spot, facing the light, with a small bob.
            transform.position = Vector3.MoveTowards(transform.position, slot, CallSpeed * 0.3f * Time.deltaTime);
            EnsureHeading();
            Vector3 toLure = Lure.position - transform.position;
            if (toLure.sqrMagnitude > 0.0001f)
                heading = Vector3.Slerp(heading, toLure.normalized, turnSpeed * Time.deltaTime).normalized;
            transform.rotation = Quaternion.LookRotation(heading) * Quaternion.Euler(modelRotationOffset);
            float bob = Mathf.Sin((Time.time + bobOffset) * bobSpeed) * bobAmount;
            transform.position += Vector3.up * bob * Time.deltaTime;
        }
    }

    void Wander()
    {
        if (!wander || !hasArea) return;

        Vector3 toTarget = target - transform.position;
        // Close enough: pick the next spot (a bit generous, so fish don't circle around a spot they can't quite reach).
        if (toTarget.magnitude < 1.5f)
        {
            PickTarget();
            return;
        }

        SwimToward(toTarget, speed);
    }

    /// <summary>Eat the fish: fires the event, then destroys the fish model.</summary>
    public void Eat()
    {
        // Plays on a temporary object, so the sound keeps going after the fish is destroyed.
        if (eatSound != null)
            AudioSource.PlayClipAtPoint(eatSound, transform.position, eatVolume);

        onEaten?.Invoke();
        Destroy(gameObject);
    }
}