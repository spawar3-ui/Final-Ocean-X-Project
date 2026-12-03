using System.Collections.Generic;
using UnityEngine;

/*
FISH SCHOOL - makes a group of fish swim around together and wiggle like real fish.

Put this on the PARENT of a group of fish (e.g. "Lanternfish"). Every direct child is one fish.
  - Swimming: the school wanders around its area together. Each fish keeps roughly its place
    in the group, swims forward, curves to turn, stays upright and doesn't bump into the others.
  - Wiggle: a swimming wave runs down each fish's body from head to tail (the mesh is bent, so
    it works on fish without bones), faster when the fish swims faster.
The head and tail are worked out from the model's shape. If the fish swim tail first, tick "Flip Head".

SETUP
Add this to "Lanternfish" and "Lanternfish (1)". Select one to see its swimming area (a cyan box).
*/
public class FishSchool : MonoBehaviour
{
    [Header("Area")]
    [Tooltip("Size of the area the school wanders in. 0 = worked out from where the fish start (plus some room).")]
    public Vector3 areaSize = Vector3.zero;
    [Tooltip("Extra room around the fish's starting spread, when Area Size is 0.")]
    public float extraRoom = 8f;

    [Header("Swimming")]
    public float speed = 1.2f;
    [Range(0f, 0.5f)] public float speedVariation = 0.2f;
    [Tooltip("How quickly fish turn (higher = sharper).")]
    public float turnSpeed = 1.5f;
    [Tooltip("How far fish keep from each other.")]
    public float personalSpace = 0.6f;
    [Tooltip("Most a fish tilts its nose up or down (degrees).")]
    public float maxPitch = 25f;
    [Tooltip("How tightly fish keep their place in the school (0 = loose, 1 = tight).")]
    [Range(0f, 1f)] public float formation = 0.6f;

    [Header("Wiggle")]
    [Tooltip("How far the tail swings, as a share of the fish's length.")]
    [Range(0f, 0.3f)] public float tailSwing = 0.08f;
    [Tooltip("Tail beats per second when swimming at normal speed.")]
    public float beatsPerSecond = 2.5f;
    [Tooltip("How much of a wave fits along the body (higher = more S-shaped).")]
    public float waveLength = 0.7f;
    [Tooltip("Tick if the fish swim tail first.")]
    public bool flipHead = false;

    // How a fish model is laid out (worked out once per mesh).
    class MeshInfo
    {
        public int longAxis, sideAxis, upAxis;
        public float headSign;      // +1 = head at the max end of the long axis
        public float min, max, length;
        public Vector3 headDir, upDir;
    }

    class Fish
    {
        public Transform root;
        public MeshFilter filter;
        public Mesh mesh;
        public Vector3[] baseVerts, verts;
        public MeshInfo info;
        public Vector3 heading;
        public Quaternion offset;   // turns "facing along heading, upright" into this fish's rotation
        public Vector3 formationOffset;
        public float speed, phase;
        public Vector3 lastPos;
    }

    readonly List<Fish> fish = new List<Fish>();
    static readonly Dictionary<Mesh, MeshInfo> infoCache = new Dictionary<Mesh, MeshInfo>();

    Vector3 areaCentre, size, schoolTarget;

