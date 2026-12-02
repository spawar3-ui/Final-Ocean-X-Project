using System.Collections.Generic;
using UnityEngine;

/*
GUIDE TRAIL - a glowing gold spark with a sparkly trail that leads the player to the tunnel.

SETUP
1. Create an empty object where the trail should start (GameObject > Create Empty).
2. Add a Box Collider, tick "Is Trigger", and size it so the player swims through it.
3. Add this script to it.
4. Drag the tunnel's scene-change trigger (or any object at the tunnel) into "Destination".
5. Optional: add empty objects to "Waypoints" to shape the path, e.g. to curve around rocks.
   Select the trigger to see the path drawn as a yellow line in the Scene view.
6. The player must be tagged "Player" (same as TriggerSceneChange).

The spark leads the player: it stays a few metres ahead and only moves on as they follow.
If the player looks away for a few seconds, it comes back in front of them and shows the way again.

The materials are loaded from Assets/Resources/GuideTrail automatically, so nothing else is needed.
*/
public class GuideTrailTrigger : MonoBehaviour
{
    [Header("Trigger")]
    public string playerTag = "Player";
    [Tooltip("Only play the first time the player swims through.")]
    public bool playOnce = true;

    [Header("Path")]
    [Tooltip("Where the trail ends: drag the tunnel / scene-change trigger here.")]
    public Transform destination;
    [Tooltip("Optional points the trail passes through on the way, in order.")]
    public Transform[] waypoints;
    [Tooltip("How far in front of the player's view the spark appears.")]
    public float spawnDistance = 2.5f;
    [Tooltip("Raise or lower where the spark appears.")]
    public float spawnHeight = 0f;

    [Header("Motion")]
    [Tooltip("How fast the spark travels toward the tunnel (metres per second).")]
    public float speed = 3f;
    [Tooltip("Seconds the spark spends doing a loop in front of the player before it leaves. 0 = no loop.")]
    public float introLoopTime = 1.8f;
    public float introLoopRadius = 1f;
    [Tooltip("How wide the spark swirls around its path, for the swooping look.")]
    public float swirlRadius = 0.6f;
    [Tooltip("How fast it swirls.")]
    public float swirlSpeed = 2.5f;

    [Header("Leading The Player")]
    [Tooltip("How far ahead of the player (along the path) the spark stays. It only moves on as the player follows.")]
    public float leadDistance = 5f;
    [Tooltip("The spark only moves forward while it's on the player's screen.")]
    public bool onlyMoveWhenSeen = true;
    [Tooltip("If the player can't see the spark for this many seconds, it flies back in front of them to get their attention. 0 = never.")]
    public float comeBackAfter = 3f;
    [Tooltip("How fast the spark flies back to the player and back to its path.")]
    public float comeBackSpeed = 6f;
    [Tooltip("Seconds for the little 'follow me' loop it does in front of the player when it comes back.")]
    public float comeBackLoopTime = 1.2f;
    [Tooltip("How much the spark pulses while it's waiting for the player.")]
    [Range(0f, 1f)] public float waitingPulse = 0.4f;
    [Tooltip("Keep circling at the tunnel after arriving (otherwise it fades out there).")]
    public bool hoverAtDestination = true;

    [Header("Look")]
    [Tooltip("Bright glow for the head of the spark. Leave empty to use GuideTrail_Glow.")]
    public Material glowMaterial;
    [Tooltip("Material for the trail sparkles. Leave empty to use GuideTrail_Sparkle.")]
    public Material sparkleMaterial;
    public float headSize = 0.35f;
    public float sparkleSize = 0.07f;
    [Tooltip("How dense the trail is.")]
    public float sparklesPerMeter = 40f;
    [Tooltip("How long the sparkles hang in the water before fading (seconds).")]
    public float sparkleLifetime = 2.2f;

    bool used;

