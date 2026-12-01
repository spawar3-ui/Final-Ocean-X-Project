using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes a fish swim randomly inside a bounding box.
/// Attach to the fish GameObject (the one with the Animator / model).
/// Set "Fish Count" to spawn that many fish in total (this one + clones).
/// Fish steer around colliders (including Mesh Colliders) but pass through each other.
/// </summary>
public class FishWander : MonoBehaviour
{
    [Header("Spawning")]
    [Tooltip("Total number of fish in the box (including this one).")]
    [Min(1)] public int fishCount = 10;
    [Tooltip("Scatter fish at random positions in the box when the game starts.")]
    public bool randomizeStartPositions = true;

    [Header("Bounding Box (world space)")]
    public Vector3 boxCenter = Vector3.zero;
    public Vector3 boxSize = new Vector3(10f, 5f, 10f);
    [Tooltip("If true, the box is centered on wherever the fish starts.")]
    public bool centerOnStart = true;

    [Header("Movement")]
    public float minSpeed = 1.5f;
    public float maxSpeed = 3.5f;
    public float turnSpeed = 2f;
    [Tooltip("How close the fish gets to a target before picking a new one.")]
    public float arriveDistance = 0.5f;
    [Tooltip("Pick a new target after this many seconds even if not reached.")]
    public float maxTimeToTarget = 8f;

    [Header("Obstacle Avoidance")]
    [Tooltip("Which layers count as solid (mesh colliders, terrain, rocks...). Other fish are always ignored.")]
    public LayerMask obstacleLayers = ~0;
    [Tooltip("Roughly half the fish's width. Increase if fish clip into walls.")]
    public float fishRadius = 0.4f;
    [Tooltip("How far ahead the fish looks for obstacles.")]
    public float lookAhead = 2f;
    [Tooltip("Turn speed is multiplied by this while avoiding an obstacle.")]
    public float avoidTurnMultiplier = 4f;

    [Header("Model Orientation")]
    [Tooltip("Add a rotation here if your fish model's 'forward' isn't +Z (e.g. 0, 90, 0).")]
    public Vector3 modelRotationOffset = Vector3.zero;

    Vector3 target;
    float speed;
    float timer;
    Quaternion offset;
    bool isClone;

    static readonly List<FishWander> allFish = new List<FishWander>();
    static readonly RaycastHit[] hitBuffer = new RaycastHit[32];
    static readonly Collider[] overlapBuffer = new Collider[32];
    Collider[] myColliders;

    void Start()
    {
        offset = Quaternion.Euler(modelRotationOffset);

        // Only the original fish sets up the box and spawns the others.
        if (!isClone)
        {
            if (centerOnStart) boxCenter = transform.position;
            SpawnClones();
        }

        // Fish never push each other around physically
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null) rb.isKinematic = true;
        RegisterAndIgnoreOtherFish();

        if (randomizeStartPositions)
        {
            transform.position = RandomFreePoint();
            transform.rotation = Random.rotation;
        }