    void Start()
    {
        // Area: around where the fish start.
        Bounds start = new Bounds(transform.position, Vector3.zero);
        foreach (Transform child in transform) start.Encapsulate(child.position);
        areaCentre = start.center;
        size = areaSize.sqrMagnitude > 0.01f ? areaSize : start.size + Vector3.one * extraRoom * 2f;
        size.y = Mathf.Max(size.y, 3f);

        foreach (Transform child in transform)
        {
            MeshFilter mf = child.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            Mesh original = mf.sharedMesh;
            if (!infoCache.TryGetValue(original, out MeshInfo info))
            {
                info = Analyse(original);
                infoCache[original] = info;
            }

            Fish f = new Fish { root = child, filter = mf, info = info };
            if (original.isReadable)
            {
                f.mesh = Instantiate(original);        // each fish bends its own copy
                f.mesh.MarkDynamic();
                Bounds bb = f.mesh.bounds; bb.Expand(info.length * 0.5f); f.mesh.bounds = bb;
                mf.mesh = f.mesh;
                f.baseVerts = original.vertices;
                f.verts = new Vector3[f.baseVerts.Length];
            }
            else
            {
                Debug.LogWarning($"FishSchool: tick 'Read/Write' in the import settings of '{original.name}' to make the fish wiggle.", this);
            }

            // Which way does this fish face right now, and which way is its back?
            Vector3 headW = mf.transform.TransformDirection(info.headDir * (flipHead ? -1f : 1f)).normalized;
            Vector3 upW = mf.transform.TransformDirection(info.upDir).normalized;
            if (Vector3.Dot(upW, Vector3.up) < 0f) upW = -upW; // assume the fish's back is the side nearer "up"
            Quaternion facing = Quaternion.LookRotation(headW, upW);
            f.offset = Quaternion.Inverse(facing) * child.rotation;

            f.heading = headW; f.heading.y = 0f;
            if (f.heading.sqrMagnitude < 0.001f) f.heading = Vector3.forward;
            f.heading.Normalize();
            f.formationOffset = child.position - start.center;
            f.speed = speed * Random.Range(1f - speedVariation, 1f + speedVariation);
            f.phase = Random.value * Mathf.PI * 2f;
            f.lastPos = child.position;
            fish.Add(f);
        }

        PickSchoolTarget();
    }

    /// <summary>Works out the fish model's long axis, which end is the head (the thicker end) and which way is up.</summary>
    static MeshInfo Analyse(Mesh m)
    {
        MeshInfo info = new MeshInfo();
        Vector3 e = m.bounds.extents;
        info.longAxis = e.x >= e.y && e.x >= e.z ? 0 : (e.y >= e.z ? 1 : 2);
        int a = (info.longAxis + 1) % 3, b = (info.longAxis + 2) % 3;
        // Fish are flat from side to side: the thinner of the other two is "side", the thicker is "up".
        if (e[a] <= e[b]) { info.sideAxis = a; info.upAxis = b; } else { info.sideAxis = b; info.upAxis = a; }

        info.min = m.bounds.min[info.longAxis];
        info.max = m.bounds.max[info.longAxis];
        info.length = Mathf.Max(0.0001f, info.max - info.min);
        info.headSign = 1f;

        if (m.isReadable)
        {
            // The head end is thicker than the tail end.
            float thickMax = 0f, thickMin = 0f; int nMax = 0, nMin = 0;
            Vector3 c = m.bounds.center;
            foreach (Vector3 v in m.vertices)
            {
                float t = (v[info.longAxis] - info.min) / info.length;
                float r = Mathf.Abs(v[info.upAxis] - c[info.upAxis]);
                if (t > 0.75f) { thickMax += r; nMax++; }
                else if (t < 0.25f) { thickMin += r; nMin++; }
            }
            if (nMax > 0 && nMin > 0 && thickMax / nMax < thickMin / nMin) info.headSign = -1f;
        }

        Vector3 longDir = Vector3.zero; longDir[info.longAxis] = info.headSign;
        Vector3 upDir = Vector3.zero; upDir[info.upAxis] = 1f;
        info.headDir = longDir;
        info.upDir = upDir;
        return info;
    }

    void PickSchoolTarget()
    {
        Vector3 h = size * 0.5f;
        // Leave room for the school's spread, so the outer fish stay inside too.
        Vector3 room = new Vector3(Mathf.Max(0f, h.x * 0.6f), Mathf.Max(0f, h.y * 0.5f), Mathf.Max(0f, h.z * 0.6f));
        schoolTarget = areaCentre + new Vector3(Random.Range(-room.x, room.x), Random.Range(-room.y, room.y), Random.Range(-room.z, room.z));
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || fish.Count == 0) return;

