using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

public enum SwordKind { Sword, Greatsword }

/// <summary>
/// Left-hand blade: trigger swings, arc hit test with trail.
/// 巨剑模式范围更大、伤害更高但更慢；拿到 SWORD WAVE 词条后挥砍会发射剑气。
/// </summary>
public class SwordWeapon : MonoBehaviour
{
    public Transform Hand;
    /// <summary>XR Origin 根节点，剑气用它避免打到自己。</summary>
    public Transform PlayerRoot;
    public HitFeedback Feedback;

    [Header("Blade")]
    public SwordKind kind = SwordKind.Sword;

    public float damage = 65f;
    public float reach = 1.6f;
    public float cooldownTime = 0.4f;

    float _cooldown;
    GameObject _swordRoot;
    TrailRenderer _trail;
    bool _swinging;

    /// <summary>4 组材质对应 sword_model.asset 的 4 个 submesh：glow / blade / metal / grip。</summary>
    static Material[][] _matCache;

    public static Material[] SwordMaterials(bool energy, bool rift)
    {
        int k = rift ? 2 : energy ? 1 : 0;
        if (_matCache == null) _matCache = new Material[3][];
        if (_matCache[k] != null && _matCache[k][0] != null) return _matCache[k];

        Color glow = rift ? new Color(0.72f, 0.42f, 1f)
                   : energy ? new Color(1f, 0.78f, 0.30f)
                   : new Color(0.35f, 0.95f, 0.88f);

        var g = new Material(Shader.Find("Standard"));
        g.color = glow * 0.30f;
        g.EnableKeyword("_EMISSION");
        g.SetColor("_EmissionColor", glow * 0.72f);   // 无 Bloom 时 >1 会截成白色
        g.SetFloat("_Metallic", 0.45f);
        g.SetFloat("_Glossiness", 0.85f);

        var b = new Material(Shader.Find("Standard"));
        b.color = new Color(0.15f, 0.18f, 0.21f);
        b.SetFloat("_Metallic", 0.85f);
        b.SetFloat("_Glossiness", 0.72f);

        var m = new Material(Shader.Find("Standard"));
        m.color = new Color(0.40f, 0.43f, 0.46f);
        m.SetFloat("_Metallic", 0.80f);
        m.SetFloat("_Glossiness", 0.55f);

        var h = new Material(Shader.Find("Standard"));
        h.color = new Color(0.13f, 0.14f, 0.12f);
        h.SetFloat("_Metallic", 0.12f);
        h.SetFloat("_Glossiness", 0.30f);

        _matCache[k] = new[] { g, b, m, h };
        return _matCache[k];
    }

    void Start()
    {
        ApplyKind();
        BuildSword();
    }

    /// <summary>拿到进化卡后重建刀身外观（变长、变色、加悬浮碎刃）。</summary>
    public void RebuildVisual()
    {
        if (_swordRoot != null)
        {
            RuntimeUtil.Kill(_swordRoot);
            _swordRoot = null;
        }
        BuildSword();
    }

    public void ApplyKind()
    {
        if (kind == SwordKind.Greatsword)
        {
            damage = 95f;
            reach = 2.3f;
            cooldownTime = 0.62f;
        }
        else
        {
            damage = 65f;
            reach = 1.6f;
            cooldownTime = 0.4f;
        }
    }

    public void SetKind(SwordKind k)
    {
        kind = k;
        ApplyKind();
        if (_swordRoot != null)
        {
            RuntimeUtil.Kill(_swordRoot);
            _swordRoot = null;
            BuildSword();
        }
    }

    /// <summary>整体显示/隐藏（只用枪时收起刀身）。</summary>
    public void SetVisible(bool on)
    {
        enabled = on;
        if (_swordRoot != null) _swordRoot.SetActive(on);
    }

    void BuildSword()
    {
        if (Hand == null) return;
        _swordRoot = new GameObject("Sword");
        _swordRoot.transform.SetParent(Hand, false);
        _swordRoot.transform.localPosition = new Vector3(0f, 0f, 0.12f);
        _swordRoot.transform.localRotation = Quaternion.Euler(68f, 0f, 0f);

        // 只保留一条路径：3D 模型。资源缺失时用单块极简刀身兜底，
        // 绝不再叠加程序化握把/护手/刀脊/设定稿卡片/悬浮碎刃，
        // 否则左手会同时出现一堆零件。
        if (BuildSwordModel()) return;
        BuildFallbackSword();
    }

