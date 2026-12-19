using UnityEngine;

/// <summary>
/// 战斗特效静态入口：爆炸、火花、火焰、冰霜、冲击环、激光束。
/// 全部程序化生成（无贴图/粒子资源），底层由 CombatFXDriver / LightningFXDriver 池化驱动。
/// </summary>
public static class CombatFX
{
    public static readonly Color ExplosionColor = new Color(1f, 0.52f, 0.16f);
    public static readonly Color FrostColor     = new Color(0.55f, 0.85f, 1f);
    public static readonly Color FlameColor     = new Color(1f, 0.52f, 0.14f);
    public static readonly Color ShockColor     = new Color(1f, 0.86f, 0.46f);
    public static readonly Color StormColor     = new Color(1f, 0.30f, 0.42f);
    public static readonly Color LaserColor     = new Color(1f, 0.36f, 0.78f);
    public static readonly Color TimeColor      = new Color(0.66f, 0.52f, 1f);
    public static readonly Color MeteorColor    = new Color(1f, 0.42f, 0.12f);
    public static readonly Color HealColor      = new Color(0.42f, 1f, 0.58f);

    /// <summary>正对玩家扩散的冲击环（复用闪电系统的锯齿电环，改色）。</summary>
    public static void ShockRing(Vector3 center, float radius, Color color, float width = 0.10f,
                                 float life = 0.30f, float delay = 0f)
    {
        Vector3 cam = Camera.main != null ? Camera.main.transform.position : center + Vector3.forward * 6f;
        Vector3 n = cam - center;
        if (n.sqrMagnitude < 0.01f) n = Vector3.forward;
        LightningFXDriver.I.SpawnRing(center, n.normalized, 0.15f, radius, color, width, life, delay);
    }