    void Reset()
    {
        Collider c = GetComponent<Collider>();
        if (c != null) c.isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag(playerTag)) return;
        if (used && playOnce) return;
        if (destination == null)
        {
            Debug.LogWarning("GuideTrailTrigger: drag the tunnel into 'Destination' first.", this);
            return;
        }
        used = true;
        Play(other.transform);
    }

    /// <summary>Starts the trail in front of the player. Can also be called from other scripts or UnityEvents.</summary>
    public void Play(Transform player)
    {
        Transform view = Camera.main != null ? Camera.main.transform : player;
        Vector3 start = view.position + view.forward * spawnDistance + Vector3.up * spawnHeight;

        GameObject go = new GameObject("Guide Spark");
        go.transform.position = start;
        go.AddComponent<GuideSpark>().Init(this, view, player, start);
    }

    public List<Vector3> PathPoints(Vector3 start)
    {
        List<Vector3> pts = new List<Vector3> { start };
        if (waypoints != null)
            foreach (Transform w in waypoints)
                if (w != null) pts.Add(w.position);
        pts.Add(destination.position);
        return pts;
    }

    void OnDrawGizmosSelected()
    {
        if (destination == null) return;
        Gizmos.color = new Color(1f, 0.75f, 0.2f);
        List<Vector3> pts = PathPoints(transform.position);
        for (int i = 0; i < pts.Count - 1; i++)
        {
            Gizmos.DrawLine(pts[i], pts[i + 1]);
            Gizmos.DrawWireSphere(pts[i + 1], 0.3f);
        }
    }
}

/// <summary>The moving spark itself. Created by GuideTrailTrigger at runtime, don't add it by hand.</summary>
public class GuideSpark : MonoBehaviour
{
    enum State { Intro, Lead, ComeBack, Loop, Return }

    GuideTrailTrigger cfg;
    Transform player;
    Transform view;
    Camera cam;

    // The path, sampled into a smooth curve so the spark moves at an even speed.
    readonly List<Vector3> curve = new List<Vector3>();
    readonly List<float> curveDist = new List<float>();
    float totalLength;
    float travelled;      // how far along the path the spark is
    float playerProgress; // how far along the path the player has got

    State state = State.Intro;
    float stateTime;
    float unseenTime;
    Vector3 loopStart, loopRight, loopUp;
    float loopDuration;
    bool finished;

    ParticleSystem head, core, sparkles;

    public void Init(GuideTrailTrigger config, Transform viewTransform, Transform playerTransform, Vector3 startPos)
    {
        cfg = config;
        player = playerTransform;
        view = viewTransform;
        cam = view != null ? view.GetComponent<Camera>() : null;
        if (cam == null) cam = Camera.main;

        BuildCurve(cfg.PathPoints(startPos));
        StartLoop(startPos, cfg.introLoopTime, State.Intro);

        Material glow = cfg.glowMaterial != null ? cfg.glowMaterial : Resources.Load<Material>("GuideTrail/GuideTrail_Glow");
        Material sparkle = cfg.sparkleMaterial != null ? cfg.sparkleMaterial : Resources.Load<Material>("GuideTrail/GuideTrail_Sparkle");
        if (glow == null || sparkle == null)
            Debug.LogWarning("GuideSpark: couldn't find the GuideTrail materials in Assets/Resources/GuideTrail.");

        head = BuildHead(glow);
        core = BuildCore(glow);
        sparkles = BuildSparkles(sparkle);
    }

    // ---------- Movement ----------

    void Update()
    {
        if (finished) return;
        float dt = Time.deltaTime;
        stateTime += dt;

        bool seen = IsOnScreen(transform.position);
        unseenTime = seen ? 0f : unseenTime + dt;
        bool waiting = false;

        switch (state)
        {
            case State.Intro:
            case State.Loop:
                // A loop in front of the player that starts and ends at the same point.
                transform.position = LoopPosition();
                if (stateTime >= loopDuration)
                    SetState(state == State.Intro ? State.Lead : State.Return);
                break;

            case State.Lead:
                waiting = Lead(seen, dt);
                if (cfg.comeBackAfter > 0f && unseenTime > cfg.comeBackAfter)
                    SetState(State.ComeBack);
                break;

            case State.ComeBack:
            {
                // Fly back in front of the player's face, then do a little "follow me" loop.
                Vector3 front = view.position + view.forward * cfg.spawnDistance + Vector3.up * cfg.spawnHeight;
                transform.position = Vector3.MoveTowards(transform.position, front, cfg.comeBackSpeed * dt);
                if (Vector3.Distance(transform.position, front) < 0.2f)
                    StartLoop(transform.position, cfg.comeBackLoopTime, State.Loop);
                break;
            }

            case State.Return:
            {
                // Head back to where it was on the path, so the player sees which way to go.
                Vector3 target = PathPosition();
                transform.position = Vector3.MoveTowards(transform.position, target, cfg.comeBackSpeed * dt);
                if (Vector3.Distance(transform.position, target) < 0.3f)
                {
                    unseenTime = 0f;
                    SetState(State.Lead);
                }
                break;
            }
        }

        Pulse(waiting);
    }

