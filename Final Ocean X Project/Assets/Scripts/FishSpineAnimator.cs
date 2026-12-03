using System.Collections.Generic;
using UnityEngine;

/*
FISH SPINE ANIMATOR - procedural swimming for a rigged fish (made for the Dragonfish, works on any fish with bones).

A swimming wave travels down the tail bones: gentle when the fish drifts, stronger and faster when it swims.
When the fish turns, the tail swings out and springs back (follow-through), like a real body in water.

SETUP
1. Put this on the fish's prefab root (the same object as DragonfishSwim).
2. The fish must face the root's blue Z arrow and be upright (green Y arrow = up).
   If the model doesn't, rotate the model child inside the prefab, not the root.
3. Leave "Auto Find Bones" on: it finds the bone chains from the Skinned Mesh Renderer.
   The chain pointing backwards becomes the tail, the one pointing forwards the head.
   If head and tail come out swapped, tick "Swap Head And Tail", or drag the bones in by hand.
4. If the fish bends up and down instead of side to side, change "Bend Axis" (try 1,0,0 or 0,0,1).
*/
[DefaultExecutionOrder(100)]
public class FishSpineAnimator : MonoBehaviour
{
    [Header("Bones")]
    [Tooltip("Find the head and tail bones automatically from the Skinned Mesh Renderer.")]
    public bool autoFindBones = true;
    [Tooltip("Tick if the auto-found head and tail come out the wrong way round.")]
    public bool swapHeadAndTail = false;
    [Tooltip("Bones from the middle of the body to the tail tip, in order.")]
    public Transform[] tailBones;
    [Tooltip("Bones from the middle of the body to the head, in order.")]
    public Transform[] headBones;
    [Tooltip("The axis the body bends around, in this object's space. (0,1,0) = side to side.")]
    public Vector3 bendAxis = Vector3.up;

    [Header("Swim Wave")]
    [Tooltip("Bend per bone (degrees) when the fish is drifting slowly.")]
    public float idleAmplitude = 5f;
    [Tooltip("Bend per bone (degrees) when the fish swims at Reference Speed.")]
    public float swimAmplitude = 14f;
    [Tooltip("Speed (m/s) at which the full swim wave is reached.")]
    public float referenceSpeed = 3f;
    [Tooltip("Tail beats per second when drifting.")]
    public float idleFrequency = 0.6f;
    [Tooltip("Extra tail beats per second for each m/s of speed.")]
    public float frequencyPerSpeed = 0.7f;
    public float maxFrequency = 3f;
    [Tooltip("How much of a wave fits along the tail. Higher = more S-shaped, eel-like.")]
    public float waveLength = 0.8f;
    [Tooltip("How much the head sways against the tail (keeps the head steady-ish).")]
    [Range(0f, 1f)] public float headSway = 0.3f;

    [Header("Turning (follow-through)")]
    [Tooltip("How far the tail swings out when turning. Higher = floppier.")]
    public float turnLag = 0.15f;
    [Tooltip("How quickly the tail springs back after a turn.")]
    public float springStiffness = 60f;
    [Tooltip("How quickly the spring settles (lower = more wobble).")]
    public float springDamping = 9f;
    [Tooltip("Most the tail can bend from turning (degrees).")]
    public float maxTurnBend = 40f;

    Rigidbody rb;
    Quaternion[] tailRest, headRest;
    Vector3 lastPos, lastForward;
    float phase, speed, bend, bendVel;

    /// <summary>The fish's current speed in m/s (handy for other scripts).</summary>
    public float Speed => speed;

    /// <summary>
    /// 0-1, set by other scripts to make the fish wiggle as if swimming harder even when it isn't moving
    /// much (e.g. the male anglerfish while he's blinking and waiting).
    /// </summary>
    public float ExtraActivity { get; set; }

