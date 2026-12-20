using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using UnityEngine;

/// <summary>
/// 实时合作联机客户端（原生 WebSocket，服务端见 Server/coop）。
/// 由启动界面选择「联机房间」并调用 EnableCoop 后才连接（单人模式绝不自动匹配）；
/// 房间创建者为主机，负责僵尸生成 / 波次推进 / 伤害结算，其他玩家同步显示。
/// 离线或后端不可达时全部静默降级为单机，不阻塞原玩法。
/// </summary>
public class CoopClient : MonoBehaviour
{
    // ---------- 协议数据 ----------

    [Serializable] public class Vec
    {
        public float[] p;   // [x,y,z]
        public float[] l;   // 左手 [x,y,z]
        public float[] r;   // 右手 [x,y,z]

        public static Vec Make(Vector3 head, Vector3 left, Vector3 right)
        {
            return new Vec
            {
                p = new[] { head.x, head.y, head.z },
                l = new[] { left.x, left.y, left.z },
                r = new[] { right.x, right.y, right.z },
            };
        }

        public Vector3 Head { get { return Read(p); } }
        public Vector3 Left { get { return Read(l); } }
        public Vector3 Right { get { return Read(r); } }
        static Vector3 Read(float[] a)
        {
            return a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : Vector3.zero;
        }
    }

    [Serializable] public class State : Vec
    {
        public string t = "state";
        public long from;   // 服务端转发时写入发送者 id
        public string n;    // 玩家名
        /// <summary>当前血量百分比 0~100（各端生命上限可能不同，用比例才能求队伍平均）。</summary>
        public int hp;
        public int k;       // 个人击杀
        public string w;    // 武器路线
    }

    /// <summary>服务端转发的 peer 消息：{"t":"peer","from":id,"p":{state}}，state 嵌在 p 里。</summary>
    [Serializable] class PeerMsg
    {
        public string t;
        public long from;
        public State p;
    }

    /// <summary>所有游戏事件共用一个 DTO：服务端 d 对象里没有的字段保持默认值。</summary>
    [Serializable] public class EventData
    {
        public int id;          // 僵尸网络 id
        public int type;        // ZombieType
        public float[] p;       // 生成位置 / 命中点
        public float speed;
        public float hp;        // 生成血量 / 血量比例
        public int layer;
        public int count;
        public float dmg;
        public bool head;
        public float[] z;       // 批量僵尸同步：[id,x,y,z,yaw, ...]
        public int score;       // 主机总分
        public int kills;       // 主机总击杀
        public string msg;
    }

    [Serializable] public class CoopEvent
    {
        public string t;
        public long from;
        public string k;
        public EventData d;
    }

    [Serializable] class PeerInfo : Vec
    {
        public long id;
        public string name;
        public int hp;      // 服务端缓存的 state.hp（百分比）
    }

    [Serializable] class Welcome
    {
        public string t;
        public long id;
        public string name;
        public string room;
        public bool host;
        public PeerInfo[] peers;
    }

    [Serializable] class MemberInfo
    {
        public long id;
        public bool host;
        public string name;
        public int kills;
        public int hp;
    }

    [Serializable] class RoomInfo
    {
        public string t;
        public string code;
        public long host;
        public MemberInfo[] members;
        public int layer;
    }

    [Serializable] class ErrInfo { public string t; public string msg; }
    [Serializable] class ByeInfo { public string t; public long from; }

    // ---------- 对外状态 ----------

    public static CoopClient Instance { get; private set; }
    public static bool Connected { get { return Instance != null && Instance._ready; } }
    public static bool IsHost { get { return Instance != null && Instance._ready && Instance._host; } }
    public static bool IsClient { get { return Instance != null && Instance._ready && !Instance._host; } }
    public static string RoomCode { get { return Instance != null ? Instance._room : ""; } }
    public static int MemberCount { get { return Instance != null ? Instance._members : 0; } }
    public static long LocalId { get { return Instance != null ? Instance._id : 0; } }

    /// <summary>启动界面选了联机才允许连接（默认关闭，避免单人模式被自动 quick-match 拉进房间）。</summary>
    public static bool CoopEnabled
    {
        get { return Instance != null && Instance._coopEnabled; }
    }

    /// <summary>已成功进入房间（welcome/room 到达，room code 非空）。</summary>
    public static bool InRoom { get { return Connected && !string.IsNullOrEmpty(RoomCode); } }

    /// <summary>最近一条服务端错误 / 连接失败原因，供启动界面提示；成功后清空。</summary>
    public static string LastError { get { return Instance != null ? Instance._lastError : ""; } }

