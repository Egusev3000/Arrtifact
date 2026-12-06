#if UNITY_EDITOR
using System.IO;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class WorldItemPrefabBuilder
{
    private const string ResourcesDir = "Assets/Resources";
    private const string PrefabPath = "Assets/Resources/WorldItem.prefab";

    static WorldItemPrefabBuilder()
    {
        EditorApplication.delayCall += EnsureWorldItemPrefab;
    }

    [MenuItem("Arrtifact/Rebuild WorldItem Prefab")]
    public static void EnsureWorldItemPrefab()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        if (!Directory.Exists(ResourcesDir))
        {
            Directory.CreateDirectory(ResourcesDir);
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            GameObject temp = new GameObject("WorldItem");
            SphereCollider col = temp.AddComponent<SphereCollider>();
            col.radius = 0.35f;

            temp.AddComponent<NetworkObject>();
            temp.AddComponent<WorldItem>();

            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            visual.name = "SphereVisual";
            visual.transform.SetParent(temp.transform, false);
            visual.transform.localScale = Vector3.one * 0.45f;
            Object.DestroyImmediate(visual.GetComponent<Collider>());

            prefab = PrefabUtility.SaveAsPrefabAsset(temp, PrefabPath);
            Object.DestroyImmediate(temp);
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