        PickNewTarget();
    }

    void OnDestroy()
    {
        allFish.Remove(this);
    }

    void RegisterAndIgnoreOtherFish()
    {
        myColliders = GetComponentsInChildren<Collider>();
        foreach (FishWander other in allFish)
        {
            if (other == null || other.myColliders == null) continue;
            foreach (Collider a in myColliders)
                foreach (Collider b in other.myColliders)
                    if (a != null && b != null) Physics.IgnoreCollision(a, b, true);
        }
        allFish.Add(this);
    }

    void SpawnClones()
    {
        for (int i = 1; i < fishCount; i++)
        {
            GameObject clone = Instantiate(gameObject, transform.position, transform.rotation, transform.parent);
            clone.name = gameObject.name + "_" + i;

            // Clone's Start() hasn't run yet, so these settings are applied before it does.
            FishWander fw = clone.GetComponent<FishWander>();
            fw.isClone = true;
            fw.centerOnStart = false;
            fw.boxCenter = boxCenter;
            fw.boxSize = boxSize;
        }
    }

    void Update()
    {
        timer += Time.deltaTime;

        Vector3 pos = transform.position;
        Vector3 forward = transform.rotation * offset * Vector3.forward;
        float step = speed * Time.deltaTime;

        // Look ahead for solid objects
        bool obstacleAhead = SweepForObstacle(pos, forward, lookAhead + step, out RaycastHit hit);
        bool blockedNow = obstacleAhead && hit.distance <= step + 0.02f;

        if (obstacleAhead)
        {
            // Aim at a new point that bounces away from the surface
            Vector3 away = Vector3.Reflect(forward, hit.normal) + hit.normal * 0.5f;
            target = ClampToBox(pos + away.normalized * Mathf.Max(lookAhead * 2f, arriveDistance * 2f));
            timer = 0f;
        }

        Vector3 toTarget = target - pos;
        if (!obstacleAhead && (toTarget.magnitude < arriveDistance || timer > maxTimeToTarget))
        {
            PickNewTarget();
            toTarget = target - pos;
        }

        // Smoothly turn toward the target (faster when avoiding)
        if (toTarget.sqrMagnitude > 0.0001f)
        {
            float turn = turnSpeed * (obstacleAhead ? avoidTurnMultiplier : 1f);
            Quaternion look = Quaternion.LookRotation(toTarget.normalized) * Quaternion.Inverse(offset);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, Mathf.Clamp01(turn * Time.deltaTime));
        }

        // Swim forward, but never into a solid object
        if (!blockedNow)
        {
            Vector3 fwd = transform.rotation * offset * Vector3.forward;
            transform.position += fwd * step;
        }

        // Safety: keep the fish inside the box
        transform.position = ClampToBox(transform.position);
    }

    // Sphere sweep that ignores triggers and every fish (including this one)
    bool SweepForObstacle(Vector3 origin, Vector3 dir, float distance, out RaycastHit nearest)
    {
        nearest = default;
        int count = Physics.SphereCastNonAlloc(origin, fishRadius, dir, hitBuffer, distance,
                                               obstacleLayers, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = hitBuffer[i];
            if (h.collider.GetComponentInParent<FishWander>() != null) continue;
            if (h.distance < best)
            {
                best = h.distance;
                nearest = h;
                found = true;
            }
        }
        return found;
    }

    // True if a fish-sized sphere at p would be inside a solid object
    bool IsPointBlocked(Vector3 p)
    {
        int count = Physics.OverlapSphereNonAlloc(p, fishRadius, overlapBuffer,
                                                  obstacleLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (overlapBuffer[i].GetComponentInParent<FishWander>() != null) continue;
            return true;
        }
        return false;
    }

    Vector3 RandomPointInBox()
    {
        return boxCenter + new Vector3(
            Random.Range(-boxSize.x * 0.5f, boxSize.x * 0.5f),
            Random.Range(-boxSize.y * 0.5f, boxSize.y * 0.5f),
            Random.Range(-boxSize.z * 0.5f, boxSize.z * 0.5f));
    }

    // Random point in the box that isn't inside a solid object
    Vector3 RandomFreePoint()
    {
        Vector3 p = RandomPointInBox();
        for (int i = 0; i < 30; i++)
        {
            if (!IsPointBlocked(p)) return p;
            p = RandomPointInBox();
        }
        return p;
    }

    void PickNewTarget()
    {
        Vector3 pos = transform.position;
        Vector3 candidate = RandomPointInBox();

        // Prefer a target that is free and has a clear path to it
        for (int i = 0; i < 10; i++)
        {
            Vector3 d = candidate - pos;
            if (!IsPointBlocked(candidate) &&
                !SweepForObstacle(pos, d.normalized, d.magnitude, out _))
                break;
            candidate = RandomPointInBox();
        }

        target = candidate;
        speed = Random.Range(minSpeed, maxSpeed);
        timer = 0f;
    }

    Vector3 ClampToBox(Vector3 p)
    {
        Vector3 half = boxSize * 0.5f;
        p.x = Mathf.Clamp(p.x, boxCenter.x - half.x, boxCenter.x + half.x);
        p.y = Mathf.Clamp(p.y, boxCenter.y - half.y, boxCenter.y + half.y);
        p.z = Mathf.Clamp(p.z, boxCenter.z - half.z, boxCenter.z + half.z);
        return p;
    }

    // Draws the box in the Scene view so you can see/size it
    void OnDrawGizmosSelected()
    {
        Vector3 c = (Application.isPlaying || !centerOnStart) ? boxCenter : transform.position;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(c, boxSize);
    }
}