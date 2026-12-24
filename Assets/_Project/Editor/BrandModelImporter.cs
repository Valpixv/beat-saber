using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BoothSaber.EditorTools
{
    /// <summary>
    /// Turns any model (FBX, OBJ, or GLB with glTFast installed) into a game-ready prefab: skinned meshes baked, all
    /// parts merged into one readable mesh (so live slicing cuts the whole model), centred, scaled to fit, and with
    /// materials that need no scene lights. The Brand Wizard calls this when a model is dropped on it.
    /// </summary>
    public static class BrandModelImporter
    {
        public const int TriBudget = 3000;

        public enum Kind { Block, Bomb, Saber }

        [MenuItem("Booth Saber/Import Selected Model as Block")]
        static void ImportSelected()
        {
            var src = Selection.activeObject as GameObject;
            if (!src) { EditorUtility.DisplayDialog("Import model", "Select a model in the Project window first.", "OK"); return; }
            var warnings = new List<string>();
            var p = Import(src, BrandFolders.Root + "/" + BrandFolders.DefaultFolder + "/models", Kind.Block, warnings);
            Selection.activeObject = p;
            EditorUtility.DisplayDialog("Import model", p ? "Saved " + AssetDatabase.GetAssetPath(p) + "\n\n" + string.Join("\n", warnings) : string.Join("\n", warnings), "OK");
        }

        /// <summary>Returns the prefab, or null with the reason in warnings.</summary>
        public static GameObject Import(GameObject src, string outDir, Kind kind, List<string> warnings)
        {
            string srcPath = AssetDatabase.GetAssetPath(src);
            if (AssetImporter.GetAtPath(srcPath) is ModelImporter mi && !mi.isReadable)
            {
                mi.isReadable = true;
                mi.SaveAndReimport();
                src = AssetDatabase.LoadAssetAtPath<GameObject>(srcPath);
            }

            var inst = Object.Instantiate(src);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var temp = new List<Mesh>();
            try
            {
                // One submesh per material, so the merged model needs as few draw calls as it has materials.
                var groups = new Dictionary<Material, List<CombineInstance>>();
                var order = new List<Material>();
                void Add(Mesh mesh, Material[] mats, Matrix4x4 m)
                {
                    for (int i = 0; i < mesh.subMeshCount; i++)
                    {
                        if (mesh.GetTopology(i) != MeshTopology.Triangles) continue;
                        var mat = mats.Length > 0 ? mats[Mathf.Min(i, mats.Length - 1)] : null;
                        if (!mat) mat = Assets.Lit;
                        if (!groups.TryGetValue(mat, out var list)) { groups[mat] = list = new List<CombineInstance>(); order.Add(mat); }
                        list.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = m });
                    }
                }
                foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
                {
                    var r = mf.GetComponent<MeshRenderer>();
                    if (mf.sharedMesh && r && r.enabled) Add(mf.sharedMesh, r.sharedMaterials, mf.transform.localToWorldMatrix);
                }
                foreach (var sk in inst.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!sk.sharedMesh) continue;
                    var baked = new Mesh();
                    temp.Add(baked);
                    sk.BakeMesh(baked, true);
                    Add(baked, sk.sharedMaterials, sk.transform.localToWorldMatrix);
                }
                if (order.Count == 0) { warnings.Add("The model has no meshes."); return null; }

                var perMat = new List<CombineInstance>();
                var tris = new Dictionary<Material, int>();
                foreach (var mat in order)
                {
                    var part = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    temp.Add(part);
                    part.CombineMeshes(groups[mat].ToArray(), true, true);
                    tris[mat] = (int)part.GetIndexCount(0) / 3;
                    perMat.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
                }
                // Biggest material first: cut pieces are drawn with the first one.
                var idx = new List<int>();
                for (int i = 0; i < order.Count; i++) idx.Add(i);
                idx.Sort((a, b) => tris[order[b]].CompareTo(tris[order[a]]));
                var sorted = idx.ConvertAll(i => perMat[i]);
                var sortedMats = idx.ConvertAll(i => order[i]);

                var mesh = new Mesh { name = src.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(sorted.ToArray(), false, false);
                if (mesh.normals.Length != mesh.vertexCount) mesh.RecalculateNormals();
                if (mesh.vertexCount < 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
                Fit(mesh, kind);

                Directory.CreateDirectory(outDir);
                string stem = $"{outDir}/{src.name}_{kind}";
                AssetDatabase.DeleteAsset(stem + ".prefab");
                AssetDatabase.DeleteAsset(stem + "_mesh.asset");
                AssetDatabase.CreateAsset(mesh, stem + "_mesh.asset");
                var outMats = new Material[sortedMats.Count];
                for (int i = 0; i < outMats.Length; i++)
                {
                    outMats[i] = ConvertMaterial(sortedMats[i]);
                    string mp = $"{stem}_mat{i}.mat";
                    AssetDatabase.DeleteAsset(mp);
                    AssetDatabase.CreateAsset(outMats[i], mp);
                }

                var root = new GameObject(src.name + "_" + kind);
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = root.AddComponent<MeshRenderer>();
                mr.sharedMaterials = outMats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, stem + ".prefab");
                Object.DestroyImmediate(root);
                AssetDatabase.SaveAssets();

                int total = 0; foreach (var t in tris.Values) total += t;
                if (total > TriBudget) warnings.Add($"{total} triangles, over the {TriBudget} budget. Simplify it in Blender (Decimate) or it may slow the headset down.");
                if (mesh.vertexCount > 6000) warnings.Add("Too heavy to slice live: the whole model is flung when cut.");
                if (outMats.Length > 3) warnings.Add($"{outMats.Length} materials: each one is an extra draw call per block. 1-2 is best.");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(inst);
                foreach (var m in temp) Object.DestroyImmediate(m);
            }
        }

        /// <summary>Blocks and bombs: centred, longest side 0.45 / 0.4 m. Sabers: longest side along +Z, blade tip at 1 m.</summary>
        static void Fit(Mesh mesh, Kind kind)
        {
            mesh.RecalculateBounds();
            var b = mesh.bounds;
            float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z), 1e-5f);
            Matrix4x4 m;
            if (kind == Kind.Saber)
            {
                var turn = b.size.y >= b.size.x && b.size.y >= b.size.z ? Quaternion.Euler(90, 0, 0)
                         : b.size.x >= b.size.z ? Quaternion.Euler(0, -90, 0) : Quaternion.identity;
                const float grip = 0.2f;
                float s = (Cfg.BladeLength + grip) / longest;
                m = Matrix4x4.Translate(new Vector3(0, 0, (Cfg.BladeLength - grip) * 0.5f)) * Matrix4x4.TRS(Vector3.zero, turn, Vector3.one * s) * Matrix4x4.Translate(-b.center);
            }
            else
            {
                float s = (kind == Kind.Bomb ? 0.4f : Cfg.NoteVisual) / longest;
                m = Matrix4x4.Scale(Vector3.one * s) * Matrix4x4.Translate(-b.center);
            }
            var v = mesh.vertices; var n = mesh.normals;
            for (int i = 0; i < v.Length; i++) { v[i] = m.MultiplyPoint3x4(v[i]); n[i] = m.MultiplyVector(n[i]).normalized; }
            mesh.vertices = v; mesh.normals = n;
            mesh.tangents = null; mesh.colors = null;
            mesh.RecalculateBounds();
        }

        /// <summary>The game has no scene lights (cheap on Quest), so models use the game's own fake-lit shader.</summary>
        static Material ConvertMaterial(Material src)
        {
            var m = new Material(Assets.LitShader) { name = src.name };
            Color c = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : src.HasProperty("_Color") ? src.GetColor("_Color")
                    : src.HasProperty("baseColorFactor") ? src.GetColor("baseColorFactor") : Color.white;
            Texture t = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : src.HasProperty("_MainTex") ? src.GetTexture("_MainTex")
                      : src.HasProperty("baseColorTexture") ? src.GetTexture("baseColorTexture") : null;
            c.a = 1f;
            m.SetColor("_Color", c);
            if (t) m.mainTexture = t;
            m.SetFloat("_Emission", 0.15f);
            return m;
        }
    }
}