    /// <summary>
    /// 启动界面选定联机后调用。mode 取值：
    /// "quick"（快速匹配） / "create"（创建房间） / "join:1234"（房间码加入）。
    /// </summary>
    public static void EnableCoop(string mode)
    {
        if (Instance == null) return;
        Instance._coopEnabled = true;
        Instance._pendingJoin = string.IsNullOrEmpty(mode) ? "quick" : mode;
        Instance._lastError = "";
        // 房间码写错时连接并没有断，重试只需重发 join 指令；否则立刻发起新连接。
        if (Instance._ready && Instance._ws != null && Instance._ws.State == WebSocketState.Open)
            Instance.SendRaw(JoinMessage(Instance._pendingJoin));
        else
            Instance._nextTry = Time.realtimeSinceStartup;
    }

    /// <summary>回到单人 / 退出房间。</summary>
    public static void DisableCoop()
    {
        if (Instance == null) return;
        Instance._coopEnabled = false;
        Instance._pendingJoin = "";
        Instance._lastError = "";
        Instance.Disconnect();
    }

    /// <summary>给 HUD 显示的一行状态；未联机时为空串。</summary>
    public static string StatusLine
    {
        get
        {
            if (!Connected) return "";
            return "联机 房间 " + RoomCode + " " + MemberCount + "/4 " + (IsHost ? "[主机]" : "[队员]");
        }
    }

    /// <summary>
    /// 队伍平均血量比例（0~1）：本机比例 + 房间内队友最新血量比例求平均。
    /// 单人 / 未进房时直接返回本机比例；用于隐藏关卡 80% 门槛判定与血量条显示。
    /// </summary>
    public static float AverageHealthRatio(float localRatio)
    {
        var inst = Instance;
        if (inst == null || !inst._coopEnabled || !InRoom) return Mathf.Clamp01(localRatio);
        float sum = Mathf.Clamp01(localRatio);
        int n = 1;
        foreach (var kv in inst._peerHp) { sum += Mathf.Clamp01(kv.Value); n++; }
        return sum / n;
    }

    /// <summary>参与平均的玩家数（含自己）。</summary>
    public static int HealthSampleCount
    {
        get
        {
            var inst = Instance;
            if (inst == null || !inst._coopEnabled || !InRoom) return 1;
            return 1 + inst._peerHp.Count;
        }
    }

    public static event Action<CoopEvent> OnEvent;

    // ---------- 实例状态 ----------