        // Move the school's goal when the group gets there.
        Vector3 centre = Vector3.zero;
        foreach (Fish f in fish) centre += f.root.position;
        centre /= fish.Count;
        if ((centre - schoolTarget).magnitude < 2f) PickSchoolTarget();

        Vector3 half = size * 0.5f;
        foreach (Fish f in fish)
        {
            Vector3 pos = f.root.position;

            // Where this fish wants to be: its place in the school around the goal.
            Vector3 myTarget = schoolTarget + f.formationOffset * formation;
            Vector3 desired = myTarget - pos;

            // Keep apart from neighbours.
            Vector3 away = Vector3.zero;
            foreach (Fish o in fish)
            {
                if (o == f) continue;
                Vector3 d = pos - o.root.position;
                float dist = d.magnitude;
                if (dist < personalSpace && dist > 0.0001f) away += d / dist * (personalSpace - dist) / personalSpace;
            }

            // Stay inside the area.
            Vector3 local = pos - areaCentre;
            Vector3 back = Vector3.zero;
            for (int i = 0; i < 3; i++)
                if (Mathf.Abs(local[i]) > half[i]) back[i] = -Mathf.Sign(local[i]);

            Vector3 wanted = desired.normalized + away * 2f + back * 2f;
            if (wanted.sqrMagnitude < 0.0001f) wanted = f.heading;

            // Keep fairly level.
            wanted.Normalize();
            float maxY = Mathf.Sin(maxPitch * Mathf.Deg2Rad);
            wanted.y = Mathf.Clamp(wanted.y, -maxY, maxY);
            wanted.Normalize();

            // Turn smoothly, swim forward, slow down in sharp turns.
            f.heading = Vector3.Slerp(f.heading, wanted, turnSpeed * dt).normalized;
            float facing = Vector3.Dot(f.heading, wanted);
            float spd = f.speed * Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(-0.2f, 0.9f, facing));
            f.root.position = pos + f.heading * spd * dt;
            f.root.rotation = Quaternion.LookRotation(f.heading, Vector3.up) * f.offset;

            Wiggle(f, dt);
        }
    }

    /// <summary>Bends the fish's mesh in a wave that grows toward the tail.</summary>
    void Wiggle(Fish f, float dt)
    {
        float moved = (f.root.position - f.lastPos).magnitude / dt;
        f.lastPos = f.root.position;
        float effort = Mathf.Clamp(moved / Mathf.Max(0.01f, speed), 0.3f, 1.6f);
        f.phase += beatsPerSecond * effort * Mathf.PI * 2f * dt;

        if (f.mesh == null) return;
        MeshInfo m = f.info;
        float sign = m.headSign * (flipHead ? -1f : 1f);
        float amp = tailSwing * m.length * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(effort));

        for (int i = 0; i < f.baseVerts.Length; i++)
        {
            Vector3 v = f.baseVerts[i];
            // 0 at the head, 1 at the tail.
            float s = sign > 0f ? (m.max - v[m.longAxis]) / m.length : (v[m.longAxis] - m.min) / m.length;
            s = Mathf.Clamp01(s);
            float bend = amp * s * s * Mathf.Sin(f.phase - s * waveLength * Mathf.PI * 2f);
            v[m.sideAxis] += bend;
            f.verts[i] = v;
        }
        f.mesh.vertices = f.verts;
    }

    void OnDestroy()
    {
        foreach (Fish f in fish) if (f.mesh != null) Destroy(f.mesh);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.7f);
        if (Application.isPlaying) { Gizmos.DrawWireCube(areaCentre, size); return; }
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Transform child in transform) b.Encapsulate(child.position);
        Gizmos.DrawWireCube(b.center, areaSize.sqrMagnitude > 0.01f ? areaSize : b.size + Vector3.one * extraRoom * 2f);
    }
}
