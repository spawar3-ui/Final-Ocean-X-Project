using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns a chosen number of fish inside a bounding box. Each fish swims randomly
/// and steers around the others so they don't pass through each other.
/// Put this on an EMPTY GameObject (not on the fish). The box is centered on this object.
/// The fish prefab's Animator/animation is not touched, so it plays exactly as before.
/// </summary>
public class FishTank : MonoBehaviour
{
    [Header("Fish")]
    public GameObject fishPrefab;
    [Min(0)] public int fishCount = 10;

    [Header("Bounding Box (centered on this object)")]
    public Vector3 boxSize = new Vector3(10f, 5f, 10f);

    [Header("Movement")]
    public float minSpeed = 1.5f;
    public float maxSpeed = 3.5f;
    public float turnSpeed = 2f;
    public float arriveDistance = 0.5f;
    public float maxTimeToTarget = 8f;

    [Header("Collision Avoidance")]
    [Tooltip("Roughly half the fish's size. Fish are kept at least 2x this far apart.")]
    public float fishRadius = 0.5f;
    [Tooltip("Fish start steering away from others within radius x this value.")]
    public float avoidDistanceMultiplier = 3f;
    [Tooltip("How strongly fish steer away from neighbors.")]
    public float avoidStrength = 2f;

    [Header("Model Orientation")]
    [Tooltip("Add a rotation if your fish model's 'forward' isn't +Z (e.g. 0, 90, 0).")]
    public Vector3 modelRotationOffset = Vector3.zero;

    class Fish
    {
        public Transform t;
        public Vector3 target;
        public float speed;
        public float timer;
    }

    readonly List<Fish> fish = new List<Fish>();
    Quaternion offset;

    void Start()
    {
        offset = Quaternion.Euler(modelRotationOffset);
        SyncCount();
    }

    void Update()
    {
        offset = Quaternion.Euler(modelRotationOffset);
        SyncCount();

        float avoidRange = fishRadius * avoidDistanceMultiplier;

        foreach (Fish f in fish)
        {
            f.timer += Time.deltaTime;

            Vector3 toTarget = f.target - f.t.position;
            if (toTarget.magnitude < arriveDistance || f.timer > maxTimeToTarget)
            {
                PickNewTarget(f);
                toTarget = f.target - f.t.position;
            }

            // Steer away from nearby fish (stronger the closer they are)
            Vector3 avoid = Vector3.zero;
            foreach (Fish other in fish)
            {
                if (other == f) continue;
                Vector3 away = f.t.position - other.t.position;
                float d = away.magnitude;
                if (d < avoidRange && d > 0.0001f)
                    avoid += (away / d) * (1f - d / avoidRange);
            }

            Vector3 desired = (toTarget.normalized + avoid * avoidStrength).normalized;

            if (desired.sqrMagnitude > 0.0001f)
            {
                Quaternion look = Quaternion.LookRotation(desired) * Quaternion.Inverse(offset);
                f.t.rotation = Quaternion.Slerp(f.t.rotation, look, turnSpeed * Time.deltaTime);
            }

            Vector3 forward = f.t.rotation * offset * Vector3.forward;
            f.t.position += forward * f.speed * Time.deltaTime;
        }

        ResolveOverlaps();

        foreach (Fish f in fish)
            f.t.position = ClampToBox(f.t.position);
    }

    // Hard guarantee: if two fish get closer than 2 x radius, push them apart.
    void ResolveOverlaps()
    {
        float minDist = fishRadius * 2f;
        for (int i = 0; i < fish.Count; i++)
        {
            for (int j = i + 1; j < fish.Count; j++)
            {
                Vector3 diff = fish[i].t.position - fish[j].t.position;
                float d = diff.magnitude;
                if (d >= minDist) continue;

                Vector3 dir = d > 0.0001f ? diff / d : Random.onUnitSphere;
                Vector3 push = dir * ((minDist - d) * 0.5f);
                fish[i].t.position += push;
                fish[j].t.position -= push;
            }
        }
    }

    // Adds or removes fish so the count matches fishCount (works while playing too).
    void SyncCount()
    {
        if (fishPrefab == null) return;

        while (fish.Count < fishCount)
            SpawnFish();

        while (fish.Count > fishCount)
        {
            Fish last = fish[fish.Count - 1];
            fish.RemoveAt(fish.Count - 1);
            if (last.t != null) Destroy(last.t.gameObject);
        }
    }

    void SpawnFish()
    {
        // Try to find a spot that isn't overlapping another fish
        Vector3 pos = RandomPointInBox();
        for (int attempt = 0; attempt < 30; attempt++)
        {
            bool free = true;
            foreach (Fish other in fish)
            {
                if (Vector3.Distance(pos, other.t.position) < fishRadius * 2f)
                {
                    free = false;
                    break;
                }
            }
            if (free) break;
            pos = RandomPointInBox();
        }

        GameObject go = Instantiate(fishPrefab, pos, Random.rotation, transform);
        go.SetActive(true); // in case the prefab source is a disabled scene object

        Fish f = new Fish { t = go.transform };
        PickNewTarget(f);
        fish.Add(f);
    }

    void PickNewTarget(Fish f)
    {
        f.target = RandomPointInBox();
        f.speed = Random.Range(minSpeed, maxSpeed);
        f.timer = 0f;
    }

    Vector3 RandomPointInBox()
    {
        Vector3 half = boxSize * 0.5f;
        return transform.position + new Vector3(
            Random.Range(-half.x, half.x),
            Random.Range(-half.y, half.y),
            Random.Range(-half.z, half.z));
    }

    Vector3 ClampToBox(Vector3 p)
    {
        Vector3 c = transform.position;
        Vector3 half = boxSize * 0.5f;
        p.x = Mathf.Clamp(p.x, c.x - half.x, c.x + half.x);
        p.y = Mathf.Clamp(p.y, c.y - half.y, c.y + half.y);
        p.z = Mathf.Clamp(p.z, c.z - half.z, c.z + half.z);
        return p;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(transform.position, boxSize);
    }
}