    /// <summary>模型资源丢失时的单块兜底：整把剑只有一个渲染体。</summary>
    void BuildFallbackSword()
    {
        var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blade.name = "Blade";
        blade.transform.SetParent(_swordRoot.transform, false);
        float len = kind == SwordKind.Greatsword ? 0.95f : 0.70f;
        blade.transform.localPosition = new Vector3(0f, len * 0.5f, 0f);
        blade.transform.localScale = new Vector3(0.05f, len, 0.012f);
        RuntimeUtil.Kill(blade.GetComponent<Collider>());

        Color glow = Perks.IsRiftBlade ? new Color(0.72f, 0.42f, 1f)
                   : Perks.IsEnergyBlade ? new Color(1f, 0.78f, 0.30f)
                   : new Color(0.35f, 0.95f, 0.88f);
        var m = new Material(Shader.Find("Standard"));
        m.color = glow * 0.35f;
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", glow * 0.7f);
        blade.GetComponent<Renderer>().sharedMaterial = m;

        _trail = blade.AddComponent<TrailRenderer>();
        _trail.time = 0.22f;
        _trail.startWidth = 0.09f;
        _trail.endWidth = 0.005f;
        _trail.material = new Material(Shader.Find("Sprites/Default"));
        _trail.startColor = new Color(glow.r, glow.g, glow.b, 0.95f);
        _trail.endColor = new Color(glow.r * 0.5f, glow.g * 0.4f, glow.b * 0.6f, 0f);
        _trail.emitting = false;
    }

    /// <summary>
    /// 左手 3D 剑（Resources/Weapons/sword_model.asset）。
    /// FBX 原本把一把剑拆成 51 个零件还带一套镜像重复，已离线合并成单网格 + 4 个 submesh；
    /// 网格的 +Y 是刃方向，握把尾在 y≈0。按包围盒反算缩放，让握把中部落在手上。
    /// </summary>
    bool BuildSwordModel()
    {
        var mesh = Resources.Load<Mesh>("Weapons/sword_model");
        if (mesh == null) return false;

        Bounds mb = mesh.bounds;
        float evo = Perks.HasSwordEvo ? 1.14f : 1f;
        float targetLen = (kind == SwordKind.Greatsword ? 1.12f : 0.82f) * evo;
        float s = targetLen / Mathf.Max(0.01f, mb.size.y);

        var model = new GameObject("Sword Model");
        model.transform.SetParent(_swordRoot.transform, false);
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = model.AddComponent<MeshRenderer>();
        r.sharedMaterials = SwordMaterials(Perks.IsEnergyBlade, Perks.IsRiftBlade);
        model.transform.localScale = Vector3.one * s;
        // 握把大致在模型 y=0~0.24，中心 0.12；把它对到 _swordRoot 原点
        model.transform.localPosition = new Vector3(0f, -0.12f * s, 0f);

        // 拖尾锚点放在刀身中段，挥砍时才有刀光而不是握把光
        var anchor = new GameObject("Trail Anchor");
        anchor.transform.SetParent(_swordRoot.transform, false);
        anchor.transform.localPosition = new Vector3(0f, 0.58f * s, 0f);

        Color glow = Perks.IsRiftBlade ? new Color(0.72f, 0.42f, 1f)
                   : Perks.IsEnergyBlade ? new Color(1f, 0.78f, 0.30f)
                   : new Color(0.35f, 0.95f, 0.88f);
        _trail = anchor.AddComponent<TrailRenderer>();
        _trail.time = 0.22f;
        _trail.startWidth = Perks.HasSwordEvo ? 0.12f : 0.09f;
        _trail.endWidth = 0.005f;
        _trail.material = new Material(Shader.Find("Sprites/Default"));
        _trail.startColor = new Color(glow.r, glow.g, glow.b, 0.95f);
        _trail.endColor = new Color(glow.r * 0.5f, glow.g * 0.4f, glow.b * 0.6f, 0f);
        _trail.emitting = false;
        return true;
    }

