using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 刚进入游戏时的登录 / 模式选择界面（世界空间面板，柔和跟随头部朝向）。
/// 层级：单人 / 联机房间 → 快速匹配 · 创建房间 · 输入房间码 → 等待进房 → 开局。
/// 交互复用营地选牌的同一套输入：手柄射线 + 扳机 / A·X，编辑器下鼠标点击。
/// 只有完成选择才回调 OnDone，ZombieGameManager 收到后才 StartRun()。
/// </summary>
public class StartupMenu : MonoBehaviour
{
    public Transform Head;
    public Transform LeftHand;
    public Transform RightHand;
    /// <summary>参数："solo" / "coop"（联机已成功进房） / "boss"（隐藏关卡）。</summary>
    public Action<string> OnDone;

    enum Page { Mode, Coop, Code, Waiting, Failed }

    struct Item
    {
        public string Key;
        public string Name;
        public string Desc;
        public Color Accent;
        public Vector3 LocalPos;
        public Vector2 Size;
    }

    Page _screen = Page.Mode;
    readonly List<GameObject> _cards = new List<GameObject>();
    readonly List<BoxCollider> _colliders = new List<BoxCollider>();
    readonly List<Material> _frameMats = new List<Material>();
    readonly List<string> _keys = new List<string>();
    readonly List<Color> _baseColors = new List<Color>();

    TextMesh _title;
    TextMesh _sub;
    GameObject _plate;
    string _code = "";
    string _coopMode = "";
    float _waitStart;
    float _pickTimer = -1f;
    int _picked = -1;
    int _hover = -1;
    bool _confirmLatch;
    bool _done;
    Vector3 _targetPos;
    Quaternion _targetRot;

    const float Distance = 1.05f;
    const float FollowLerp = 7f;

    static readonly Color Blue = new Color(0.42f, 0.80f, 1f);
    static readonly Color Purple = new Color(0.78f, 0.68f, 1f);
    static readonly Color Green = new Color(0.45f, 0.92f, 0.62f);
    static readonly Color Amber = new Color(1f, 0.78f, 0.35f);

    public bool IsOpen { get { return !_done; } }

    void Start()
    {
        SnapToHead();
        transform.position = _targetPos;
        transform.rotation = _targetRot;
        BuildPlate();
        Show(Page.Mode);
    }

    // ---------- 面板骨架 ----------

    void SnapToHead()
    {
        Vector3 head = Head != null ? Head.position : Vector3.zero;
        Vector3 fwd = Head != null ? Head.forward : Vector3.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        _targetPos = head + fwd * Distance;
        _targetRot = Quaternion.LookRotation(fwd);
    }

