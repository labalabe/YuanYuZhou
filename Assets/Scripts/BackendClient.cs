using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// 后端接入（离线优先）：
///   - 设备免密登录：按设备唯一标识向 /api/auth/device-login 换取 JWT，账号自动创建
///   - 开局 / 结算上报：/api/runs/start → /api/runs/finish，服务端重算分数与排名
///   - 排行榜：结算后拉取榜首用于展示
/// 所有网络失败都静默降级，不阻塞游戏；未上传的成绩存本地队列，下次登录成功后补传。
/// 服务端地址可用 PlayerPrefs "backend_url" 覆盖。
/// </summary>
public class BackendClient : MonoBehaviour
{
#if UNITY_EDITOR
    static readonly string[] DefaultCandidates = { "http://127.0.0.1:8080" };
#else
    // 候选后端地址，启动时按顺序探测 /api/health 选第一个可达的：
    //   1) 127.0.0.1：PC 插着 USB 且执行过 `adb reverse tcp:8080 tcp:8080`
    //      （校园网/公共 Wi-Fi 常做客户端隔离，无线直连不通；没设 reverse 时本机拒绝连接会立刻失败）
    //   2) 局域网直连 PC（同一 Wi-Fi 且未开启 AP 隔离时可用）
    // 换网络后若局域网 IP 变了，真机无线直连会失败：更新下面这个局域网地址即可（或 PlayerPrefs backend_url 覆盖）。
    static readonly string[] DefaultCandidates = { "http://127.0.0.1:8080", "http://10.89.193.92:8080", "http://10.89.177.1:8080" };
#endif

    const string PrefToken = "backend_token";
    const string PrefPlayerId = "backend_player_id";
    const string PrefUsername = "backend_username";
    const string PrefDeviceId = "device_id";
    const string PrefBaseUrl = "backend_url";
    const string PrefQueue = "backend_offline_runs";
    const int MaxQueue = 10;
    const int RequestTimeout = 5;

    // ---------- 数据模型（字段名与后端 JSON 一致）----------

    [Serializable] class DeviceLoginReq { public string deviceId; }
    [Serializable] class AuthResp { public string token; public long playerId; public string username; }
    [Serializable] class StartResp { public long runId; public long seed; }

    [Serializable] class FinishReq
    {
        public long runId;
        public int depth;
        public int kills;
        public int durationS;
        public int remainingHp;
        public int score;          // 游戏内结算分（命中/爆头/伤害×强化倍率），网页应显示此值
        public bool hidden;
        public bool bossCleared;
        public string[] perkIds;
        public string weaponPath;
    }

    [Serializable] class FinishResp
    {
        public int score;
        public int bestScore;
        public int totalRuns;
        public string[] newUnlocks;
        public int rank;
        public int totalPlayers;
    }

    [Serializable] class LeaderboardEntry
    {
        public int rank;
        public long playerId;
        public string username;
        public int bestScore;
        public int totalRuns;
        public int maxDepth;
        public string lastPlayed;
    }

    [Serializable] class LeaderboardWrap { public List<LeaderboardEntry> entries; }
    [Serializable] class PerkIdsWrap { public string[] items; }

    [Serializable] class PendingRun
    {
        public int depth;
        public int kills;
        public int durationS;
        public int remainingHp;
        public int score;          // 离线补传也要带上游戏结算分，保证补传后网页分数一致
        public bool hidden;
        public bool bossCleared;
        public string perkIdsJson;
        public string weaponPath;
    }

    [Serializable] class PendingList { public List<PendingRun> items; }

    /// <summary>一局结算的线上结果（供结算界面展示）。offline=true 表示已存入本地补传队列。</summary>
    public struct RemoteResult
    {
        public bool ok;
        public bool offline;
        public int score;
        public int rank;
        public int totalPlayers;
        public int bestScore;
    }

    // ---------- 静态访问 ----------

    public static BackendClient Instance { get; private set; }
    public static event Action<RemoteResult> OnRunResult;

