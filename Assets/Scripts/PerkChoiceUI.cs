using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 营地/开局选择：悬浮卡牌（营地含第 4 张「休整」，四张时按弧形排布）。
/// 支持两种输入——VR 里伸手抓（手距 &lt; 阈值），编辑器/键鼠下鼠标点击。
/// 卡面：深色底 + 按稀有度着色的发光边框 + 顶部图标 + 名称 + 描述。
/// </summary>
public class PerkChoiceUI : MonoBehaviour
{
    /// <summary>一个可选卡片。Key 由调用方解析（"perk:xxx" / "loadout:xxx"）。</summary>
    public struct Option
    {
        public string Key;
        public string Name;
        public string Desc;
        public Color Accent;
        /// <summary>品阶：0 普通 / 1 稀有 / 2 史诗；决定光粒数量、亮度、速度与环绕轨道。</summary>
        public int Tier;
    }

    public Transform Head;
    public Transform LeftHand;
    public Transform RightHand;
    public Action<string> OnOptionPicked;

    const float CardW = 0.30f;
    const float CardH = 0.42f;
    const float CardGap = 0.07f;
    const float Distance = 1.10f;
    const float PickRadius = 0.16f;
    const float HoverRadius = 0.26f;
    const float MaxSelectionTime = 45f;

    readonly List<GameObject> _cards = new List<GameObject>();
    readonly List<BoxCollider> _colliders = new List<BoxCollider>();
    readonly List<Material> _frameMats = new List<Material>();
    readonly List<string> _keys = new List<string>();
    readonly List<Color> _baseColors = new List<Color>();
    readonly List<CardParticles.Rig> _particles = new List<CardParticles.Rig>();

    bool _active;
    float _pickTimer = -1f;
    int _pickedIndex = -1;
    int _hoverIndex = -1;
    float _elapsed;
    bool _confirmLatch;

    // 一次性刷新：每次选牌开始时重置，点一次后本次选牌不再出现刷新按钮。
    bool _refreshEnabled;      // 本类选牌是否允许刷新（由 GameManager 决定：固定配置页不允许）
    bool _refreshUsed;
    GameObject _refreshButton;

    public bool IsActive { get { return _active; } }

    /// <summary>开始新一轮选牌：允许一次刷新（若该页支持）。</summary>
    public void ResetRefresh(bool enabled)
    {
        _refreshEnabled = enabled;
        _refreshUsed = false;
    }

    // ---- 对外入口 ----

    /// <summary>展示词条候选（自动附带稀有度配色）。</summary>
    public void ShowPerks(List<Perks.Def> defs)
    {
        var opts = new List<Option>();
        foreach (var d in defs)
        {
            string tag = d.Rarity == Rarity.Epic ? "[史诗] "
                       : d.Rarity == Rarity.Rare ? "[稀有] " : "";
            opts.Add(new Option
            {
                Key = "perk:" + d.Id,
                Name = d.Name,
                Desc = tag + d.Desc,
                Accent = Perks.RarityColor(d.Rarity),
                Tier = (int)d.Rarity,
            });
        }
        ShowOptions(opts);
    }

    public void ShowOptions(List<Option> options)
    {
        Clear();
        _active = true;
        _elapsed = 0f;
        // 弹卡时若扳机仍按着，不算"按下"——必须松开再按才会选中下一张
        _confirmLatch = ConfirmHeld();

        Vector3 headPos = Head != null ? Head.position : transform.position;
        Vector3 fwd = Head != null ? Head.forward : Vector3.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();

        int n = options.Count;
        // 4 张卡（3 张强化 + 休整）时收窄间距，并沿以头部为圆心的圆弧排布：
        // 直线排布会让最外侧两张落到 ±33° 视野边缘，弧形则每张都与眼睛等距、正对玩家。
        float gap = n >= 4 ? CardGap * 0.65f : CardGap;
        float step = CardW + gap;
        Vector3 right = Quaternion.AngleAxis(90f, Vector3.up) * fwd;
        for (int i = 0; i < n; i++)
        {
            float offset = (i - (n - 1) * 0.5f) * step;
            Vector3 pos;
            if (n >= 4)
            {
                float ang = offset / Distance;
                pos = headPos + (fwd * Mathf.Cos(ang) + right * Mathf.Sin(ang)) * Distance;
            }
            else
            {
                pos = headPos + fwd * Distance + right * offset;
            }
            pos.y = headPos.y - 0.08f;

            _cards.Add(BuildCard(options[i], pos, headPos));
            _keys.Add(options[i].Key);
            _baseColors.Add(options[i].Accent);
        }

        // 一次性刷新按钮：放在牌阵正下方中央，本次选牌仅出现一次，点掉后由 GameManager 重洗
        if (_refreshEnabled && !_refreshUsed)
        {
            Vector3 btnPos = headPos + fwd * Distance;
            btnPos.y = headPos.y - 0.08f - CardH * 0.5f - 0.09f;
            _refreshButton = BuildRefreshButton(btnPos, headPos);
            _cards.Add(_refreshButton);
            _keys.Add("refresh");
            _baseColors.Add(new Color(0.42f, 0.82f, 1f));
        }
    }

