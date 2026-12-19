using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 回旋刃（稀有词条 Boomerang）：挥刀时掷出的旋转发光飞刃。
/// 先直线飞出约 7 米，再折返追回玩家当前位置，沿途对每只首次碰到的僵尸造成一次伤害。
/// </summary>
public class BoomerangBlade : MonoBehaviour
{
    public float damage = 60f;
    public float outSpeed = 15f;
    public float outTime = 0.46f;      // 最远约 7 米
    public float backSpeed = 21f;
    public float hitRadius = 0.55f;
    public Transform returnTo;

    Vector3 _dir;
    Vector3 _start;
    float _t;
    bool _returning;
    readonly HashSet<Zombie> _hit = new HashSet<Zombie>();
    readonly Collider[] _overlapBuf = new Collider[16];

    /// <summary>从 pos 沿 dir 掷出回旋刃。returnTo 为玩家根节点（会飞回其胸口高度）。</summary>
    public static BoomerangBlade Throw(Vector3 pos, Vector3 dir, float damage, Transform returnTo)
    {
        var go = new GameObject("Boomerang");
        go.transform.position = pos;
        var b = go.AddComponent<BoomerangBlade>();
        b.damage = damage;
        b.returnTo = returnTo;
        b._dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
        b._start = pos;
        b.BuildVisual();
        return b;
    }

    void BuildVisual()
    {
        Color c = CombatFX.ShockColor;
        var mat = new Material(Shader.Find("Standard"));
        mat.color = c * 0.6f;
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", c * 0.85f);

        // V 形双刃
        for (int i = 0; i < 2; i++)
        {
            var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
            arm.name = "Arm";
            arm.transform.SetParent(transform, false);
            float s = i == 0 ? 1f : -1f;
            arm.transform.localRotation = Quaternion.Euler(0f, 0f, s * 38f);
            arm.transform.localPosition = new Vector3(s * 0.10f, 0f, 0f);
            arm.transform.localScale = new Vector3(0.34f, 0.045f, 0.10f);
            RuntimeUtil.Kill(arm.GetComponent<Collider>());
            arm.GetComponent<Renderer>().sharedMaterial = mat;
        }

        // 中心光核
        var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "Core";
        core.transform.SetParent(transform, false);
        core.transform.localScale = Vector3.one * 0.10f;
        RuntimeUtil.Kill(core.GetComponent<Collider>());
        core.GetComponent<Renderer>().sharedMaterial = mat;

        var trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.18f;
        trail.startWidth = 0.14f;
        trail.endWidth = 0.01f;
        trail.material = new Material(Shader.Find("Sprites/Default"));
        trail.startColor = new Color(c.r, c.g, c.b, 0.85f);
        trail.endColor = new Color(c.r, c.g * 0.6f, c.b * 0.4f, 0f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        _t += dt;
        transform.Rotate(0f, 900f * dt, 0f, Space.World);

        if (!_returning)
        {
            Vector3 p = _start + _dir * (outSpeed * _t);
            p.y = _start.y;
            transform.position = p;
            if (_t >= outTime)
            {
                _returning = true;
                _t = 0f;
            }
        }
        else
        {
            Vector3 target = returnTo != null ? returnTo.position + Vector3.up * 1.15f : _start;
            Vector3 back = target - transform.position;
            float d = back.magnitude;
            // 回到手上或超时兜底销毁（防止玩家位置异常时飞刃永存）
            if (d < 0.55f || _t > 1.8f)
            {
                Destroy(gameObject);
                return;
            }
            transform.position += back / d * (backSpeed * dt);
        }

        // 沿途切割：同一只僵尸只伤一次
        int n = Physics.OverlapSphereNonAlloc(transform.position, hitRadius, _overlapBuf, ~0,
                                              QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var col = _overlapBuf[i];
            if (col == null) continue;
            var z = col.GetComponentInParent<Zombie>();
            if (z == null || z.IsDead || _hit.Contains(z)) continue;
            _hit.Add(z);
            z.TakeDamage(damage, false, transform.position);
            CombatFX.Sparks(transform.position, CombatFX.ShockColor, 3, 2.2f, 0.05f, 0.22f);
        }
    }
}
