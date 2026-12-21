using System;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 对局结算面板：结算后居中显示，提供"再来一局 / 返回主菜单"两个按钮。
/// 交互与暂停菜单一致：手柄射线 + 扳机/A、鼠标点击、键盘 A(重开) / ESC(主菜单)。
/// 不暂停世界（结算时本局已停），只用实时输入，与 timeScale 无关。
/// </summary>
public class SettleMenu : MonoBehaviour
{
    public Transform Head;
    public Transform LeftHand;
    public Transform RightHand;

    /// <summary>参数："restart" / "menu"。</summary>
    public Action<string> OnAction;

    const float PanelW = 0.62f;
    const float PanelH = 0.50f;
    const float Distance = 1.15f;

    bool _visible;
    GameObject _root;
    GameObject _panel;
    TextMesh _summary;
    readonly System.Collections.Generic.List<BoxCollider> _colliders = new System.Collections.Generic.List<BoxCollider>();
    readonly System.Collections.Generic.List<Material> _frameMats = new System.Collections.Generic.List<Material>();
    readonly System.Collections.Generic.List<string> _keys = new System.Collections.Generic.List<string>();
    readonly System.Collections.Generic.List<GameObject> _options = new System.Collections.Generic.List<GameObject>();
    readonly System.Collections.Generic.List<Color> _baseColors = new System.Collections.Generic.List<Color>();
    int _hover = -1;
    bool _clickLatch;
    bool _aLatch;

    static readonly Color Green = new Color(0.45f, 0.92f, 0.62f);
    static readonly Color Blue = new Color(0.42f, 0.80f, 1f);
    static readonly Color Amber = new Color(1f, 0.78f, 0.35f);

    public bool IsVisible { get { return _visible; } }

    /// <summary>显示结算面板；summary 为一行或多行结算摘要。</summary>
    public void Show(string summary)
    {
        if (Head == null) return;
        if (_root == null) Build();
        _summary.text = summary ?? "";
        _root.SetActive(true);
        _panel.SetActive(true);
        _visible = true;
        _hover = -1;
        _clickLatch = true;   // 结算瞬间扳机多半还按着，松开再按才算选择
    }

    /// <summary>线上结算结果异步到达后刷新面板摘要，不重建面板。</summary>
    public void SetSummary(string summary)
    {
        if (_summary != null) _summary.text = summary ?? "";
    }

    public void Hide()
    {
        _visible = false;
        _hover = -1;
        if (_root != null) _root.SetActive(false);
    }

    void OnDestroy()
    {
        if (_root != null) Kill(_root);
        foreach (var m in _frameMats) Kill(m);
        _root = null;
    }

    static void Kill(UnityEngine.Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    void Build()
    {
        _root = new GameObject("Settle Panel");
        _root.transform.SetParent(transform, false);

        _panel = new GameObject("Face Root");
        _panel.transform.SetParent(_root.transform, false);

        Cube("Backdrop", _panel.transform, new Vector3(PanelW + 0.02f, PanelH + 0.02f, 0.004f),
            new Vector3(0f, 0f, 0.006f), Emissive(Blue * 0.16f, Blue * 0.65f));
        Cube("Face", _panel.transform, new Vector3(PanelW, PanelH, 0.004f),
            Vector3.zero, Emissive(new Color(0.05f, 0.06f, 0.10f), new Color(0.03f, 0.05f, 0.09f)));
        Cube("Top Bar", _panel.transform, new Vector3(PanelW * 0.9f, 0.006f, 0.003f),
            new Vector3(0f, PanelH * 0.5f - 0.02f, -0.003f), Emissive(Amber, Amber * 1.3f));

        MakeText(_panel.transform, new Vector3(0f, PanelH * 0.5f - 0.07f, -0.005f), "对 局 结 算",
            0.0085f, 64, new Color(1f, 0.92f, 0.72f), FontStyle.Bold,
            TextAnchor.MiddleCenter, TextAlignment.Center);

        _summary = MakeText(_panel.transform, new Vector3(0f, 0.115f, -0.005f), "",
            0.0052f, 52, new Color(0.82f, 0.88f, 0.96f), FontStyle.Normal,
            TextAnchor.MiddleCenter, TextAlignment.Center);

        AddOption("restart", "再来一局", "保留模式，重新配置", Green, new Vector3(0f, 0.005f, -0.004f));
        AddOption("menu", "返回主菜单", "回到模式选择", Blue, new Vector3(0f, -0.135f, -0.004f));
    }

    void AddOption(string key, string name, string desc, Color accent, Vector3 pos)
    {
        var root = new GameObject("Opt_" + key);
        root.transform.SetParent(_panel.transform, false);
        root.transform.localPosition = pos;
        root.transform.localRotation = Quaternion.identity;

        var frameMat = Emissive(accent * 0.22f, accent * 0.85f);
        Cube("Frame", root.transform, new Vector3(0.50f, 0.11f, 0.004f),
            new Vector3(0f, 0f, 0.006f), frameMat);
        _frameMats.Add(frameMat);
        Cube("Face", root.transform, new Vector3(0.49f, 0.10f, 0.004f),
            Vector3.zero, Emissive(new Color(0.07f, 0.08f, 0.13f), new Color(0.04f, 0.06f, 0.10f)));
        MakeText(root.transform, new Vector3(0f, 0.019f, -0.004f), name,
            0.0060f, 56, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter, TextAlignment.Center);
        MakeText(root.transform, new Vector3(0f, -0.025f, -0.004f), desc,
            0.0040f, 44, new Color(0.72f, 0.78f, 0.88f), FontStyle.Normal, TextAnchor.MiddleCenter, TextAlignment.Center);

        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(0.50f, 0.11f, 0.03f);
        box.center = new Vector3(0f, 0f, 0.004f);
        _colliders.Add(box);
        _keys.Add(key);
        _baseColors.Add(accent);
        _options.Add(root);
    }

    static Material Emissive(Color baseColor, Color glow)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = baseColor;
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", glow);
        return m;
    }

