using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 周身剑阵（稀有卡）/ 万剑归宗（史诗进化）：飞剑环绕玩家旋转，
/// 定时切割半径内的僵尸；进化后飞剑更多、范围更大，并自动向最近目标发射剑气。
/// 由 ZombieGameManager 按 Perks.HasSwordAura 每帧状态驱动创建/销毁。
/// </summary>
public class SwordAura : MonoBehaviour
{
    static SwordAura _instance;
    Transform _player;
    GameObject _bladeRoot;
    readonly List<Transform> _blades = new List<Transform>();
    Material _bladeMat;
    Material _glowMat;
    float _angle;
    float _tick;
    float _waveTick;
    readonly HashSet<Zombie> _hitThisTick = new HashSet<Zombie>();

    public static bool Active { get { return _instance != null; } }

    /// <summary>按当前卡牌状态创建/更新剑阵；不需要时调用 Detach。</summary>
    public static void Attach(Transform player)
    {
        if (player == null) return;
        // 域重载后静态引用会丢，但场景物体还在：先找回已有实例
        if (_instance == null)
            _instance = FindObjectOfType<SwordAura>(true);
        if (_instance == null)
        {
            var go = new GameObject("SwordAura");
            go.transform.SetParent(player, false);
            _instance = go.AddComponent<SwordAura>();
        }
        _instance._player = player;
        _instance.transform.SetParent(player, false);
        _instance.RebuildIfNeeded();
    }

    public static void Detach()
    {
        if (_instance == null)
            _instance = FindObjectOfType<SwordAura>(true);
        if (_instance == null) return;
        var go = _instance.gameObject;
        _instance = null;
        if (Application.isPlaying) Destroy(go);
        else DestroyImmediate(go);
    }

    void OnDestroy()
    {
        if (_bladeMat != null) Destroy(_bladeMat);
        if (_glowMat != null) Destroy(_glowMat);
        if (_instance == this) _instance = null;
    }

    int _builtCount = -1;

    void RebuildIfNeeded()
    {
        if (_builtCount == Perks.SwordAuraCount) return;
        _builtCount = Perks.SwordAuraCount;
        if (_bladeRoot != null)
        {
            if (Application.isPlaying) Destroy(_bladeRoot);
            else DestroyImmediate(_bladeRoot);
        }
        _blades.Clear();

        _bladeRoot = new GameObject("Blades");
        _bladeRoot.transform.SetParent(transform, false);

        Color core = Perks.IsSwordTempest ? new Color(1f, 0.45f, 0.85f)
                    : (Perks.IsStormBlade ? CombatFX.StormColor : new Color(0.65f, 0.95f, 1f));
        if (_bladeMat == null) _bladeMat = Emissive(core, core * 1.7f);
        if (_glowMat == null) _glowMat = Transparent(new Color(core.r, core.g, core.b, 0.28f));

        for (int i = 0; i < _builtCount; i++)
        {
            var blade = new GameObject("Blade_" + i);
            blade.transform.SetParent(_bladeRoot.transform, false);
            var star = GameObject.CreatePrimitive(PrimitiveType.Cube);
            star.name = "Core";
            star.transform.SetParent(blade.transform, false);
            star.transform.localScale = new Vector3(0.42f, 0.055f, 0.018f);
            var c = star.GetComponent<Collider>();
            if (c != null) Destroy(c);
            star.GetComponent<Renderer>().sharedMaterial = _bladeMat;

            var halo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            halo.name = "Halo";
            halo.transform.SetParent(blade.transform, false);
            halo.transform.localScale = new Vector3(0.48f, 0.12f, 0.010f);
            var hc = halo.GetComponent<Collider>();
            if (hc != null) Destroy(hc);
            halo.GetComponent<Renderer>().sharedMaterial = _glowMat;
            _blades.Add(blade.transform);
        }
    }

    void Update()
    {
        if (_player == null) return;
        RebuildIfNeeded();

        float dt = Time.deltaTime;
        _angle += 150f * dt;   // 每秒 150°，慢到能看清剑阵又不晕
        float radius = Perks.SwordAuraRadius;
        Vector3 center = _player.position + Vector3.up * 1.05f;
        for (int i = 0; i < _blades.Count; i++)
        {
            float a = (_angle + i * 360f / _blades.Count) * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 p = center + dir * radius;
            p.y += Mathf.Sin(a * 2f + _angle * 0.5f) * 0.12f;
            _blades[i].position = p;
            // 剑尖朝切线方向，像在绕圈切割
            _blades[i].rotation = Quaternion.LookRotation(new Vector3(-dir.z, 0f, dir.x));
        }

        _tick -= dt;
        if (_tick <= 0f)
        {
            _tick = Perks.SwordAuraInterval;
            Cut(center, radius);
        }

        float autoWave = Perks.SwordAuraAutoWaveInterval;
        if (autoWave > 0f)
        {
            _waveTick -= dt;
            if (_waveTick <= 0f)
            {
                _waveTick = autoWave;
                FireAutoWave(center);
            }
        }
    }

    void Cut(Vector3 center, float radius)
    {
        float dmg = Perks.SwordAuraDamage * Perks.SwordDamageMul
                  * Perks.BerserkMul() * Perks.SwordEvoDamageMul;
        _hitThisTick.Clear();
        var list = Zombie.Active;
        for (int i = 0; i < list.Count; i++)
        {
            var z = list[i];
            if (z == null || z.IsDead || !z.isActiveAndEnabled || _hitThisTick.Contains(z)) continue;
            if ((z.transform.position - center).sqrMagnitude > radius * radius) continue;
            _hitThisTick.Add(z);
            Vector3 to = z.ChestWorld;
            z.TakeDamage(dmg, false, to);
            CombatFX.Sparks(to, Perks.IsSwordTempest ? CombatFX.LaserColor : new Color(0.7f, 0.95f, 1f),
                            3, 2.2f, 0.045f, 0.22f);
        }
    }

    void FireAutoWave(Vector3 center)
    {
        Zombie nearest = null;
        float best = 14f * 14f;
        var list = Zombie.Active;
        for (int i = 0; i < list.Count; i++)
        {
            var z = list[i];
            if (z == null || z.IsDead || !z.isActiveAndEnabled) continue;
            float d = (z.transform.position - center).sqrMagnitude;
            if (d < best) { best = d; nearest = z; }
        }
        if (nearest == null) return;
        Vector3 dir = nearest.ChestWorld - center;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return;
        dir.Normalize();
        float dmg = Perks.SwordAuraDamage * 0.8f * Perks.SwordDamageMul
                  * Perks.BerserkMul() * Perks.SwordEvoDamageMul;
        Color? tint = Perks.IsSwordTempest ? (Color?)CombatFX.LaserColor : null;
        SwordWave.Create(center + dir * 0.4f, dir, dmg, _player, tint);
    }

    static Material Emissive(Color baseColor, Color glow)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = baseColor;
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", glow);
        return m;
    }

    static Material Transparent(Color color)
    {
        var m = new Material(Shader.Find("Sprites/Default"));
        m.color = color;
        return m;
    }
}
