using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 战斗特效驱动器（爆炸 / 火焰 / 冰霜 / 火花粒子 + 激光束），首次使用时自动创建并常驻。
/// 粒子是加法发光球（ZombieForest/CombatGlow，颜色经 MaterialPropertyBlock 传入），
/// 激光束是双层直线 LineRenderer（外晕 + 亮芯，LightningArc 材质）。
/// 全部池化、在 Update/Tick 中统一推进，不产生协程也不反复创建销毁对象；
/// 预览工具可以手动调用 Tick 逐帧驱动。
/// </summary>
public class CombatFXDriver : MonoBehaviour
{
    const int MaxPuffs = 90;
    const int MaxBeams = 8;

    class Puff
    {
        public GameObject go;
        public MeshRenderer mr;
        public Vector3 pos, vel;
        public Color colA, colB;
        public float sizeA, sizeB, life, age, delay, gravity, drag;
    }

    class Beam
    {
        public GameObject go;
        public LineRenderer glow, core;
        public Vector3 from, to;
        public Color color;
        public float width, life, age, delay;
    }

    static CombatFXDriver _inst;

    public static CombatFXDriver I
    {
        get
        {
            if (_inst == null)
            {
                var go = new GameObject("CombatFX");
                if (Application.isPlaying) DontDestroyOnLoad(go);
                _inst = go.AddComponent<CombatFXDriver>();
            }
            return _inst;
        }
    }

    Mesh _sphere;
    Material _puffMat, _arcMat;
    MaterialPropertyBlock _mpb;

    readonly List<Puff> _puffs = new List<Puff>();
    readonly Stack<Puff> _puffPool = new Stack<Puff>();
    readonly List<Beam> _beams = new List<Beam>();
    readonly Stack<Beam> _beamPool = new Stack<Beam>();

    void Awake() { _inst = this; }

    void OnDestroy()
    {
        if (_inst == this) _inst = null;
        if (_puffMat != null) KillObj(_puffMat);
        if (_arcMat != null) KillObj(_arcMat);
    }