    /// <summary>向外飞散的火花（带重力、拖尾减速）。</summary>
    public static void Sparks(Vector3 center, Color color, int count, float speed, float size = 0.06f,
                              float life = 0.38f)
    {
        var drv = CombatFXDriver.I;
        Color hot = Color.Lerp(color, Color.white, 0.45f);
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = Random.onUnitSphere;
            dir.y = Mathf.Abs(dir.y) * 0.8f + 0.15f;
            dir.Normalize();
            float sp = speed * Random.Range(0.45f, 1f);
            drv.SpawnPuff(center, dir * sp, hot, color, size * Random.Range(0.7f, 1.25f), size * 0.15f,
                          life * Random.Range(0.65f, 1f), 0f, -9f, 1.6f);
        }
    }

    /// <summary>爆裂：双层冲击环 + 火球核心 + 飞溅火花。</summary>
    public static void Explosion(Vector3 center, float radius, Color color)
    {
        ShockRing(center, radius * 1.15f, color, 0.12f, 0.34f);
        ShockRing(center, radius * 0.72f, Color.Lerp(color, Color.white, 0.45f), 0.07f, 0.22f, 0.03f);

        Color hot = Color.Lerp(color, new Color(1f, 0.95f, 0.72f), 0.55f);
        CombatFXDriver.I.SpawnPuff(center, Vector3.zero, hot, color, radius * 1.25f, radius * 0.35f, 0.17f);

        Sparks(center, color, Mathf.Clamp(Mathf.RoundToInt(radius * 5f), 7, 12), 5.5f, 0.075f, 0.42f);
    }

    /// <summary>火焰：中心火舌 + 几簇向上飘散的橙黄火苗。</summary>
    public static void FlamePuff(Vector3 center, float scale = 1f)
    {
        var drv = CombatFXDriver.I;

        // 中心火舌：黄白 → 橙，快速缩没
        drv.SpawnPuff(center, Vector3.up * 0.45f * scale, new Color(1f, 0.95f, 0.62f), FlameColor,
                      0.42f * scale, 0.10f * scale, 0.22f);
        drv.SpawnPuff(center + Vector3.up * 0.1f * scale, Vector3.up * 0.8f * scale,
                      new Color(1f, 0.82f, 0.38f), new Color(1f, 0.35f, 0.10f),
                      0.34f * scale, 0.06f * scale, 0.30f, 0.03f);

        for (int i = 0; i < 5; i++)
        {
            Vector3 off = Random.insideUnitSphere * 0.20f * scale;
            Vector3 vel = new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(1.1f, 2.0f), Random.Range(-0.5f, 0.5f))
                        * scale;
            Color cA = new Color(1f, 0.75f, 0.28f);
            Color cB = new Color(1f, 0.26f, 0.06f);
            drv.SpawnPuff(center + off, vel, cA, cB, Random.Range(0.18f, 0.28f) * scale, 0.03f * scale,
                          Random.Range(0.26f, 0.44f), i * 0.02f, 1.6f, 1.0f);
        }
    }

    /// <summary>冰霜：冰蓝冲击环 + 白蓝闪核 + 向外飞散的冰屑。</summary>
    public static void FrostBurst(Vector3 center, float scale = 1f)
    {
        ShockRing(center, 0.9f * scale, FrostColor, 0.06f, 0.22f);

        var drv = CombatFXDriver.I;
        Color ice = new Color(0.82f, 0.95f, 1f);
        drv.SpawnPuff(center, Vector3.zero, ice, FrostColor, 0.44f * scale, 0.10f * scale, 0.16f);

        for (int i = 0; i < 5; i++)
        {
            Vector3 dir = Random.onUnitSphere;
            dir.y = Mathf.Abs(dir.y) * 0.6f + 0.1f;
            dir.Normalize();
            drv.SpawnPuff(center + dir * 0.1f, dir * Random.Range(1.2f, 2.2f) * scale, ice, FrostColor,
                          0.13f * scale, 0.02f, Random.Range(0.24f, 0.36f), i * 0.015f, -2.5f, 2.4f);
        }
    }

    /// <summary>贯穿激光束 + 末端命中火花。</summary>
    public static void LaserBeam(Vector3 from, Vector3 to, Color color, float width = 0.11f, float life = 0.16f)
    {
        CombatFXDriver.I.SpawnBeam(from, to, color, width, life);
        Sparks(to, color, 5, 3.2f, 0.055f, 0.30f);
    }

    /// <summary>休整回血：柔和的绿色双层光环 + 绕着身体缓缓上升的治疗光点。</summary>
    public static void HealBurst(Vector3 center, float scale = 1f)
    {
        ShockRing(center, 1.30f * scale, HealColor, 0.075f, 0.40f);
        ShockRing(center, 0.78f * scale, Color.Lerp(HealColor, Color.white, 0.55f), 0.045f, 0.28f, 0.06f);

        var drv = CombatFXDriver.I;
        Color warm = new Color(0.88f, 1f, 0.66f);
        for (int i = 0; i < 9; i++)
        {
            float ang = (i / 9f) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
            float r = Random.Range(0.22f, 0.46f) * scale;
            Vector3 start = center + new Vector3(Mathf.Cos(ang) * r, Random.Range(-0.62f, -0.25f) * scale, Mathf.Sin(ang) * r);
            Vector3 vel = new Vector3(-Mathf.Sin(ang) * 0.10f, Random.Range(0.48f, 0.85f), Mathf.Cos(ang) * 0.10f) * scale;
            drv.SpawnPuff(start, vel, warm, HealColor, Random.Range(0.075f, 0.13f) * scale, 0.02f * scale,
                          Random.Range(0.46f, 0.66f), i * 0.035f, 0.55f, 1.1f);
        }
    }

    /// <summary>天火陨石：从 target 正上方 height 处落下的橙红火球（带拖尾光球），
    /// fallTime 秒后到达地面——落点爆炸由调用方在同一时刻触发。</summary>
    public static void MeteorFall(Vector3 target, float height, float fallTime)
    {
        var drv = CombatFXDriver.I;
        float speed = height / Mathf.Max(0.05f, fallTime);
        Vector3 start = target + Vector3.up * height;
        Color hot = new Color(1f, 0.86f, 0.45f);

        // 主火球：略延迟后竖直下落；寿命比下落时间稍长，落地瞬间仍保持明亮，随后被落点爆炸接替
        drv.SpawnPuff(start, Vector3.down * speed, hot, MeteorColor, 0.48f, 0.32f,
                      fallTime + 0.14f, 0.02f);
        // 拖尾：几颗稍早出发的小火球，在下降路线上连成一条光迹
        for (int i = 0; i < 4; i++)
        {
            float d = 0.035f * (i + 1);
            drv.SpawnPuff(start + Vector3.up * (d * speed), Vector3.down * speed, hot, MeteorColor,
                          0.26f - i * 0.045f, 0.12f, Mathf.Max(0.08f, fallTime - d + 0.14f), d);
        }
    }
}