    void BuildPlate()
    {
        _plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _plate.name = "Login Plate";
        _plate.transform.SetParent(transform, false);
        _plate.transform.localPosition = new Vector3(0f, 0.02f, 0.032f);
        _plate.transform.localScale = new Vector3(0.94f, 0.66f, 0.012f);
        Kill(_plate.GetComponent<Collider>());
        var mat = new Material(Shader.Find("Standard"));
        mat.color = new Color(0.045f, 0.052f, 0.085f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", new Color(0.05f, 0.09f, 0.16f));
        _plate.GetComponent<Renderer>().sharedMaterial = mat;

        // 顶部细光条，给面板一点"登录界面"的科技感
        var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = "Top Bar";
        bar.transform.SetParent(transform, false);
        bar.transform.localPosition = new Vector3(0f, 0.292f, 0.022f);
        bar.transform.localScale = new Vector3(0.86f, 0.006f, 0.004f);
        Kill(bar.GetComponent<Collider>());
        var bm = new Material(Shader.Find("Standard"));
        bm.color = Blue * 0.8f;
        bm.EnableKeyword("_EMISSION");
        bm.SetColor("_EmissionColor", Blue * 1.3f);
        bar.GetComponent<Renderer>().sharedMaterial = bm;

        _title = MakeText(new Vector3(0f, 0.225f, 0.018f), "尸潮森林",
            0.0105f, 64, Color.white, FontStyle.Bold);
        _sub = MakeText(new Vector3(0f, -0.275f, 0.018f), "",
            0.0062f, 48, new Color(0.72f, 0.78f, 0.90f), FontStyle.Normal);
    }

    TextMesh MakeText(Vector3 localPos, string text, float charSize, int fontSize,
                      Color color, FontStyle style)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;   // TextMesh 正面朝 -Z，正好面向玩家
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

    // ---------- 各层界面 ----------

    void Show(Page s)
    {
        ClearCards();
        _screen = s;
        _pickTimer = -1f;
        _hover = -1;
        _confirmLatch = ConfirmHeld();     // 切层时若扳机还按着，不算新的一次按下

        switch (s)
        {
            case Page.Mode:
                _title.text = "尸 潮 森 林";
                SetSub("选择游戏模式 · 手柄射线指向卡片，扣扳机确认");
                AddRange(new[]
                {
                    new Item { Key="solo", Name="单人模式", Desc="独自进入森林\n离线也能玩",
                        Accent=Green, LocalPos=new Vector3(-0.305f,-0.005f,0f), Size=new Vector2(0.28f,0.40f) },
                    new Item { Key="coop", Name="联机房间", Desc="与队友合作\n最多 4 人同场",
                        Accent=Purple, LocalPos=new Vector3(0f,-0.005f,0f), Size=new Vector2(0.28f,0.40f) },
                    new Item { Key="boss", Name="隐藏关卡", Desc="双生 BOSS\n伤害即积分",
                        Accent=new Color(0.68f,0.42f,0.95f), LocalPos=new Vector3(0.305f,-0.005f,0f), Size=new Vector2(0.28f,0.40f) },
                });
                break;

            case Page.Coop:
                _title.text = "联 机 房 间";
                SetSub(BackendClient.Online
                    ? "已登录 " + BackendClient.Username + " · 房主负责战斗结算"
                    : "后端离线，联机可能不可用");
                float x0 = -0.345f;
                AddRange(new[]
                {
                    new Item { Key="quick", Name="快速匹配", Desc="自动进入\n人数最少房间",
                        Accent=Blue, LocalPos=new Vector3(x0,-0.005f,0f), Size=new Vector2(0.215f,0.34f) },
                    new Item { Key="create", Name="创建房间", Desc="新建房间\n成为房主",
                        Accent=Green, LocalPos=new Vector3(x0+0.23f,-0.005f,0f), Size=new Vector2(0.215f,0.34f) },
                    new Item { Key="code", Name="房间码", Desc="输入 4 位\n数字加入",
                        Accent=Amber, LocalPos=new Vector3(x0+0.46f,-0.005f,0f), Size=new Vector2(0.215f,0.34f) },
                    new Item { Key="back", Name="返回", Desc="回到\n模式选择",
                        Accent=new Color(0.65f,0.68f,0.76f), LocalPos=new Vector3(x0+0.69f,-0.005f,0f), Size=new Vector2(0.215f,0.34f) },
                });
                break;

            case Page.Code:
                _title.text = "输 入 房 间 码";
                SetSub("房间码  " + _code.PadRight(4, '_') + "   （4 位数字）");
                BuildKeypad();
                break;

            case Page.Waiting:
                _title.text = "正 在 连 接";
                SetSub("正在加入联机房间…");
                break;

            case Page.Failed:
                _title.text = "连 接 失 败";
                SetSub(string.IsNullOrEmpty(CoopClient.LastError) ? "联机服务不可用" : CoopClient.LastError);
                AddRange(new[]
                {
                    new Item { Key="retry", Name="重试", Desc="重新连接",
                        Accent=Amber, LocalPos=new Vector3(-0.155f,-0.03f,0f), Size=new Vector2(0.28f,0.30f) },
                    new Item { Key="solo", Name="单人开始", Desc="离线直接开局",
                        Accent=Green, LocalPos=new Vector3(0.155f,-0.03f,0f), Size=new Vector2(0.28f,0.30f) },
                });
                break;
        }
    }

    void SetSub(string t) { if (_sub != null) _sub.text = t; }

    void BuildKeypad()
    {
        // 4 列 x 3 行数字盘 + 底部返回，全部挂在面板根下，跟随头部一起移动
        string[] labels = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "删除", "确定" };
        string[] keys = { "d1", "d2", "d3", "d4", "d5", "d6", "d7", "d8", "d9", "d0", "del", "ok" };
        var items = new List<Item>();
        for (int i = 0; i < 12; i++)
        {
            int c = i % 4, r = i / 4;
            Color a = keys[i] == "ok" ? Green : keys[i] == "del" ? Amber : Blue;
            items.Add(new Item
            {
                Key = keys[i], Name = labels[i], Desc = "", Accent = a,
                LocalPos = new Vector3((c - 1.5f) * 0.155f, 0.13f - r * 0.105f, 0f),
                Size = new Vector2(0.135f, 0.088f),
            });
        }
        items.Add(new Item
        {
            Key = "back", Name = "返回", Desc = "", Accent = new Color(0.65f, 0.68f, 0.76f),
            LocalPos = new Vector3(0f, -0.175f, 0f), Size = new Vector2(0.30f, 0.07f),
        });
        AddRange(items.ToArray());
    }

    void AddRange(Item[] items)
    {
        foreach (var it in items) _cards.Add(BuildCard(it));
    }