    GameObject BuildRefreshButton(Vector3 pos, Vector3 headPos)
    {
        var root = new GameObject("Btn_refresh");
        root.transform.SetParent(transform, false);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.LookRotation(pos - headPos);

        Color accent = new Color(0.42f, 0.82f, 1f);
        Vector2 size = new Vector2(0.30f, 0.085f);

        var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
        frame.name = "Frame";
        frame.transform.SetParent(root.transform, false);
        frame.transform.localScale = new Vector3(size.x + 0.012f, size.y + 0.012f, 0.004f);
        frame.transform.localPosition = new Vector3(0f, 0f, 0.006f);
        Kill(frame.GetComponent<Collider>());
        var fm = new Material(Shader.Find("Standard"));
        fm.color = accent * 0.22f;
        fm.EnableKeyword("_EMISSION");
        fm.SetColor("_EmissionColor", accent * 0.9f);
        frame.GetComponent<Renderer>().sharedMaterial = fm;
        _frameMats.Add(fm);

        var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
        face.name = "Face";
        face.transform.SetParent(root.transform, false);
        face.transform.localScale = new Vector3(size.x, size.y, 0.004f);
        Kill(face.GetComponent<Collider>());
        var faceMat = new Material(Shader.Find("Standard"));
        faceMat.color = new Color(0.06f, 0.12f, 0.18f);
        faceMat.EnableKeyword("_EMISSION");
        faceMat.SetColor("_EmissionColor", accent * 0.28f);
        face.GetComponent<Renderer>().sharedMaterial = faceMat;

        MakeText(root.transform, new Vector3(0f, 0f, -0.004f), "↻ 刷新一次 (1/1)",
            0.0052f, 56, new Color(0.72f, 0.92f, 1f), FontStyle.Bold,
            TextAnchor.MiddleCenter, 0f);

        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(size.x, size.y, 0.03f);
        box.center = new Vector3(0f, 0f, 0.004f);
        _colliders.Add(box);
        return root;
    }

    // ---- 构建 ----

