// Положить в папку Assets/Editor/
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class MeshCombinerTool
{
    [MenuItem("Tools/Combine Selected Into One Mesh")]
    static void Combine()
    {
        var root = Selection.activeGameObject;
        if (!root) return;

        // 1. Группируем все сабмеши по материалу
        var byMat = new Dictionary<Material, List<CombineInstance>>();
        var toLocal = root.transform.worldToLocalMatrix;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (!mr || !mf.sharedMesh) continue;
            var mats = mr.sharedMaterials;
            for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
            {
                var mat = mats[Mathf.Min(s, mats.Length - 1)];
                if (!mat) continue;
                if (!byMat.TryGetValue(mat, out var list)) byMat[mat] = list = new List<CombineInstance>();
                list.Add(new CombineInstance
                {
                    mesh = mf.sharedMesh,
                    subMeshIndex = s,
                    transform = toLocal * mf.transform.localToWorldMatrix
                });
            }
        }

        // 2. Каждый материал — в свой кусок, затем куски — сабмешами в итоговый меш
        var parts = new List<CombineInstance>();
        foreach (var list in byMat.Values)
        {
            var part = new Mesh { indexFormat = IndexFormat.UInt32 };
            part.CombineMeshes(list.ToArray(), true, true);
            parts.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
        }
        var result = new Mesh { name = root.name + "_Combined", indexFormat = IndexFormat.UInt32 };
        result.CombineMeshes(parts.ToArray(), false, true);
        foreach (var p in parts) Object.DestroyImmediate(p.mesh);
        result.RecalculateBounds();
        Unwrapping.GenerateSecondaryUVSet(result); // новые UV для лайтмап, старые бы перекрывались

        // 3. Сохраняем ассет и создаём объект на месте кластера
        string path = EditorUtility.SaveFilePanelInProject("Save combined mesh", result.name, "asset", "");
        if (string.IsNullOrEmpty(path)) return;
        AssetDatabase.CreateAsset(result, path);

        var go = new GameObject(result.name);
        go.transform.SetParent(root.transform.parent, false);
        go.transform.localPosition = root.transform.localPosition;
        go.transform.localRotation = root.transform.localRotation;
        go.transform.localScale = root.transform.localScale;
        go.AddComponent<MeshFilter>().sharedMesh = result;
        go.AddComponent<MeshRenderer>().sharedMaterials = byMat.Keys.ToArray();
        Undo.RegisterCreatedObjectUndo(go, "Combine Meshes");
        Undo.RecordObject(root, "Disable source");
        root.SetActive(false);
        Selection.activeGameObject = go;
    }
}