    GameObject BuildCard(Item it)
    {
        var root = new GameObject("Btn_" + it.Key);
        root.transform.SetParent(transform, false);
        root.transform.localPosition = it.LocalPos;
        root.transform.localRotation = Quaternion.identity;

        var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
        frame.name = "Frame";
        frame.transform.SetParent(root.transform, false);
        frame.transform.localScale = new Vector3(it.Size.x + 0.012f, it.Size.y + 0.012f, 0.004f);
        frame.transform.localPosition = new Vector3(0f, 0f, 0.007f);
        Kill(frame.GetComponent<Collider>());
        var fm = new Material(Shader.Find("Standard"));
        fm.color = it.Accent * 0.22f;
        fm.EnableKeyword("_EMISSION");
        fm.SetColor("_EmissionColor", it.Accent * 0.9f);
        frame.GetComponent<Renderer>().sharedMaterial = fm;
        _frameMats.Add(fm);

        var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
        face.name = "Face";
        face.transform.SetParent(root.transform, false);
        face.transform.localScale = new Vector3(it.Size.x, it.Size.y, 0.004f);
        Kill(face.GetComponent<Collider>());
        var cm = new Material(Shader.Find("Standard"));
        cm.color = new Color(0.065f, 0.07f, 0.11f);
        face.GetComponent<Renderer>().sharedMaterial = cm;

        // 矮卡（数字键 / 返回）名称居中；高卡名称靠上、下方留描述。
        // 模式页三张窄卡用略小的字号，避免四字标题顶出边框。
        bool small = it.Size.y < 0.12f;
        bool narrow = it.Size.x < 0.30f;
        MakeCardText(root.transform, new Vector3(0f, small ? 0f : 0.045f, -0.004f),
            it.Name, small ? 0.0050f : narrow ? 0.0052f : 0.0060f, 64, Color.white, FontStyle.Bold);
        if (!string.IsNullOrEmpty(it.Desc))
            MakeCardText(root.transform, new Vector3(0f, -0.065f, -0.004f),
                it.Desc, narrow ? 0.0042f : 0.0043f, 48,
                new Color(0.74f, 0.78f, 0.86f), FontStyle.Normal);

        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(it.Size.x, it.Size.y, 0.03f);
        box.center = new Vector3(0f, 0f, 0.004f);
        _colliders.Add(box);
        _keys.Add(it.Key);
        _baseColors.Add(it.Accent);
        return root;
    }

    static void MakeCardText(Transform parent, Vector3 localPos, string text,
                             float charSize, int fontSize, Color color, FontStyle style)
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
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = color;
        tm.fontStyle = style;
    }

    // ---------- 交互 ----------

    void Update()
    {
        if (_done) return;

        // 水平柔和跟随，低头/抬头不把面板拽走
        SnapToHead();
        transform.position = Vector3.Lerp(transform.position, _targetPos, 1f - Mathf.Exp(-FollowLerp * Time.deltaTime));
        transform.rotation = Quaternion.Slerp(transform.rotation, _targetRot, 1f - Mathf.Exp(-FollowLerp * Time.deltaTime));

        if (_screen == Page.Waiting) { TickWaiting(); return; }

        if (_pickTimer > 0f)
        {
            _pickTimer -= Time.deltaTime;
            if (_picked >= 0 && _picked < _cards.Count)
            {
                float k = 1f - Mathf.Clamp01(_pickTimer / 0.20f);
                _cards[_picked].transform.localScale = Vector3.one * (1f + k * 0.12f);
            }
            if (_pickTimer <= 0f) FirePicked();
            return;
        }

        bool confirmDown = ConfirmDown();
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

#if UNITY_EDITOR || UNITY_STANDALONE
        int mouseIndex;
        bool mouseDown;
        if (TryMouse(out mouseIndex, out mouseDown))
        {
            SetHover(mouseIndex);
            if (mouseDown) { Pick(mouseIndex); return; }
        }
        else
#endif
        if (hasRay)
        {
            SetHover(rayIndex);
            if (confirmDown) { Pick(rayIndex); return; }
        }
        else
        {
            SetHover(nearIndex >= 0 && nearDist < 0.20f ? nearIndex : -1);
            if (nearIndex >= 0 && nearDist < 0.10f) { Pick(nearIndex); return; }
        }
    }

    void TickWaiting()
    {
        if (CoopClient.InRoom)
        {
            SetSub("房间 " + CoopClient.RoomCode + "  " + CoopClient.MemberCount + "/4 "
                   + (CoopClient.IsHost ? "[房主]" : "[队员]") + "  等待队友…");
            // 稍等一下让 room 广播的成员列表到位，再开局
            float t = Time.realtimeSinceStartup - _waitStart;
            if (t > 1.2f) Finish("coop");
            return;
        }
        SetSub("正在加入联机房间…  " + (Time.realtimeSinceStartup - _waitStart).ToString("F0") + "s");
        if (!string.IsNullOrEmpty(CoopClient.LastError) || Time.realtimeSinceStartup - _waitStart > 12f)
            Show(Page.Failed);
    }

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
            Vector3 n = ct.forward;
            float denom = Vector3.Dot(dir, n);
            if (Mathf.Abs(denom) < 1e-4f) continue;
            float t = Vector3.Dot(ct.position - origin, n) / denom;
            if (t <= 0f || t >= bestDist) continue;
            Vector3 local = ct.InverseTransformPoint(origin + dir * t);
            var box = _colliders[i];
            if (Mathf.Abs(local.x) <= box.size.x * 0.5f + 0.015f
             && Mathf.Abs(local.y) <= box.size.y * 0.5f + 0.015f)
            {
                bestIndex = i;
                bestDist = t;
            }
        }
    }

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

