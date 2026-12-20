using UnityEngine;

/// <summary>
/// 隐藏关卡双生 BOSS 血量条：显示两只 BOSS 当前剩余血量合计 / 总血量。
/// 只在 BOSS 战期间显示，平时隐藏。血量已按用户要求放大 10 倍（普通基准 ×6 → ×60，两只合计 7200）。
/// 无碰撞体、不投阴影，避免挡住射击射线。
/// </summary>
public class BossHealthBar : MonoBehaviour
{
    const float W = 0.72f;      // 条宽，比原来的队伍血量条更长更醒目
    const float H = 0.030f;

    Transform _root;
    Transform _fill;
    Material _fillMat;
    Material _backMat;
    Material _tickMat;
    TextMesh _label;
    TextMesh _note;

    public static BossHealthBar Create(Transform camera)
    {
        var go = new GameObject("BossHealthBar");
        // 关键：组件对象必须挂在相机下，且可视内容挂在组件对象下（不是直接挂相机）。
        // 否则 go.SetActive(false) 只隐藏空对象，挂相机上的条会一直显示。
        go.transform.SetParent(camera, false);
        var bar = go.AddComponent<BossHealthBar>();
        bar.Build();
        return bar;
    }

    void Build()
    {
        _root = new GameObject("Bar Root").transform;
        _root.SetParent(transform, false);   // 挂到组件对象下，SetActive 才能整体隐藏
        _root.localPosition = new Vector3(0f, -0.62f, 1.25f);
        _root.localRotation = Quaternion.identity;

        _backMat = Emissive(new Color(0.045f, 0.052f, 0.085f), new Color(0.05f, 0.09f, 0.16f));
        _fillMat = Emissive(new Color(0.48f, 0.30f, 0.68f), new Color(0.75f, 0.45f, 1f));
        _tickMat = Emissive(new Color(0.95f, 0.78f, 0.32f), new Color(1f, 0.85f, 0.35f));

        Cube("Back", _root, new Vector3(W + 0.012f, H + 0.014f, 0.003f),
            new Vector3(0f, 0f, 0.004f), _backMat);
        _fill = Cube("Fill", _root, new Vector3(W, H, 0.003f), Vector3.zero, _fillMat);
        // 半血刻度，方便看清 BOSS 是否过半
        Cube("Half Tick", _root, new Vector3(0.005f, H + 0.026f, 0.003f),
            new Vector3(0f, 0f, -0.002f), _tickMat);

        _label = MakeText(new Vector3(0f, 0.058f, -0.002f), "双生 BOSS 血量 7200 / 7200  100%",
            0.0082f, 48, new Color(1f, 0.82f, 0.92f), FontStyle.Bold);
        _note = MakeText(new Vector3(0f, -0.052f, -0.002f), "体力 ×60（原 6 倍 ×10） · 伤害即积分",
            0.0055f, 48, new Color(0.85f, 0.78f, 0.95f), FontStyle.Normal);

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
        GameFont.Apply(tm);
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
    public void Set(float remaining, float total)
    {
        if (_root == null) return;
        total = Mathf.Max(1f, total);
        float frac = Mathf.Clamp01(remaining / total);
        float w = Mathf.Max(0.0005f, W * frac);
        _fill.localScale = new Vector3(w, H, 0.003f);
        _fill.localPosition = new Vector3(-W * 0.5f + w * 0.5f, 0f, 0f);

        // 满血紫 → 半血橙 → 濒死红，越危险脉动越快
        Color c = frac > 0.5f
            ? Color.Lerp(new Color(1f, 0.60f, 0.35f), new Color(0.78f, 0.48f, 1f), (frac - 0.5f) * 2f)
            : Color.Lerp(new Color(1f, 0.28f, 0.28f), new Color(1f, 0.60f, 0.35f), frac * 2f);
        float speed = 3f + (1f - frac) * 7f;
        _fillMat.color = c * 0.75f;
        _fillMat.SetColor("_EmissionColor", c * (1.05f + 0.22f * Mathf.Sin(Time.time * speed)));

        _label.text = "双生 BOSS 血量 " + Mathf.RoundToInt(Mathf.Max(0f, remaining)) + " / "
                    + Mathf.RoundToInt(total) + "   " + Mathf.RoundToInt(frac * 100f) + "%";
        _label.color = c * 0.45f + new Color(0.55f, 0.55f, 0.55f);
        if (_note != null) _note.gameObject.SetActive(frac > 0f);
    }

    void OnDestroy()
    {
        if (_fillMat != null) Destroy(_fillMat);
        if (_backMat != null) Destroy(_backMat);
        if (_tickMat != null) Destroy(_tickMat);
    }
}