    static void KillObj(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    // ------------------------------------------------------------ 创建接口

    /// <summary>生成一个发光粒子（直径从 sizeA 过渡到 sizeB，颜色 colA→colB，最后淡出）。</summary>
    public void SpawnPuff(Vector3 pos, Vector3 vel, Color colA, Color colB, float sizeA, float sizeB,
                          float life, float delay = 0f, float gravity = 0f, float drag = 0f)
    {
        while (_puffs.Count >= MaxPuffs) RecyclePuff(0);
        Puff p = _puffPool.Count > 0 ? _puffPool.Pop() : NewPuff();
        p.pos = pos;
        p.vel = vel;
        p.colA = colA;
        p.colB = colB;
        p.sizeA = sizeA;
        p.sizeB = sizeB;
        p.life = Mathf.Max(0.02f, life);
        p.age = 0f;
        p.delay = Mathf.Max(0f, delay);
        p.gravity = gravity;
        p.drag = drag;
        p.go.SetActive(p.delay <= 0f);
        if (p.delay <= 0f) ApplyPuff(p, 0f);
        _puffs.Add(p);
    }

    /// <summary>生成一道直线激光束（从 from 到 to，宽度渐细、透明度渐隐）。</summary>
    public void SpawnBeam(Vector3 from, Vector3 to, Color color, float width, float life, float delay = 0f)
    {
        while (_beams.Count >= MaxBeams) RecycleBeam(0);
        Beam b = _beamPool.Count > 0 ? _beamPool.Pop() : NewBeam();
        b.from = from;
        b.to = to;
        b.color = color;
        b.width = width;
        b.life = Mathf.Max(0.02f, life);
        b.age = 0f;
        b.delay = Mathf.Max(0f, delay);
        b.glow.positionCount = 2;
        b.core.positionCount = 2;
        b.glow.SetPosition(0, from);
        b.glow.SetPosition(1, to);
        b.core.SetPosition(0, from);
        b.core.SetPosition(1, to);
        b.go.SetActive(b.delay <= 0f);
        if (b.delay <= 0f) ApplyBeam(b, 0f);
        _beams.Add(b);
    }

    // ------------------------------------------------------------ 每帧驱动

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt > 0f) Tick(dt);
    }

    /// <summary>手动推进一帧（编辑预览脚本用；运行时由 Update 调用）。</summary>
    public void Tick(float dt)
    {
        for (int i = _puffs.Count - 1; i >= 0; i--)
        {
            Puff p = _puffs[i];
            if (p.delay > 0f)
            {
                p.delay -= dt;
                if (p.delay > 0f)
                {
                    if (p.go.activeSelf) p.go.SetActive(false);
                    continue;
                }
                p.go.SetActive(true);
            }

            p.age += dt;
            if (p.age >= p.life)
            {
                RecyclePuff(i);
                continue;
            }

            p.vel.y += p.gravity * dt;
            if (p.drag > 0f) p.vel *= Mathf.Max(0f, 1f - p.drag * dt);
            p.pos += p.vel * dt;
            ApplyPuff(p, p.age / p.life);
        }

        for (int i = _beams.Count - 1; i >= 0; i--)
        {
            Beam b = _beams[i];
            if (b.delay > 0f)
            {
                b.delay -= dt;
                if (b.delay > 0f)
                {
                    if (b.go.activeSelf) b.go.SetActive(false);
                    continue;
                }
                b.go.SetActive(true);
            }

            b.age += dt;
            if (b.age >= b.life)
            {
                RecycleBeam(i);
                continue;
            }
            ApplyBeam(b, b.age / b.life);
        }
    }

    void ApplyPuff(Puff p, float k)
    {
        p.go.transform.position = p.pos;
        float s = Mathf.Lerp(p.sizeA, p.sizeB, k);
        p.go.transform.localScale = Vector3.one * Mathf.Max(0.001f, s);
        Color c = Color.Lerp(p.colA, p.colB, k);
        c.a *= (1f - k * k);                    // 尾段加速淡出
        _mpb.SetColor("_Color", c);
        p.mr.SetPropertyBlock(_mpb);
    }

    void ApplyBeam(Beam b, float k)
    {
        float fade = 1f - k;
        float w = 1f - 0.5f * k;
        b.glow.widthMultiplier = b.width * 3.4f * w;
        b.core.widthMultiplier = b.width * w;

        Color c = b.color;
        b.glow.startColor = new Color(c.r * 0.9f, c.g * 0.9f, c.b * 0.9f, 0.60f * fade);
        b.glow.endColor = new Color(c.r * 0.9f, c.g * 0.9f, c.b * 0.9f, 0.45f * fade);

        Color core = Color.Lerp(c, Color.white, 0.72f);
        core.a = fade;
        b.core.startColor = core;
        b.core.endColor = new Color(core.r, core.g, core.b, fade * 0.7f);
    }

    // ------------------------------------------------------------ 对象池

    Mesh SphereMesh()
    {
        if (_sphere != null) return _sphere;
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        _sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
        tmp.SetActive(false);
        KillObj(tmp);
        return _sphere;
    }

    Material PuffMaterial()
    {
        if (_puffMat != null) return _puffMat;
        Shader sh = Shader.Find("ZombieForest/CombatGlow");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        _puffMat = new Material(sh);
        _puffMat.name = "CombatGlowMat";
        return _puffMat;
    }

    Material ArcMaterial()
    {
        if (_arcMat != null) return _arcMat;
        Shader sh = Shader.Find("ZombieForest/LightningArc");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        _arcMat = new Material(sh);
        _arcMat.name = "CombatBeamMat";
        if (_arcMat.HasProperty("_Intensity")) _arcMat.SetFloat("_Intensity", 1.8f);
        return _arcMat;
    }

    Puff NewPuff()
    {
        var p = new Puff();
        p.go = new GameObject("FX Puff");
        p.go.transform.SetParent(transform, false);
        p.go.AddComponent<MeshFilter>().sharedMesh = SphereMesh();
        p.mr = p.go.AddComponent<MeshRenderer>();
        p.mr.sharedMaterial = PuffMaterial();
        p.mr.shadowCastingMode = ShadowCastingMode.Off;
        p.mr.receiveShadows = false;
        p.mr.lightProbeUsage = LightProbeUsage.Off;
        p.mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        return p;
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

    Beam NewBeam()
    {
        var b = new Beam();
        b.go = new GameObject("FX Beam");
        b.go.transform.SetParent(transform, false);
        b.glow = MakeLine(b.go, "Glow");
        var coreGo = new GameObject("Core");
        coreGo.transform.SetParent(b.go.transform, false);
        b.core = MakeLine(coreGo, "Core");
        return b;
    }

    void RecyclePuff(int index)
    {
        Puff p = _puffs[index];
        _puffs.RemoveAt(index);
        if (p.go != null) p.go.SetActive(false);
        _puffPool.Push(p);
    }

    void RecycleBeam(int index)
    {
        Beam b = _beams[index];
        _beams.RemoveAt(index);
        if (b.go != null) b.go.SetActive(false);
        _beamPool.Push(b);
    }
}
