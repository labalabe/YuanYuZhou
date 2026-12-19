using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 闪电 / 放电特效驱动器（运行时首次使用时自动创建，DontDestroyOnLoad）。
/// 用池化的 LineRenderer 画双层锯齿电弧（外层发光晕 + 内层白亮芯，加法混合），
/// 支持：单道电弧、链式电弧、扩散电环、等离子爆裂与枪口电花。
/// 所有电弧在 Update 里按时间重新抖动顶点、渐细、渐隐并回收，
/// 战斗中不反复创建销毁 GameObject（VR 帧预算敏感）。
/// </summary>
public class LightningFXDriver : MonoBehaviour
{
    const int MaxArcs = 36;        // 同屏电弧上限（超出回收最老的）
    const int RingSegments = 20;   // 电环分段（闭合）

    class ArcState
    {
        public GameObject go;
        public LineRenderer glow, core;
        public Vector3 a, b;
        public Color color;
        public float width, life, jitter, delay;
        public float age;
        public int seed;
        public int shownStep = -1;
    }

    class RingState
    {
        public GameObject go;
        public LineRenderer lr;
        public Vector3 center, axisX, axisY;
        public float startR, endR, width, life, delay;
        public float age;
        public Color color;
        public int seed;
    }

    static LightningFXDriver _inst;

    public static LightningFXDriver I
    {
        get
        {
            if (_inst == null)
            {
                var go = new GameObject("LightningFX");
                if (Application.isPlaying) DontDestroyOnLoad(go);
                _inst = go.AddComponent<LightningFXDriver>();
            }
            return _inst;
        }
    }

    Material _mat;
    readonly List<ArcState> _arcs = new List<ArcState>();
    readonly Stack<ArcState> _arcPool = new Stack<ArcState>();
    readonly List<RingState> _rings = new List<RingState>();
    readonly Stack<RingState> _ringPool = new Stack<RingState>();

    void Awake() { _inst = this; }

    void OnDestroy()
    {
        if (_inst == this) _inst = null;
        if (_mat != null)
        {
            if (Application.isPlaying) Destroy(_mat);
            else DestroyImmediate(_mat);
        }
    }

    Material ArcMaterial()
    {
        if (_mat != null) return _mat;
        Shader sh = Shader.Find("ZombieForest/LightningArc");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        _mat = new Material(sh);
        _mat.name = "LightningArcMat";
        if (_mat.HasProperty("_Intensity")) _mat.SetFloat("_Intensity", 1.8f);
        return _mat;
    }

    // ------------------------------------------------------------ 创建

    /// <summary>生成一道从 from 到 to 的锯齿电弧。jitter &lt;= 0 时按长度自动取。</summary>
    public void SpawnArc(Vector3 from, Vector3 to, Color color, float width, float life, float jitter, float delay)
    {
        float len = Vector3.Distance(from, to);
        if (len < 0.03f) return;
        if (jitter <= 0f) jitter = Mathf.Clamp(len * 0.16f, 0.05f, 0.60f);

        while (_arcs.Count >= MaxArcs) RecycleArc(0);

        ArcState a = _arcPool.Count > 0 ? _arcPool.Pop() : NewArc();
        a.a = from;
        a.b = to;
        a.color = color;
        a.width = width;
        a.life = Mathf.Max(0.02f, life);
        a.jitter = jitter;
        a.delay = Mathf.Max(0f, delay);
        a.age = 0f;
        a.shownStep = -1;
        a.seed = Random.Range(1, 99999);
        a.go.SetActive(a.delay <= 0f);
        // 立即生成首帧折线与宽度/颜色：否则 LineRenderer 默认 width=1、白色，
        // 在当前帧渲染出来会是一大块白片
        if (a.delay <= 0f)
        {
            RebuildArc(a, 0);
            ApplyArcVisual(a, 0f);
        }
        _arcs.Add(a);
    }

