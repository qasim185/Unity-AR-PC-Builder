#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PCBuilder.Editor
{
    /// <summary>
    /// Removes coplanar overlapping duplicate triangles (Z-fighting geometry) and degenerate triangles
    /// from RTX_3060Ti normalized meshes so the GPU never flickers on PC or mobile.
    /// </summary>
    public static class FixRTX3060TiGeometryUtility
    {
        private static readonly string[] TargetMeshPaths =
        {
            "Assets/Models/Graphic Card/NormalizedMeshes/RTX_3060Ti_Body_FlippedX.asset",
            "Assets/Models/Graphic Card/NormalizedMeshes/RTX_3060Ti_Fan1_FlippedX.asset",
            "Assets/Models/Graphic Card/NormalizedMeshes/RTX_3060Ti_Fan2_FlippedX.asset"
        };

        private struct QuantizedTriKey : IEquatable<QuantizedTriKey>
        {
            public long a, b, c;

            public QuantizedTriKey(Vector3 v0, Vector3 v1, Vector3 v2)
            {
                long k0 = PackVertex(v0);
                long k1 = PackVertex(v1);
                long k2 = PackVertex(v2);

                // Sort ascending so both identical and reversed-winding coincident triangles share the exact same key
                if (k0 > k1) (k0, k1) = (k1, k0);
                if (k1 > k2) (k1, k2) = (k2, k1);
                if (k0 > k1) (k0, k1) = (k1, k0);

                a = k0;
                b = k1;
                c = k2;
            }

            private static long PackVertex(Vector3 v)
            {
                // Quantize to 0.1mm precision (10000 units per meter)
                long qx = (long)Mathf.Round(v.x * 10000f) + 100000L;
                long qy = (long)Mathf.Round(v.y * 10000f) + 100000L;
                long qz = (long)Mathf.Round(v.z * 10000f) + 100000L;
                return (qx << 42) | ((qy & 0x1FFFFFL) << 21) | (qz & 0x1FFFFFL);
            }

            public bool Equals(QuantizedTriKey other) => a == other.a && b == other.b && c == other.c;
            public override bool Equals(object obj) => obj is QuantizedTriKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(a, b, c);
        }

        [MenuItem("Tools/PC Builder/Fix RTX 3060 Ti Flickering Geometry")]
        public static void CleanRTX3060TiMeshes()
        {
            int totalRemoved = 0;
            int totalDegenerate = 0;

            foreach (string path in TargetMeshPaths)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh == null)
                {
                    Debug.LogWarning($"[FixRTX3060TiGeometry] Mesh not found: {path}");
                    continue;
                }

                Vector3[] verts = mesh.vertices;
                var seenAcrossMesh = new HashSet<QuantizedTriKey>();
                int removedInMesh = 0;
                int degenInMesh = 0;

                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    int[] tris = mesh.GetTriangles(sub);
                    var cleaned = new List<int>(tris.Length);

                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int i0 = tris[i];
                        int i1 = tris[i + 1];
                        int i2 = tris[i + 2];

                        if (i0 == i1 || i1 == i2 || i0 == i2)
                        {
                            degenInMesh++;
                            continue;
                        }

                        Vector3 v0 = verts[i0];
                        Vector3 v1 = verts[i1];
                        Vector3 v2 = verts[i2];

                        // Skip truly zero-area degenerate slivers only (preserve sub-millimeter heatsink fins)
                        if (Vector3.Cross(v1 - v0, v2 - v0).sqrMagnitude < 1e-18f)
                        {
                            degenInMesh++;
                            continue;
                        }

                        var key = new QuantizedTriKey(v0, v1, v2);
                        if (!seenAcrossMesh.Add(key))
                        {
                            // Overlapping coincident triangle (Z-fighting duplicate!) — remove it!
                            removedInMesh++;
                            continue;
                        }

                        cleaned.Add(i0);
                        cleaned.Add(i1);
                        cleaned.Add(i2);
                    }

                    mesh.SetTriangles(cleaned, sub);
                }

                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                totalRemoved += removedInMesh;
                totalDegenerate += degenInMesh;
                Debug.Log($"[FixRTX3060TiGeometry] Cleaned {mesh.name}: removed {removedInMesh} overlapping Z-fighting tris + {degenInMesh} degenerate tris.");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[FixRTX3060TiGeometry] DONE! Total removed: {totalRemoved} overlapping tris, {totalDegenerate} degenerate tris.");
        }
    }
}
#endif