    void Update()
    {
        _cooldown -= Time.deltaTime;
        var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        bool pressed = false;
        if (left.isValid)
        {
            // PICO firmware may expose the trigger as a bool usage or as an analog axis.
            pressed = (left.TryGetFeatureValue(CommonUsages.triggerButton, out bool b) && b)
                    || (left.TryGetFeatureValue(CommonUsages.trigger, out float f) && f >= 0.55f);
        }
#if UNITY_EDITOR || UNITY_STANDALONE
        // 编辑器 / 桌面（无左手手柄）：空格 或 J 挥砍
        if (!left.isValid && (Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.J)))
            pressed = true;
#endif
        if (pressed && _cooldown <= 0f)
            Swing();
    }

    void Swing()
    {
        // 疾斩：挥砍冷却更短
        _cooldown = cooldownTime * Perks.SwingCooldownMul;
        if (!_swinging) StartCoroutine(SwingAnimation());
        ShooterRig.Pulse(XRNode.LeftHand, 0.45f, 0.12f);

        Vector3 origin = Hand.position;
        Vector3 forward = Hand.forward;
        // 刃域 / 能量刃：挥砍范围更大
        float reachNow = reach * Perks.BladeReachMul * Perks.SwordEvoReachMul;
        float evoMul = Perks.SwordEvoDamageMul;

        // 剑气：稀有卡自带，裂空刃进化后无条件附带
        if (Perks.WaveAlways)
        {
            Vector3 waveDir = ProjectOnPlane(forward);
            float waveDmg = damage * 0.75f * Perks.SwordDamageMul * Perks.LoadoutSwordMul
                          * Perks.BerserkMul() * evoMul * Perks.WaveDamageMul;
            SwordWave.Create(origin + waveDir * 0.55f + Vector3.up * 0.05f, waveDir,
                             waveDmg, PlayerRoot);
        }
        var hitSet = new HashSet<Zombie>();
        Collider[] hits = Physics.OverlapSphere(origin + forward * 0.75f, reachNow);
        for (int i = 0; i < hits.Length; i++)
        {
            var zombie = hits[i].GetComponentInParent<Zombie>();
            if (zombie == null || zombie.IsDead || hitSet.Contains(zombie)) continue;
            Vector3 toZ = zombie.transform.position - origin;
            toZ.y = 0f;
            if (toZ.sqrMagnitude < 0.01f) continue;
            if (Vector3.Dot(toZ.normalized, ProjectOnPlane(forward)) < 0.5f) continue;
            hitSet.Add(zombie);
            Vector3 point = hits[i].ClosestPoint(origin);
            float dmg = damage * Perks.SwordDamageMul * Perks.LoadoutSwordMul
                      * Perks.BerserkMul() * evoMul;
            bool crit = Random.value < Perks.CritChance;
            if (crit) dmg *= 2f;
            zombie.TakeDamage(dmg, false, point);
            if (Feedback != null)
            {
                Feedback.DamageText(point, (crit ? "暴击 " : "") + "-" + Mathf.RoundToInt(dmg),
                    crit ? new Color(1f, 0.85f, 0.35f) : new Color(0.55f, 0.9f, 1f));
                Feedback.HitBurst(point, new Color(0.5f, 0.85f, 1f));
            }
        }
    }

    static Vector3 ProjectOnPlane(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude < 0.001f ? Vector3.forward : v.normalized;
    }

    IEnumerator SwingAnimation()
    {
        _swinging = true;
        if (_trail != null) _trail.emitting = true;
        Quaternion start = Quaternion.Euler(68f, 0f, -45f);
        Quaternion end = Quaternion.Euler(68f, 0f, 55f);
        float t = 0f;
        while (t < 0.20f)
        {
            t += Time.deltaTime;
            _swordRoot.transform.localRotation = Quaternion.Slerp(start, end, t / 0.20f);
            yield return null;
        }
        _swordRoot.transform.localRotation = Quaternion.Euler(68f, 0f, 0f);
        if (_trail != null) _trail.emitting = false;
        _swinging = false;
    }
}