    /// <summary>按寿命进度应用宽度渐细与颜色/透明度渐隐。</summary>
    void ApplyArcVisual(ArcState a, float k)
    {
        float fade = 1f - k;
        float wScale = 1f - 0.5f * k;
        a.glow.widthMultiplier = a.width * 3.2f * wScale;
        a.core.widthMultiplier = a.width * wScale;

        Color c = a.color;
        float ga = 0.64f * fade;
        a.glow.startColor = new Color(c.r * 0.80f, c.g * 0.90f, c.b, ga);
        a.glow.endColor = new Color(c.r * 0.80f, c.g * 0.90f, c.b, ga * 0.6f);

        // 亮芯保留一部分色相（不是纯白），电弧本体仍能看出青/蓝色
        Color core = new Color(Mathf.Lerp(c.r, 1f, 0.58f), Mathf.Lerp(c.g, 1f, 0.58f),
                               Mathf.Lerp(c.b, 1f, 0.58f), fade);
        a.core.startColor = core;
        a.core.endColor = new Color(core.r, core.g, core.b, fade * 0.62f);
    }

    /// <summary>生成一个正对 normal 方向扩张的发光电环。</summary>
    public void SpawnRing(Vector3 center, Vector3 normal, float startR, float endR, Color color,
                          float width, float life, float delay)
    {
        if (normal.sqrMagnitude < 1e-4f) normal = Vector3.forward;
        normal.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, normal);
        if (right.sqrMagnitude < 0.01f) right = Vector3.right;
        right.Normalize();
        Vector3 up = Vector3.Cross(normal, right).normalized;

        RingState r;
        if (_ringPool.Count > 0)
        {
            r = _ringPool.Pop();
        }
        else
        {
            r = NewRing();
        }

