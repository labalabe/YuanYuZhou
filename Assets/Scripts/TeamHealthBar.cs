using UnityEngine;

/// <summary>
/// 相机下方的队伍平均血量条：显示队伍平均血量、80% 隐藏关卡门槛刻度与达标状态。
/// 单机只统计自己，联机把房间内队友的血量比例一起取平均（CoopClient.AverageHealthRatio）。
/// 条形全部用无碰撞体的 Cube + 自发光材质，不挡子弹射线、不吃阴影。
/// </summary>
public class TeamHealthBar : MonoBehaviour
{
    const float W = 0.56f;      // 条宽（米，世界空间）
    const float H = 0.026f;     // 条高
    const float Gate = 0.80f;   // 与 ZombieGameManager.BossHealthGate 一致

    Transform _root;
    Transform _fill;
    Material _fillMat;
    Material _backMat;
    Material _tickMat;
    TextMesh _label;
    TextMesh _gateLabel;

    public static TeamHealthBar Create(Transform camera)
    {
        var go = new GameObject("TeamHealthBar");
        var bar = go.AddComponent<TeamHealthBar>();
        bar.Build(camera);
        return bar;
    }

    void Build(Transform cam)
    {
        _root = new GameObject("Bar Root").transform;
        _root.SetParent(cam, false);
        // 屏幕下方居中，避开左上常驻 HUD 与右下结算横幅，也不挡准星
        _root.localPosition = new Vector3(0f, -0.62f, 1.25f);
        _root.localRotation = Quaternion.identity;

        _backMat = Emissive(new Color(0.045f, 0.052f, 0.085f), new Color(0.05f, 0.09f, 0.16f));
        _fillMat = Emissive(new Color(0.28f, 0.62f, 0.40f), new Color(0.45f, 1f, 0.68f));
        _tickMat = Emissive(new Color(0.95f, 0.78f, 0.32f), new Color(1f, 0.85f, 0.35f));

        Cube("Back", _root, new Vector3(W + 0.012f, H + 0.014f, 0.003f),
            new Vector3(0f, 0f, 0.004f), _backMat);
        _fill = Cube("Fill", _root, new Vector3(W, H, 0.003f), Vector3.zero, _fillMat);
        // 80% 门槛刻度：达标线一眼可见
        Cube("Gate Tick", _root, new Vector3(0.005f, H + 0.030f, 0.003f),
            new Vector3(-W * 0.5f + W * Gate, 0f, -0.002f), _tickMat);

        _label = MakeText(new Vector3(0f, 0.056f, -0.002f), "血量 100%",
            0.0082f, 48, Color.white, FontStyle.Bold);
        _gateLabel = MakeText(new Vector3(-W * 0.5f + W * Gate, -0.052f, -0.002f), "80%",
            0.0055f, 48, new Color(1f, 0.85f, 0.35f), FontStyle.Normal);

        Set(1f, false);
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

    /// <summary>每帧由 ZombieGameManager.UpdateHud 调用。</summary>
    public void Set(float ratio, bool bossActive)
    {
        if (_root == null) return;
        ratio = Mathf.Clamp01(ratio);
        float w = Mathf.Max(0.0005f, W * ratio);
        _fill.localScale = new Vector3(w, H, 0.003f);
        _fill.localPosition = new Vector3(-W * 0.5f + w * 0.5f, 0f, 0f);

        bool ready = ratio > Gate;
        Color c = bossActive ? new Color(0.72f, 0.45f, 1f)
                : ready ? new Color(0.45f, 1f, 0.68f)
                        : new Color(1f, 0.60f, 0.30f);
        float pulse = ready || bossActive ? 1.15f + 0.25f * Mathf.Sin(Time.time * 4f) : 0.85f;
        _fillMat.color = c * 0.7f;
        _fillMat.SetColor("_EmissionColor", c * pulse);

        int n = CoopClient.HealthSampleCount;
        string state = bossActive ? "隐藏关卡进行中"
                     : ready ? "隐藏关卡就绪"
                             : "未达 80% 门槛";
        _label.text = (n > 1 ? "队伍平均血量 " : "血量 ")
                    + Mathf.RoundToInt(ratio * 100f) + "%   " + state;
        _label.color = bossActive ? new Color(0.86f, 0.72f, 1f)
                     : ready ? new Color(0.72f, 1f, 0.82f)
                             : new Color(1f, 0.85f, 0.70f);
        if (_gateLabel != null) _gateLabel.gameObject.SetActive(!bossActive);
    }

    void OnDestroy()
    {
        if (_fillMat != null) Destroy(_fillMat);
        if (_backMat != null) Destroy(_backMat);
        if (_tickMat != null) Destroy(_tickMat);
    }
}
