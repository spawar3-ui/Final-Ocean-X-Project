using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click: replaces the BleachedCoral model inside each "Bleached Coral N" in the
/// "Bleached Coral (8)" prefab with the Squid04 model. Everything else stays exactly as it was:
/// the Ocean Pickup script, the collider, Glow Light, Glow Halo, names and positions.
/// Menu: Tools > Ocean X > Replace Bleached Coral Model With Squid04
/// </summary>
public static class ReplaceBleachedCoralModel
{
    const string PrefabPath = "Assets/Prefabs/Bleached Coral (8).prefab";
    const string NewModelPath = "Assets/Prefabs/Squid04.fbx";

    [MenuItem("Tools/Ocean X/Replace Bleached Coral Model With Squid04")]
    static void Replace()
    {
        GameObject newModel = AssetDatabase.LoadAssetAtPath<GameObject>(NewModelPath);
        if (newModel == null) { EditorUtility.DisplayDialog("Replace model", "Couldn't find " + NewModelPath, "OK"); return; }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) { EditorUtility.DisplayDialog("Replace model", "Couldn't find " + PrefabPath, "OK"); return; }

        if (!EditorUtility.DisplayDialog("Replace model",
            "Replace the coral model in all 8 Bleached Corals with Squid04?\n\nScripts, colliders and glow lights stay the same.",
            "Replace", "Cancel"))
            return;

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        int replaced = 0;
        try
        {
            foreach (Transform coral in root.transform)
            {
                Transform oldModel = FindOldModel(coral);
                if (oldModel == null) continue;

                // Size of the old model, so the squid fits the same space (and the same trigger/collider).
                Bounds oldBounds = RendererBounds(oldModel);

                GameObject squid = (GameObject)PrefabUtility.InstantiatePrefab(newModel, coral);
                squid.name = "Squid04";
                squid.transform.localPosition = oldModel.localPosition;
                squid.transform.localRotation = oldModel.localRotation;
                squid.transform.localScale = Vector3.one;

                Bounds newBounds = RendererBounds(squid.transform);
                float oldSize = Mathf.Max(oldBounds.size.x, oldBounds.size.y, oldBounds.size.z);
                float newSize = Mathf.Max(newBounds.size.x, newBounds.size.y, newBounds.size.z);
                if (oldSize > 0.0001f && newSize > 0.0001f)
                    squid.transform.localScale = Vector3.one * (oldSize / newSize);

                // Centre the squid where the coral was.
                Bounds fitted = RendererBounds(squid.transform);
                squid.transform.position += oldBounds.center - fitted.center;

                squid.transform.SetSiblingIndex(oldModel.GetSiblingIndex());
                Object.DestroyImmediate(oldModel.gameObject);
                replaced++;
            }

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        EditorUtility.DisplayDialog("Replace model", $"Replaced the model in {replaced} Bleached Coral(s) with Squid04.", "OK");
    }

    /// <summary>The child that is the coral model (not Glow Light / Glow Halo).</summary>
    static Transform FindOldModel(Transform coral)
    {
        foreach (Transform child in coral)
        {
            if (child.name.StartsWith("Glow")) continue;
            if (child.GetComponentInChildren<Renderer>() != null) return child;
        }
        return null;
    }

    static Bounds RendererBounds(Transform t)
    {
        Renderer[] rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }
}
