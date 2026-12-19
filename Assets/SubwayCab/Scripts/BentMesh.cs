using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// Shows a straight asset mesh (rail, tunnel section, cable run) bent along a curve, so curved track is made of
    /// real curved pieces instead of straight ones laid at angles. Placed in the scene at the start of its stretch of
    /// curve, facing along the track; works in the editor and at runtime. Identical pieces share one bent mesh.
    /// The source mesh's model needs Read/Write enabled for builds (already set for the meshes used here).
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class BentMesh : MonoBehaviour
    {
        public Mesh source;
        [Tooltip("Curve radius in metres. Positive bends to the right, negative to the left.")]
        public float radius = 150f;
        [Tooltip("Length of track this piece covers, measured along the curve (metres).")]
        public float arcLength = 6f;
        [Tooltip("Shift applied to the source mesh before bending (e.g. to centre a tunnel tube on the track).")]
        public Vector3 offset;
        [Tooltip("Turn the source mesh around Y before bending (degrees).")]
        public float yaw;

        // bent meshes shared between identical pieces: source mesh -> (bend settings -> bent mesh)
        static readonly Dictionary<Mesh, Dictionary<string, Mesh>> Cache = new Dictionary<Mesh, Dictionary<string, Mesh>>();

        void OnEnable() { Rebuild(); }
        void OnValidate() { if (isActiveAndEnabled) Rebuild(); }

        public void Rebuild()
        {
            if (source == null) return;
            string key = $"{radius:F3}|{arcLength:F3}|{offset.x:F3},{offset.y:F3},{offset.z:F3}|{yaw:F1}";
            if (!Cache.TryGetValue(source, out var bySettings))
            {
                bySettings = new Dictionary<string, Mesh>();
                Cache[source] = bySettings;
            }
            if (!bySettings.TryGetValue(key, out var mesh) || mesh == null)
            {
                mesh = Bend();
                if (mesh == null) return;
                bySettings[key] = mesh;
            }
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        Mesh Bend()
        {
            if (!source.isReadable)
            {
                Debug.LogWarning($"[SubwayCab] {source.name} is not readable; enable Read/Write on its model to bend it.", this);
                return null;
            }
            var pre = Matrix4x4.TRS(offset, Quaternion.Euler(0f, yaw, 0f), Vector3.one);
            var v = source.vertices;
            var n = source.normals;
            var t = source.tangents;

            float zMin = float.MaxValue, zMax = float.MinValue;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = pre.MultiplyPoint3x4(v[i]);
                zMin = Mathf.Min(zMin, v[i].z); zMax = Mathf.Max(zMax, v[i].z);
            }
            float k = arcLength / Mathf.Max(0.001f, zMax - zMin);   // stretch so the piece covers exactly arcLength
            float R = Mathf.Abs(radius) < 0.01f ? 1e6f : radius;

            for (int i = 0; i < v.Length; i++)
            {
                float s = (v[i].z - zMin) * k;
                float phi = s / R;
                float d = R - v[i].x;                     // distance from the bend centre (centre sits at x = R)
                v[i] = new Vector3(R - d * Mathf.Cos(phi), v[i].y, d * Mathf.Sin(phi));
                var rot = Quaternion.Euler(0f, phi * Mathf.Rad2Deg, 0f);
                if (n.Length == v.Length) n[i] = rot * pre.MultiplyVector(n[i]);
                if (t.Length == v.Length)
                {
                    var tv = rot * pre.MultiplyVector(new Vector3(t[i].x, t[i].y, t[i].z));
                    t[i] = new Vector4(tv.x, tv.y, tv.z, t[i].w);
                }
            }

            var m = new Mesh { name = source.name + "_Bent", hideFlags = HideFlags.DontSave };
            m.indexFormat = source.indexFormat;
            m.vertices = v;
            if (n.Length == v.Length) m.normals = n;
            if (t.Length == v.Length) m.tangents = t;
            m.uv = source.uv;
            if (source.uv2 != null && source.uv2.Length == v.Length) m.uv2 = source.uv2;
            if (source.colors != null && source.colors.Length == v.Length) m.colors = source.colors;
            m.subMeshCount = source.subMeshCount;
            for (int i = 0; i < source.subMeshCount; i++) m.SetTriangles(source.GetTriangles(i), i);
            m.RecalculateBounds();
            return m;
        }
    }
}
