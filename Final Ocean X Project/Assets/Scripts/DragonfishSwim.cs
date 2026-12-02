using UnityEngine;

/*
DRAGONFISH SWIM - physics-based swimming with a Rigidbody.

The fish pushes itself forward with thrust and glides on water drag, so it speeds up and slows down
naturally. It wanders around an area, sometimes sprints or hangs still, steers around rocks,
and can lunge at the player (optional). Add FishSpineAnimator to the same object for the body motion.

SETUP
1. Make an empty parent object, put the fish model inside it, and add this script to the PARENT
   (a Rigidbody is added automatically).
2. Click the three dots on this component and choose "Align Model". It turns and centres the model
   so the head faces the parent's blue arrow, and fits a capsule collider around the body.
   - Head at the back? Tick "Flip Head And Tail" and choose "Align Model" again.
   - Fish lying on its side or upside down? Choose "Roll Model 90" until its back points up.
3. Place it in the scene where it should live. It wanders inside "Area Size" around where it starts.
4. Optional: drag the Player into "Prey" to make it lunge at them when they get close.
*/
[RequireComponent(typeof(Rigidbody))]
public class DragonfishSwim : MonoBehaviour
{
    [Header("Model Setup")]
    [Tooltip("Tick if 'Align Model' points the tail forward instead of the head, then run it again.")]
    public bool flipHeadAndTail = false;

    [Header("Area")]
    [Tooltip("Size of the box the fish wanders in, centred on where it starts (or on Area Centre).")]
    public Vector3 areaSize = new Vector3(20f, 6f, 20f);
    [Tooltip("Optional: centre the area on this object instead of the start position.")]
    public Transform areaCentre;

    [Header("Swimming")]
    [Tooltip("Normal swimming speed (m/s).")]
    public float cruiseSpeed = 1.5f;
    [Tooltip("Speed of a sudden sprint (m/s).")]
    public float sprintSpeed = 4f;
    [Tooltip("Chance (0-1) of sprinting to the next spot instead of cruising.")]
    [Range(0f, 1f)] public float sprintChance = 0.2f;
    [Tooltip("Chance (0-1) of hanging still for a moment after reaching a spot, like real dragonfish.")]
    [Range(0f, 1f)] public float pauseChance = 0.35f;
    public Vector2 pauseSeconds = new Vector2(1.5f, 4f);
    [Tooltip("How hard the fish pushes to reach its speed.")]
    public float thrust = 2.5f;
    [Tooltip("How fast it can turn (degrees per second).")]
    public float turnSpeed = 70f;
    [Tooltip("Water drag: higher = stops sooner after a push.")]
    public float waterDrag = 1.2f;
    [Tooltip("Stops the fish drifting sideways, so it swims where it points.")]
    public float sideGrip = 3f;
    [Tooltip("Most it tilts its nose up or down (degrees).")]
    public float maxPitch = 30f;

    [Header("Obstacles")]
    [Tooltip("Steer around colliders on these layers (needs colliders on rocks/terrain).")]
    public LayerMask obstacleLayers = ~0;
    public float lookAhead = 3f;

    [Header("Hunting (optional)")]
    [Tooltip("Drag the Player here to make the dragonfish lunge at them.")]
    public Transform prey;
    public float huntRange = 8f;
    public float lungeSpeed = 6f;
    public float lungeDuration = 1.2f;
    [Tooltip("Seconds before it can lunge again.")]
    public float lungeCooldown = 5f;

    Rigidbody rb;
    Vector3 home;
    Vector3 target;
    float desiredSpeed;
    float pauseUntil;
    float lungeUntil = -1f;
    float nextLungeTime;
    readonly RaycastHit[] hits = new RaycastHit[8];
    Collider[] ownColliders;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;
        rb.linearDamping = waterDrag;
        rb.angularDamping = 5f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        ownColliders = GetComponentsInChildren<Collider>();