    [Header("Model Setup (three dots menu > Align Model)")]
    [Tooltip("Tick if 'Align Model' points the tail forward instead of the head, then run it again.")]
    public bool flipModelDirection = false;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (autoFindBones) AutoFindBones();
        if (swapHeadAndTail)
        {
            Transform[] t = tailBones;
            tailBones = headBones;
            headBones = t;
        }
        tailRest = CaptureRest(tailBones);
        headRest = CaptureRest(headBones);
        lastPos = transform.position;
        lastForward = transform.forward;
        phase = Random.value * Mathf.PI * 2f; // so several fish don't beat in sync
    }

    static Quaternion[] CaptureRest(Transform[] bones)
    {
        if (bones == null) return new Quaternion[0];
        Quaternion[] rest = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++)
            rest[i] = bones[i] != null ? bones[i].localRotation : Quaternion.identity;
        return rest;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 axis = transform.TransformDirection(bendAxis).normalized;

        // --- How fast is the fish going and turning? ---
        float rawSpeed = rb != null && !rb.isKinematic
            ? rb.linearVelocity.magnitude
            : (transform.position - lastPos).magnitude / dt;
        speed = Mathf.Lerp(speed, rawSpeed, 1f - Mathf.Exp(-6f * dt));

        float yawRate = Vector3.SignedAngle(lastForward, transform.forward, axis) / dt; // degrees per second
        lastPos = transform.position;
        lastForward = transform.forward;

        // --- Follow-through: the tail lags behind turns on a spring ---
        float target = Mathf.Clamp(-yawRate * turnLag, -maxTurnBend, maxTurnBend);
        bendVel += (target - bend) * springStiffness * dt;
        bendVel *= Mathf.Exp(-springDamping * dt);
        bend = Mathf.Clamp(bend + bendVel * dt, -maxTurnBend * 1.3f, maxTurnBend * 1.3f);

        // --- Swim wave ---
        float k = Mathf.Clamp01(speed / Mathf.Max(0.01f, referenceSpeed) + ExtraActivity);
        float amplitude = Mathf.Lerp(idleAmplitude, swimAmplitude, k);
        float frequency = Mathf.Min(idleFrequency + frequencyPerSpeed * (speed + ExtraActivity * referenceSpeed), maxFrequency);
        phase += frequency * Mathf.PI * 2f * dt;
        if (phase > 1000f) phase -= Mathf.PI * 2f * 100f;

        // Tail: each bone bends a little more than the one before, with the wave travelling backwards.
        int n = tailBones != null ? tailBones.Length : 0;
        float uSum = (n + 1) * 0.5f;
        for (int i = 0; i < n; i++)
        {
            Transform bone = tailBones[i];
            if (bone == null) continue;
            bone.localRotation = tailRest[i];

            float u = (i + 1f) / n; // 0 = middle of body, 1 = tail tip
            float wave = amplitude * u * Mathf.Sin(phase - u * waveLength * Mathf.PI * 2f);
            float turn = bend * u / uSum;
            bone.rotation = Quaternion.AngleAxis(wave + turn, axis) * bone.rotation;
        }

        // Head: a small sway against the tail, and it leads into turns.
        int h = headBones != null ? headBones.Length : 0;
        for (int i = 0; i < h; i++)
        {
            Transform bone = headBones[i];
            if (bone == null) continue;
            bone.localRotation = headRest[i];
            if (i > 0) continue; // only the first head bone moves; the rest follow it

            float sway = -amplitude * headSway * Mathf.Sin(phase);
            bone.rotation = Quaternion.AngleAxis(sway - bend * 0.25f, axis) * bone.rotation;
        }
    }

    /// <summary>
    /// Finds the bone chains in the skinned mesh. The chain whose tip is furthest behind the
    /// fish becomes the tail, the one furthest in front becomes the head.
    /// </summary>
    void AutoFindBones()
    {
        SkinnedMeshRenderer smr = GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr == null || smr.bones == null || smr.bones.Length == 0)
        {
            Debug.LogWarning("FishSpineAnimator: no Skinned Mesh Renderer with bones found. Drag the bones in by hand.", this);
            return;
        }

        HashSet<Transform> skinBones = new HashSet<Transform>();
        foreach (Transform b in smr.bones) if (b != null) skinBones.Add(b);

        // A chain starts at any bone whose parent isn't a skinned bone, and follows the first skinned child.
        List<List<Transform>> chains = new List<List<Transform>>();
        foreach (Transform b in skinBones)
        {
            if (b.parent != null && skinBones.Contains(b.parent)) continue;
            List<Transform> chain = new List<Transform>();
            Transform cur = b;
            while (cur != null)
            {
                chain.Add(cur);
                Transform next = null;
                foreach (Transform c in cur)
                    if (skinBones.Contains(c)) { next = c; break; }
                cur = next;
            }
            chains.Add(chain);
        }
        if (chains.Count == 0) return;

        // Sort by how far forward the tip of each chain is.
        chains.Sort((a, b) => TipForward(a).CompareTo(TipForward(b)));

        tailBones = chains[0].ToArray();
        headBones = chains.Count > 1 ? chains[chains.Count - 1].ToArray() : new Transform[0];
    }

    // ---------- One-click model setup ----------

    /// <summary>
    /// Turns and centres the model child so its head points along this object's blue (Z) arrow.
    /// Head = tip of the shorter bone chain, tail = tip of the longer one (tick Flip Model Direction if wrong).
    /// </summary>
    [ContextMenu("Align Model")]
    void AlignModel()
    {
        SkinnedMeshRenderer smr = GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr == null || smr.transform == transform)
        {
            Debug.LogWarning("Align Model: put the rigged model INSIDE this object (as a child) first.", this);
            return;
        }
        Transform model = smr.transform;
        while (model.parent != transform) model = model.parent;