    /// <summary>
    /// 统一销毁入口：编辑模式下 Destroy 不被允许（会报 "Destroy may not be called
    /// from edit mode"），而卡牌预览工具正是以编辑模式调用的，所以这里按场景分流。
    /// </summary>
    static void Kill(UnityEngine.Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    GameObject BuildCard(Option opt, Vector3 pos, Vector3 headPos)
    {
        var root = new GameObject("Card_" + opt.Key);
        root.transform.SetParent(transform, false);
        root.transform.position = pos;
        // 卡面 +Z 背离玩家，正面朝向玩家
        root.transform.rotation = Quaternion.LookRotation(pos - headPos);

        // 发光边框
        var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
        frame.name = "Frame";
        frame.transform.SetParent(root.transform, false);
        frame.transform.localScale = new Vector3(CardW + 0.016f, CardH + 0.016f, 0.004f);
        frame.transform.localPosition = new Vector3(0f, 0f, 0.006f);
        Kill(frame.GetComponent<Collider>());
        var frameMat = new Material(Shader.Find("Standard"));
        frameMat.color = opt.Accent * 0.22f;
        frameMat.EnableKeyword("_EMISSION");
        frameMat.SetColor("_EmissionColor", opt.Accent * 0.9f);
        frame.GetComponent<Renderer>().sharedMaterial = frameMat;
        _frameMats.Add(frameMat);

        // 卡面
        var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
        face.name = "Face";
        face.transform.SetParent(root.transform, false);
        face.transform.localScale = new Vector3(CardW, CardH, 0.004f);
        Kill(face.GetComponent<Collider>());
        var faceMat = new Material(Shader.Find("Standard"));
        faceMat.color = new Color(0.055f, 0.05f, 0.085f);
        face.GetComponent<Renderer>().sharedMaterial = faceMat;

        // 顶部图标
        var icon = GameObject.CreatePrimitive(PrimitiveType.Cube);
        icon.name = "Icon";
        icon.transform.SetParent(root.transform, false);
        icon.transform.localScale = new Vector3(0.078f, 0.078f, 0.004f);
        icon.transform.localPosition = new Vector3(0f, 0.128f, -0.004f);
        icon.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        Kill(icon.GetComponent<Collider>());
        var iconMat = new Material(Shader.Find("Standard"));
        iconMat.color = opt.Accent * 0.85f;
        iconMat.EnableKeyword("_EMISSION");
        iconMat.SetColor("_EmissionColor", opt.Accent * 1.15f);
        icon.GetComponent<Renderer>().sharedMaterial = iconMat;

        // 分隔条：用稀有度色，视觉上把"名称"和"效果"分开
        var divider = GameObject.CreatePrimitive(PrimitiveType.Cube);
        divider.name = "Divider";
        divider.transform.SetParent(root.transform, false);
        divider.transform.localScale = new Vector3(0.19f, 0.0022f, 0.003f);
        divider.transform.localPosition = new Vector3(0f, 0.004f, -0.003f);
        Kill(divider.GetComponent<Collider>());
        var divMat = new Material(Shader.Find("Standard"));
        divMat.color = opt.Accent * 0.6f;
        divMat.EnableKeyword("_EMISSION");
        divMat.SetColor("_EmissionColor", opt.Accent * 0.7f);
        divider.GetComponent<Renderer>().sharedMaterial = divMat;

        // 字高 ≈ characterSize × fontSize / 15（实测反推）。卡宽 0.30m，
        // 名称按最长的 11 字符算仍只占 ~0.17m，留足边距。
        MakeText(root.transform, new Vector3(0f, 0.046f, -0.004f), opt.Name,
            0.0059f, 64, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        MakeText(root.transform, new Vector3(0f, -0.030f, -0.004f), opt.Desc,
            0.0048f, 48, new Color(0.74f, 0.76f, 0.82f), FontStyle.Normal,
            TextAnchor.UpperCenter, 13f);

        // 品阶光粒：每卡一个批次，随卡牌一起隐藏 / 销毁
        var rig = new CardParticles.Rig(root.transform, opt.Accent, opt.Tier, opt.Key.GetHashCode());
        if (rig.Valid) _particles.Add(rig);

        // 交互碰撞体
        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(CardW, CardH, 0.03f);
        box.center = new Vector3(0f, 0f, 0.004f);
        _colliders.Add(box);

        return root;
    }

    static GameObject MakeText(Transform parent, Vector3 localPos, string text,
                               float charSize, int fontSize, Color color, FontStyle style,
                               TextAnchor anchor, float wrapEm)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        // 卡面正面朝 -Z（朝玩家），TextMesh 的正面也在 -Z，
        // 所以这里用 identity；再转 180° 会把字翻成镜像。
        go.transform.localRotation = Quaternion.identity;
        var tm = go.AddComponent<TextMesh>();
        // 中文必须换字体：默认 Arial 没有中文字形，会显示成方块。
        GameFont.Apply(tm);
        tm.text = wrapEm > 0f ? Wrap(text, wrapEm) : text;
        tm.fontSize = fontSize;
        tm.characterSize = charSize;
        tm.anchor = anchor;
        tm.alignment = TextAlignment.Center;
        tm.color = color;
        tm.fontStyle = style;
        return go;
    }

    /// <summary>
    /// 按「字宽预算」折行。中文是全角（算 1），ASCII 算 0.55。
    /// TextMesh 不会自动换行，长描述会直接溢出卡外。
    /// </summary>
    static string Wrap(string text, float maxEm)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new System.Text.StringBuilder(text.Length + 8);
        float w = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\n') { sb.Append(c); w = 0f; continue; }
            float cw = c >= 0x2E80 ? 1f : 0.55f;   // 0x2E80 起是 CJK 区
            if (w > 0f && w + cw > maxEm)
            {
                sb.Append('\n');
                w = 0f;
                if (c == ' ') continue;            // 行首不留空格
            }
            sb.Append(c);
            w += cw;
        }
        return sb.ToString();
    }

    // ---- 交互 ----

    void Update()
    {
        if (!_active) return;
        _elapsed += Time.deltaTime;

        // 光粒每帧推进；悬停的那张整体提亮，和边框高亮呼应
        for (int i = 0; i < _particles.Count; i++)
            _particles[i].Tick(_elapsed, i == _hoverIndex ? 1.55f : 1f);

        if (_pickTimer > 0f)
        {
            _pickTimer -= Time.deltaTime;
            if (_pickedIndex >= 0 && _pickedIndex < _cards.Count)
            {
                float k = 1f - Mathf.Clamp01(_pickTimer / 0.30f);
                _cards[_pickedIndex].transform.localScale = Vector3.one * (1f + k * 0.12f);
            }
            if (_pickTimer <= 0f) Finish();
            return;
        }

        // 扳机上升沿每帧只采样一次（按住不连选）
        bool confirmDown = ConfirmDown();

        // 键鼠：悬停高亮 + 左键点选（仅编辑器 / 桌面）。
        // 真机不能走 Input.mousePosition 那条路——Android 上它不可靠，
        // 一旦射线碰巧打到卡牌就会吞掉手柄输入，所以用编译条件隔离。
#if UNITY_EDITOR || UNITY_STANDALONE
        if (TryMouse(out int mouseIndex, out bool mouseDown))
        {
            SetHover(mouseIndex);
            if (mouseDown) { Pick(mouseIndex); return; }
        }
        else
#endif
        {
            // VR 手柄：射线指向哪张就高亮哪张，扣扳机 / 按 A·X 选中；
            // 没指到卡牌时退回「伸手够到卡牌直接抓」的老交互。
            int rayIndex;
            float rayDist;
            bool hasRay = TryHandRay(out rayIndex, out rayDist);

            int nearIndex = -1;
            float nearDist = float.MaxValue;
            for (int i = 0; i < _cards.Count; i++)
            {
                float d = HandDistance(_cards[i].transform.position);
                if (d < nearDist) { nearDist = d; nearIndex = i; }
            }

            if (hasRay)
            {
                SetHover(rayIndex);
                if (confirmDown) { Pick(rayIndex); return; }
            }
            else
            {
                SetHover(nearIndex >= 0 && nearDist < HoverRadius ? nearIndex : -1);
                if (nearIndex >= 0 && nearDist < PickRadius) { Pick(nearIndex); return; }
            }
        }

        if (_elapsed > MaxSelectionTime && _cards.Count > 0)
            Pick(0);
    }

    // ---- VR 手柄选择（射线指向 + 扳机确认）----

    /// <summary>
    /// 左右手各沿自身 forward（+Z，与枪口朝向一致）发一条射线，与每张卡牌做
    /// 射线-卡面求交；命中卡面矩形则返回最近一张卡的索引和距离。
    /// 纯几何求交，不依赖 Physics，避免被场景/地形碰撞体挡住。
    /// </summary>
    bool TryHandRay(out int index, out float distance)
    {
        index = -1;
        distance = float.MaxValue;
        if (LeftHand != null) RayOnCards(LeftHand.position, LeftHand.forward, ref index, ref distance);
        if (RightHand != null) RayOnCards(RightHand.position, RightHand.forward, ref index, ref distance);
        return index >= 0;
    }

    void RayOnCards(Vector3 origin, Vector3 dir, ref int bestIndex, ref float bestDist)
    {
        if (dir.sqrMagnitude < 1e-6f) return;
        dir.Normalize();
        for (int i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            if (card == null || !card.activeSelf) continue;
            Transform ct = card.transform;
            Vector3 n = ct.forward;                     // 卡面法线（朝玩家外侧）
            float denom = Vector3.Dot(dir, n);
            if (Mathf.Abs(denom) < 1e-4f) continue;
            float t = Vector3.Dot(ct.position - origin, n) / denom;
            if (t <= 0f || t >= bestDist) continue;
            Vector3 local = ct.InverseTransformPoint(origin + dir * t);
            // 用碰撞体实际尺寸判定：刷新按钮比普通卡小，不能用 CardW/CardH 常量
            var box = _colliders[i];
            if (Mathf.Abs(local.x) <= box.size.x * 0.5f + 0.02f
             && Mathf.Abs(local.y) <= box.size.y * 0.5f + 0.02f)
            {
                bestIndex = i;
                bestDist = t;
            }
        }
    }

    /// <summary>扳机（或手柄 A / X 主键）本帧刚按下；按住不会反复触发。</summary>
    bool ConfirmDown()
    {
        bool held = ConfirmHeld();
        bool down = held && !_confirmLatch;
        _confirmLatch = held;
        return down;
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

    bool TryMouse(out int index, out bool mouseDown)
    {
        index = -1;
        mouseDown = false;

        var cam = Camera.main;
        if (cam == null || _colliders.Count == 0) return false;

        var ray = cam.ScreenPointToRay(Input.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 20f)) return false;

        int idx = _colliders.IndexOf(hit.collider as BoxCollider);
        if (idx < 0) return false;

        index = idx;
        mouseDown = Input.GetMouseButtonDown(0);
        return true;
    }

    void SetHover(int index)
    {
        if (_hoverIndex == index) return;
        _hoverIndex = index;

        for (int i = 0; i < _frameMats.Count; i++)
        {
            bool on = i == index;
            Color baseCol = i < _baseColors.Count ? _baseColors[i] : Color.cyan;
            _frameMats[i].SetColor("_EmissionColor",
                on ? new Color(1f, 0.85f, 0.40f) * 1.2f : baseCol * 0.9f);
            if (i < _cards.Count && _cards[i] != null)
                _cards[i].transform.localScale = Vector3.one * (on ? 1.06f : 1f);
        }
    }

    void Pick(int index)
    {
        if (index < 0 || index >= _cards.Count) return;
        _pickedIndex = index;
        _pickTimer = 0.30f;
        for (int i = 0; i < _cards.Count; i++)
            if (i != index) _cards[i].SetActive(false);
    }

    float HandDistance(Vector3 p)
    {
        float d = float.MaxValue;
        if (LeftHand != null) d = Mathf.Min(d, Vector3.Distance(LeftHand.position, p));
        if (RightHand != null) d = Mathf.Min(d, Vector3.Distance(RightHand.position, p));
        return d;
    }

    void Finish()
    {
        var key = _pickedIndex >= 0 && _pickedIndex < _keys.Count ? _keys[_pickedIndex] : "";

        // 一次性刷新：不结束选牌，标记本次已用完，清掉旧卡后回调让 GameManager 重新洗牌。
        if (key == "refresh")
        {
            _refreshUsed = true;
            _active = false;
            _pickTimer = -1f;
            _hoverIndex = -1;
            _pickedIndex = -1;
            Clear();
            if (OnOptionPicked != null) OnOptionPicked("refresh");
            return;
        }

        _active = false;
        _pickTimer = -1f;
        _hoverIndex = -1;
        Clear();
        if (OnOptionPicked != null) OnOptionPicked(key);
    }

    /// <summary>外部强制清理（例如死亡结算时还没选完）。</summary>
    public void ClearNow()
    {
        _active = false;
        _pickTimer = -1f;
        _hoverIndex = -1;
        Clear();
    }

    void Clear()
    {
        for (int i = 0; i < _cards.Count; i++)
            Kill(_cards[i]);
        for (int i = 0; i < _frameMats.Count; i++)
            Kill(_frameMats[i]);
        for (int i = 0; i < _particles.Count; i++)
            _particles[i].Dispose();

        _cards.Clear();
        _colliders.Clear();
        _frameMats.Clear();
        _keys.Clear();
        _baseColors.Clear();
        _particles.Clear();
        _pickedIndex = -1;
        _refreshButton = null;
    }

    void OnDestroy()
    {
        // 卡牌都是本物体的子节点，会随父物体一起被销毁；这里只清引用，
        // 避免在退出播放时对正在销毁的对象再调一次销毁。
        _cards.Clear();
        _colliders.Clear();
        _frameMats.Clear();
        _keys.Clear();
        _baseColors.Clear();
        _particles.Clear();
    }
}
