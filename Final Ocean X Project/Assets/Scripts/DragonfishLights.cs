using System.Collections.Generic;
using UnityEngine;

/*
DRAGONFISH LIGHTS - glowing photophores that stick to the fish's body and bend with it.

  - Eyes: a blue glow below/behind each eye.
  - Belly: two rows of small blue dots along the lower sides (counter-illumination).
  - Chin lure: a glow at the tip of the chin (where the barbel would hang).

SETUP
Add this to the dragonfish's prefab root (same object as DragonfishSwim), after you've used "Align Model",
so the head points along the blue arrow. Press Play: the lights find their places on the body by themselves.
To change the colour, open Assets/Resources/DragonfishLights/Dragonfish_BlueGlow and change "Color".
*/
[DefaultExecutionOrder(200)] // after FishSpineAnimator has bent the bones
public class DragonfishLights : MonoBehaviour
{
    [Tooltip("Glow material. Leave empty to use Dragonfish_BlueGlow.")]
    public Material glowMaterial;

    [Header("Eyes")]
    public bool eyes = true;
    [Tooltip("Size of each eye glow, as a fraction of the fish's length.")]
    public float eyeSize = 0.07f;
    [Tooltip("Where the eyes are, from the snout (0) towards the tail (1).")]
    [Range(0f, 0.4f)] public float eyePosition = 0.1f;
    [Tooltip("How much the eyes slowly pulse (0 = steady).")]
    [Range(0f, 1f)] public float eyePulse = 0.25f;

    [Header("Belly Dots")]
    public bool bellyDots = true;
    [Tooltip("Dots in each row (one row on each side).")]
    [Range(2, 40)] public int dotsPerRow = 16;
    public float dotSize = 0.018f;
    [Tooltip("How much the dots twinkle (0 = steady).")]
    [Range(0f, 1f)] public float dotTwinkle = 0.3f;

    [Header("Chin Lure")]
    public bool chinLure = true;
    public float lureSize = 0.06f;
    [Tooltip("How much the lure pulses, to attract prey.")]
    [Range(0f, 1f)] public float lurePulse = 0.5f;

    class Spot { public Transform anchor; public float size; public float pulse; public float speed; public float phase; }

    readonly List<Spot> spots = new List<Spot>();
    ParticleSystem ps;
    ParticleSystem.Particle[] particles;
    float length = 1f;

    void Start()
    {
        SkinnedMeshRenderer smr = GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr == null)
        {
            Debug.LogWarning("DragonfishLights: no Skinned Mesh Renderer found under this object.", this);
            enabled = false;
            return;
        }

        // Get the body's vertices in this object's space (head = +Z, up = +Y after Align Model).
        Mesh baked = new Mesh();
        smr.BakeMesh(baked, true);
        Vector3[] verts = baked.vertices;
        Destroy(baked);