    static GameObject Cube(string name, Transform parent, Vector3 scale, Vector3 pos, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        Kill(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }

    static TextMesh MakeText(Transform parent, Vector3 localPos, string text, float charSize, int fontSize,
                             Color color, FontStyle style, TextAnchor anchor, TextAlignment align)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);
        tm.text = text;
        tm.fontSize = fontSize;
        tm.characterSize = charSize;
        tm.anchor = anchor;
        tm.alignment = align;
        tm.color = color;
        tm.fontStyle = style;
        return tm;
    }

    void Update()
    {
        if (!_visible || Head == null || _root == null) return;
        Layout();

        int idx = -1;
        if (LeftHand != null) RayOnOptions(LeftHand.position, LeftHand.forward, ref idx);
        if (RightHand != null) RayOnOptions(RightHand.position, RightHand.forward, ref idx);
        if (Camera.main != null)
        {
            var ray = Camera.main.ScreenPointToRay(Input.mousePosition);
            RayOnOptions(ray.origin, ray.direction, ref idx);
        }
        SetHover(idx);

        bool held = idx >= 0 && (ConfirmHeld() || Input.GetMouseButton(0));
        bool down = held && !_clickLatch;
        _clickLatch = held;

        // 手柄 A 键：指向按钮则选它，未指向则默认再来一局（沿用结算横幅提示）
        bool aNow = PrimaryDown(XRNode.LeftHand) || PrimaryDown(XRNode.RightHand);
        bool aPressed = aNow && !_aLatch;
        _aLatch = aNow;
        if (aPressed)
        {
            if (idx >= 0) Activate(idx);
            else if (OnAction != null) OnAction("restart");
            return;
        }

        // 键盘快捷：Enter 再来一局，ESC/M 返回主菜单（即使没有指向按钮也生效）
        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M))
        {
            if (OnAction != null) OnAction("menu");
            return;
        }
        if (Input.GetKeyDown(KeyCode.Return))
        {
            if (OnAction != null) OnAction("restart");
            return;
        }
        if (down) Activate(idx);
    }

    void Layout()
    {
        Vector3 headPos = Head.position;
        Vector3 fwd = Head.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 pos = headPos + fwd * Distance;
        pos.y = headPos.y + 0.04f;
        _root.transform.position = pos;
        _root.transform.rotation = Quaternion.LookRotation(fwd);
    }

    void Activate(int idx)
    {
        if (idx < 0 || idx >= _keys.Count) return;
        string key = _keys[idx];
        if (OnAction != null) OnAction(key);
    }

    void SetHover(int idx)
    {
        if (_hover == idx) return;
        _hover = idx;
        for (int i = 0; i < _frameMats.Count; i++)
        {
            bool on = i == idx;
            Color b = i < _baseColors.Count ? _baseColors[i] : Color.cyan;
            _frameMats[i].SetColor("_EmissionColor", on ? new Color(1f, 0.85f, 0.4f) * 1.3f : b * 0.85f);
            if (i < _options.Count && _options[i] != null)
                _options[i].transform.localScale = Vector3.one * (on ? 1.06f : 1f);
        }
    }

    void RayOnOptions(Vector3 origin, Vector3 dir, ref int best)
    {
        if (dir.sqrMagnitude < 1e-6f) return;
        dir.Normalize();
        for (int i = 0; i < _colliders.Count; i++)
        {
            var c = _colliders[i];
            Vector3 n = c.transform.forward;
            float denom = Vector3.Dot(dir, n);
            if (Mathf.Abs(denom) < 1e-4f) continue;
            float t = Vector3.Dot(c.transform.position - origin, n) / denom;
            if (t <= 0f) continue;
            Vector3 local = c.transform.InverseTransformPoint(origin + dir * t);
            if (Mathf.Abs(local.x) <= c.size.x * 0.5f + 0.015f && Mathf.Abs(local.y) <= c.size.y * 0.5f + 0.015f)
                best = i;
        }
    }

    static bool ConfirmHeld()
    {
        return ConfirmOn(XRNode.LeftHand) || ConfirmOn(XRNode.RightHand);
    }

    static bool ConfirmOn(XRNode node)
    {
        var dev = InputDevices.GetDeviceAtXRNode(node);
        if (!dev.isValid) return false;
        if (dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool tb) && tb) return true;
        if (dev.TryGetFeatureValue(CommonUsages.trigger, out float tf) && tf >= 0.55f) return true;
        return false;
    }

    static bool PrimaryDown(XRNode node)
    {
        var dev = InputDevices.GetDeviceAtXRNode(node);
        return dev.isValid && dev.TryGetFeatureValue(CommonUsages.primaryButton, out bool pb) && pb;
    }
}
