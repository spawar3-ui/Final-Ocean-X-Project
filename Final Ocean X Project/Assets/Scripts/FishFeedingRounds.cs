using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/*
FISH FEEDING ROUNDS - Level 1: the light decides how many fish come.

  - Fish no longer all swim to the light. The player calls them with the knob:
      bright (50% or more)   -> 5 fish come
      low (about 15% - 50%)  -> 2-3 fish come
      very dim               -> no fish come
  - Only one group comes at a time. The player eats them (2-3 per click, as before).
  - The player can't just stay bright: after eating a group of 5, bright light calls nothing
    until they dim the light and eat 2. Then bright light works again.
  - If the light goes off for a moment, the fish that were coming lose interest and swim away.
  - After 15 fish in total, the hidden objects appear (the guide trail, scene change trigger,
    corals and the final cave), so the player can't leave the level before eating.

SETUP
Add this to any object in Level 1 (e.g. an empty called "Fish Feeding"). The objects in
"Reveal After Eating" are found by their names automatically - or drag them in yourself.
*/
public class FishFeedingRounds : MonoBehaviour
{
    [Header("Light Levels (0-1, how far the knob is turned)")]
    [Tooltip("At or above this, the light is 'bright' and calls the big group.")]
    [Range(0f, 1f)] public float brightAbove = 0.5f;
    [Tooltip("At or above this (but below Bright Above), the light is 'low' and calls the small group.")]
    [Range(0f, 1f)] public float lowAbove = 0.15f;

    [Header("How Many Fish Come")]
    public int brightGroup = 5;
    [Tooltip("The small group is a random number between these.")]
    public int lowGroupMin = 2;
    public int lowGroupMax = 3;
    [Tooltip("Fish the player must eat on low light before bright light works again.")]
    public int lowFishToUnlockBright = 2;

    [Header("Goal")]
    [Tooltip("Fish to eat before the hidden objects appear.")]
    public int fishToEat = 15;
    [Tooltip("Hidden at the start, shown after 'Fish To Eat' fish. Leave empty to find them by the names below.")]
    public GameObject[] revealAfterEating;
    [Tooltip("Used only if 'Reveal After Eating' is empty.")]
    public string[] revealNames = { "Particle Guid", "Scene Change Trigger", "coral", "coral (4)", "coral (5)", "final Cave (1)" };
    public UnityEvent onGoalReached;

    [Header("Calling")]
    [Tooltip("Fish farther than this from the light can't be called.")]
    public float callRange = 30f;
    [Tooltip("How fast called fish swim to the player at low light and at full light (m/s). Brighter = they rush in.")]
    public Vector2 comeSpeed = new Vector2(1.2f, 3.5f);
    [Tooltip("How far in front of the player the called fish line up (metres).")]
    public float rowDistance = 1.1f;
    [Tooltip("Gap between fish in the row (metres).")]
    public float rowSpacing = 0.7f;

    [Header("Bites")]
    [Tooltip("Bright group: the first click eats this many, the next click eats the rest.")]
    public int firstBiteOfBigGroup = 3;
    [Tooltip("Seconds the light has to be off before the coming fish give up.")]
    public float giveUpAfter = 1.5f;

    [Header("Live values (read-only)")]
    [SerializeField, Range(0f, 1f)] float lightLevel;
    [SerializeField] string lightBand;
    [SerializeField] string state;
    [SerializeField] int fishComing;
    [SerializeField] int eatenThisGroup;
    [SerializeField] int totalEaten;
    [SerializeField] bool brightLocked;   // true after a group of 5, until 2 are eaten on low light

    enum Group { None, Bright, Low }
    Group group = Group.None;
    readonly List<EdibleFish> coming = new List<EdibleFish>();
    int groupSize;
    int eatenAtGroupStart;
    float darkTimer;
    bool goalReached;

    FirstPersonController player;
    PlayerEat eater;

    void Start()
    {
        EdibleFish.RequireCalling = true;
        EdibleFish.SlotFrame = Camera.main != null ? Camera.main.transform : null;
        player = FindAnyObjectByType<FirstPersonController>();
        eater = FindAnyObjectByType<PlayerEat>();
        if (eater == null) Debug.LogWarning("FishFeedingRounds: no PlayerEat found on the player.", this);

        // Find the objects to hide by name if none were dragged in.
        if (revealAfterEating == null || revealAfterEating.Length == 0)
        {
            var found = new List<GameObject>();
            foreach (string n in revealNames)
            {
                GameObject g = GameObject.Find(n);
                if (g != null) found.Add(g);
                else Debug.LogWarning($"FishFeedingRounds: couldn't find an object named '{n}' to hide.", this);
            }
            revealAfterEating = found.ToArray();
        }
        foreach (GameObject g in revealAfterEating) if (g != null) g.SetActive(false);
    }

    void OnDestroy()
    {
        EdibleFish.RequireCalling = false; // back to normal for other levels
        EdibleFish.SlotFrame = null;
        if (eater != null) eater.BiteOverride = 0;
    }