        r.center = center;
        r.axisX = right;
        r.axisY = up;
        r.startR = startR;
        r.endR = endR;
        r.width = width;
        r.life = Mathf.Max(0.02f, life);
        r.delay = Mathf.Max(0f, delay);
        r.age = 0f;
        r.color = color;
        r.seed = Random.Range(1, 99999);
        r.go.transform.rotation = Quaternion.LookRotation(normal, up);
        r.go.SetActive(r.delay <= 0f);
        if (r.delay <= 0f)
        {
            DrawRing(r, r.startR);
            ApplyRingVisual(r, 0f);
        }
        _rings.Add(r);
    }

    // ------------------------------------------------------------ 每帧驱动

    /// <summary>电环的宽度渐细与透明度渐隐。</summary>
    void ApplyRingVisual(RingState r, float k)
    {
        r.lr.widthMultiplier = r.width * (1f - 0.55f * k);
        float fade = (1f - k) * (1f - k);
        Color c = r.color;
        Color ringCol = new Color(Mathf.Lerp(c.r, 1f, 0.35f), Mathf.Lerp(c.g, 1f, 0.35f),
                                  Mathf.Lerp(c.b, 1f, 0.35f), fade);
        r.lr.startColor = ringCol;
        r.lr.endColor = ringCol;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt > 0f) Tick(dt);
    }

    /// <summary>手动推进一帧（编辑预览脚本用；运行时由 Update 调用）。</summary>
    public void Tick(float dt)
    {
        for (int i = _arcs.Count - 1; i >= 0; i--)
        {
            ArcState a = _arcs[i];
            if (a.delay > 0f)
            {
                a.delay -= dt;
                if (a.delay > 0f)
                {
                    if (a.go.activeSelf) a.go.SetActive(false);
                    continue;
                }
                a.go.SetActive(true);
                a.age = 0f;
                a.shownStep = -1;
            }

            a.age += dt;
            if (a.age >= a.life)
            {
                RecycleArc(i);
                continue;
            }

            float k = a.age / a.life;

            // 每 ~1/42s 重抖一次顶点：产生电流"噼啪"跳动的感觉
            int step = Mathf.FloorToInt(a.age * 42f);
            if (step != a.shownStep)
            {
                a.shownStep = step;
                RebuildArc(a, step);
            }
            ApplyArcVisual(a, k);
        }

        for (int i = _rings.Count - 1; i >= 0; i--)
        {
            RingState r = _rings[i];
            if (r.delay > 0f)
            {
                r.delay -= dt;
                if (r.delay > 0f)
                {
                    if (r.go.activeSelf) r.go.SetActive(false);
                    continue;
                }
                r.go.SetActive(true);
                r.age = 0f;
            }

            r.age += dt;
            if (r.age >= r.life)
            {
                RecycleRing(i);
                continue;
            }

            float k = r.age / r.life;
            float e = 1f - (1f - k) * (1f - k);      // 先快后慢扩张
            DrawRing(r, Mathf.Lerp(r.startR, r.endR, e));
            ApplyRingVisual(r, k);
        }
    }

    // ------------------------------------------------------------ 几何

    void RebuildArc(ArcState a, int step)
    {
        Vector3 d = a.b - a.a;
        float len = d.magnitude;
        int n = Mathf.Clamp(Mathf.RoundToInt(len / 0.20f) + 2, 5, 20);
        Vector3 dir = len > 1e-4f ? d / len : Vector3.forward;

        // 沿方向的垂直基：电弧在垂直于走向的平面里左右折断
        Vector3 p1 = Vector3.Cross(dir, Vector3.up);
        if (p1.sqrMagnitude < 0.02f) p1 = Vector3.Cross(dir, Vector3.right);
        p1.Normalize();
        Vector3 p2 = Vector3.Cross(dir, p1).normalized;

        a.glow.positionCount = n + 1;
        a.core.positionCount = n + 1;
        for (int i = 0; i <= n; i++)
        {
            float t = (float)i / n;
            Vector3 p = a.a + d * t;
            if (i > 0 && i < n)
            {
                // 两端收拢到端点，中段振幅最大
                float env = Mathf.Pow(Mathf.Sin(t * Mathf.PI), 0.72f);
                float j1 = Hash(i, step, a.seed) * 2f - 1f;
                float j2 = Hash(i, step, a.seed + 977) * 2f - 1f;
                float jd = Hash(i, step, a.seed + 331) * 2f - 1f;
                p += p1 * (j1 * a.jitter * env);
                p += p2 * (j2 * a.jitter * env);
                p += dir * (jd * 0.12f * env);
            }
            a.glow.SetPosition(i, p);
            a.core.SetPosition(i, p);
        }
    }

    void DrawRing(RingState r, float radius)
    {
        int n = RingSegments;
        r.lr.positionCount = n + 1;
        for (int i = 0; i <= n; i++)
        {
            float ang = (float)i / n * Mathf.PI * 2f;
            // 径向锯齿抖动，像电流环而不是规整圆
            float wob = 1f + (Hash(i, 0, r.seed) - 0.5f) * 0.22f + (Hash(i, 3, r.seed) - 0.5f) * 0.10f;
            Vector3 p = r.center + (r.axisX * Mathf.Cos(ang) + r.axisY * Mathf.Sin(ang)) * (radius * wob);
            r.lr.SetPosition(i, p);
        }
    }

    static float Hash(int a, int b, int c)
    {
        unchecked
        {
            uint h = (uint)(a * 73856093 ^ b * 19349663 ^ c * 83492791);
            h ^= h << 13;
            h ^= h >> 17;
            h ^= h << 5;
            return (h & 0x00FFFFFFu) / 16777216f;
        }
    }

    // ------------------------------------------------------------ 对象池

    ArcState NewArc()
    {
        var a = new ArcState();
        a.go = new GameObject("Arc");
        a.go.transform.SetParent(transform, false);
        a.glow = MakeLine(a.go, "Glow");
        var coreGo = new GameObject("Core");
        coreGo.transform.SetParent(a.go.transform, false);
        a.core = MakeLine(coreGo, "Core");
        return a;
    }

    LineRenderer MakeLine(GameObject go, string goName)
    {
        go.name = goName;
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.alignment = LineAlignment.View;
        lr.textureMode = LineTextureMode.Stretch;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.lightProbeUsage = LightProbeUsage.Off;
        lr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        lr.sharedMaterial = ArcMaterial();
        lr.numCapVertices = 0;
        lr.numCornerVertices = 0;
        lr.positionCount = 2;
        return lr;
    }

    RingState NewRing()
    {
        var r = new RingState();
        r.go = new GameObject("Arc Ring");
        r.go.transform.SetParent(transform, false);
        var lr = r.go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.alignment = LineAlignment.TransformZ;
        lr.textureMode = LineTextureMode.Stretch;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.lightProbeUsage = LightProbeUsage.Off;
        lr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        lr.sharedMaterial = ArcMaterial();
        lr.numCapVertices = 0;
        lr.numCornerVertices = 0;
        lr.positionCount = RingSegments + 1;
        r.lr = lr;
        return r;
    }

    void RecycleArc(int index)
    {
        ArcState a = _arcs[index];
        _arcs.RemoveAt(index);
        if (a.go != null) a.go.SetActive(false);
        _arcPool.Push(a);
    }

    void RecycleRing(int index)
    {
        RingState r = _rings[index];
        _rings.RemoveAt(index);
        if (r.go != null) r.go.SetActive(false);
        _ringPool.Push(r);
    }
}
