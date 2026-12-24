using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Runtime plane slicer for convex meshes (primitive notes and normalized brand models).
    /// Outputs two meshes, each with submesh 0 = original surface and submesh 1 = cap (for the glowing cut face).
    /// Allocation-free after warm-up: reuses lists and the output Mesh objects.
    /// Drop-in alternative: EzySlice (MIT) for concave models.
    /// </summary>
    public static class MeshSlicer
    {
        class Side
        {
            public readonly List<Vector3> v = new List<Vector3>(256);
            public readonly List<Vector3> n = new List<Vector3>(256);
            public readonly List<Vector2> uv = new List<Vector2>(256);
            public readonly List<int> tri = new List<int>(512);
            public readonly List<int> cap = new List<int>(128);
            public void Clear() { v.Clear(); n.Clear(); uv.Clear(); tri.Clear(); cap.Clear(); }
        }

        static readonly Side pos = new Side(), neg = new Side();
        static readonly List<Vector3> capPts = new List<Vector3>(64);
        static readonly List<Vector3> srcV = new List<Vector3>(), srcN = new List<Vector3>();
        static readonly List<Vector2> srcUV = new List<Vector2>();
        static readonly List<int> srcT = new List<int>();
        static readonly Vector3[] polyP = new Vector3[4], polyN = new Vector3[4];
        static readonly Vector2[] polyUV = new Vector2[4];
        static readonly Vector3[] P = new Vector3[3], N = new Vector3[3];
        static readonly Vector2[] U = new Vector2[3];
        static readonly float[] D = new float[3];
        static readonly List<float> angles = new List<float>(64);
        static readonly List<int> order = new List<int>(64);

        /// <summary>Slice src by plane (mesh-local normal/point). Returns false if the plane misses the mesh.</summary>
        public static bool Slice(Mesh src, Vector3 normal, Vector3 point, Mesh outPos, Mesh outNeg)
        {
            if (src == null || !src.isReadable) return false;
            normal.Normalize();
            pos.Clear(); neg.Clear(); capPts.Clear();
            src.GetVertices(srcV);
            src.GetNormals(srcN);
            src.GetUVs(0, srcUV);
            bool hasN = srcN.Count == srcV.Count, hasUV = srcUV.Count == srcV.Count;

            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                srcT.Clear();
                src.GetTriangles(srcT, sm);
                for (int i = 0; i < srcT.Count; i += 3)
                {
                    int a = srcT[i], b = srcT[i + 1], c = srcT[i + 2];
                    float da = Vector3.Dot(srcV[a] - point, normal);
                    float db = Vector3.Dot(srcV[b] - point, normal);
                    float dc = Vector3.Dot(srcV[c] - point, normal);
                    Vector3 na = hasN ? srcN[a] : Vector3.up, nb = hasN ? srcN[b] : Vector3.up, nc = hasN ? srcN[c] : Vector3.up;
                    Vector2 ua = hasUV ? srcUV[a] : Vector2.zero, ub = hasUV ? srcUV[b] : Vector2.zero, uc = hasUV ? srcUV[c] : Vector2.zero;

                    if (da >= 0 && db >= 0 && dc >= 0) { AddTri(pos, srcV[a], srcV[b], srcV[c], na, nb, nc, ua, ub, uc); continue; }
                    if (da <= 0 && db <= 0 && dc <= 0) { AddTri(neg, srcV[a], srcV[b], srcV[c], na, nb, nc, ua, ub, uc); continue; }

                    Clip(pos, 1f, srcV[a], srcV[b], srcV[c], na, nb, nc, ua, ub, uc, da, db, dc, true);
                    Clip(neg, -1f, srcV[a], srcV[b], srcV[c], na, nb, nc, ua, ub, uc, da, db, dc, false);
                }
            }

            if (pos.tri.Count == 0 || neg.tri.Count == 0 || capPts.Count < 3) return false;

            BuildCap(pos, -normal, normal);
            BuildCap(neg, normal, normal);
            Write(pos, outPos);
            Write(neg, outNeg);
            return true;
        }

        static void AddTri(Side s, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            int i = s.v.Count;
            s.v.Add(a); s.v.Add(b); s.v.Add(c);
            s.n.Add(na); s.n.Add(nb); s.n.Add(nc);
            s.uv.Add(ua); s.uv.Add(ub); s.uv.Add(uc);
            s.tri.Add(i); s.tri.Add(i + 1); s.tri.Add(i + 2);
        }

        /// <summary>Sutherland–Hodgman clip of one triangle against one half-space, keeping vertex order.</summary>
        static void Clip(Side s, float sign, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc,
                         Vector2 ua, Vector2 ub, Vector2 uc, float da, float db, float dc, bool collectCap)
        {
            int count = 0;
            P[0] = a; P[1] = b; P[2] = c;
            N[0] = na; N[1] = nb; N[2] = nc;
            U[0] = ua; U[1] = ub; U[2] = uc;
            D[0] = da * sign; D[1] = db * sign; D[2] = dc * sign;
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3;
                bool inI = D[i] >= 0, inJ = D[j] >= 0;
                if (inI) { polyP[count] = P[i]; polyN[count] = N[i]; polyUV[count] = U[i]; count++; }
                if (inI != inJ)
                {
                    float t = D[i] / (D[i] - D[j]);
                    var ip = Vector3.Lerp(P[i], P[j], t);
                    polyP[count] = ip;
                    polyN[count] = Vector3.Lerp(N[i], N[j], t).normalized;
                    polyUV[count] = Vector2.Lerp(U[i], U[j], t);
                    count++;
                    if (collectCap) capPts.Add(ip);
                }
            }
            for (int k = 1; k + 1 < count; k++)
                AddTri(s, polyP[0], polyP[k], polyP[k + 1], polyN[0], polyN[k], polyN[k + 1], polyUV[0], polyUV[k], polyUV[k + 1]);
        }

        static void BuildCap(Side s, Vector3 faceNormal, Vector3 planeNormal)
        {
            // Unique-ish points sorted by angle around the centroid.
            Vector3 centroid = Vector3.zero;
            foreach (var p in capPts) centroid += p;
            centroid /= capPts.Count;
            Vector3 u = Vector3.Cross(planeNormal, Mathf.Abs(planeNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(planeNormal, u);
            angles.Clear(); order.Clear();
            for (int i = 0; i < capPts.Count; i++)
            {
                Vector3 d = capPts[i] - centroid;
                angles.Add(Mathf.Atan2(Vector3.Dot(d, w), Vector3.Dot(d, u)));
                order.Add(i);
            }
            // insertion sort (tiny lists, no allocation)
            for (int i = 1; i < order.Count; i++)
            {
                int key = order[i]; float ka = angles[key]; int j = i - 1;
                while (j >= 0 && angles[order[j]] > ka) { order[j + 1] = order[j]; j--; }
                order[j + 1] = key;
            }

            int c0 = s.v.Count;
            s.v.Add(centroid); s.n.Add(faceNormal); s.uv.Add(new Vector2(0.5f, 0.5f));
            for (int k = 0; k < order.Count; k++)
            {
                Vector3 p = capPts[order[k]];
                s.v.Add(p); s.n.Add(faceNormal);
                Vector3 d = p - centroid;
                s.uv.Add(new Vector2(Vector3.Dot(d, u), Vector3.Dot(d, w)) + new Vector2(0.5f, 0.5f));
            }
            int m = order.Count;
            for (int k = 0; k < m; k++)
            {
                int i1 = c0 + 1 + k, i2 = c0 + 1 + (k + 1) % m;
                Vector3 fn = Vector3.Cross(s.v[i1] - s.v[c0], s.v[i2] - s.v[c0]);
                if (Vector3.Dot(fn, faceNormal) >= 0) { s.cap.Add(c0); s.cap.Add(i1); s.cap.Add(i2); }
                else { s.cap.Add(c0); s.cap.Add(i2); s.cap.Add(i1); }
            }
        }

        static void Write(Side s, Mesh m)
        {
            m.Clear();
            m.SetVertices(s.v);
            m.SetNormals(s.n);
            m.SetUVs(0, s.uv);
            m.subMeshCount = 2;
            m.SetTriangles(s.tri, 0);
            m.SetTriangles(s.cap, 1);
            m.RecalculateBounds();
        }
    }
}
