using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 卡面光粒：按品阶（0 普通 / 1 稀有 / 2 史诗）分档的加法混合光点。
///
/// 性能考虑（真机 90FPS 预算已经很紧）：每张卡只用 <b>一个</b> MeshRenderer，
/// 所有光点合成一个动态 Mesh，顶点色做「中心亮、边缘透明」的柔和光斑，
/// 逐帧只在 CPU 上改几十个顶点。复用已注册到 AlwaysIncludedShaders 的
/// ZombieForest/LightningArc（顶点色 × _Intensity，Blend One One），不新增 shader。
///
/// 光点是卡牌的子物体，卡牌 SetActive(false) / 被销毁时会一起消失。
/// </summary>
public sealed class CardParticles
{
    /// <summary>一张卡的粒子批次。</summary>
    public sealed class Rig
    {
        const float CardW = 0.30f;
        const float CardH = 0.42f;
        const float Z = -0.012f;          // 卡面正面朝 -Z，光粒浮在文字之前

        static Material _sharedMat;

        GameObject _go;
        Mesh _mesh;
        MeshRenderer _mr;
        Vector3[] _verts;
        Color[] _cols;
        Color[] _tint;
        float[] _phase, _x, _size, _speed, _wobble, _orbitSpd, _twinkle;
        bool[] _orbit;
        int _count;
        float _glow;

        public bool Valid { get { return _go != null; } }
        public int Count { get { return _count; } }