#if UNITY_EDITOR || UNITY_STANDALONE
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
#endif

    void SetHover(int index)
    {
        if (_hover == index) return;
        _hover = index;
        for (int i = 0; i < _frameMats.Count; i++)
        {
            bool on = i == index;
            Color b = i < _baseColors.Count ? _baseColors[i] : Color.cyan;
            _frameMats[i].SetColor("_EmissionColor",
                on ? new Color(1f, 0.85f, 0.40f) * 1.3f : b * 0.9f);
            if (i < _cards.Count && _cards[i] != null)
                _cards[i].transform.localScale = Vector3.one * (on ? 1.07f : 1f);
        }
    }

    void Pick(int index)
    {
        if (index < 0 || index >= _cards.Count) return;
        _picked = index;
        _pickTimer = 0.20f;
        for (int i = 0; i < _cards.Count; i++)
            if (i != index) _cards[i].SetActive(false);
    }

    void FirePicked()
    {
        string key = _picked >= 0 && _picked < _keys.Count ? _keys[_picked] : "";
        _picked = -1;
        _pickTimer = -1f;
        Handle(key);
    }

    void Handle(string key)
    {
        switch (key)
        {
            case "solo":
                CoopClient.DisableCoop();
                Finish("solo");
                break;
            case "coop":
                Show(Page.Coop);
                break;
            case "boss":
                CoopClient.DisableCoop();
                Finish("boss");
                break;
            case "back":
                Show(_screen == Page.Code ? Page.Coop : Page.Mode);
                break;
            case "quick":
            case "create":
                _coopMode = key;
                StartCoop(key);
                break;
            case "code":
                _code = "";
                Show(Page.Code);
                break;
            case "retry":
                StartCoop(_coopMode);
                break;
            case "del":
                if (_code.Length > 0) _code = _code.Substring(0, _code.Length - 1);
                Show(Page.Code);
                break;
            case "ok":
                if (_code.Length == 4)
                {
                    _coopMode = "join:" + _code;
                    StartCoop(_coopMode);
                }
                else { SetSub("请输入 4 位房间码  " + _code.PadRight(4, '_')); }
                break;
            default:
                if (key.StartsWith("d") && key.Length == 2 && _code.Length < 4)
                {
                    _code += key[1];
                    if (_code.Length == 4) _coopMode = "join:" + _code;
                    Show(Page.Code);
                }
                break;
        }
    }

    void StartCoop(string mode)
    {
        CoopClient.EnableCoop(mode);
        _waitStart = Time.realtimeSinceStartup;
        Show(Page.Waiting);
    }

    void Finish(string mode)
    {
        if (_done) return;
        _done = true;
        ClearCards();
        gameObject.SetActive(false);
        if (OnDone != null) OnDone(mode);
    }

    void ClearCards()
    {
        for (int i = 0; i < _cards.Count; i++) Kill(_cards[i]);
        for (int i = 0; i < _frameMats.Count; i++) Kill(_frameMats[i]);
        _cards.Clear();
        _colliders.Clear();
        _frameMats.Clear();
        _keys.Clear();
        _baseColors.Clear();
        _hover = -1;
    }

    float HandDistance(Vector3 p)
    {
        float d = float.MaxValue;
        if (LeftHand != null) d = Mathf.Min(d, Vector3.Distance(LeftHand.position, p));
        if (RightHand != null) d = Mathf.Min(d, Vector3.Distance(RightHand.position, p));
        return d;
    }

    static void Kill(UnityEngine.Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    void OnDestroy()
    {
        _cards.Clear();
        _colliders.Clear();
        _frameMats.Clear();
        _keys.Clear();
        _baseColors.Clear();
    }
}