        Vector3[] local = new Vector3[verts.Length];
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 world = smr.transform.position + smr.transform.rotation * verts[i];
            local[i] = transform.InverseTransformPoint(world);
            min = Vector3.Min(min, local[i]);
            max = Vector3.Max(max, local[i]);
        }
        length = Mathf.Max(0.01f, max.z - min.z);

        if (eyes)
        {
            float z0 = max.z - length * (eyePosition + 0.03f), z1 = max.z - length * Mathf.Max(0f, eyePosition - 0.03f);
            AddSideSpots(local, smr, z0, z1, upperHalf: true, eyeSize, eyePulse, 0.8f);
        }

        if (bellyDots)
        {
            float start = max.z - length * 0.2f, end = min.z + length * 0.15f;
            for (int i = 0; i < dotsPerRow; i++)
            {
                float z = Mathf.Lerp(start, end, i / (dotsPerRow - 1f));
                float half = length / dotsPerRow * 0.5f;
                AddSideSpots(local, smr, z - half, z + half, upperHalf: false, dotSize, dotTwinkle, Random.Range(1.5f, 3.5f));
            }
        }

        if (chinLure)
        {
            // The lowest point near the front of the head.
            int best = -1;
            for (int i = 0; i < local.Length; i++)
            {
                if (local[i].z < max.z - length * 0.08f) continue;
                if (best < 0 || local[i].y < local[best].y) best = i;
            }
            if (best >= 0) AddSpot(smr, local[best] + Vector3.down * length * 0.02f, lureSize, lurePulse, 1.2f);
        }

        BuildParticles();
    }

    /// <summary>
    /// In a slice of the body, finds the outermost point on the left and on the right
    /// (in the upper half for eyes, the lower half for belly dots) and puts a light there.
    /// </summary>
    void AddSideSpots(Vector3[] local, SkinnedMeshRenderer smr, float z0, float z1, bool upperHalf,
                      float size, float pulse, float speed)
    {
        float yMin = float.MaxValue, yMax = float.MinValue;
        for (int i = 0; i < local.Length; i++)
        {
            if (local[i].z < z0 || local[i].z > z1) continue;
            yMin = Mathf.Min(yMin, local[i].y);
            yMax = Mathf.Max(yMax, local[i].y);
        }
        if (yMin > yMax) return;

        float yMid = (yMin + yMax) * 0.5f;
        // Eyes: upper-middle of the head. Belly: lower third of the sides.
        float lo = upperHalf ? yMid : yMin + (yMax - yMin) * 0.1f;
        float hi = upperHalf ? yMin + (yMax - yMin) * 0.8f : yMin + (yMax - yMin) * 0.35f;

        int left = -1, right = -1;
        for (int i = 0; i < local.Length; i++)
        {
            Vector3 v = local[i];
            if (v.z < z0 || v.z > z1 || v.y < lo || v.y > hi) continue;
            if (left < 0 || v.x < local[left].x) left = i;
            if (right < 0 || v.x > local[right].x) right = i;
        }

        float push = length * 0.008f; // sit just outside the skin
        if (left >= 0) AddSpot(smr, local[left] + Vector3.left * push, size, pulse, speed);
        if (right >= 0 && right != left) AddSpot(smr, local[right] + Vector3.right * push, size, pulse, speed);
    }

    /// <summary>Creates an anchor on the nearest bone, so the light moves when the body bends.</summary>
    void AddSpot(SkinnedMeshRenderer smr, Vector3 localPos, float size, float pulse, float speed)
    {
        Vector3 world = transform.TransformPoint(localPos);
        Transform parent = NearestBone(smr, world);

        Transform anchor = new GameObject("Photophore").transform;
        anchor.SetParent(parent, true);
        anchor.position = world;

        spots.Add(new Spot { anchor = anchor, size = size * length, pulse = pulse, speed = speed, phase = Random.value * 10f });
    }

    Transform NearestBone(SkinnedMeshRenderer smr, Vector3 world)
    {
        Transform best = smr.rootBone != null ? smr.rootBone : smr.transform;
        float bestSqr = float.MaxValue;
        if (smr.bones != null)
        {
            foreach (Transform b in smr.bones)
            {
                if (b == null) continue;
                // Measure to the middle of the bone, not just its start.
                Vector3 mid = b.childCount > 0 ? (b.position + b.GetChild(0).position) * 0.5f : b.position;
                float d = (mid - world).sqrMagnitude;
                if (d < bestSqr) { bestSqr = d; best = b; }
            }
        }
        return best;
    }

    void BuildParticles()
    {
        Material mat = glowMaterial != null ? glowMaterial : Resources.Load<Material>("DragonfishLights/Dragonfish_BlueGlow");

        GameObject g = new GameObject("Dragonfish Lights");
        g.transform.SetParent(transform, false);
        ps = g.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = Mathf.Max(1, spots.Count);
        main.startLifetime = 1000f;
        main.startSpeed = 0f;

        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;

        ParticleSystemRenderer r = g.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        if (mat != null) r.sharedMaterial = mat;
        else Debug.LogWarning("DragonfishLights: couldn't find Dragonfish_BlueGlow in Assets/Resources/DragonfishLights.", this);

        particles = new ParticleSystem.Particle[spots.Count];
        ps.Play();
    }

    void LateUpdate()
    {
        if (ps == null || particles == null) return;

        for (int i = 0; i < spots.Count; i++)
        {
            Spot s = spots[i];
            float glow = 1f - s.pulse * 0.5f * (1f + Mathf.Sin((Time.time + s.phase) * s.speed));
            particles[i].position = s.anchor.position;
            particles[i].startSize = s.size * glow;
            particles[i].startColor = Color.white;
            particles[i].remainingLifetime = 1000f;
            particles[i].startLifetime = 1000f;
        }
        ps.SetParticles(particles, particles.Length);
    }
}