        home = transform.position;
        PickTarget();
    }

    Vector3 Centre => areaCentre != null ? areaCentre.position : home;

    void PickTarget()
    {
        for (int i = 0; i < 12; i++)
        {
            Vector3 p = Centre + new Vector3(
                Random.Range(-0.5f, 0.5f) * areaSize.x,
                Random.Range(-0.5f, 0.5f) * areaSize.y,
                Random.Range(-0.5f, 0.5f) * areaSize.z);
            if (!Blocked(transform.position, p)) { target = p; break; }
            target = p;
        }
        desiredSpeed = Random.value < sprintChance ? sprintSpeed : cruiseSpeed;
    }

    void FixedUpdate()
    {
        rb.linearDamping = waterDrag;
        float now = Time.time;
        Vector3 pos = rb.position;

        // --- Decide where to go and how fast ---
        float speedGoal = desiredSpeed;
        Vector3 goal = target;

        if (prey != null && now >= nextLungeTime && lungeUntil < now
            && Vector3.Distance(pos, prey.position) < huntRange)
        {
            lungeUntil = now + lungeDuration;
            nextLungeTime = now + lungeDuration + lungeCooldown;
            pauseUntil = 0f;
        }

        if (now < lungeUntil && prey != null)
        {
            goal = prey.position;
            speedGoal = lungeSpeed;
        }
        else if (now < pauseUntil)
        {
            speedGoal = 0f; // hang in the water
        }
        else if ((target - pos).magnitude < 1.5f)
        {
            if (Random.value < pauseChance)
                pauseUntil = now + Random.Range(pauseSeconds.x, pauseSeconds.y);
            PickTarget();
        }

        // --- Steer ---
        Vector3 dir = goal - pos;
        if (dir.sqrMagnitude > 0.0001f)
        {
            dir.Normalize();
            dir = AvoidObstacles(pos, dir);

            // Keep it fairly level.
            float pitch = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(pitch, -maxPitch, maxPitch);
            Vector3 flat = new Vector3(dir.x, 0f, dir.z);
            if (flat.sqrMagnitude < 0.0001f) flat = transform.forward;
            flat.y = 0f;
            dir = Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, flat.normalized)) * flat.normalized;

            float turn = turnSpeed * (speedGoal <= 0.01f ? 0.3f : 1f) * Time.fixedDeltaTime;
            Quaternion look = Quaternion.LookRotation(dir, Vector3.up);
            rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, look, turn));
        }
        rb.angularVelocity = Vector3.zero; // bumps shouldn't send it spinning

        // --- Push forward and glide on drag ---
        Vector3 fwd = rb.rotation * Vector3.forward;
        Vector3 vel = rb.linearVelocity;
        float forwardSpeed = Vector3.Dot(vel, fwd);
        if (forwardSpeed < speedGoal)
            rb.AddForce(fwd * (speedGoal - forwardSpeed) * thrust, ForceMode.Acceleration);

        Vector3 sideways = vel - fwd * forwardSpeed;
        rb.AddForce(-sideways * sideGrip, ForceMode.Acceleration);
    }

    Vector3 AvoidObstacles(Vector3 pos, Vector3 dir)
    {
        if (!FirstHit(pos, dir, lookAhead, out RaycastHit hit)) return dir;

        float urgency = 1f - hit.distance / lookAhead;
        Vector3 slide = Vector3.ProjectOnPlane(dir, hit.normal);
        if (slide.sqrMagnitude < 0.0001f) slide = Vector3.Cross(hit.normal, Vector3.up);
        Vector3 away = (slide.normalized + hit.normal * urgency).normalized;
        if (urgency > 0.7f) PickTarget(); // blocked: choose somewhere else
        return Vector3.Slerp(dir, away, Mathf.Clamp01(urgency * 1.5f)).normalized;
    }

    bool Blocked(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        return FirstHit(from, d.normalized, d.magnitude, out _);
    }

    bool FirstHit(Vector3 from, Vector3 dir, float dist, out RaycastHit best)
    {
        best = default;
        float bestDist = float.MaxValue;
        int n = Physics.SphereCastNonAlloc(from, 0.3f, dir, hits, dist, obstacleLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = hits[i].collider;
            if (hits[i].distance <= 0f || IsOwn(c)) continue;
            if (prey != null && c.transform.IsChildOf(prey)) continue;
            if (hits[i].distance < bestDist) { bestDist = hits[i].distance; best = hits[i]; }
        }
        return bestDist < float.MaxValue;
    }

    bool IsOwn(Collider c)
    {
        foreach (Collider own in ownColliders) if (own == c) return true;
        return false;
    }

    // ---------- One-click model setup (three dots menu on this component) ----------

    [ContextMenu("Align Model")]
    void AlignModel()
    {
        SkinnedMeshRenderer smr = GetComponentInChildren<SkinnedMeshRenderer>();
        Renderer rend = smr != null ? smr : GetComponentInChildren<Renderer>();
        if (rend == null || rend.transform == transform)
        {
            Debug.LogWarning("Align Model: put the fish model INSIDE this object (as a child) first.", this);
            return;
        }

        // The child of this object that holds the model.
        Transform model = rend.transform;
        while (model.parent != transform) model = model.parent;

#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(transform, "Align Model");
        UnityEditor.Undo.RecordObject(model, "Align Model");
#endif
        transform.rotation = Quaternion.identity; // the parent stays straight; only the model turns

        // Find the head and tail tips from the bones (or the mesh's longest side if there are none).
        Vector3 head, tail;
        if (!BoneTips(smr, out head, out tail))
        {
            Bounds b = rend.bounds;
            Vector3 e = b.extents;
            Vector3 axis = e.x >= e.y && e.x >= e.z ? Vector3.right : (e.y >= e.z ? Vector3.up : Vector3.forward);
            head = b.center + Vector3.Scale(axis, e);
            tail = b.center - Vector3.Scale(axis, e);
        }
        if (flipHeadAndTail) { Vector3 t = head; head = tail; tail = t; }

        // Turn the model so tail -> head points along the parent's blue (Z) arrow.
        Quaternion turn = Quaternion.FromToRotation(head - tail, transform.forward);
        model.rotation = turn * model.rotation;

        CentreModel(model, rend);
        FitCollider(rend, Vector3.Distance(head, tail));
        Debug.Log("Align Model: done. Head points along the blue arrow. Use 'Roll Model 90' if it's on its side.", this);
    }

    [ContextMenu("Roll Model 90")]
    void RollModel()
    {
        Renderer rend = GetComponentInChildren<Renderer>();
        if (rend == null || rend.transform == transform) return;
        Transform model = rend.transform;
        while (model.parent != transform) model = model.parent;
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(model, "Roll Model");
#endif
        model.RotateAround(transform.position, transform.forward, 90f);
        CentreModel(model, rend);
    }

    void CentreModel(Transform model, Renderer rend)
    {
        model.position += transform.position - rend.bounds.center;
    }

    void FitCollider(Renderer rend, float length)
    {
        CapsuleCollider cap = GetComponent<CapsuleCollider>();
#if UNITY_EDITOR
        if (cap == null) cap = UnityEditor.Undo.AddComponent<CapsuleCollider>(gameObject);
        else UnityEditor.Undo.RecordObject(cap, "Align Model");
#else
        if (cap == null) cap = gameObject.AddComponent<CapsuleCollider>();
#endif
        Vector3 e = rend.bounds.extents;
        cap.direction = 2; // Z
        cap.center = Vector3.zero;
        cap.radius = Mathf.Max(0.05f, Mathf.Min(e.x, e.y) * 0.9f);
        cap.height = Mathf.Max(length, e.z * 2f);
    }

    /// <summary>Head tip = end of the shorter bone chain, tail tip = end of the longer one.</summary>
    static bool BoneTips(SkinnedMeshRenderer smr, out Vector3 head, out Vector3 tail)
    {
        head = tail = Vector3.zero;
        if (smr == null || smr.bones == null || smr.bones.Length == 0) return false;

        var skin = new System.Collections.Generic.HashSet<Transform>();
        foreach (Transform b in smr.bones) if (b != null) skin.Add(b);

        var chains = new System.Collections.Generic.List<System.Collections.Generic.List<Transform>>();
        foreach (Transform b in skin)
        {
            if (b.parent != null && skin.Contains(b.parent)) continue;
            var chain = new System.Collections.Generic.List<Transform>();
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
            head = Tip(chains[0]);
            tail = Tip(chains[chains.Count - 1]);
            return true;
        }
        if (chains.Count == 1 && chains[0].Count > 1)
        {
            head = chains[0][0].position;
            tail = Tip(chains[0]);
            return true;
        }
        return false;
    }

    static Vector3 Tip(System.Collections.Generic.List<Transform> chain)
    {
        Transform last = chain[chain.Count - 1];
        return last.childCount > 0 ? last.GetChild(0).position : last.position;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.6f);
        Vector3 c = Application.isPlaying ? Centre : (areaCentre != null ? areaCentre.position : transform.position);
        Gizmos.DrawWireCube(c, areaSize);
        if (Application.isPlaying) Gizmos.DrawLine(transform.position, target);
    }
}