        static Material Mat()
        {
            // 域重载后静态材质引用会失效（Unity 的 == 会判为 null），这里自动重建。
            if (_sharedMat != null) return _sharedMat;
            Shader sh = Shader.Find("ZombieForest/LightningArc");
            if (sh == null) return null;
            _sharedMat = new Material(sh);
            _sharedMat.name = "CardParticlesMat";
            if (_sharedMat.HasProperty("_Intensity")) _sharedMat.SetFloat("_Intensity", 1.0f);
            return _sharedMat;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <param name="seed">确定性随机种子（用卡牌 Key 生成），预览时不会每帧乱跳。</param>
        public Rig(Transform card, Color accent, int tier, int seed)
        {
            var mat = Mat();
            if (mat == null || card == null) return;

            bool epic = tier >= 2;
            bool rare = tier == 1;
            _count = epic ? 22 : rare ? 13 : 7;
            float sMin = epic ? 0.010f : rare ? 0.008f : 0.006f;
            float sMax = epic ? 0.019f : rare ? 0.014f : 0.010f;
            float speed = epic ? 0.34f : rare ? 0.22f : 0.13f;
            _glow = epic ? 1.45f : rare ? 1.00f : 0.62f;
            int orbitN = epic ? 8 : rare ? 3 : 0;

            var rnd = new System.Random(seed);
            _phase = new float[_count];
            _x = new float[_count];
            _size = new float[_count];
            _speed = new float[_count];
            _wobble = new float[_count];
            _orbitSpd = new float[_count];
            _twinkle = new float[_count];
            _orbit = new bool[_count];
            _tint = new Color[_count];

            // 越高的品阶越偏白、越亮；普通档偏冷、稀疏。
            Color baseTint = Color.Lerp(accent, Color.white, epic ? 0.38f : rare ? 0.26f : 0.45f)
                           * (epic ? 1.25f : rare ? 1.0f : 0.72f);
            for (int i = 0; i < _count; i++)
            {
                float r0 = (float)rnd.NextDouble();
                float r1 = (float)rnd.NextDouble();
                float r2 = (float)rnd.NextDouble();
                float r3 = (float)rnd.NextDouble();
                _phase[i] = r0;
                _x[i] = (r1 * 2f - 1f) * (CardW * 0.5f + 0.022f);
                _size[i] = Mathf.Lerp(sMin, sMax, r2);
                _speed[i] = speed * (0.75f + 0.5f * r3);
                _wobble[i] = 0.5f + 1.8f * (float)rnd.NextDouble();
                _orbitSpd[i] = (0.20f + 0.16f * (float)rnd.NextDouble()) * (rnd.Next(2) == 0 ? 1f : -1f);
                _twinkle[i] = 2.2f + 4.2f * (float)rnd.NextDouble();
                _orbit[i] = i >= _count - orbitN;
                // 少量粒子染成纯白做"亮点"，层次更明显
                _tint[i] = r2 > 0.82f ? Color.white * (epic ? 1.3f : 0.95f) : baseTint;
            }

            _verts = new Vector3[_count * 5];       // 每粒 1 中心 + 4 边（三角扇）
            _cols = new Color[_count * 5];
            var tris = new int[_count * 12];
            for (int i = 0; i < _count; i++)
            {
                int v = i * 5, t = i * 12;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
                tris[t + 6] = v; tris[t + 7] = v + 3; tris[t + 8] = v + 4;
                tris[t + 9] = v; tris[t + 10] = v + 4; tris[t + 11] = v + 1;
            }

            _mesh = new Mesh { name = "Card Particles" };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.colors = _cols;
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(new Vector3(0f, 0f, Z),
                new Vector3(CardW + 0.16f, CardH + 0.16f, 0.04f));

            _go = new GameObject("Card Particles");
            _go.transform.SetParent(card, false);
            _go.transform.localPosition = Vector3.zero;
            _go.transform.localRotation = Quaternion.identity;
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _mr = _go.AddComponent<MeshRenderer>();
            _mr.sharedMaterial = mat;
            _mr.shadowCastingMode = ShadowCastingMode.Off;
            _mr.receiveShadows = false;
            _mr.lightProbeUsage = LightProbeUsage.Off;
            _mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

            Tick(0f, 1f);
        }

        /// <summary>逐帧更新光点：上升 / 横向摆动 / 呼吸闪烁；史诗与稀有另有环绕轨道粒子。</summary>
        /// <param name="t">累计时间（秒）。</param>
        /// <param name="boost">悬停时整体提亮。</param>
        public void Tick(float t, float boost)
        {
            if (!Valid) return;
            for (int i = 0; i < _count; i++)
            {
                float life = Mathf.Repeat(t * _speed[i] + _phase[i], 1f);
                float x, y;
                if (_orbit[i])
                {
                    // 沿卡面外圈椭圆缓慢公转，像被卡牌吸住的星屑
                    float a = t * _orbitSpd[i] * 6.283f + _phase[i] * 6.283f;
                    x = Mathf.Cos(a) * (CardW * 0.5f + 0.030f);
                    y = Mathf.Sin(a) * (CardH * 0.5f + 0.022f);
                }
                else
                {
                    x = _x[i] + Mathf.Sin(t * _wobble[i] + _phase[i] * 6.283f) * 0.014f;
                    y = -CardH * 0.5f - 0.025f + life * (CardH + 0.075f);
                }

                float fade = _orbit[i] ? 0.75f : Mathf.Sin(life * Mathf.PI);
                float tw = 0.62f + 0.38f * Mathf.Sin(t * _twinkle[i] + _phase[i] * 19f);
                float b = fade * tw * _glow * boost;
                float s = _size[i] * (0.85f + 0.20f * tw);
                Color c = _tint[i];

                int v = i * 5;
                _verts[v] = new Vector3(x, y, Z);
                _verts[v + 1] = new Vector3(x, y + s, Z);
                _verts[v + 2] = new Vector3(x + s, y, Z);
                _verts[v + 3] = new Vector3(x, y - s, Z);
                _verts[v + 4] = new Vector3(x - s, y, Z);

                // 中心不透明、四边 alpha=0，加法混合下形成柔和光斑
                _cols[v] = new Color(c.r * b, c.g * b, c.b * b, 1f);
                Color edge = new Color(c.r * b, c.g * b, c.b * b, 0f);
                _cols[v + 1] = edge; _cols[v + 2] = edge; _cols[v + 3] = edge; _cols[v + 4] = edge;
            }
            _mesh.vertices = _verts;
            _mesh.colors = _cols;
        }

        public void Dispose()
        {
            Kill(_go);
            Kill(_mesh);
            _go = null;
            _mesh = null;
            _mr = null;
        }
    }
}
