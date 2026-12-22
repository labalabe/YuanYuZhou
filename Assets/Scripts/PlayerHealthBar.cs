using UnityEngine;

/// <summary>
/// 玩家血量条：常驻视野「中间偏左下」，战斗/选牌/营地期间实时显示 当前生命 / 上限 / 百分比。
/// VR 玩时余光就能看到，不用抬头找左上角 HUD 文字。
/// 真实 MeshRenderer 渲染（自发光材质），VR 双眼都可见；无碰撞体、不投阴影，不挡射线。
/// </summary>
public class PlayerHealthBar : MonoBehaviour
{
    const float W = 0.42f;      // 条宽
    const float H = 0.026f;     // 条高

    Transform _root;
    Transform _fill;
    Material _fillMat;
    Material _backMat;
    Material _tickMat;
    TextMesh _label;

    public static PlayerHealthBar Create(Transform camera)
    {
        var go = new GameObject("PlayerHealthBar");
        // 关键：组件对象必须挂在相机下，可视内容挂在组件对象下（不是直接挂相机）。
        // 否则 go.SetActive(false) 只隐藏空对象，挂相机上的条会一直显示。
        go.transform.SetParent(camera, false);
        var bar = go.AddComponent<PlayerHealthBar>();
        bar.Build();
        return bar;
    }

    void Build()
    {
        _root = new GameObject("Bar Root").transform;
        _root.SetParent(transform, false);
        // 中间偏左下：在左上 HUD 文字与正中下方 BOSS 血条之间留出位置。
        _root.localPosition = new Vector3(-0.48f, -0.54f, 1.25f);
        _root.localRotation = Quaternion.identity;

        _backMat = Emissive(new Color(0.04f, 0.05f, 0.07f), new Color(0.03f, 0.04f, 0.06f));
        _fillMat = Emissive(new Color(0.25f, 0.85f, 0.40f), new Color(0.35f, 1f, 0.50f));
        _tickMat = Emissive(new Color(0.90f, 0.90f, 0.90f), new Color(1f, 1f, 1f));

        Cube("Back", _root, new Vector3(W + 0.010f, H + 0.012f, 0.003f),
            new Vector3(0f, 0f, 0.004f), _backMat);
        _fill = Cube("Fill", _root, new Vector3(W, H, 0.003f), Vector3.zero, _fillMat);
        // 50% 刻度，方便一眼看出是否过半
        Cube("Half Tick", _root, new Vector3(0.003f, H + 0.020f, 0.003f),
            new Vector3(0f, 0f, -0.002f), _tickMat);

        _label = MakeText(new Vector3(0f, 0.048f, -0.002f), "生命 100/100  100%",
            0.0072f, 48, new Color(1f, 1f, 1f), FontStyle.Bold);
        Set(1f, 1f);
    }

    static Material Emissive(Color baseColor, Color glow)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = baseColor;
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", glow);
        return m;
    }

    static Transform Cube(string name, Transform parent, Vector3 scale, Vector3 pos, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var col = go.GetComponent<Collider>();
        if (col != null)
        {
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    TextMesh MakeText(Vector3 localPos, string text, float charSize, int fontSize,
                      Color color, FontStyle style)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(_root, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;   // TextMesh 正面朝 -Z，正对相机
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);            // 中文必须中文字体
        tm.text = text;
        tm.fontSize = fontSize;
        tm.characterSize = charSize;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = color;
        tm.fontStyle = style;
        return tm;
    }

    /// <summary>每帧由 ZombieGameManager.Update 调用。</summary>
    public void Set(float current, float total)
    {
        if (_root == null) return;
        total = Mathf.Max(1f, total);
        float frac = Mathf.Clamp01(current / total);
        float w = Mathf.Max(0.0005f, W * frac);
        _fill.localScale = new Vector3(w, H, 0.003f);
        _fill.localPosition = new Vector3(-W * 0.5f + w * 0.5f, 0f, 0f);

        // 满血绿 → 半血黄 → 濒死红；越低脉动越快
        Color c = frac > 0.5f
            ? Color.Lerp(new Color(1f, 0.82f, 0.25f), new Color(0.25f, 1f, 0.40f), (frac - 0.5f) * 2f)
            : Color.Lerp(new Color(1f, 0.24f, 0.24f), new Color(1f, 0.82f, 0.25f), frac * 2f);
        float speed = 3f + (1f - frac) * 7f;
        _fillMat.color = c * 0.75f;
        _fillMat.SetColor("_EmissionColor", c * (1.0f + 0.20f * Mathf.Sin(Time.time * speed)));

        _label.text = "生命 " + Mathf.Max(0, Mathf.CeilToInt(current)) + " / " + Mathf.CeilToInt(total)
                    + "   " + Mathf.RoundToInt(frac * 100f) + "%";
        _label.color = c * 0.45f + new Color(0.55f, 0.55f, 0.55f);
    }

    void OnDestroy()
    {
        if (_fillMat != null) Destroy(_fillMat);
        if (_backMat != null) Destroy(_backMat);
        if (_tickMat != null) Destroy(_tickMat);
    }
}
