using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 剑气：挥砍时发射的飞行伤害体。直线前进，碰到僵尸结算伤害后继续飞行（可穿透）。
/// 用 OverlapSphere 逐帧检测而不是物理触发器，避免给僵尸加额外 Collider。
/// </summary>
public class SwordWave : MonoBehaviour
{
    public float speed = 17f;
    public float damage = 50f;
    public float life = 1.1f;
    public float radius = 0.42f;

    Transform _owner;
    Color _color = new Color(0.6f, 0.95f, 1f);
    float _age;
    readonly HashSet<Zombie> _hit = new HashSet<Zombie>();

    /// <summary>创建一个飞行剑气。tint 为空时用默认青白色（剑刃风暴会传红色）。</summary>
    public static SwordWave Create(Vector3 pos, Vector3 dir, float damage, Transform owner, Color? tint = null)
    {
        var go = new GameObject("SwordWave");
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(dir);

        Color c = tint ?? new Color(0.6f, 0.95f, 1f);

        // 剑形光刃：中间厚、两头薄的扁片
        var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blade.name = "Blade";
        blade.transform.SetParent(go.transform, false);
        blade.transform.localScale = new Vector3(0.55f, 0.075f, 0.018f);
        var col = blade.GetComponent<Collider>();
        if (col != null) Destroy(col);

        var mat = new Material(Shader.Find("Standard"));
        mat.color = c;
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", c * 2.2f);
        blade.GetComponent<Renderer>().sharedMaterial = mat;

        // 外层辉光：宽而淡，和内核形成层次（挂根物体，避免继承刀身缩放）
        var halo = GameObject.CreatePrimitive(PrimitiveType.Cube);
        halo.name = "Halo";
        halo.transform.SetParent(go.transform, false);
        halo.transform.localScale = new Vector3(0.72f, 0.17f, 0.012f);
        var hc = halo.GetComponent<Collider>();
        if (hc != null) Destroy(hc);
        var haloMat = new Material(Shader.Find("Sprites/Default"));
        haloMat.color = new Color(c.r, c.g, c.b, 0.30f);
        halo.GetComponent<Renderer>().sharedMaterial = haloMat;

        var trail = blade.AddComponent<TrailRenderer>();
        trail.time = 0.22f;
        trail.startWidth = 0.13f;
        trail.endWidth = 0.005f;
        trail.material = new Material(Shader.Find("Sprites/Default"));
        trail.startColor = new Color(c.r, c.g, c.b, 0.95f);
        trail.endColor = new Color(c.r * 0.5f, c.g * 0.8f, c.b, 0f);

        var w = go.AddComponent<SwordWave>();
        w.damage = damage;
        w._owner = owner;
        w._color = c;
        return w;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        _age += dt;
        if (_age > life)
        {
            Destroy(gameObject);
            return;
        }

        transform.position += transform.forward * (speed * dt);
        // 光刃自转，视觉上更像"飞行剑气"
        transform.Rotate(0f, 0f, 720f * dt, Space.Self);

        var hits = Physics.OverlapSphere(transform.position, radius);
        for (int i = 0; i < hits.Length; i++)
        {
            var col = hits[i];
            if (col == null) continue;
            if (_owner != null && col.transform.root == _owner) continue;

            var z = col.GetComponentInParent<Zombie>();
            if (z == null || z.IsDead || _hit.Contains(z)) continue;

            _hit.Add(z);
            z.TakeDamage(damage, false, transform.position);
            CombatFX.Sparks(transform.position, _color, 3, 2.0f, 0.04f, 0.18f);
        }
    }
}
