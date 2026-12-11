using System.Collections.Generic;
using UnityEngine;

namespace Twilight
{
    /// <summary>第四十二轮（PICO：贴合系统眼手范式）：被看着的物件外缘描一圈实体边。
    /// 给一个物件下所有网格各复制一份“外壳”（同一网格、Twilight/Outline 材质：只画背面、沿法线往外推），
    /// Hover 从 0 到 1 时描边从无到有地长出来（0.12 秒），不看了再收回去。外壳挂在原网格下面，跟着按钮按下、浮起、缩放一起动。
    /// 网格可读时先把同一位置的顶点法线合并（硬边处外壳不会裂开），不可读就直接用原网格。</summary>
    public class TKOutline : MonoBehaviour
    {
        /// <summary>描边材质模板（八音盒从场景引用里给；打包才带着色器）。</summary>
        public static Material Template;
        /// <summary>八音盒金边同色系的香槟金（不发光）。</summary>
        public static readonly Color Champagne = new(0.80f, 0.62f, 0.34f);
        /// <summary>深铜（象牙瓷 + 金边的八音盒按钮上用：香槟金会和金边混在一起看不出来）。</summary>
        public static readonly Color Bronze = new(0.45f, 0.29f, 0.14f);

        /// <summary>要不要描边（0 / 1，每帧给）。</summary>
        public float Hover { get; set; }
        public float width = 0.001f;
        public Color color = Champagne;

        readonly List<(Renderer src, MeshRenderer shell)> shells = new();
        Material mat;
        float k;
        bool built;
        static readonly Dictionary<Mesh, Mesh> smooth = new();

        public static TKOutline Add(Transform target, Color c, float width)
        {
            if (!target) return null;
            var o = target.gameObject.AddComponent<TKOutline>();
            o.color = c; o.width = width;
            return o;
        }

        void Build()
        {
            if (built || !Template) return;
            built = true;
            mat = new Material(Template);
            mat.SetColor("_Color", color);
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh || mf.gameObject.name == "Outline") continue;
                var src = mf.GetComponent<MeshRenderer>();
                if (!src) continue;
                var go = new GameObject("Outline");
                go.transform.SetParent(mf.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = Smooth(mf.sharedMesh);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                r.enabled = false;
                shells.Add((src, r));
            }
        }

        static Mesh Smooth(Mesh m)
        {
            if (smooth.TryGetValue(m, out var s)) return s;
            s = m;
            if (m.isReadable && m.vertexCount > 0 && m.vertexCount < 20000)
            {
                var v = m.vertices; var n = m.normals;
                if (n != null && n.Length == v.Length)
                {
                    var sum = new Dictionary<Vector3Int, Vector3>();
                    Vector3Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
                    for (int i = 0; i < v.Length; i++) { var key = Key(v[i]); sum[key] = (sum.TryGetValue(key, out var a) ? a : Vector3.zero) + n[i]; }
                    var nn = new Vector3[v.Length];
                    for (int i = 0; i < v.Length; i++) nn[i] = sum[Key(v[i])].normalized;
                    s = Instantiate(m); s.name = m.name + "_outline"; s.normals = nn;
                }
            }
            smooth[m] = s;
            return s;
        }

        void LateUpdate()
        {
            if (!built) Build();
            if (!mat) return;
            k = Mathf.MoveTowards(k, Hover > 0.5f ? 1f : 0f, Time.deltaTime / 0.12f);
            float e = k * k * (3f - 2f * k);
            mat.SetFloat("_Width", width * e);
            foreach (var (src, shell) in shells)
            {
                bool on = e > 0.01f && src && src.enabled && src.gameObject.activeInHierarchy;
                if (shell && shell.enabled != on) shell.enabled = on;
            }
        }
    }
}