    /// <summary>Moves along the path, staying Lead Distance ahead of the player. Returns true while waiting.</summary>
    bool Lead(bool seen, float dt)
    {
        UpdatePlayerProgress();

        float goal = Mathf.Min(playerProgress + cfg.leadDistance, totalLength);
        bool canMove = !cfg.onlyMoveWhenSeen || seen;
        if (canMove && travelled < goal)
            travelled = Mathf.Min(travelled + cfg.speed * dt, goal);

        transform.position = PathPosition();

        if (travelled >= totalLength && !cfg.hoverAtDestination
            && player != null && Vector3.Distance(player.position, transform.position) < cfg.leadDistance)
            Finish();

        return travelled < totalLength && (travelled >= goal - 0.05f || !canMove);
    }

    /// <summary>Finds how far along the path the player is (never goes backwards, never past the spark).</summary>
    void UpdatePlayerProgress()
    {
        if (player == null) return;
        Vector3 p = player.position;
        float bestSqr = float.MaxValue;
        float best = playerProgress;
        for (int i = 0; i < curve.Count && curveDist[i] <= travelled + 0.5f; i++)
        {
            float d = (curve[i] - p).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; best = curveDist[i]; }
        }
        playerProgress = Mathf.Max(playerProgress, best);
    }

    /// <summary>Where the spark sits on the path right now, including its swooping swirl.</summary>
    Vector3 PathPosition()
    {
        Vector3 basePos = SampleCurve(travelled);
        Vector3 tangent = SampleCurve(Mathf.Min(travelled + 0.25f, totalLength)) - SampleCurve(Mathf.Max(travelled - 0.25f, 0f));
        if (tangent.sqrMagnitude < 0.0001f) tangent = view != null ? view.forward : Vector3.forward;
        tangent.Normalize();

        Vector3 side = Vector3.Cross(tangent, Vector3.up);
        if (side.sqrMagnitude < 0.0001f) side = Vector3.Cross(tangent, Vector3.right);
        side.Normalize();
        Vector3 up = Vector3.Cross(side, tangent);
        float amount = cfg.swirlRadius * Mathf.Clamp01(travelled / 3f);
        float t = Time.time * cfg.swirlSpeed;
        return basePos + (side * Mathf.Cos(t) + up * Mathf.Sin(t)) * amount;
    }

    void StartLoop(Vector3 from, float duration, State loopState)
    {
        loopStart = from;
        loopRight = view != null ? view.right : Vector3.right;
        loopUp = view != null ? view.up : Vector3.up;
        loopDuration = Mathf.Max(0f, duration);
        SetState(loopState);
        if (loopDuration <= 0f) SetState(loopState == State.Intro ? State.Lead : State.Return);
    }

    Vector3 LoopPosition()
    {
        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(stateTime / Mathf.Max(loopDuration, 0.0001f)));
        float a = k * Mathf.PI * 2f;
        float r = cfg.introLoopRadius;
        Vector3 centre = loopStart + loopRight * r;
        return centre - loopRight * (r * Mathf.Cos(a)) + loopUp * (r * Mathf.Sin(a));
    }

    void SetState(State s)
    {
        state = s;
        stateTime = 0f;
    }

    bool IsOnScreen(Vector3 pos)
    {
        if (cam == null) return true;
        Vector3 v = cam.WorldToViewportPoint(pos);
        return v.z > 0f && v.x > 0.05f && v.x < 0.95f && v.y > 0.05f && v.y < 0.95f;
    }

    /// <summary>The head grows and shrinks gently while the spark is waiting, to say "this way".</summary>
    void Pulse(bool waiting)
    {
        float pulse = waiting ? 1f + cfg.waitingPulse * (0.5f + 0.5f * Mathf.Sin(Time.time * 5f)) : 1f;
        var main = head.main;
        main.startSize = new ParticleSystem.MinMaxCurve(cfg.headSize * 0.8f * pulse, cfg.headSize * 1.2f * pulse);
    }

    void BuildCurve(List<Vector3> pts)
    {
        // Catmull-Rom spline through all points (ends duplicated so it passes through them).
        List<Vector3> p = new List<Vector3>(pts);
        p.Insert(0, pts[0]);
        p.Add(pts[pts.Count - 1]);

        curve.Clear();
        curveDist.Clear();
        const int steps = 24;
        for (int i = 1; i < p.Count - 2; i++)
            for (int s = 0; s < steps; s++)
                curve.Add(CatmullRom(p[i - 1], p[i], p[i + 1], p[i + 2], s / (float)steps));
        curve.Add(pts[pts.Count - 1]);

        totalLength = 0f;
        curveDist.Add(0f);
        for (int i = 1; i < curve.Count; i++)
        {
            totalLength += Vector3.Distance(curve[i - 1], curve[i]);
            curveDist.Add(totalLength);
        }
    }

    static Vector3 CatmullRom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);
    }

    Vector3 SampleCurve(float dist)
    {
        if (curve.Count == 1 || dist <= 0f) return curve[0];
        for (int i = 1; i < curve.Count; i++)
        {
            if (curveDist[i] >= dist)
            {
                float seg = curveDist[i] - curveDist[i - 1];
                float k = seg > 0f ? (dist - curveDist[i - 1]) / seg : 0f;
                return Vector3.Lerp(curve[i - 1], curve[i], k);
            }
        }
        return curve[curve.Count - 1];
    }

    void Finish()
    {
        finished = true;
        head.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        core.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        sparkles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(gameObject, cfg.sparkleLifetime + 0.5f);
    }

    // ---------- Particles ----------

    ParticleSystem NewSystem(string name, Material mat, ParticleSystemSimulationSpace space, int maxParticles)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(transform, false);
        ParticleSystem ps = g.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystemRenderer r = g.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        if (mat != null) r.sharedMaterial = mat;

        var main = ps.main;
        main.loop = true;
        main.duration = 5f;
        main.playOnAwake = false;
        main.simulationSpace = space;
        main.maxParticles = maxParticles;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

        var shape = ps.shape;
        shape.enabled = false;
        return ps;
    }

    static ParticleSystem.MinMaxCurve FadeOutCurve()
    {
        return new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
    }

    /// <summary>The bright glowing ball at the front.</summary>
    ParticleSystem BuildHead(Material mat)
    {
        ParticleSystem ps = NewSystem("Head", mat, ParticleSystemSimulationSpace.Local, 60);
        var main = ps.main;
        main.startLifetime = 0.25f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(cfg.headSize * 0.8f, cfg.headSize * 1.2f);

        var emission = ps.emission;
        emission.rateOverTime = 40f;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

        ps.Play();
        return ps;
    }

    /// <summary>The bright streak right behind the head.</summary>
    ParticleSystem BuildCore(Material mat)
    {
        ParticleSystem ps = NewSystem("Streak", mat, ParticleSystemSimulationSpace.World, 600);
        var main = ps.main;
        main.startLifetime = 0.5f;
        main.startSpeed = 0f;
        main.startSize = cfg.headSize * 0.35f;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.rateOverDistance = 60f;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = FadeOutCurve();

        ps.Play();
        return ps;
    }

    /// <summary>The glittering dust that lingers and drifts behind the spark.</summary>
    ParticleSystem BuildSparkles(Material mat)
    {
        ParticleSystem ps = NewSystem("Sparkles", mat, ParticleSystemSimulationSpace.World, 4000);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(cfg.sparkleLifetime * 0.5f, cfg.sparkleLifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(cfg.sparkleSize * 0.4f, cfg.sparkleSize * 1.3f);
        main.gravityModifier = -0.01f; // drift up slowly, like in water

        var emission = ps.emission;
        emission.rateOverTime = 15f; // a little glitter even while waiting
        emission.rateOverDistance = cfg.sparklesPerMeter;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.12f;

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.3f;
        noise.frequency = 0.5f;
        noise.scrollSpeed = 0.3f;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = FadeOutCurve();

        ps.Play();
        return ps;
    }
}