#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(transform, "Align Model");
        UnityEditor.Undo.RecordObject(model, "Align Model");
#endif
        transform.rotation = Quaternion.identity;

        if (!BoneTips(smr, out Vector3 head, out Vector3 tail))
        {
            Bounds b = smr.bounds;
            Vector3 e = b.extents;
            Vector3 axisDir = e.x >= e.y && e.x >= e.z ? Vector3.right : (e.y >= e.z ? Vector3.up : Vector3.forward);
            head = b.center + Vector3.Scale(axisDir, e);
            tail = b.center - Vector3.Scale(axisDir, e);
        }
        if (flipModelDirection) { Vector3 t = head; head = tail; tail = t; }

        model.rotation = Quaternion.FromToRotation(head - tail, transform.forward) * model.rotation;
        model.position += transform.position - smr.bounds.center;
        Debug.Log("Align Model: done. The head points along the blue arrow. Use 'Roll Model 90' if it's on its side.", this);
    }

    [ContextMenu("Roll Model 90")]
    void RollModel()
    {
        SkinnedMeshRenderer smr = GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr == null || smr.transform == transform) return;
        Transform model = smr.transform;
        while (model.parent != transform) model = model.parent;
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(model, "Roll Model");
#endif
        model.RotateAround(transform.position, transform.forward, 90f);
        model.position += transform.position - smr.bounds.center;
    }

    static bool BoneTips(SkinnedMeshRenderer smr, out Vector3 head, out Vector3 tail)
    {
        head = tail = Vector3.zero;
        if (smr.bones == null || smr.bones.Length == 0) return false;

        var skin = new HashSet<Transform>();
        foreach (Transform b in smr.bones) if (b != null) skin.Add(b);

        var chains = new List<List<Transform>>();
        foreach (Transform b in skin)
        {
            if (b.parent != null && skin.Contains(b.parent)) continue;
            var chain = new List<Transform>();
            for (Transform cur = b; cur != null; )
            {
                chain.Add(cur);
                Transform next = null;
                foreach (Transform c in cur) if (skin.Contains(c)) { next = c; break; }
                cur = next;
            }
            chains.Add(chain);
        }

        if (chains.Count >= 2)
        {
            chains.Sort((a, b) => a.Count.CompareTo(b.Count));
            head = ChainTip(chains[0]);
            tail = ChainTip(chains[chains.Count - 1]);
            return true;
        }
        if (chains.Count == 1 && chains[0].Count > 1)
        {
            head = chains[0][0].position;
            tail = ChainTip(chains[0]);
            return true;
        }
        return false;
    }

    static Vector3 ChainTip(List<Transform> chain)
    {
        Transform last = chain[chain.Count - 1];
        return last.childCount > 0 ? last.GetChild(0).position : last.position;
    }

    float TipForward(List<Transform> chain)
    {
        Transform last = chain[chain.Count - 1];
        Vector3 tip = last.childCount > 0 ? last.GetChild(0).position : last.position;
        return transform.InverseTransformPoint(tip).z;
    }
}
