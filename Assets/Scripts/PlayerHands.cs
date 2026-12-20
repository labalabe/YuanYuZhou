using UnityEngine;

/// <summary>
/// 第一人称玩家手模：程序化握姿手（掌心 + 四指 + 拇指 + 袖口），替代原来的
/// XR 手柄外壳。挂在左右控制器下，掌心正好包住枪柄 / 刀柄。
///
/// 控制器坐标系：-Z 为手柄指向（ShooterRig 的 ApplyControllerMaterials 注释），
/// 但枪 / 刀模型都建在 +Z 前方，所以手模也朝 +Z 张开握持。
/// 所有几何共用一个皮肤材质 + 一个袖口材质，不额外增加 draw call 变体。
/// </summary>
public static class PlayerHands
{
    // 玩家模型制服/皮肤配色（与落日暖色扁平插画风一致）
    static readonly Color Skin = new Color(0.86f, 0.68f, 0.54f);
    static readonly Color Sleeve = new Color(0.30f, 0.34f, 0.30f);
    static readonly Color Glove = new Color(0.24f, 0.22f, 0.20f);

    static Material _skinMat, _sleeveMat, _gloveMat;

    static void EnsureMaterials()
    {
        if (_skinMat != null) return;
        _skinMat = Mat(Skin, 0f, 0.28f);
        _sleeveMat = Mat(Sleeve, 0f, 0.22f);
        _gloveMat = Mat(Glove, 0f, 0.35f);
    }

    static Material Mat(Color c, float metallic, float gloss)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = c;
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Glossiness", gloss);
        return m;
    }

    static GameObject Prim(string name, PrimitiveType type, Transform parent,
                           Vector3 pos, Vector3 scale, Material mat, Vector3? euler = null)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        if (euler.HasValue) go.transform.localRotation = Quaternion.Euler(euler.Value);
        var col = go.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.Destroy(col);
        var r = go.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        return go;
    }

    /// <summary>
    /// 在一只控制器下建握姿手模。
    /// </summary>
    /// <param name="controller">控制器 Transform</param>
    /// <param name="left">是否左手（影响拇指朝向与袖口偏转）</param>
    /// <param name="gripZ">握把中心相对控制器的 +Z 距离（枪 ~0.16 / 刀 ~0.12）</param>
    /// <param name="gripY">握把中心相对控制器的高度偏移</param>
    public static Transform Build(Transform controller, bool left, float gripZ, float gripY)
    {
        EnsureMaterials();
        var root = new GameObject(left ? "Player Hand L" : "Player Hand R");
        root.transform.SetParent(controller, false);
        root.transform.localPosition = new Vector3(0f, gripY, gripZ);
        root.transform.localRotation = Quaternion.identity;

        float s = left ? -1f : 1f;

        // 袖口 / 前臂：从手腕往身体方向（-Z）延伸
        Prim("Forearm", PrimitiveType.Capsule, root.transform,
            new Vector3(s * 0.006f, -0.012f, -0.095f),
            new Vector3(0.052f, 0.072f, 0.052f), _sleeveMat,
            new Vector3(90f, 0f, 0f));
        Prim("Cuff", PrimitiveType.Cylinder, root.transform,
            new Vector3(0f, -0.012f, -0.030f),
            new Vector3(0.056f, 0.012f, 0.056f), _sleeveMat,
            new Vector3(90f, 0f, 0f));

        // 掌心：包住握把的厚方块（握把握在掌心中央）
        Prim("Palm", PrimitiveType.Cube, root.transform,
            new Vector3(0f, 0.004f, 0.006f),
            new Vector3(0.072f, 0.078f, 0.062f), _gloveMat);

        // 四指：沿 +Z 从掌心上方伸出并向内弯，扣住握把前侧
        for (int i = 0; i < 4; i++)
        {
            float x = (-0.024f + i * 0.016f) * (left ? -1f : 1f);
            float len = i == 0 ? 0.048f : i == 3 ? 0.042f : 0.054f;
            Prim("Finger" + i, PrimitiveType.Capsule, root.transform,
                new Vector3(x, 0.036f, 0.030f),
                new Vector3(0.014f, len * 0.5f, 0.014f), _gloveMat,
                new Vector3(90f, 0f, 0f));
            // 指尖向内扣
            Prim("FingerTip" + i, PrimitiveType.Capsule, root.transform,
                new Vector3(x, 0.024f, 0.030f + len * 0.48f),
                new Vector3(0.013f, 0.015f, 0.013f), _skinMat,
                new Vector3(0f, 0f, 0f));
        }

        // 拇指：从掌心外侧斜向内侧扣住握把
        Prim("Thumb", PrimitiveType.Capsule, root.transform,
            new Vector3(s * 0.042f, 0.014f, 0.008f),
            new Vector3(0.017f, 0.030f, 0.017f), _gloveMat,
            new Vector3(0f, 0f, s * 58f));

        // 手背/腕部皮肤，避免袖口与手套之间露出断层
        Prim("Wrist", PrimitiveType.Capsule, root.transform,
            new Vector3(0f, -0.006f, -0.026f),
            new Vector3(0.048f, 0.020f, 0.048f), _skinMat,
            new Vector3(90f, 0f, 0f));

        return root.transform;
    }
}
