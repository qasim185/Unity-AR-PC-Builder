using System.IO;
using UnityEditor;
using UnityEngine;

namespace Building.Editor
{
    public static class NormalizeMotherboardsUtility
    {
        [MenuItem("PCBuilder/Normalize All Motherboard Meshes")]
        public static void NormalizeAllMotherboards()
        {
            string[] moboPrefabs = new[]
            {
                "Assets/Models/Motherboards/ASUS ROG MAXIMUS IX FORMULA.prefab",
                "Assets/Models/Motherboards/ASUS ROG STRIX B550-A GAMING.prefab",
                "Assets/Models/Motherboards/ASUS ROG STRIX X570-E GAMING.prefab",
                "Assets/Models/Motherboards/ASUS ROG STRIX Z490-E GAMING.prefab",
                "Assets/Models/Motherboards/ASUS TUF GAMING B660M-PLUS WIFI D4.prefab",
                "Assets/Models/Motherboards/MSI B450 TOMAHAWK MAX.prefab",
                "Assets/Models/Motherboards/NZXT N7 Z490.prefab"
            };

            string outputDir = "Assets/Models/Motherboards/NormalizedMeshes";
            if (!AssetDatabase.IsValidFolder(outputDir))
            {
                AssetDatabase.CreateFolder("Assets/Models/Motherboards", "NormalizedMeshes");
            }

            foreach (var prefabPath in moboPrefabs)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                {
                    Debug.LogWarning($"[NormalizeMotherboards] Could not load: {prefabPath}");
                    continue;
                }

                var mf = prefab.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                var origMesh = mf.sharedMesh;
                string meshAssetPath = $"{outputDir}/{prefab.name}_NormalizedMesh.asset";

                // Check if already created or create new
                var newMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);
                if (newMesh == null)
                {
                    newMesh = new Mesh();
                    newMesh.name = $"{prefab.name}_Normalized";
                    AssetDatabase.CreateAsset(newMesh, meshAssetPath);
                }

                var verts = origMesh.vertices;
                var norms = origMesh.normals;
                var tangents = origMesh.tangents;
                var uvs = origMesh.uv;
                var colors = origMesh.colors;

                // Flip X coordinate of vertices and normals
                for (int i = 0; i < verts.Length; i++)
                {
                    verts[i].x = -verts[i].x;
                    if (norms != null && i < norms.Length) norms[i].x = -norms[i].x;
                    if (tangents != null && i < tangents.Length) tangents[i].x = -tangents[i].x;
                }

                newMesh.Clear();
                newMesh.subMeshCount = origMesh.subMeshCount;
                newMesh.vertices = verts;
                if (norms != null && norms.Length > 0) newMesh.normals = norms;
                if (tangents != null && tangents.Length > 0) newMesh.tangents = tangents;
                if (uvs != null && uvs.Length > 0) newMesh.uv = uvs;
                if (colors != null && colors.Length > 0) newMesh.colors = colors;

                // Reverse triangle winding order for each submesh so backface culling is correct
                for (int s = 0; s < origMesh.subMeshCount; s++)
                {
                    var indices = origMesh.GetIndices(s);
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        int temp = indices[i];
                        indices[i] = indices[i + 2];
                        indices[i + 2] = temp;
                    }
                    newMesh.SetIndices(indices, MeshTopology.Triangles, s);
                }

                newMesh.RecalculateBounds();
                EditorUtility.SetDirty(newMesh);

                // Update the prefab instance
                string prefabInstancePath = AssetDatabase.GetAssetPath(prefab);
                using (var scope = new PrefabUtility.EditPrefabContentsScope(prefabInstancePath))
                {
                    var root = scope.prefabContentsRoot;
                    var rootMf = root.GetComponent<MeshFilter>();
                    if (rootMf != null) rootMf.sharedMesh = newMesh;

                    var pto = root.GetComponent<Building.PartTransformOffset>();
                    if (pto == null) pto = root.AddComponent<Building.PartTransformOffset>();
                    pto.positionOffset = Vector3.zero;
                    pto.rotationOffset = Vector3.zero;
                    pto.scaleMultiplier = Vector3.one;

                    root.transform.localScale = Vector3.one;
                    root.transform.localRotation = Quaternion.identity;
                }

                Debug.Log($"[NormalizeMotherboards] Successfully normalized and saved: {prefab.name}");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
    }
}