    void Update()
    {
        lightLevel = LightLevel();
        totalEaten = eater != null ? eater.fishEaten : 0;

        lightBand = lightLevel >= brightAbove ? "Bright" : lightLevel >= lowAbove ? "Low" : "Dim (no fish)";

        // The fish react to the light: the brighter it is, the faster the called fish rush in.
        EdibleFish.CallSpeed = Mathf.Lerp(comeSpeed.x, comeSpeed.y, Mathf.InverseLerp(lowAbove, 1f, lightLevel));
        if (EdibleFish.SlotFrame == null && Camera.main != null) EdibleFish.SlotFrame = Camera.main.transform;

        if (group != Group.None) UpdateGroup();
        else TryCallGroup();

        if (!goalReached && totalEaten >= fishToEat) RevealGoal();

        fishComing = CountComing();
        state = group == Group.None
            ? (brightLocked ? "Dim the light and eat 2 before bright works again" : "Waiting for the light")
            : $"{group} group: {eatenThisGroup}/{RequiredForGroup()} eaten";
    }

    void TryCallGroup()
    {
        if (lightLevel >= brightAbove && !brightLocked)
            CallGroup(Group.Bright, brightGroup);
        else if (lightLevel >= lowAbove)
            CallGroup(Group.Low, Random.Range(lowGroupMin, Mathf.Max(lowGroupMin, lowGroupMax) + 1));
    }

    void CallGroup(Group g, int size)
    {
        coming.Clear();
        Transform lure = EdibleFish.Lure;
        if (lure == null) return;

        // The closest fish answer first.
        var candidates = new List<EdibleFish>();
        foreach (EdibleFish f in EdibleFish.All)
            if (f != null && !f.called && f.attractedToLure &&
                Vector3.Distance(f.transform.position, lure.position) <= callRange)
                candidates.Add(f);
        candidates.Sort((a, b) =>
            (a.transform.position - lure.position).sqrMagnitude.CompareTo((b.transform.position - lure.position).sqrMagnitude));

        for (int i = 0; i < candidates.Count && coming.Count < size; i++)
        {
            candidates[i].called = true;
            coming.Add(candidates[i]);
        }
        if (coming.Count == 0) return;

        // Give each fish its own spot in a gentle curved row in front of the player.
        int n = coming.Count;
        for (int i = 0; i < n; i++)
        {
            float x = (i - (n - 1) * 0.5f) * rowSpacing;
            float y = (i % 2 == 0 ? -0.12f : 0.12f) - 0.1f;
            float z = rowDistance + Mathf.Abs(x) * 0.25f; // outer fish slightly further back, like an arc
            coming[i].hoverOffset = new Vector3(x, y, z);
        }

        group = g;
        groupSize = coming.Count;
        eatenAtGroupStart = totalEaten;
        eatenThisGroup = 0;
        darkTimer = 0f;
    }

    void UpdateGroup()
    {
        // Count this group's fish that have been eaten (eaten fish are destroyed).
        int eaten = 0;
        foreach (EdibleFish f in coming) if (f == null) eaten++;
        eatenThisGroup = eaten;

        // Light switched off: the fish lose interest and swim away.
        if (lightLevel < lowAbove)
        {
            darkTimer += Time.deltaTime;
            if (darkTimer >= giveUpAfter) { EndGroup(false); return; }
        }
        else darkTimer = 0f;

        // Bite sizes: big group = 3 first, then the rest; small group = all of them in one bite.
        if (eater != null)
        {
            int left = groupSize - eaten;
            eater.BiteOverride = group == Group.Bright && eaten == 0 ? Mathf.Min(firstBiteOfBigGroup, left) : Mathf.Max(1, left);
        }

        if (eaten >= RequiredForGroup()) EndGroup(true);
    }

    int RequiredForGroup()
    {
        if (group == Group.Low) return Mathf.Min(lowFishToUnlockBright, groupSize);
        return groupSize;
    }

    void EndGroup(bool finished)
    {
        if (finished)
        {
            if (group == Group.Bright && groupSize >= brightGroup) brightLocked = true;  // ate 5: now they must dim
            if (group == Group.Low) brightLocked = false;                                 // ate 2 on low: bright works again
        }

        // Any of this group's fish still swimming go back to wandering.
        foreach (EdibleFish f in coming) if (f != null) f.called = false;
        coming.Clear();
        group = Group.None;
        if (eater != null) eater.BiteOverride = 0;
    }

    int CountComing()
    {
        int n = 0;
        foreach (EdibleFish f in coming) if (f != null) n++;
        return n;
    }

    void RevealGoal()
    {
        goalReached = true;
        foreach (GameObject g in revealAfterEating) if (g != null) g.SetActive(true);
        onGoalReached?.Invoke();
    }

    float LightLevel()
    {
        ArduinoSerial arduino = ArduinoSerial.Active;
        if (arduino != null && arduino.IsConnected) return arduino.Brightness01;
        return player != null ? player.brightnessWhenDisconnected : 1f;
    }
}