    ClientWebSocket _ws;
    CancellationTokenSource _cts;
    Thread _recvThread;
    readonly ConcurrentQueue<string> _incoming = new ConcurrentQueue<string>();
    readonly object _sendLock = new object();
    volatile bool _ready;
    bool _host;
    string _room = "";
    int _members = 1;
    long _id;
    string _name = "";
    float _nextTry;
    float _nextState;
    string _tokenUsed = "";
    bool _connecting;
    bool _coopEnabled;      // 启动界面选择联机后才置 true
    string _pendingJoin = "";   // 连接建立后要发的建房/加入指令（"quick"/"create"/"join:xxxx"）
    string _lastError = "";
    /// <summary>队友 id → 血量比例(0~1)，只在主线程 DrainMessages 里写。</summary>
    readonly Dictionary<long, float> _peerHp = new Dictionary<long, float>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("CoopClient");
        DontDestroyOnLoad(go);
        go.AddComponent<CoopClient>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        _nextTry = Time.realtimeSinceStartup + 2f;
    }

    void OnDestroy()
    {
        Disconnect();
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        DrainMessages();

        // 编辑器的手动调试键：C 建房 / J 快速加入 / L 离开（真机走自动匹配）
        if (Application.isPlaying && UnityEngine.Input.GetKeyDown(KeyCode.C)) CreateRoom();
        if (Application.isPlaying && UnityEngine.Input.GetKeyDown(KeyCode.J)) QuickMatch();
        if (Application.isPlaying && UnityEngine.Input.GetKeyDown(KeyCode.L)) Leave();

        // 单人模式绝不连接 WebSocket；从联机切回单人时立即断开。
        if (!_coopEnabled)
        {
            if (_ready || _connecting) Disconnect();
            return;
        }

        if (!BackendClient.Online)
        {
            if (_ready) Disconnect();
            _lastError = "后端未连接，联机不可用";
            return;
        }

        if (!_ready && !_connecting && Time.realtimeSinceStartup >= _nextTry)
            StartCoroutine(ConnectRoutine());

        if (_ready && Time.realtimeSinceStartup >= _nextState)
        {
            _nextState = Time.realtimeSinceStartup + 0.066f;   // ~15Hz
            SendLocalState();
        }
    }

    // ---------- 连接 / 断线 ----------

    IEnumerator ConnectRoutine()
    {
        _connecting = true;
        _nextTry = Time.realtimeSinceStartup + 6f;
        string token = BackendClient.Token;
        if (string.IsNullOrEmpty(token))
        {
            _connecting = false;
            _lastError = "设备未登录，联机不可用";
            yield break;
        }

        string baseUrl = BackendClient.BaseUrl;
        string wsUrl = (baseUrl.StartsWith("https://") ? "wss://" : "ws://")
                       + baseUrl.Replace("http://", "").Replace("https://", "")
                       + "/ws/coop?token=" + Uri.EscapeDataString(token);

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var ws = new ClientWebSocket();
        var task = ws.ConnectAsync(new Uri(wsUrl), cts.Token);
        while (!task.IsCompleted) yield return null;
        if (task.IsFaulted || task.IsCanceled || ws.State != WebSocketState.Open)
        {
            _connecting = false;
            _lastError = "联机服务连接失败";
            try { ws.Dispose(); } catch { }
            yield break;
        }

        _ws = ws;
        _cts = new CancellationTokenSource();
        _tokenUsed = token;
        _connecting = false;
        _ready = true;   // 连接建立即可发送，房间信息等 welcome 到达再填
        var capture = _ws;
        _recvThread = new Thread(() => ReceiveLoop(capture)) { IsBackground = true, Name = "CoopRecv" };
        _recvThread.Start();
        _lastError = "";
        SendRaw(JoinMessage(_pendingJoin));
        Debug.Log("[Coop] WebSocket 已连接，指令=" + _pendingJoin);
    }

    static string JoinMessage(string mode)
    {
        if (string.IsNullOrEmpty(mode)) return "{\"t\":\"quick\"}";
        if (mode.StartsWith("join:"))
        {
            string code = mode.Substring("join:".Length).Replace("\"", "");
            return "{\"t\":\"join\",\"room\":\"" + code + "\"}";
        }
        if (mode == "create") return "{\"t\":\"create\"}";
        return "{\"t\":\"quick\"}";
    }

    void ReceiveLoop(WebSocket ws)
    {
        var buffer = new byte[1 << 16];
        try
        {
            while (!_cts.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                var result = ws.ReceiveAsync(new ArraySegment<byte>(buffer), _cts.Token).GetAwaiter().GetResult();
                if (result.MessageType == WebSocketMessageType.Close) break;
                if (result.Count > 0)
                    _incoming.Enqueue(Encoding.UTF8.GetString(buffer, 0, result.Count));
            }
        }
        catch (Exception) { /* 断线由 Disconnect 统一处理 */ }
    }

    void Disconnect()
    {
        _ready = false;
        _connecting = false;
        _host = false;
        _room = "";
        _members = 0;
        _peerHp.Clear();
        var ws = _ws;
        _ws = null;
        try { if (_cts != null) _cts.Cancel(); } catch { }
        try { if (ws != null) ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None).GetAwaiter().GetResult(); } catch { }
        try { if (ws != null) ws.Dispose(); } catch { }
        _cts = null;
        _nextTry = Time.realtimeSinceStartup + 4f;
    }

    // ---------- 消息分发 ----------

    void DrainMessages()
    {
        string msg;
        int budget = 256;   // 防止一帧内消息过多卡住主线程
        while (budget-- > 0 && _incoming.TryDequeue(out msg))
        {
            if (string.IsNullOrEmpty(msg) || msg.Length < 4) continue;
            string kind = ExtractType(msg);
            switch (kind)
            {
                case "welcome":
                    {
                        var w = FromJson<Welcome>(msg);
                        if (w == null) break;
                        _id = w.id;
                        _name = w.name;
                        _host = w.host;
                        _room = w.room ?? "";
                        _members = 1;
                        _peerHp.Clear();
                        if (!string.IsNullOrEmpty(_room)) _lastError = "";
                        if (w.peers != null)
                            foreach (var peer in w.peers)
                            {
                                CoopAvatars.Set(peer.id, peer.name, peer.Left, peer.Right, peer.Head);
                                if (peer.hp > 0) _peerHp[peer.id] = peer.hp / 100f;
                            }
                        Debug.Log("[Coop] 加入房间 " + _room + " " + (_host ? "主机" : "队员") + " id=" + _id);
                        break;
                    }
                case "room":
                    {
                        var r = FromJson<RoomInfo>(msg);
                        if (r == null) break;
                        _room = r.code ?? "";
                        _host = r.host == _id;
                        _members = r.members != null ? r.members.Length : 1;
                        var alive = new System.Collections.Generic.HashSet<long>();
                        if (r.members != null)
                            foreach (var m in r.members)
                            {
                                if (m.id == _id) continue;
                                alive.Add(m.id);
                                if (m.hp > 0) _peerHp[m.id] = m.hp / 100f;
                                CoopAvatars.Set(m.id, m.name, Vector3.zero, Vector3.zero, Vector3.zero, true);
                            }
                        // 成员离房后不再计入队伍平均血量
                        var stale = new List<long>();
                        foreach (var id in _peerHp.Keys) if (!alive.Contains(id)) stale.Add(id);
                        foreach (var id in stale) _peerHp.Remove(id);
                        CoopAvatars.RemoveAbsent(alive);
                        break;
                    }
                case "peer":
                    {
                        var pm = FromJson<PeerMsg>(msg);
                        var s = pm != null ? pm.p : null;
                        if (s == null) break;
                        if (s.hp > 0 && pm.from != _id) _peerHp[pm.from] = s.hp / 100f;
                        CoopAvatars.Set(pm.from, s.n, s.Left, s.Right, s.Head);
                        break;
                    }
                case "ev":
                    {
                        var e = FromJson<CoopEvent>(msg);
                        if (e != null && e.d != null && OnEvent != null) OnEvent(e);
                        break;
                    }
                case "bye":
                    {
                        var b = FromJson<ByeInfo>(msg);
                        if (b != null) { CoopAvatars.Remove(b.from); _peerHp.Remove(b.from); }
                        break;
                    }
                case "error":
                    {
                        var err = FromJson<ErrInfo>(msg);
                        if (err != null)
                        {
                            _lastError = err.msg ?? "联机失败";
                            Debug.LogWarning("[Coop] " + err.msg);
                        }
                        break;
                    }
            }
        }
    }

    static string ExtractType(string json)
    {
        const string key = "\"t\":\"";
        int i = json.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return "";
        i += key.Length;
        int j = json.IndexOf('"', i);
        return j > i ? json.Substring(i, j - i) : "";
    }

    static T FromJson<T>(string json)
    {
        try { return JsonUtility.FromJson<T>(json); } catch { return default(T); }
    }

    // ---------- 对外发送 ----------

    public static void CreateRoom() { if (Instance != null) Instance.SendRaw("{\"t\":\"create\"}"); }
    public static void QuickMatch() { if (Instance != null) Instance.SendRaw("{\"t\":\"quick\"}"); }
    public static void JoinRoom(string code)
    {
        if (Instance == null || string.IsNullOrEmpty(code)) return;
        Instance.SendRaw(JoinMessage("join:" + code));
    }
    public static void Leave()
    {
        if (Instance == null) return;
        Instance.SendRaw("{\"t\":\"leave\"}");
        Instance._room = "";
        Instance._members = 0;
        Instance._lastError = "";
        Instance._peerHp.Clear();
    }

    public static void SendState(State s)
    {
        if (Instance == null || !Instance._ready || s == null) return;
        s.n = BackendClient.Username;
        // 服务端把 state 内容放在 "p" 对象里（saveState / peer 转发都取 msg.p）。
        // 顶层只保留 t，嵌套的 State 仍带 p/l/r 位姿数组与 hp 等字段。
        Instance.SendRaw("{\"t\":\"state\",\"p\":" + JsonUtility.ToJson(s) + "}");
    }

    public static void SendEvent(string key, EventData d)
    {
        if (Instance == null || !Instance._ready || string.IsNullOrEmpty(key)) return;
        var e = new CoopEvent { t = "ev", k = key, d = d ?? new EventData() };
        Instance.SendRaw(JsonUtility.ToJson(e));
    }

    void SendLocalState()
    {
        var rig = UnityEngine.Object.FindObjectOfType<ShooterRig>();
        if (rig == null) return;
        var mgr = UnityEngine.Object.FindObjectOfType<ZombieGameManager>();
        var s = new State
        {
            p = V3(rig.Camera != null ? rig.Camera.transform.position : rig.transform.position),
            l = V3(rig.LeftController != null ? rig.LeftController.position : rig.transform.position),
            r = V3(rig.RightController != null ? rig.RightController.position : rig.transform.position),
            hp = mgr != null ? Mathf.RoundToInt(100f * mgr.HealthRatio) : 100,
            k = mgr != null ? mgr.Kills : 0,
            w = mgr != null && mgr.HasGun ? (mgr.HasSword ? "dual" : "gun") : "sword",
        };
        SendState(s);
    }

    static float[] V3(Vector3 v) { return new[] { v.x, v.y, v.z }; }

    void SendRaw(string json)
    {
        if (_ws == null || _ws.State != WebSocketState.Open) return;
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        try
        {
            lock (_sendLock)
                _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true,
                    _cts != null ? _cts.Token : CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception) { _ready = false; }
    }
}
