using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 程序化闪电 / 放电特效（无贴图、无粒子资源，运行时生成）。
/// 核心是锯齿形 LineRenderer 双层叠加：外层青色发光晕 + 内层白亮芯，
/// 用加法混合（ZombieForest/LightningArc）叠出电弧的刺眼高光。
/// 底层由 LightningFXDriver 池化并统一驱动（电流抖动、渐隐、回收），
/// 这里只暴露静态调用入口。
/// </summary>
public static class LightningFX
{
    /// <summary>等离子放电：青绿色电弧。</summary>
    public static readonly Color PlasmaColor = new Color(0.42f, 1f, 0.94f);
    /// <summary>连锁词条：偏冰蓝的电弧，和等离子区分。</summary>
    public static readonly Color ChainColor = new Color(0.66f, 0.82f, 1f);

    /// <summary>画一道电弧（from → to）。jitter &lt;= 0 时按长度自动取。</summary>
    public static void Arc(Vector3 from, Vector3 to, Color color, float width = 0.07f, float life = 0.16f,
                           float jitter = 0f, float delay = 0f)
    {
        LightningFXDriver.I.SpawnArc(from, to, color, width, life, jitter, delay);
    }

    /// <summary>从 from 向一串目标逐跳放电（闪电连锁）。targets 为躯干中心世界坐标。</summary>
    public static void Chain(Vector3 from, IList<Vector3> targets, Color color,
                             float width = 0.08f, float life = 0.24f, float stepDelay = 0.05f)
    {
        var drv = LightningFXDriver.I;
        ZapBody(from, color, 3, 0.55f, 0f);
        Vector3 prev = from;
        int n = targets.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 to = targets[i];
            float arrive = 0.02f + i * stepDelay;
            float w = Mathf.Lerp(width, width * 0.62f, n > 1 ? i / (float)(n - 1) : 0f);
            drv.SpawnArc(prev, to, color, w, life, 0f, arrive);
            ZapBody(to, color, 2, 0.45f, arrive + 0.02f);
            prev = to;
        }
    }

    /// <summary>枪口放电：主束向枪口前方偏转 + 侧向噼啪小弧。scale 控制大小和条数。</summary>
    public static void MuzzleArc(Vector3 muzzle, Vector3 forward, Color color, float scale = 1f)
    {
        var drv = LightningFXDriver.I;
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
        forward.Normalize();

        Vector3 f = (forward + Random.insideUnitSphere * 0.45f).normalized;
        float len = Random.Range(0.18f, 0.34f) * scale;
        drv.SpawnArc(muzzle, muzzle + f * len, color, 0.026f * Mathf.Max(0.6f, scale), 0.10f, len * 0.32f, 0f);

        int extra = scale >= 1f ? 2 : 1;
        for (int i = 0; i < extra; i++)
        {
            Vector3 d = (forward * 0.3f + Random.onUnitSphere).normalized;
            float l = Random.Range(0.09f, 0.22f) * scale;
            drv.SpawnArc(muzzle, muzzle + d * l, color, 0.016f * Mathf.Max(0.6f, scale), 0.075f, l * 0.35f,
                         0.015f + i * 0.02f);
        }
    }

    /// <summary>点附近的细碎电弧（被电击的僵尸身上、放电起点）。</summary>
    public static void ZapBody(Vector3 point, Color color, int arcs = 3, float reach = 0.45f, float delay = 0f)
    {
        var drv = LightningFXDriver.I;
        for (int i = 0; i < arcs; i++)
        {
            Vector3 from = point + Random.insideUnitSphere * 0.14f;
            Vector3 to = point + Random.onUnitSphere * Random.Range(reach * 0.5f, reach);
            drv.SpawnArc(from, to, color, 0.022f, Random.Range(0.08f, 0.14f), reach * 0.35f, delay + i * 0.018f);
        }
    }

    /// <summary>
    /// 等离子命中爆裂：扩散电环 + 中心放射电花 + 向被波及僵尸的链式电弧。
    /// chained 需按离 center 由近到远排好序，电弧才会像"连锁闪电"一跳一跳传过去。
    /// </summary>
    public static void PlasmaBlast(Vector3 center, float radius, IList<Vector3> chained,
                                   Vector3 viewPos, Color color)
    {
        var drv = LightningFXDriver.I;

        // 1) 冲击电环：环面正对玩家，快速扩散后淡出
        Vector3 viewDir = viewPos - center;
        if (viewDir.sqrMagnitude < 1e-4f) viewDir = Vector3.forward;
        drv.SpawnRing(center, viewDir.normalized, 0.12f, radius * 1.28f, color, 0.10f, 0.31f, 0f);

        // 2) 中心放射电花
        int sparks = Mathf.Clamp(Mathf.RoundToInt(radius * 3.6f), 6, 9);
        for (int i = 0; i < sparks; i++)
        {
            Vector3 dir = Random.onUnitSphere;
            float len = radius * Random.Range(0.5f, 1.0f);
            drv.SpawnArc(center, center + dir * len, color, 0.042f, Random.Range(0.11f, 0.17f),
                         len * 0.20f, i * 0.008f);
        }

        // 3) 链式电弧：命中点 → 最近的僵尸 → 下一只……（被波及目标已按距离排好）
        Vector3 prev = center;
        int n = chained.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 to = chained[i];
            float arrive = 0.03f + i * 0.055f;
            float w = Mathf.Lerp(0.10f, 0.060f, n > 1 ? i / (float)(n - 1) : 0f);
            drv.SpawnArc(prev, to, color, w, 0.25f, 0f, arrive);
            ZapBody(to, color, 3, 0.50f, arrive + 0.01f);
            prev = to;
        }
    }
}