    /// <summary>榜首展示文本（结算后拉取），如 "榜首 玩家_ABCD 12345"</summary>
    public static string TopLine { get; private set; } = "";

    public static bool Online { get { return Instance != null && Instance._loggedIn; } }
    public static string Username { get { return Instance != null ? Instance._username : ""; } }
    /// <summary>联机房间 WebSocket 握手用；未登录时为空串。</summary>
    public static string Token { get { return Instance != null && Instance._loggedIn ? Instance._token : ""; } }

    static string _baseUrl;
    public static string BaseUrl
    {
        get
        {
            if (string.IsNullOrEmpty(_baseUrl))
            {
                string saved = PlayerPrefs.GetString(PrefBaseUrl, "");
                _baseUrl = (!string.IsNullOrEmpty(saved) ? saved : DefaultCandidates[0]).TrimEnd('/');
            }
            return _baseUrl;
        }
        set { _baseUrl = value == null ? null : value.TrimEnd('/'); }
    }

    // ---------- 实例状态 ----------

    string _token = "";
    long _playerId;
    string _username = "";
    bool _loggedIn;
    bool _loginInProgress;
    bool _loginFailLogged;
    bool _baseResolved;
    float _nextLoginRetry;
    float _nextRestoreTry;

    long _runId;
    int _runGen;
    bool _startPending;
    bool _flushInProgress;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("BackendClient");
        DontDestroyOnLoad(go);
        go.AddComponent<BackendClient>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _token = PlayerPrefs.GetString(PrefToken, "");
        _username = PlayerPrefs.GetString(PrefUsername, "");
        long.TryParse(PlayerPrefs.GetString(PrefPlayerId, "0"), out _playerId);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        _nextLoginRetry = Time.realtimeSinceStartup + 20f;
        StartCoroutine(RestoreSessionRoutine());
    }

    void Update()
    {
        if (_loggedIn || _loginInProgress) return;
        if (Time.realtimeSinceStartup < _nextLoginRetry) return;
        _nextLoginRetry = Time.realtimeSinceStartup + 20f;
        StartCoroutine(RestoreSessionRoutine());
    }

    // ---------- 对外接口 ----------

    /// <summary>新的一局开始（GameManager.StartRun 调用）。</summary>
    public static void OnRunStarted()
    {
        if (Instance == null) return;
        Instance.StartCoroutine(Instance.StartRunFlowRoutine());
    }

    /// <summary>一局结束（GameManager.EndRun 调用）：有网就上报，没网入本地队列。</summary>
    public static void SubmitRun(int depth, int kills, int durationS, int remainingHp,
                                 int score, bool hidden, bool bossCleared,
                                 string[] perkIds, string weaponPath)
    {
        if (Instance == null) return;
        var run = new PendingRun
        {
            depth = depth,
            kills = kills,
            durationS = durationS,
            remainingHp = remainingHp,
            score = score,
            hidden = hidden,
            bossCleared = bossCleared,
            perkIdsJson = JsonUtility.ToJson(new PerkIdsWrap { items = perkIds ?? new string[0] }),
            weaponPath = string.IsNullOrEmpty(weaponPath) ? "both" : weaponPath,
        };
        Instance.StartCoroutine(Instance.SubmitRunRoutine(run));
    }

    // ---------- 登录 ----------

    /// <summary>首次使用前探测可达的后端地址（PlayerPrefs "backend_url" 优先）。</summary>
    IEnumerator EnsureBaseUrlRoutine()
    {
        if (_baseResolved) yield break;
        string saved = PlayerPrefs.GetString(PrefBaseUrl, "").TrimEnd('/');
        if (!string.IsNullOrEmpty(saved))
        {
            BaseUrl = saved;
            _baseResolved = true;
            yield break;
        }
        foreach (string url in DefaultCandidates)
        {
            int status = 0;
            yield return SendTo(url.TrimEnd('/'), "GET", "/api/health", null, false, 2, (s, b) => status = s);
            if (status == 200)
            {
                BaseUrl = url;
                _baseResolved = true;
                Debug.Log("[Backend] 后端地址: " + BaseUrl);
                yield break;
            }
        }
    }

    IEnumerator RestoreSessionRoutine()
    {
        if (_loginInProgress) yield break;
        _loginInProgress = true;
        _nextRestoreTry = Time.realtimeSinceStartup + 20f;
        yield return EnsureBaseUrlRoutine();

        if (!string.IsNullOrEmpty(_token))
        {
            int status = 0;
            yield return Send("GET", "/api/leaderboard/me", null, true, (s, b) => status = s);
            if (status == 200)
            {
                _loggedIn = true;
                _loginInProgress = false;
                StartCoroutine(FlushQueueRoutine());
                yield break;
            }
            if (status != 401)
            {
                // 网络不可达：保留本地 token，稍后再试
                _loginInProgress = false;
                yield break;
            }
            ClearAuth();     // token 失效，走设备重新登录
        }

        _loginInProgress = false;
        yield return LoginRoutine();
    }

    IEnumerator LoginRoutine()
    {
        _loginInProgress = true;
        var req = new DeviceLoginReq { deviceId = GetDeviceId() };
        int status = 0;
        string body = "";
        yield return Send("POST", "/api/auth/device-login", JsonUtility.ToJson(req), false,
            (s, b) => { status = s; body = b; });
        if (status == 200 && !string.IsNullOrEmpty(body))
        {
            AuthResp resp = ParseAuth(body);
            if (resp != null && !string.IsNullOrEmpty(resp.token))
            {
                _token = resp.token;
                _playerId = resp.playerId;
                _username = resp.username;
                _loggedIn = true;
                _loginFailLogged = false;
                PlayerPrefs.SetString(PrefToken, _token);
                PlayerPrefs.SetString(PrefPlayerId, _playerId.ToString());
                PlayerPrefs.SetString(PrefUsername, _username);
                PlayerPrefs.Save();
                Debug.Log("[Backend] 设备登录成功: " + _username + " (playerId=" + _playerId + ")");
            }
        }
        else if (!_loginFailLogged)
        {
            _loginFailLogged = true;
            Debug.Log("[Backend] 后端不可达（" + BaseUrl + "），离线继续；20 秒后重试");
        }
        _loginInProgress = false;
        if (_loggedIn) StartCoroutine(FlushQueueRoutine());
    }

    IEnumerator EnsureLoginRoutine()
    {
        for (float t = 0f; _loginInProgress && t < 8f; t += Time.unscaledDeltaTime)
            yield return null;
        if (_loggedIn) yield break;
        yield return EnsureBaseUrlRoutine();
        yield return LoginRoutine();
    }

    void ClearAuth()
    {
        _token = "";
        _playerId = 0;
        _username = "";
        _loggedIn = false;
        PlayerPrefs.DeleteKey(PrefToken);
        PlayerPrefs.DeleteKey(PrefPlayerId);
        PlayerPrefs.DeleteKey(PrefUsername);
        PlayerPrefs.Save();
    }

    static string GetDeviceId()
    {
        string id = PlayerPrefs.GetString(PrefDeviceId, "");
        if (!string.IsNullOrEmpty(id)) return id;
        id = SystemInfo.deviceUniqueIdentifier;
        if (string.IsNullOrEmpty(id) || id == "n/a")
            id = Guid.NewGuid().ToString("N");
        PlayerPrefs.SetString(PrefDeviceId, id);
        PlayerPrefs.Save();
        return id;
    }

    // ---------- 开局 / 结算 ----------

    IEnumerator StartRunFlowRoutine()
    {
        while (_startPending) yield return null;
        int gen = ++_runGen;
        _runId = 0;
        yield return EnsureLoginRoutine();
        if (!_loggedIn || gen != _runGen) yield break;
        yield return StartRemoteRunRoutine(gen);
    }

    IEnumerator StartRemoteRunRoutine(int gen)
    {
        _startPending = true;
        int status = 0;
        string body = "";
        yield return Send("POST", "/api/runs/start", null, true, (s, b) => { status = s; body = b; });
        if (status == 200 && !string.IsNullOrEmpty(body) && gen == _runGen)
        {
            StartResp resp = ParseStart(body);
            if (resp != null && resp.runId > 0) _runId = resp.runId;
        }
        _startPending = false;
    }

    IEnumerator SubmitRunRoutine(PendingRun run)
    {
        // 等本局的 start 请求有结果（最多 6 秒，离线时不能无限等）
        for (float t = 0f; _startPending && t < 6f; t += Time.unscaledDeltaTime)
            yield return null;

        yield return EnsureLoginRoutine();

        if (!_loggedIn)
        {
            Enqueue(run);
            Notify(new RemoteResult { ok = false, offline = true });
            yield break;
        }

        long runId = _runId;
        if (runId <= 0)
        {
            yield return StartRemoteRunRoutine(_runGen);
            runId = _runId;
        }
        if (runId <= 0)
        {
            Enqueue(run);
            Notify(new RemoteResult { ok = false, offline = true });
            yield break;
        }

        FinishResp resp = null;
        int status = 0;
        yield return FinishRequest(runId, run, (s, r) => { status = s; resp = r; });
        if (resp == null)
        {
            // 409 = 该局已结算过（如上次响应丢失后重试），不重复入队
            if (status != 409) Enqueue(run);
            Notify(new RemoteResult { ok = false, offline = status != 409 });
            yield break;
        }

        _runId = 0;
        yield return FetchTopLineRoutine();
        Notify(new RemoteResult
        {
            ok = true,
            score = resp.score,
            rank = resp.rank,
            totalPlayers = resp.totalPlayers,
            bestScore = resp.bestScore,
        });
    }

    IEnumerator FinishRequest(long runId, PendingRun run, Action<int, FinishResp> done)
    {
        var req = new FinishReq
        {
            runId = runId,
            depth = run.depth,
            kills = run.kills,
            durationS = run.durationS,
            remainingHp = run.remainingHp,
            score = run.score,
            hidden = run.hidden,
            bossCleared = run.bossCleared,
            perkIds = ParsePerkIds(run.perkIdsJson),
            weaponPath = run.weaponPath,
        };
        int status = 0;
        string body = "";
        yield return Send("POST", "/api/runs/finish", JsonUtility.ToJson(req), true,
            (s, b) => { status = s; body = b; });
        FinishResp resp = null;
        if (status == 200 && !string.IsNullOrEmpty(body))
        {
            try { resp = JsonUtility.FromJson<FinishResp>(body); } catch { }
        }
        done(status, resp);
    }

    // ---------- 排行榜榜首 ----------

    IEnumerator FetchTopLineRoutine()
    {
        int status = 0;
        string body = "";
        yield return Send("GET", "/api/leaderboard?top=1", null, false, (s, b) => { status = s; body = b; });
        TopLine = status == 200 ? ParseTopLine(body) : "";
    }

    static string ParseTopLine(string body)
    {
        if (string.IsNullOrEmpty(body)) return "";
        try
        {
            string trimmed = body.Trim();
            if (!trimmed.StartsWith("[")) return "";
            // JsonUtility 不能解析顶层数组，包一层 entries 再解析
            var wrap = JsonUtility.FromJson<LeaderboardWrap>("{\"entries\":" + trimmed + "}");
            if (wrap != null && wrap.entries != null && wrap.entries.Count > 0)
            {
                var e = wrap.entries[0];
                return "榜首 " + e.username + " " + e.bestScore;
            }
        }
        catch { }
        return "";
    }

    // ---------- 离线队列（PlayerPrefs）----------

    static List<PendingRun> LoadQueue()
    {
        string json = PlayerPrefs.GetString(PrefQueue, "");
        if (string.IsNullOrEmpty(json)) return new List<PendingRun>();
        try
        {
            var wrap = JsonUtility.FromJson<PendingList>(json);
            if (wrap != null && wrap.items != null) return wrap.items;
        }
        catch { }
        return new List<PendingRun>();
    }

    static void SaveQueue(List<PendingRun> list)
    {
        var wrap = new PendingList { items = list };
        PlayerPrefs.SetString(PrefQueue, JsonUtility.ToJson(wrap));
        PlayerPrefs.Save();
    }

    static void Enqueue(PendingRun run)
    {
        var list = LoadQueue();
        list.Add(run);
        while (list.Count > MaxQueue) list.RemoveAt(0);
        SaveQueue(list);
        Debug.Log("[Backend] 离线缓存成绩，待补传（队列 " + list.Count + " 条）");
    }

    IEnumerator FlushQueueRoutine()
    {
        if (_flushInProgress) yield break;
        _flushInProgress = true;

        var list = LoadQueue();
        while (list.Count > 0 && _loggedIn)
        {
            int status = 0;
            string body = "";
            yield return Send("POST", "/api/runs/start", null, true, (s, b) => { status = s; body = b; });
            long runId = 0;
            if (status == 200) { StartResp sr = ParseStart(body); if (sr != null) runId = sr.runId; }
            if (runId <= 0) break;      // 网络仍不可用，保留队列下次再补

            FinishResp resp = null;
            int fstatus = 0;
            yield return FinishRequest(runId, list[0], (s, r) => { fstatus = s; resp = r; });
            if (resp == null && fstatus != 409) break;

            list.RemoveAt(0);
            SaveQueue(list);
            Debug.Log("[Backend] 补传离线成绩成功（剩余 " + list.Count + " 条）");
        }
        _flushInProgress = false;
    }

    // ---------- 解析辅助（try/catch 不能和 yield 混在同一个方法里，单独拆出来）----------

    static AuthResp ParseAuth(string body)
    {
        try { return JsonUtility.FromJson<AuthResp>(body); } catch { return null; }
    }

    static StartResp ParseStart(string body)
    {
        try { return JsonUtility.FromJson<StartResp>(body); } catch { return null; }
    }

    static string[] ParsePerkIds(string json)
    {
        if (string.IsNullOrEmpty(json)) return new string[0];
        try
        {
            var wrap = JsonUtility.FromJson<PerkIdsWrap>(json);
            return wrap != null && wrap.items != null ? wrap.items : new string[0];
        }
        catch { return new string[0]; }
    }

    static void Notify(RemoteResult r)
    {
        var h = OnRunResult;
        if (h != null) h(r);
    }

    // ---------- HTTP ----------

    IEnumerator Send(string method, string path, string json, bool auth, Action<int, string> onDone)
    {
        return SendTo(BaseUrl, method, path, json, auth, RequestTimeout, onDone);
    }

    IEnumerator SendTo(string baseUrl, string method, string path, string json, bool auth,
                       int timeout, Action<int, string> onDone)
    {
        int status = 0;
        string body = "";
        using (var req = new UnityWebRequest(baseUrl + path, method))
        {
            if (json != null)
            {
                byte[] payload = Encoding.UTF8.GetBytes(json);
                req.uploadHandler = new UploadHandlerRaw(payload);
                req.SetRequestHeader("Content-Type", "application/json");
            }
            req.downloadHandler = new DownloadHandlerBuffer();
            if (auth && !string.IsNullOrEmpty(_token))
                req.SetRequestHeader("Authorization", "Bearer " + _token);
            req.timeout = timeout;
            yield return req.SendWebRequest();
            status = (int)req.responseCode;
            if (req.downloadHandler != null && req.downloadHandler.text != null)
                body = req.downloadHandler.text;
        }
        if (onDone != null) onDone(status, body);
    }
}
