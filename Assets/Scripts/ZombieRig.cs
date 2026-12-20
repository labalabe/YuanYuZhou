using UnityEngine;

/// <summary>
/// 给没有骨骼的僵尸静态模型烘焙程序化步态权重：
///   uv2.x/uv2.y = +X/-X 腿权重
///   uv3.x/uv3.y = +X/-X 手臂权重
///   uv4.x       = 小腿（膝以下）权重
/// 供 ZombieForest/ZombieWalk 顶点着色器驱动髋 / 膝 / 肩摆动与躯干起伏。
/// </summary>
public static class ZombieRig
{
    public struct RigParams
    {
        public float hipY, kneeY, hipZ;
        public float legLen;
        public float shoulderY, shoulderZ;
    }

    // 归一化身高比例（0=脚底，1=头顶），按三种僵尸模型的体型统计得出
    const float HipU = 0.52f;
    const float KneeU = 0.27f;
    const float ShoulderU = 0.82f;
    const float ArmBottomU0 = 0.275f;   // 手垂到约 0.33H；低于此高度只可能是脚，防止脚被误当手臂
    const float ArmBottomU1 = 0.335f;

    // 各类型模型躯干与手臂之间的 |x| 空隙（局部坐标，米）：Ranger / Lumberjack / Hiker / Boss
    static readonly float[] ArmInnerX = { 0.225f, 0.300f, 0.215f, 0.300f };
    static readonly float[] ArmOuterX = { 0.290f, 0.370f, 0.265f, 0.400f };

    static float SStep(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    public static Mesh Bake(Mesh src, int typeIndex, out RigParams rig)
    {
        rig = default;
        if (src == null) return null;
        var verts = src.vertices;
        if (verts.Length == 0) return null;

        float minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < verts.Length; i++)
        {
            float y = verts[i].y;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        float h = Mathf.Max(0.01f, maxY - minY);
        int ti = Mathf.Clamp(typeIndex, 0, ArmInnerX.Length - 1);
        float armInner = ArmInnerX[ti];
        float armOuter = ArmOuterX[ti];

        // 先统计腿部 / 手臂的平均 z，作为髋、膝、肩旋转轴的 z 位置
        float legZSum = 0f; int legZCount = 0;
        float armZSum = 0f; int armZCount = 0;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            float u = (v.y - minY) / h;
            float ax = Mathf.Abs(v.x);
            float armW = SStep(ArmBottomU0, ArmBottomU1, u) * SStep(armInner, armOuter, ax);
            if (armW > 0.5f) { armZSum += v.z; armZCount++; }
            if (u < 0.38f && ax > 0.02f) { legZSum += v.z; legZCount++; }
        }
        rig.hipY = minY + HipU * h;
        rig.kneeY = minY + KneeU * h;
        rig.legLen = rig.hipY - minY;
        rig.hipZ = legZCount > 0 ? legZSum / legZCount : 0f;
        rig.shoulderY = minY + ShoulderU * h;
        rig.shoulderZ = armZCount > 0 ? armZSum / armZCount : 0f;

        var uv2 = new Vector2[verts.Length];
        var uv3 = new Vector2[verts.Length];
        var uv4 = new Vector2[verts.Length];

        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            float u = (v.y - minY) / h;
            float ax = Mathf.Abs(v.x);

            // 手臂：|x| 超出躯干宽度，且高于手部最低点
            float armW = SStep(ArmBottomU0, ArmBottomU1, u) * SStep(armInner, armOuter, ax);
            // 腿：髋部以下且不是手臂；髋线上下平滑过渡
            float legY = 1f - SStep(HipU - 0.055f, HipU + 0.050f, u);
            float legW = legY * (1f - armW);
            // 左右侧在 x=0（裆部中线）平滑混合
            float sidePos = SStep(-0.02f, 0.02f, v.x);
            float sideNeg = 1f - sidePos;

            uv2[i] = new Vector2(legW * sidePos, legW * sideNeg);
            uv3[i] = new Vector2(armW * sidePos, armW * sideNeg);
            // 膝以下权重（小腿 + 脚）
            float shin = 1f - SStep(KneeU - 0.040f, KneeU + 0.045f, u);
            uv4[i] = new Vector2(shin, 0f);
        }

        var mesh = Object.Instantiate(src);
        mesh.name = src.name + "_Rig";
        mesh.SetUVs(1, uv2);
        mesh.SetUVs(2, uv3);
        mesh.SetUVs(3, uv4);
        return mesh;
    }
}
