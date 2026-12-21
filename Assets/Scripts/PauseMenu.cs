using System;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 游戏途中常驻右下角的暂停按钮 + 弹出面板。
/// 暂停时由 ZombieGameManager 把 Time.timeScale 设为 0 冻结世界；本类交互用 unscaledDeltaTime / 实时输入，
/// 手柄射线与鼠标点击都走纯几何求交（不依赖 Physics，timeScale=0 也不受影响）。
/// 面板三项：继续游戏 / 重新开始 / 退回主菜单，通过回调交给 GameManager 处理。
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public Transform Head;
    public Transform LeftHand;
    public Transform RightHand;

    /// <summary>参数："resume" / "restart" / "menu"。</summary>
    public Action<string> OnAction;

    const float ButtonSize = 0.10f;
    const float PanelW = 0.52f;
    const float PanelH = 0.46f;
    const float Distance = 1.05f;

    bool _visible;      // 按钮是否常驻（游戏进行中）
    bool _open;         // 暂停面板是否弹出
    bool _clickLatch;
    GameObject _root;
    GameObject _buttonFace;
    Material _buttonMat;
    GameObject _panel;
    readonly System.Collections.Generic.List<GameObject> _options = new System.Collections.Generic.List<GameObject>();
    readonly System.Collections.Generic.List<BoxCollider> _colliders = new System.Collections.Generic.List<BoxCollider>();
    readonly System.Collections.Generic.List<Material> _frameMats = new System.Collections.Generic.List<Material>();
    readonly System.Collections.Generic.List<string> _keys = new System.Collections.Generic.List<string>();
    readonly System.Collections.Generic.List<Color> _baseColors = new System.Collections.Generic.List<Color>();
    int _hover = -1;

    public bool IsOpen { get { return _open; } }
    public bool IsVisible { get { return _visible; } }

    static readonly Color Blue = new Color(0.42f, 0.80f, 1f);
    static readonly Color Green = new Color(0.45f, 0.92f, 0.62f);
    static readonly Color Amber = new Color(1f, 0.78f, 0.35f);

    /// <summary>显示常驻暂停按钮（游戏进行中），不自动弹面板。</summary>
    public void Show()
    {
        if (Head == null) return;
        if (_root == null) Build();
        _visible = true;
        _root.SetActive(true);
    }

    /// <summary>完全隐藏（启动菜单 / 结算），并收起面板。</summary>
    public void Hide()
    {
        _visible = false;
        ClosePanel();
        if (_root != null) _root.SetActive(false);
    }

    /// <summary>外部强制关闭面板（例如 GameManager 恢复游戏）。</summary>
    public void ClosePanel()
    {
        if (_panel != null) _panel.SetActive(false);
        _open = false;
        _hover = -1;
    }

    void OnDestroy()
    {
        if (_root != null) Kill(_root);
        if (_buttonMat != null) Kill(_buttonMat);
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
        _root = new GameObject("Pause Button");
        _root.transform.SetParent(transform, false);

        // —— 常驻小按钮：双竖条暂停图标 + 边框 ——
        _buttonMat = Emissive(new Color(0.06f, 0.10f, 0.16f), new Color(0.10f, 0.22f, 0.34f));
        Cube("Frame", _root.transform, new Vector3(ButtonSize + 0.014f, ButtonSize + 0.014f, 0.006f),
            Vector3.zero, _buttonMat);
        _buttonFace = Cube("Face", _root.transform, new Vector3(ButtonSize, ButtonSize, 0.006f),
            new Vector3(0f, 0f, -0.004f), Emissive(new Color(0.05f, 0.08f, 0.13f), new Color(0.08f, 0.14f, 0.22f)));
        // 暂停两条竖杠
        var barMat = Emissive(new Color(0.72f, 0.86f, 1f), new Color(0.75f, 0.90f, 1f) * 1.2f);
        Cube("Bar L", _root.transform, new Vector3(ButtonSize * 0.16f, ButtonSize * 0.46f, 0.006f),
            new Vector3(-ButtonSize * 0.18f, 0f, -0.008f), barMat);
        Cube("Bar R", _root.transform, new Vector3(ButtonSize * 0.16f, ButtonSize * 0.46f, 0.006f),
            new Vector3(ButtonSize * 0.18f, 0f, -0.008f), barMat);

        // —— 暂停面板：独立挂在组件下，居中正对玩家（不跟随右下角按钮的倾斜朝向）——
        _panel = new GameObject("Pause Panel");
        _panel.transform.SetParent(transform, false);
        _panel.SetActive(false);

        Cube("Backdrop", _panel.transform, new Vector3(PanelW + 0.02f, PanelH + 0.02f, 0.004f),
            new Vector3(0f, 0f, 0.006f), Emissive(Blue * 0.18f, Blue * 0.7f));
        Cube("Face", _panel.transform, new Vector3(PanelW, PanelH, 0.004f),
            Vector3.zero, Emissive(new Color(0.05f, 0.06f, 0.10f), new Color(0.03f, 0.05f, 0.09f)));
        Cube("Top Bar", _panel.transform, new Vector3(PanelW * 0.9f, 0.006f, 0.003f),
            new Vector3(0f, PanelH * 0.5f - 0.02f, -0.003f), Emissive(Blue, Blue * 1.3f));

        MakeText(_panel.transform, new Vector3(0f, PanelH * 0.5f - 0.07f, -0.005f), "暂 停",
            0.0080f, 64, new Color(0.86f, 0.94f, 1f), FontStyle.Bold,
            TextAnchor.MiddleCenter, TextAlignment.Center);

        // 三个选项：继续 / 重开 / 退回主菜单
        AddOption(_panel.transform, "resume", "继续游戏", "返回战场", Green, new Vector3(0f, 0.085f, -0.004f));
        AddOption(_panel.transform, "restart", "重新开始", "本局重来", Amber, new Vector3(0f, -0.045f, -0.004f));
        AddOption(_panel.transform, "menu", "退回主菜单", "回到模式选择", Blue, new Vector3(0f, -0.175f, -0.004f));
    }

    void AddOption(Transform parent, string key, string name, string desc, Color accent, Vector3 pos)
    {
        var root = new GameObject("Opt_" + key);
        root.transform.SetParent(parent, false);
        root.transform.localPosition = pos;
        root.transform.localRotation = Quaternion.identity;

        var frameMat = Emissive(accent * 0.22f, accent * 0.85f);
        Cube("Frame", root.transform, new Vector3(0.44f, 0.105f, 0.004f),
            new Vector3(0f, 0f, 0.006f), frameMat);
        _frameMats.Add(frameMat);
        Cube("Face", root.transform, new Vector3(0.43f, 0.095f, 0.004f),
            Vector3.zero, Emissive(new Color(0.07f, 0.08f, 0.13f), new Color(0.04f, 0.06f, 0.10f)));
        MakeText(root.transform, new Vector3(0f, 0.018f, -0.004f), name,
            0.0058f, 56, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter, TextAlignment.Center);
        MakeText(root.transform, new Vector3(0f, -0.024f, -0.004f), desc,
            0.0040f, 44, new Color(0.72f, 0.78f, 0.88f), FontStyle.Normal, TextAnchor.MiddleCenter, TextAlignment.Center);

        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(0.44f, 0.105f, 0.03f);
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

        // 键鼠模式快捷键：ESC / P 切换暂停面板（打开时等同"继续游戏"）。
        // timeScale=0 不影响 Update 与 Input.GetKeyDown，所以暂停中仍可用。
        bool keyToggle = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);

        if (!_open)
        {
            // 只检测暂停按钮：手柄射线 + 鼠标（热区放大 1.5 倍，方便键鼠点中）
            const float hot = ButtonSize * 1.5f;
            bool pointed = RayOnFace(_buttonFace, LeftHand, hot, hot)
                        || RayOnFace(_buttonFace, RightHand, hot, hot)
                        || RayOnFaceCam(_buttonFace, hot, hot);
            if (_buttonMat != null)
                _buttonMat.SetColor("_EmissionColor", pointed ? new Color(0.20f, 0.42f, 0.62f) : new Color(0.10f, 0.22f, 0.34f));
            bool held = pointed && (ConfirmHeld() || Input.GetMouseButton(0));
            bool down = (held && !_clickLatch) || keyToggle;
            _clickLatch = held;
            if (down) OpenPanel();
        }
        else
        {
            // 面板打开：检测三个选项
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
            bool down = (held && !_clickLatch) || keyToggle;
            _clickLatch = held;
            if (keyToggle)
            {
                // ESC/P 在面板中 = 继续游戏
                if (OnAction != null) OnAction("resume"); else ClosePanel();
                return;
            }
            if (down) Activate(idx);
        }
    }

    void OpenPanel()
    {
        _panel.SetActive(true);
        _open = true;
        _hover = -1;
        _clickLatch = true;   // 打开时扳机多半还按着，松开再按才算选择
    }

    void Activate(int idx)
    {
        if (idx < 0 || idx >= _keys.Count) return;
        string key = _keys[idx];
        ClosePanel();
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

    void Layout()
    {
        Vector3 headPos = Head.position;
        Vector3 fwd = Head.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(fwd, Vector3.up);   // fwd=+Z → right=+X
        // 暂停按钮放右下角，避开左侧背包图标
        Vector3 pos = headPos + fwd * 0.95f - right * 0.60f;
        pos.y = headPos.y - 0.20f;
        _root.transform.position = pos;
        _root.transform.rotation = Quaternion.LookRotation(pos - headPos);

        // 面板居中、正对玩家：+Z 指向远处，面板内容在 -Z 面朝玩家（与启动菜单一致）
        if (_panel != null && _panel.activeSelf)
        {
            Vector3 panelPos = headPos + fwd * Distance;
            panelPos.y = headPos.y + 0.05f;
            _panel.transform.position = panelPos;
            _panel.transform.rotation = Quaternion.LookRotation(fwd);
        }
    }

    bool RayOnFace(GameObject face, Transform hand, float w, float h)
    {
        if (hand == null || face == null) return false;
        return RayOnFace(face, hand.position, hand.forward, w, h);
    }

    bool RayOnFaceCam(GameObject face, float w, float h)
    {
        if (face == null || Camera.main == null) return false;
        var ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        return RayOnFace(face, ray.origin, ray.direction, w, h);
    }

    bool RayOnFace(GameObject face, Vector3 origin, Vector3 dir, float w, float h)
    {
        if (face == null || dir.sqrMagnitude < 1e-6f) return false;
        dir.Normalize();
        Vector3 n = face.transform.forward;
        float denom = Vector3.Dot(dir, n);
        if (Mathf.Abs(denom) < 1e-4f) return false;
        float t = Vector3.Dot(face.transform.position - origin, n) / denom;
        if (t <= 0f || t > 3f) return false;
        Vector3 local = face.transform.InverseTransformPoint(origin + dir * t);
        return Mathf.Abs(local.x) <= w * 0.5f + 0.02f && Mathf.Abs(local.y) <= h * 0.5f + 0.02f;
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
            {
                best = i;   // 后检测的覆盖前面的（取最靠近视线的）
            }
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
        if (dev.TryGetFeatureValue(CommonUsages.primaryButton, out bool pb) && pb) return true;
        return false;
    }
}
