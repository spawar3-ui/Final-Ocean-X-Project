using UnityEngine;

/*
PLAY AREA BOUNDARY - invisible walls that keep the player inside an area.

When the game starts, this builds invisible walls around a box (sides, and optionally the
top and bottom). The player's CharacterController can't swim through them, so they can't
wander off into the dark where there's nothing to find their way back by.

SETUP
1. GameObject > Create Empty, name it "Play Area Boundary", add this script.
2. Move it to the middle of the area the player should stay in.
3. Set "Area Size". Select the object to see the boundary as a green box in the Scene view
   (always shown faintly, bright when selected). Make sure the player starts inside it.
4. Press Play. The walls are invisible and only exist while playing.
*/
public class PlayAreaBoundary : MonoBehaviour
{
    [Tooltip("Size of the area the player must stay inside (metres).")]
    public Vector3 areaSize = new Vector3(60f, 20f, 60f);
    [Tooltip("How thick the invisible walls are. Thicker = harder to slip through at speed.")]
    public float wallThickness = 2f;

    [Header("Which Sides")]
    public bool sides = true;
    [Tooltip("A ceiling, so the player can't swim up and away (e.g. out of the water).")]
    public bool ceiling = true;
    [Tooltip("A floor. Usually not needed if the seabed already has a collider.")]
    public bool floor = false;

    [Header("Editor")]
    public Color gizmoColor = new Color(0.2f, 1f, 0.4f, 1f);

    void Start()
    {
        Vector3 h = areaSize * 0.5f;
        float t = Mathf.Max(0.1f, wallThickness);
        Vector3 s = areaSize;

        if (sides)
        {
            MakeWall("Wall +X", new Vector3(h.x + t * 0.5f, 0f, 0f), new Vector3(t, s.y + t * 2f, s.z + t * 2f));
            MakeWall("Wall -X", new Vector3(-h.x - t * 0.5f, 0f, 0f), new Vector3(t, s.y + t * 2f, s.z + t * 2f));
            MakeWall("Wall +Z", new Vector3(0f, 0f, h.z + t * 0.5f), new Vector3(s.x + t * 2f, s.y + t * 2f, t));
            MakeWall("Wall -Z", new Vector3(0f, 0f, -h.z - t * 0.5f), new Vector3(s.x + t * 2f, s.y + t * 2f, t));
        }
        if (ceiling) MakeWall("Ceiling", new Vector3(0f, h.y + t * 0.5f, 0f), new Vector3(s.x + t * 2f, t, s.z + t * 2f));
        if (floor) MakeWall("Floor", new Vector3(0f, -h.y - t * 0.5f, 0f), new Vector3(s.x + t * 2f, t, s.z + t * 2f));
    }

    void MakeWall(string wallName, Vector3 localCentre, Vector3 size)
    {
        GameObject wall = new GameObject(wallName);
        wall.transform.SetParent(transform, false);
        wall.transform.localPosition = localCentre;
        BoxCollider box = wall.AddComponent<BoxCollider>();
        box.size = size;   // a collider only, no mesh, so it's invisible
    }

    void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 0.15f);
        Gizmos.DrawWireCube(Vector3.zero, areaSize);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = gizmoColor;
        Gizmos.DrawWireCube(Vector3.zero, areaSize);
        Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 0.05f);
        Gizmos.DrawCube(Vector3.zero, areaSize);
    }
}
