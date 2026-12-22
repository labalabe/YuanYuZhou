using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 单局主循环：选武器配置 → 营地选强化 → 逐层清怪 → 结算。
/// </summary>
public class ZombieGameManager : MonoBehaviour
{
    struct LayerDef
    {
        public string Name;
        public int Zombies;
        public float Speed;
        public float Hp;

        public LayerDef(string name, int zombies, float speed, float hp)
        {
            Name = name;
            Zombies = zombies;
            Speed = speed;
            Hp = hp;
        }
    }

    // 难度曲线，共 5 层：前四层逐层加码，第五层数量少但血厚、速度快，当作精英层。
    static readonly LayerDef[] Layers =
    {
        new LayerDef("第 1 层", 12, 0.55f, 60f),
        new LayerDef("第 2 层", 16, 0.75f, 90f),
        new LayerDef("第 3 层", 18, 0.85f, 120f),
        new LayerDef("第 4 层", 16, 0.95f, 170f),
        new LayerDef("第 5 层", 8, 1.05f, 240f),
    };

    enum Phase { Loadout, Camp, Combat, Settle }
    enum Loadout { Dual, SwordOnly, GunOnly }

    [Header("Run")]
    public float baseMaxHealth = 100f;
    public float nextFloorDelay = 2.2f;

    [Header("Debug")]
    [Tooltip("开启后不掉血，方便跑完整流程看每层配置")]
    public bool debugInvincible = false;
    [Tooltip("开启后在控制台打印每次选中的词条与本局汇总")]
    public bool debugLogPerks = true;
    [Tooltip("从指定层开始（0=第一层）")]
    public int debugStartLayer = 0;

    ShooterRig _rig;
    ZombieSpawner _spawner;
    RifleWeapon _rifle;
    SwordWeapon _sword;
    HitFeedback _feedback;
    PerkChoiceUI _choiceUI;
    TextMesh _hud;
    TextMesh _banner;

    Phase _phase;
    Loadout _loadout = Loadout.Dual;
    bool _hasSword = true;
    bool _hasGun = true;
    int _layer;
    float _health;
    float _maxHealth;
    int _score;
    int _kills;
    float _runTime;
    float _delay;
    float _hpAlert;
    bool _runActive;
    bool _chaining;      // 连锁放电执行中，用来挡住递归
    bool _bursting;      // 尸爆术执行中，用来挡住递归
    float _shockTimer;   // 震荡波计时（拿到卡时先立即触发一次）
    float _timeFieldTimer;   // 时缓力场计时
    float _meteorTimer;      // 天火陨石计时
    float _novaCd;           // 冰霜新星触发冷却
    BackpackUI _backpack;
    CampScene _campScene;       // 复活点篝火场景（固定装饰，常驻显示）
    BossHealthBar _bossBar;     // 隐藏关卡双生 BOSS 剩余血量条（只在 BOSS 战显示）
    PlayerHealthBar _playerBar; // 玩家血量条：视野中间偏左下常驻（一局内随时可见）
    StartupMenu _startup;    // 刚进入游戏时的模式选择界面
    PauseMenu _pause;        // 游戏途中常驻的暂停按钮 + 面板（继续/重开/退回主菜单）
    SettleMenu _settle;      // 对局结算面板（再来一局 / 返回主菜单）
    string _settleSummary;   // 结算面板摘要（线上结果异步到达后追加）
    bool _paused;            // 暂停中：冻结世界（timeScale=0）并禁用武器
    bool _startupDone;       // 选完模式才允许开局（也挡住 A 键重开的误触）
    string _restNote;        // 本阶段选了「休整」时，进层横幅附带的回血提示
    enum ChoiceKind { None, Loadout, Perk, ZombieBuff }
    ChoiceKind _choiceKind;  // 当前选牌类型，供「刷新一次」按钮重洗用

    // ---------- 隐藏关卡 / 双生 BOSS ----------
    /// <summary>BOSS 体力 = 普通僵尸基准体力的 60 倍（原 6 倍 × 10）。</summary>
    public const float BossHealthMul = 60f;
    /// <summary>隐藏关卡每点伤害折算的积分。</summary>
    public const float BossScorePerDamage = 1f;
    /// <summary>隐藏关卡开启门槛：队伍平均血量比例必须严格大于 80%。</summary>
    public const float BossHealthGate = 0.80f;
    bool _bossRun;           // 本局是否已进入隐藏关卡（由清场时的队伍平均血量触发）
    string _bossNote;        // 开启隐藏关卡时横幅附带的一行提示
    float _bossDamage;       // 对两只 BOSS 造成的累计伤害（用来算积分）
    // 隐藏关开场 3 秒倒计时：倒计时期间显示提示文字与大号数字，结束后刷 BOSS 并清掉提示文字。
    const float BossCountdownSeconds = 3f;
    bool _bossCountdown;     // 倒计时进行中（期间不刷怪、不判定清场）
    float _bossCountdownTimer;
    TextMesh _bossCountdownText;
    public bool IsBossRun { get { return _bossRun; } }
    public float BossDamage { get { return _bossDamage; } }
    /// <summary>两只 BOSS 的总血量，用于 HUD 的伤害进度与血量条满值。继承本局所选僵尸强化牌的血量加成。</summary>
    public float BossTotalHealth { get { return Layers[0].Hp * BossHealthMul * ZombieBuffs.HpMul * 2f; } }
    /// <summary>场上两只 BOSS 当前剩余血量合计，血量条每帧读它。</summary>
    public float BossHealthRemaining
    {
        get
        {
            float sum = 0f;
            for (int i = 0; i < Zombie.Active.Count; i++)
            {
                var z = Zombie.Active[i];
                if (z != null && z.Type == ZombieType.Boss && !z.IsDead)
                    sum += Mathf.Max(0f, z.HealthForSync);
            }
            return sum;
        }
    }

    /// <summary>休整回复的最大生命比例（每个阶段营地都可选一次休整）。</summary>
    public const float RestHealRatio = 0.40f;
    public int RestHealAmount { get { return Mathf.CeilToInt(_maxHealth * RestHealRatio); } }

    public int HealthCap { get { return Mathf.CeilToInt(baseMaxHealth + Perks.BonusMaxHealth); } }
    public RifleWeapon Gun { get { return _rifle; } }
    public bool HasGun { get { return _hasGun; } }
    public bool HasSword { get { return _hasSword; } }
    public int Score { get { return _score; } }
    public int Kills { get { return _kills; } }
    public float CurrentHealth { get { return _health; } }
    /// <summary>本机血量比例 0~1。</summary>
    public float HealthRatio { get { return _maxHealth > 0f ? Mathf.Clamp01(_health / _maxHealth) : 1f; } }
    /// <summary>队伍平均血量比例：单机就是本机，联机把房间内队友一并取平均。</summary>
    public float TeamHealthRatio { get { return CoopClient.AverageHealthRatio(HealthRatio); } }

    // ---------- 联机：队友侧只接收主机的世界状态 ----------
    public void ApplyRemoteLayer(int layer)
    {
        _layer = Mathf.Clamp(layer, 0, Layers.Length - 1);
        _phase = Phase.Combat;
        _delay = 0f;
        if (_backpack != null) _backpack.Hide();
        _banner.text = (_bossRun ? "隐藏关卡" : Layers[_layer].Name) + "\n[联机] 同步主机波次";
        _banner.color = new Color(1f, 0.85f, 0.3f);
    }

    public void ApplyRemoteScore(int score, int kills)
    {
        _score = score;
        _kills = kills;
    }

    public void ApplyRemoteRunOver(bool victory)
    {
        if (!_runActive) return;
        _runActive = false;
        _phase = Phase.Settle;
        if (_bossBar != null) _bossBar.gameObject.SetActive(false);
        if (_choiceUI != null) _choiceUI.ClearNow();
        if (_backpack != null) _backpack.Hide();
        if (_banner != null) _banner.gameObject.SetActive(false);
        if (_settle != null)
        {
            _settleSummary = (victory ? "队伍通关" : "队伍阵亡")
                + "\n总分 " + _score + "   击杀 " + _kills;
            _settle.Show(_settleSummary);
        }
    }
    // 线上结算（BackendClient 异步回调后追加到结算横幅）
    bool _settleVictory;
    bool _remoteReceived;
    BackendClient.RemoteResult _remote;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindObjectOfType<ZombieGameManager>() == null)
        {
            var go = new GameObject("ZombieGameManager");
            go.AddComponent<ZombieGameManager>();
        }
    }

    void Start()
    {
        var oldCam = Camera.main;
        if (oldCam != null) Destroy(oldCam.gameObject);

        ForestBuilder.Build();
        _rig = ShooterRig.Create(new Vector3(0f, ForestBuilder.TerrainHeight(0f, 0f), 0f));

        _feedback = gameObject.AddComponent<HitFeedback>();
        _feedback.MainCamera = _rig.Camera;

        _spawner = gameObject.AddComponent<ZombieSpawner>();
        _spawner.Game = this;
        _spawner.Player = _rig.transform;
        _spawner.View = _rig.Camera.transform;   // 刷怪方向跟随玩家当前看向哪里

        // 两把武器只创建一次，靠 SetActive 切换配置
        _sword = _rig.LeftController.gameObject.AddComponent<SwordWeapon>();
        _sword.Hand = _rig.LeftController;
        _sword.PlayerRoot = _rig.transform;
        _sword.Feedback = _feedback;

        _rifle = _rig.RightController.gameObject.AddComponent<RifleWeapon>();
        _rifle.Hand = _rig.RightController;
        _rifle.AimCamera = _rig.Camera;
        _rifle.Feedback = _feedback;
        // Shots must ignore the rig's own CharacterController collider.
        _rifle.PlayerRoot = _rig.transform;

        _choiceUI = gameObject.AddComponent<PerkChoiceUI>();
        _choiceUI.Head = _rig.Camera.transform;
        _choiceUI.LeftHand = _rig.LeftController;
        _choiceUI.RightHand = _rig.RightController;
        _choiceUI.OnOptionPicked = OnChoicePicked;

        // 左侧常驻背包小图标：点开才看数值/词条；启动菜单期间先隐藏
        _backpack = gameObject.AddComponent<BackpackUI>();
        _backpack.Head = _rig.Camera.transform;
        _backpack.Game = this;
        _backpack.LeftHand = _rig.LeftController;
        _backpack.RightHand = _rig.RightController;
        _backpack.Hide();

        // 复活点篝火：固定装饰，开局就在那、常驻显示（不再跟随玩家/随阶段显隐）
        _campScene = gameObject.AddComponent<CampScene>();

        BuildHud();
        _bossBar = BossHealthBar.Create(_rig.Camera.transform);
        _bossBar.gameObject.SetActive(false);
        _playerBar = PlayerHealthBar.Create(_rig.Camera.transform);
        _playerBar.gameObject.SetActive(false);
        BackendClient.OnRunResult += OnRemoteResult;

        // 刚进入游戏先显示登录 / 模式选择界面；选完才开局。
        // 界面期间关掉武器和 HUD，避免扣扳机就开枪、以及未完成初始化的 0/0 生命显示。
        SetWeaponActive(_sword, false);
        SetWeaponActive(_rifle, false);
        _hud.gameObject.SetActive(false);
        _banner.gameObject.SetActive(false);

        var menu = new GameObject("StartupMenu");
        _startup = menu.AddComponent<StartupMenu>();
        _startup.Head = _rig.Camera.transform;
        _startup.LeftHand = _rig.LeftController;
        _startup.RightHand = _rig.RightController;
        _startup.OnDone = OnStartupDone;

        // 游戏途中常驻右下角暂停按钮；选完模式开局后才显示
        var pauseGo = new GameObject("PauseMenu");
        _pause = pauseGo.AddComponent<PauseMenu>();
        _pause.Head = _rig.Camera.transform;
        _pause.LeftHand = _rig.LeftController;
        _pause.RightHand = _rig.RightController;
        _pause.OnAction = OnPauseAction;
        _pause.Hide();

        // 对局结算面板：结算后才弹出，提供再来一局 / 返回主菜单
        var settleGo = new GameObject("SettleMenu");
        _settle = settleGo.AddComponent<SettleMenu>();
        _settle.Head = _rig.Camera.transform;
        _settle.LeftHand = _rig.LeftController;
        _settle.RightHand = _rig.RightController;
        _settle.OnAction = OnSettleAction;
        _settle.Hide();
    }

    void OnStartupDone(string mode)
    {
        _startupDone = true;
        _hud.gameObject.SetActive(true);
        _banner.gameObject.SetActive(true);
        if (mode == "coop")
            _banner.text = "联机房间 " + CoopClient.RoomCode + "\n选择开局配置";
        // 隐藏关卡不再由菜单选择：第五层清场时队伍平均血量 > 80% 才自动开启。
        StartRun();
    }

    /// <summary>暂停面板三个选项：继续 / 重新开始 / 退回主菜单。</summary>
    void OnPauseAction(string action)
    {
        if (action == "resume") { ResumeGame(); return; }
        if (action == "restart")
        {
            ResumeGame();
            StartRun();          // 重置本局（保留当前联机房间与模式）
            return;
        }
        if (action == "menu")
        {
            ResumeGame();
            ReturnToMainMenu();
        }
    }

    /// <summary>结算面板两个选项：再来一局 / 返回主菜单。</summary>
    void OnSettleAction(string action)
    {
        if (_paused) ResumeGame();
        if (action == "restart") StartRun();
        else if (action == "menu") ReturnToMainMenu();
    }

    void PauseGame()
    {
        if (_paused) return;
        _paused = true;
        Time.timeScale = 0f;
        // 暂停时禁用武器，避免扣扳机仍开火（武器 Update 里走的是实时输入，不看 deltaTime）
        SetWeaponActive(_sword, false);
        SetWeaponActive(_rifle, false);
    }

    void ResumeGame()
    {
        if (!_paused) return;
        _paused = false;
        Time.timeScale = 1f;
        if (_pause != null) _pause.ClosePanel();
        // 恢复武器的可见性由 loadout 决定，不能无条件全开
        SetWeaponActive(_sword, _hasSword);
        SetWeaponActive(_rifle, _hasGun);
    }

    /// <summary>退回主菜单：结束本局、清场、重新显示模式选择面板。</summary>
    void ReturnToMainMenu()
    {
        _runActive = false;
        _phase = Phase.Settle;
        _bossCountdown = false;
        CoopBridge.ReportRunOver(false);
        if (_spawner != null) _spawner.DespawnAll();
        if (_choiceUI != null) _choiceUI.ClearNow();
        if (_backpack != null) _backpack.Hide();
        if (_bossBar != null) _bossBar.gameObject.SetActive(false);
        if (_bossCountdownText != null) _bossCountdownText.gameObject.SetActive(false);
        if (_settle != null) _settle.Hide();
        SwordAura.Detach();
        if (_banner != null) _banner.text = "";
        SetWeaponActive(_sword, false);
        SetWeaponActive(_rifle, false);
        CoopClient.DisableCoop();
        _startupDone = false;
        if (_startup == null)
        {
            var menu = new GameObject("StartupMenu");
            _startup = menu.AddComponent<StartupMenu>();
            _startup.OnDone = OnStartupDone;
        }
        _startup.Head = _rig.Camera.transform;
        _startup.LeftHand = _rig.LeftController;
        _startup.RightHand = _rig.RightController;
        // 委托热重载兜底：Start() 里已设过，这里再确保一次
        _startup.OnDone = OnStartupDone;
        _startup.Reopen();
    }

    void OnDestroy()
    {
        Time.timeScale = 1f;
        BackendClient.OnRunResult -= OnRemoteResult;
    }

    void BuildHud()
    {
        // 两块文字都缩小并挪到角落，屏幕正中留空给准星/战斗视野。
        // 常驻状态放左上（左对齐向右下展开），提示/结算放右下（右对齐向左上展开）。
        _hud = CreateText("HUD", new Vector3(-0.92f, 0.86f, 1.25f), 64, 0.015f,
            Color.white, TextAnchor.UpperLeft);
        _banner = CreateText("Banner", new Vector3(1.20f, -1.02f, 1.6f), 80, 0.019f,
            new Color(1f, 0.85f, 0.3f), TextAnchor.LowerRight);
        // 隐藏关开场倒计时大号数字：屏幕正中，平时隐藏，倒计时时显示 3/2/1。
        _bossCountdownText = CreateText("Boss Countdown", new Vector3(0f, 0.05f, 1.6f), 200, 0.06f,
            new Color(0.55f, 1f, 0.72f), TextAnchor.MiddleCenter);
        _bossCountdownText.gameObject.SetActive(false);
    }

    TextMesh CreateText(string name, Vector3 localPos, int fontSize, float charSize,
                        Color color, TextAnchor anchor)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_rig.Camera.transform, false);
        go.transform.localPosition = localPos;
        // 相机朝 +Z，文字在相机前方；TextMesh 的正面本来就朝 -Z（朝着相机），
        // 所以这里必须是 identity。转 180° 会把字变成镜像（之前一直是这样）。
        go.transform.localRotation = Quaternion.identity;
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);            // 中文需要中文字体，否则显示成方块
        tm.fontSize = fontSize;
        tm.characterSize = charSize;
        tm.anchor = anchor;
        tm.alignment = anchor == TextAnchor.UpperLeft ? TextAlignment.Left
                     : anchor == TextAnchor.LowerRight ? TextAlignment.Right
                     : TextAlignment.Center;
        tm.color = color;
        return tm;
    }

    // ---------- Run 流程 ----------

    void StartRun()
    {
        // 重开/新局前清场：停掉旧僵尸与未完成的刷怪，避免残留敌人
        if (_spawner != null) _spawner.DespawnAll();
        if (_settle != null) _settle.Hide();
        if (_banner != null) _banner.gameObject.SetActive(true);
        SwordAura.Detach();
        Perks.Reset();
        ZombieBuffs.Reset();
        _loadout = Loadout.Dual;
        _hasSword = true;
        _hasGun = true;
        _layer = _bossRun ? 0 : Mathf.Clamp(debugStartLayer, 0, Layers.Length - 1);
        _score = 0;
        _kills = 0;
        _bossDamage = 0f;
        _runTime = 0f;
        _hpAlert = 0f;
        _delay = 0f;
        _runActive = true;
        _chaining = false;
        _bursting = false;
        _shockTimer = 0f;
        _timeFieldTimer = 0f;
        _meteorTimer = 0f;
        _novaCd = 0f;
        _restNote = null;
        _bossRun = false;      // 重开一局重新按血量门槛判定
        _bossNote = null;
        _bossCountdown = false;
        _bossCountdownTimer = 0f;
        if (_bossCountdownText != null) _bossCountdownText.gameObject.SetActive(false);
        if (_bossBar != null) _bossBar.gameObject.SetActive(false);
        CoopBridge.ResetRun();
        _maxHealth = baseMaxHealth;
        _health = _maxHealth;

        SetWeaponActive(_sword, true);
        SetWeaponActive(_rifle, true);
        _remoteReceived = false;
        _remote = default;
        BeginLoadout();
        // 通知后端开一局（设备登录 + /api/runs/start，异步、失败静默）
        BackendClient.OnRunStarted();
    }

    void BeginLoadout()
    {
        _phase = Phase.Loadout;
        if (_backpack != null) _backpack.Hide();
        // 开局配置只在普通局选一次；隐藏关由第五层清场进入，直接沿用当前武器与卡牌
        _banner.text = "选择开局配置";
        _banner.color = new Color(0.8f, 0.85f, 1f);
        _choiceKind = ChoiceKind.Loadout;
        _choiceUI.ResetRefresh(false);   // 开局配置是固定三选一，不提供刷新

        var opts = new List<PerkChoiceUI.Option>
        {
            new PerkChoiceUI.Option
            {
                Key = "loadout:dual", Name = "双持", Desc = "刀枪兼备 均衡",
                Accent = new Color(0.78f, 0.72f, 1f),
            },
            new PerkChoiceUI.Option
            {
                Key = "loadout:sword", Name = "只持刀", Desc = "刀伤+30% 移速+10%",
                Accent = new Color(1f, 0.52f, 0.45f),
            },
            new PerkChoiceUI.Option
            {
                Key = "loadout:gun", Name = "只持枪", Desc = "弹匣+50% 射速+15%",
                Accent = new Color(0.42f, 0.80f, 1f),
            },
        };
        _choiceUI.ShowOptions(opts);
    }

    void OnChoicePicked(string key)
    {
        if (string.IsNullOrEmpty(key)) key = "loadout:dual";

        // 一次性刷新：按当前选牌类型重新生成候选，注意不要再重置刷新机会（否则变成无限刷新）
        if (key == "refresh")
        {
            GameSfx.PlayReloadMagIn();
            if (_choiceKind == ChoiceKind.Perk) ShowPerkChoice(false);
            else if (_choiceKind == ChoiceKind.ZombieBuff) ShowZombieBuffChoice(false);
            return;
        }

        if (key.StartsWith("loadout:"))
        {
            ApplyLoadout(key.Substring("loadout:".Length));
            return;
        }
        if (key == "rest")
        {
            OnRestPicked();
            return;
        }
        if (key.StartsWith("perk:"))
        {
            if (System.Enum.TryParse(key.Substring("perk:".Length), out PerkId id))
                OnPerkPicked(id);
            return;
        }
        if (key.StartsWith("zbuff:"))
        {
            if (System.Enum.TryParse(key.Substring("zbuff:".Length), out ZombieBuffId zb))
                OnZombieBuffPicked(zb);
            return;
        }
    }

    /// <summary>选了僵尸强化牌：僵尸变强 + 本局积分倍率放大，然后进入下一层。</summary>
    void OnZombieBuffPicked(ZombieBuffId id)
    {
        ZombieBuffs.Add(id);
        if (debugLogPerks)
            Debug.Log("[ZombieBuff] picked=" + id
                    + "  scoreMul=" + ZombieBuffs.ScoreMul.ToString("F2")
                    + "  hpMul=" + ZombieBuffs.HpMul.ToString("F2")
                    + "  speedMul=" + ZombieBuffs.SpeedMul.ToString("F2")
                    + "  dmgMul=" + ZombieBuffs.DamageMul.ToString("F2")
                    + "  countAdd=" + ZombieBuffs.CountAdd);
        BeginLayer();
    }

    void ApplyLoadout(string name)
    {
        switch (name)
        {
            case "sword":
                _loadout = Loadout.SwordOnly;
                Perks.LoadoutSwordMul = 1.3f;
                Perks.LoadoutMoveMul = 1.1f;
                break;
            case "gun":
                _loadout = Loadout.GunOnly;
                Perks.LoadoutGunMagMul = 1.5f;
                Perks.LoadoutGunRateMul = 0.87f;
                break;
            default:
                _loadout = Loadout.Dual;
                break;
        }

        _hasSword = _loadout != Loadout.GunOnly;
        _hasGun = _loadout != Loadout.SwordOnly;
        SetWeaponActive(_sword, _hasSword);
        SetWeaponActive(_rifle, _hasGun);
        if (_rifle != null && _hasGun) _rifle.ApplyPerks();

        _bossNote = null;      // 开启提示只在开局配置页显示一次
        BeginCamp();
    }

    static void SetWeaponActive(MonoBehaviour weapon, bool on)
    {
        if (weapon == null) return;
        if (weapon is SwordWeapon s) { s.SetVisible(on); return; }
        if (weapon is RifleWeapon r) { r.SetVisible(on); return; }
        weapon.enabled = on;
    }

    void BeginCamp()
    {
        _phase = Phase.Camp;

        // 词条带来的生命上限变化
        _maxHealth = baseMaxHealth + Perks.BonusMaxHealth;
        _health = Mathf.Min(_health, _maxHealth);
        // 再生词条：从第二层起，每次进营地回血
        if (_layer > 0 && Perks.RegenPerFloor > 0)
            _health = Mathf.Min(_health + Perks.RegenPerFloor, _maxHealth);

        if (_rifle != null && _hasGun) _rifle.ApplyPerks();

        // 营地第一步：词条三选一（僵尸强化牌改为选完词条后单独第二步）
        ShowPerkChoice();
        // 背包图标常驻左侧，数值由 Update 状态驱动保持可见；玩家点图标自行展开查看
    }

    void ShowPerkChoice(bool resetRefresh = true)
    {
        var opts = new List<PerkChoiceUI.Option>();
        foreach (var d in Perks.RollChoices(3, _hasSword, _hasGun))
        {
            string tag = d.Rarity == Rarity.Epic ? "[史诗] "
                       : d.Rarity == Rarity.Rare ? "[稀有] " : "";
            opts.Add(new PerkChoiceUI.Option
            {
                Key = "perk:" + d.Id,
                Name = d.Name,
                Desc = tag + d.Desc,
                Accent = Perks.RarityColor(d.Rarity),
                Tier = (int)d.Rarity,
            });
        }

        // 每个阶段营地都额外给一张「休整」：不拿强化、跳过本阶段其余选择，换一段生命回复。
        opts.Add(new PerkChoiceUI.Option
        {
            Key = "rest",
            Name = "休整",
            Desc = "回复 " + RestHealAmount + " 生命\n放弃强化 直接开战",
            Accent = new Color(0.42f, 0.95f, 0.58f),
            Tier = 1,                 // 休整不算强化牌，给中档绿色光粒
        });

        _choiceKind = ChoiceKind.Perk;
        if (resetRefresh) _choiceUI.ResetRefresh(true);    // 词条选牌：每次营地一次刷新机会
        _choiceUI.ShowOptions(opts);
        _banner.text = _bossRun ? "隐藏营地\n选择一张强化 或 休整" : "营地\n选择一张强化 或 休整";
        _banner.color = _bossRun ? new Color(0.6f, 1f, 0.78f) : new Color(0.55f, 0.95f, 1f);
    }

    /// <summary>休整：回复最大生命的 40%，放弃本阶段强化（含僵尸强化选择），直接进入下一层。</summary>
    void OnRestPicked()
    {
        int cap = Mathf.CeilToInt(_maxHealth);
        int before = Mathf.CeilToInt(_health);
        int heal = RestHealAmount;
        _health = Mathf.Min(_maxHealth, _health + heal);
        int healed = Mathf.Max(0, Mathf.CeilToInt(_health) - before);

        Vector3 center = (_rig != null ? _rig.transform.position : transform.position) + Vector3.up * 1.05f;
        CombatFX.HealBurst(center, healed > 0 ? 1f : 0.55f);
        GameSfx.PlayHeal();
        ShooterRig.Pulse(XRNode.LeftHand, 0.35f, 0.10f);
        ShooterRig.Pulse(XRNode.RightHand, 0.35f, 0.10f);

        if (debugLogPerks)
            Debug.Log("[Rest] healed=" + healed + " hp=" + Mathf.CeilToInt(_health) + "/" + cap
                    + " layer=" + (_layer + 1) + " buffs=" + ZombieBuffs.PickedCount);

        _restNote = healed > 0 ? "休整 · 生命 +" + healed : "休整 · 生命已满";
        BeginLayer();
    }

    /// <summary>营地第二步（一层结束后）：从最多 3 张僵尸强化牌里选一张，用僵尸变强换积分倍率。</summary>
    bool ShowZombieBuffChoice(bool resetRefresh = true)
    {
        var buffs = ZombieBuffs.RollChoices(3);
        if (buffs.Count == 0) return false;
        var opts = new List<PerkChoiceUI.Option>();
        foreach (var b in buffs)
        {
            opts.Add(new PerkChoiceUI.Option
            {
                Key = "zbuff:" + b.Id,
                Name = b.Name,
                Desc = "[强化] " + b.Desc,
                Accent = new Color(1f, 0.38f, 0.30f),
                Tier = 1,
            });
        }
        _choiceKind = ChoiceKind.ZombieBuff;
        if (resetRefresh) _choiceUI.ResetRefresh(true);    // 僵尸强化选牌：一次刷新机会
        _choiceUI.ShowOptions(opts);
        _banner.text = _bossRun ? "僵尸强化\n选一张换伤害积分倍率" : "僵尸强化\n选择一张换积分倍率";
        _banner.color = new Color(1f, 0.55f, 0.35f);
        return true;
    }

    void OnPerkPicked(PerkId id)
    {
        Perks.Add(id);

        // 武器进化：不换武器，只把当前这把重建成进化外观
        if ((id == PerkId.GunOvercharge || id == PerkId.GunPlasma || id == PerkId.GunRailgun)
            && _rifle != null && _hasGun)
            _rifle.RebuildVisual();
        if ((id == PerkId.SwordEnergy || id == PerkId.SwordRift || id == PerkId.SwordStorm || id == PerkId.FlameBlade)
            && _sword != null && _hasSword)
            _sword.RebuildVisual();

        if (debugLogPerks)
        {
            Debug.Log("[Perk] picked=" + id
                    + "  total=" + Perks.TotalOwned
                    + "  bulletMul=" + (Perks.BulletDamageMul * Perks.GunEvoDamageMul).ToString("F2")
                    + "  swordMul=" + (Perks.SwordDamageMul * Perks.LoadoutSwordMul * Perks.SwordEvoDamageMul).ToString("F2")
                    + "  mag=" + (_rifle != null ? _rifle.magazineSize : 0)
                    + "  gunEvo=" + (Perks.IsOvercharge ? "overcharge" : Perks.IsPlasma ? "plasma" : Perks.IsRailgun ? "railgun" : "-")
                    + "  bladeEvo=" + (Perks.IsEnergyBlade ? "energy" : Perks.IsRiftBlade ? "rift" : Perks.IsStormBlade ? "storm" : "-"));
        }

        if (_rifle != null && _hasGun) _rifle.ApplyPerks();

        // 一层结束后（_layer > 0）以及隐藏关卡开局：词条选完，再单独选一张僵尸强化牌。
        // 隐藏关卡沿用同一套僵尸强化牌，用「BOSS 变强」换伤害积分倍率。
        if ((_layer > 0 || _bossRun) && ShowZombieBuffChoice()) return;
        BeginLayer();
    }

    void BeginLayer()
    {
        _phase = Phase.Combat;
        if (_backpack != null) _backpack.Hide();
        if (_bossRun) { BeginBossLayer(); return; }
        var L = Layers[_layer];
        int count = L.Zombies + ZombieBuffs.CountAdd;
        float speed = L.Speed * ZombieBuffs.SpeedMul;
        float hp = L.Hp * ZombieBuffs.HpMul;
        // 联机队友不自己刷怪，等主机的 zspawn / zsync；主机负责权威结算并广播层号
        if (CoopClient.IsClient)
        {
            _banner.text = L.Name + "\n[联机] 等待主机同步…";
            _banner.color = new Color(1f, 0.85f, 0.3f);
            _delay = nextFloorDelay;
            return;
        }
        _spawner.StartWave(count, speed, hp);
        CoopBridge.ReportLayer(_layer, count, speed, hp);
        _banner.text = L.Name + (!string.IsNullOrEmpty(_restNote) ? "\n" + _restNote : "");
        _restNote = null;
        _banner.color = new Color(1f, 0.85f, 0.3f);
        _delay = nextFloorDelay;
    }

    /// <summary>
    /// 隐藏关卡开场：先显示 3 秒倒计时 + 隐藏关卡提示文字，倒计时结束才刷 BOSS 并清掉提示文字。
    /// 血量 = 普通僵尸基准 × 60 × 本局所选僵尸强化牌的血量加成（铁骨/石肤等现在也会加在 BOSS 上）；
    /// 速度/伤害/攻速同样受僵尸强化牌影响，让「沿用僵尸的强化牌」全面生效。
    /// 武器与已选卡牌全部沿用开局到第五层的积累，不重新选配置。
    /// </summary>
    void BeginBossLayer()
    {
        _bossCountdown = true;
        _bossCountdownTimer = BossCountdownSeconds;
        if (_bossCountdownText != null)
        {
            _bossCountdownText.text = BossCountdownSeconds.ToString("0");
            _bossCountdownText.gameObject.SetActive(true);
        }
        string gate = string.IsNullOrEmpty(_bossNote) ? "" : _bossNote + "\n";
        if (CoopClient.IsClient)
            _banner.text = gate + "隐藏关卡\n[联机] 等待主机同步…";
        else
            _banner.text = gate + "隐藏关卡 · 双生 BOSS\n左右两侧各一只  体力×" + (60f * ZombieBuffs.HpMul).ToString("0") + "\n造成的伤害即积分";
        _banner.color = new Color(0.55f, 1f, 0.72f);
        // 倒计时期间不刷怪：血量条也先隐藏，倒计时结束再显示。
        if (_bossBar != null) _bossBar.gameObject.SetActive(false);
        _delay = 0f;
    }

    /// <summary>隐藏关 3 秒倒计时结束：刷 BOSS、显示血量条、清掉屏幕上的隐藏关卡提示文字与倒计时数字。</summary>
    void FinishBossCountdown()
    {
        _bossCountdown = false;
        if (_bossCountdownText != null)
        {
            _bossCountdownText.text = "";
            _bossCountdownText.gameObject.SetActive(false);
        }
        // 隐藏关卡提示文字在倒计时结束后消失
        if (_banner != null) _banner.text = "";

        // 隐藏 BOSS 继承本局所选僵尸强化牌：血量、速度、伤害、攻速全部吃到加成。
        float hp = Layers[0].Hp * BossHealthMul * ZombieBuffs.HpMul;
        float speed = 0.85f * ZombieBuffs.SpeedMul;
        if (_bossBar != null) _bossBar.gameObject.SetActive(true);
        // 联机队友不自己刷怪，等主机的 zspawn / zsync
        if (CoopClient.IsClient)
        {
            _delay = nextFloorDelay;
            return;
        }
        _spawner.StartBossWave(speed, hp);
        CoopBridge.ReportLayer(0, 2, speed, hp);
        _delay = nextFloorDelay;
    }

    // ---------- 隐藏关卡：第五层清场时按队伍平均血量开启 ----------

    /// <summary>
    /// 只有第五层清场时判定一次：队伍（单机=自己，联机=所有玩家）平均血量严格大于 80%
    /// 才开启隐藏关卡，否则本局正常通关。隐藏关沿用开局的武器与全部已选卡牌，不再重新选配置。
    /// 队友侧由主机的 boss 事件同步，不自己判定。
    /// </summary>
    bool TryStartHiddenBoss()
    {
        if (_bossRun || CoopClient.IsClient) return false;
        if (_layer != Layers.Length - 1) return false;   // 仅第五层清场
        float avg = TeamHealthRatio;
        if (avg <= BossHealthGate) return false;
        StartHiddenBoss(avg);
        return true;
    }

    void StartHiddenBoss(float avg)
    {
        _bossRun = true;
        _bossDamage = 0f;
        _restNote = null;
        _phase = Phase.Combat;
        _bossNote = "队伍平均血量 " + Mathf.RoundToInt(avg * 100f) + "% > 80%";
        if (_choiceUI != null) _choiceUI.ClearNow();
        if (_backpack != null) _backpack.Hide();
        GameSfx.PlayHeal();
        ShooterRig.Pulse(XRNode.LeftHand, 0.30f, 0.10f);
        ShooterRig.Pulse(XRNode.RightHand, 0.30f, 0.10f);
        CoopBridge.ReportBossStart();   // 主机通知队友一起切隐藏关
        if (debugLogPerks)
            Debug.Log("[BossGate] 第五层队伍平均血量=" + avg.ToString("F2") + " 开启隐藏关卡");
        BeginBossLayer();               // 直接沿用当前武器/卡牌与全部强化
    }

    /// <summary>联机队友收到主机 boss 事件：沿用当前配置进入隐藏关卡。</summary>
    public void ApplyRemoteBossStart()
    {
        if (_bossRun) return;
        _bossRun = true;
        _bossDamage = 0f;
        _bossNote = "联机 · 队伍状态达标";
        if (_choiceUI != null) _choiceUI.ClearNow();
        if (_backpack != null) _backpack.Hide();
        BeginBossLayer();
    }

    void Update()
    {
        // 编辑器内改脚本会触发域重载，委托类型字段不会被序列化、重载后变 null，
        // 于是卡牌选完就没有回调。这里每帧兜底重绑（真机无域重载，重绑也无副作用）。
        if (_choiceUI != null && _choiceUI.OnOptionPicked == null)
            _choiceUI.OnOptionPicked = OnChoicePicked;
        // 启动界面回调同样是委托，编辑器热重载会丢，每帧兜底重绑
        if (_startup != null && _startup.OnDone == null)
            _startup.OnDone = OnStartupDone;
        if (_pause != null && _pause.OnAction == null)
            _pause.OnAction = OnPauseAction;

        // 暂停按钮：本局进行中常驻（选牌/战斗/BOSS 都可暂停），结算与启动菜单隐藏。
        // 面板打开即冻结世界，关闭即恢复；用每帧状态驱动，防热重载残留。
        if (_pause != null)
        {
            bool showPause = _runActive && _phase != Phase.Settle;
            if (_pause.IsVisible != showPause)
            {
                if (showPause) _pause.Show();
                else _pause.Hide();
            }
            if (_pause.IsOpen && !_paused) PauseGame();
            else if (!_pause.IsOpen && _paused) ResumeGame();
        }

        // 周身剑阵：按卡牌状态驱动（热重载后也能自动重建），结算/菜单阶段不残留
        bool wantAura = _runActive && Perks.HasSwordAura;
        if (wantAura && !SwordAura.Active) SwordAura.Attach(_rig.transform);
        else if (!wantAura && SwordAura.Active) SwordAura.Detach();

        // 狂怒词条读这里：血量比例每帧同步，武器不需要持有 GameManager 引用。
        Perks.PlayerHpRatio = _maxHealth > 0f ? Mathf.Clamp01(_health / _maxHealth) : 1f;
        CoopBridge.Tick();

        if (_runActive)
        {
            _runTime += Time.deltaTime;

            // 隐藏关开场倒计时：3→2→1，期间不刷怪、不判定清场；结束才刷 BOSS 并清提示文字。
            if (_bossCountdown)
            {
                _bossCountdownTimer -= Time.deltaTime;
                if (_bossCountdownText != null)
                {
                    int n = Mathf.CeilToInt(_bossCountdownTimer);
                    _bossCountdownText.text = n > 0 ? n.ToString() : "";
                    // 每跳一秒做一次轻微放大脉动
                    float pulse = 1f + 0.18f * Mathf.Clamp01(_bossCountdownTimer - Mathf.FloorToInt(_bossCountdownTimer));
                    _bossCountdownText.transform.localScale = Vector3.one * pulse;
                }
                if (_bossCountdownTimer <= 0f)
                    FinishBossCountdown();
            }

            // 队友的波次由主机推进，本地 spawner 不刷怪，不能自己判定清场
            // 倒计时期间 spawner 还没刷怪，WaveFinished() 会瞬间为真，必须排除掉避免误判清场。
            if (!CoopClient.IsClient && !_bossCountdown && _phase == Phase.Combat && _spawner != null && _spawner.WaveFinished())
            {
                _delay -= Time.deltaTime;
                if (_delay <= 0f)
                {
                    // 隐藏关卡只有一场 BOSS 战，清场即通关；
                    // 普通模式先检查队伍平均血量是否达到隐藏关卡门槛，否则继续逐层推进
                    if (_bossRun) EndRun(true);
                    else if (!TryStartHiddenBoss())
                    {
                        _layer++;
                        if (_layer >= Layers.Length) EndRun(true);
                        else BeginCamp();
                    }
                }
            }

            // 震荡波词条：战斗中定时向四周释放冲击波（拿到卡的瞬间也会先放一次）
            if (_phase == Phase.Combat && Perks.ShockwaveInterval > 0f)
            {
                _shockTimer -= Time.deltaTime;
                if (_shockTimer <= 0f)
                {
                    _shockTimer = Perks.ShockwaveInterval;
                    FireShockwave();
                }
            }

            // 时缓力场词条：战斗中定时减速周围僵尸
            if (_phase == Phase.Combat && Perks.TimeFieldInterval > 0f)
            {
                _timeFieldTimer -= Time.deltaTime;
                if (_timeFieldTimer <= 0f)
                {
                    _timeFieldTimer = Perks.TimeFieldInterval;
                    FireTimeField();
                }
            }

            // 天火陨石词条：战斗中定时让火球从天而降轰击随机僵尸
            if (_phase == Phase.Combat && Perks.MeteorInterval > 0f)
            {
                _meteorTimer -= Time.deltaTime;
                if (_meteorTimer <= 0f)
                {
                    if (TryStartMeteor()) _meteorTimer = Perks.MeteorInterval;
                    else _meteorTimer = 0.5f;   // 场上没有目标，稍后再试
                }
            }
        }

        if (_novaCd > 0f) _novaCd -= Time.deltaTime;

        UpdateHud();
        // 血量条「只」在隐藏关 BOSS 战期间显示，其它任何情况（普通层、营地、选牌、
        // 结算、启动菜单、联机队友尚未收到 boss 事件）一律强制隐藏。
        // 用每帧状态驱动，避免热重载/引用重建后残留的 SetActive(true) 让血条乱显示。
        if (_bossBar != null)
        {
            bool showBossBar = _runActive && _bossRun && _phase == Phase.Combat && !_bossCountdown;
            if (_bossBar.gameObject.activeSelf != showBossBar)
                _bossBar.gameObject.SetActive(showBossBar);
            // 满值 = 两只 BOSS 的总血量（普通基准 ×60 ×2）
            if (showBossBar)
                _bossBar.Set(BossHealthRemaining, BossTotalHealth);
        }

        // 玩家血量条：中间偏左下常驻，整局（选牌/营地/战斗/隐藏关）都显示，只有启动菜单与结算隐藏。
        // 每帧状态驱动，避免热重载/引用重建后残留的 SetActive(true) 让血条乱显示。
        if (_playerBar != null)
        {
            bool showPlayerBar = _runActive;
            if (_playerBar.gameObject.activeSelf != showPlayerBar)
                _playerBar.gameObject.SetActive(showPlayerBar);
            if (showPlayerBar)
                _playerBar.Set(_health, _maxHealth);
        }

        // 倒计时数字只在隐藏关倒计时的 3 秒内显示，其它情况一律强制隐藏（防热重载残留）。
        if (_bossCountdownText != null)
        {
            bool showCountdown = _runActive && _bossCountdown;
            if (_bossCountdownText.gameObject.activeSelf != showCountdown)
                _bossCountdownText.gameObject.SetActive(showCountdown);
        }

        // 背包图标只在「选牌阶段」出现：开局配置(Loadout) 与 营地选强化牌/僵尸强化牌(Camp)。
        // 战斗 / BOSS 战 / 结算 / 启动菜单一律隐藏。面板展开与否由玩家点图标 Toggle 决定（可开可关）。
        // 每帧状态驱动，避免热重载/引用重建后残留的 SetActive 让图标乱显示。
        if (_backpack != null)
        {
            bool selecting = _runActive && (_phase == Phase.Loadout || _phase == Phase.Camp);
            if (_backpack.IsVisible != selecting)
            {
                if (selecting) _backpack.Show();
                else _backpack.Hide();
            }
        }

        if (_hpAlert > 0f) _hpAlert -= Time.deltaTime;
        // 结算面板显示时 A 键交给面板处理（指向按钮则选它，否则默认重开），避免与面板双重触发
        if (_startupDone && !_runActive && (_settle == null || !_settle.IsVisible) && AnyButtonPressed())
            StartRun();
    }

    static bool AnyButtonPressed()
    {
        var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        return (left.isValid && left.TryGetFeatureValue(CommonUsages.primaryButton, out bool a) && a)
            || (right.isValid && right.TryGetFeatureValue(CommonUsages.primaryButton, out bool b) && b);
    }

    void UpdateHud()
    {
        if (_hud != null)
        {
            // 弹药数已移到手枪旁的悬浮文字（RifleWeapon.BuildAmmoLabel），HUD 不再重复显示
            _hud.text = "生命 " + Mathf.Max(0, Mathf.CeilToInt(_health)) + "/" + Mathf.CeilToInt(_maxHealth)
                      + (_bossRun ? "   隐藏关卡" : "   第 " + Mathf.Min(_layer + 1, Layers.Length) + " 层/" + Layers.Length)
                      + "\n分数 " + _score + "   击杀 " + _kills
                      + (_bossRun ? "\nBOSS 伤害 " + Mathf.RoundToInt(_bossDamage) + "/" + Mathf.RoundToInt(BossTotalHealth)
                                    + "   (伤害即积分)" : "")
                      + "\n词条 " + Perks.TotalOwned + "   " + TimeText()
                      + "\n线上 " + (BackendClient.Online ? BackendClient.Username : "离线");
            string coop = CoopClient.StatusLine;
            if (!string.IsNullOrEmpty(coop)) _hud.text += "\n" + coop;
            // Weak damage cue: HP text fades from a soft red back to white.
            _hud.color = Color.Lerp(Color.white, new Color(1f, 0.42f, 0.38f), Mathf.Clamp01(_hpAlert));
        }
        if (_banner != null && _runActive && _phase == Phase.Combat && _delay > 0f)
        {
            _banner.color = new Color(1f, 0.85f, 0.3f, Mathf.Clamp01(_delay));
        }
    }

    string TimeText()
    {
        int s = Mathf.FloorToInt(_runTime);
        return (s / 60).ToString("0") + ":" + (s % 60).ToString("00");
    }

    // ---------- 战斗回调 ----------

    public void DamagePlayer(int amount, Zombie attacker = null)
    {
        if (!_runActive || _phase != Phase.Combat) return;
        if (debugInvincible) return;

        if (Perks.DodgeChance > 0f && Random.value < Perks.DodgeChance)
        {
            ShooterRig.Pulse(XRNode.LeftHand, 0.10f, 0.05f);
            return;
        }

        _health -= amount;
        _hpAlert = 1f;                 // subtle HUD tint instead of a full-screen red flash
        ShooterRig.Pulse(XRNode.LeftHand, 0.18f, 0.08f);
        GameSfx.PlayPlayerHurt();

        // 荆棘：把伤害反弹给攻击者
        if (attacker != null && !attacker.IsDead && Perks.ThornsDamage > 0)
            attacker.TakeDamage(Perks.ThornsDamage, false, attacker.transform.position);

        // 冰霜新星：被咬时冰封周围僵尸
        if (Perks.FrostNovaRadius > 0f && _novaCd <= 0f)
        {
            _novaCd = Perks.FrostNovaCooldown;
            FireFrostNova();
        }

        if (_health <= 0f)
        {
            _health = 0f;
            EndRun(false);
        }
    }

    public void OnZombieHit(Zombie zombie, bool headshot, Vector3 point)
    {
        if (!_runActive) return;
        // 隐藏关卡按实际伤害计分（OnDamageDealt），不再叠固定命中分
        if (_bossRun) return;
        _score += Mathf.RoundToInt((headshot ? 30 : 10) * ZombieBuffs.ScoreMul);
    }

    /// <summary>隐藏关卡专用：把对 BOSS 造成的实际伤害折算成积分（每点 1 分）。</summary>
    public void OnDamageDealt(float damage, Zombie target)
    {
        if (!_runActive || !_bossRun || damage <= 0f) return;
        if (target == null || target.Type != ZombieType.Boss) return;
        _bossDamage += damage;
        _score = Mathf.RoundToInt(_bossDamage * BossScorePerDamage * ZombieBuffs.ScoreMul);
    }

    public void OnZombieKilled(Zombie zombie)
    {
        if (!_runActive) return;
        if (!_bossRun) _score += Mathf.RoundToInt(20 * ZombieBuffs.ScoreMul);
        _kills++;
        if (Perks.LifestealPerKill > 0)
            _health = Mathf.Min(_health + Perks.LifestealPerKill, _maxHealth);
        if (_spawner != null) _spawner.NotifyKilled();

        // 拾荒者：击杀概率补 1 发弹药
        if (Perks.ScavengerChance > 0f && _hasGun && _rifle != null && Random.value < Perks.ScavengerChance)
            _rifle.RefillAmmo(1);

        // CHAIN：击杀向周围放电。连锁击杀本身不再触发连锁，
        // 否则一枪可能无限递归清空整层。
        if (!_chaining && zombie != null && Perks.ChainDamage > 0f && _spawner != null)
        {
            _chaining = true;
            var hit = _spawner.DamageArea(zombie.transform.position, Perks.ChainRadius,
                                          Perks.ChainDamage, zombie, 3);
            _chaining = false;

            // 放电连锁表现：从被击杀僵尸向每个受电目标拉出闪电弧（由近到远逐跳）
            if (hit != null && hit.Count > 0)
            {
                Vector3 from = zombie.ChestWorld;
                hit.Sort((a, b) =>
                    (a.ChestWorld - from).sqrMagnitude.CompareTo((b.ChestWorld - from).sqrMagnitude));
                var chain = new List<Vector3>(hit.Count);
                for (int i = 0; i < hit.Count; i++) chain.Add(hit[i].ChestWorld);
                LightningFX.Chain(from, chain, LightningFX.ChainColor);
                GameSfx.PlayLightning(true);
            }
        }

        // 尸爆术：击杀时尸体爆裂，波及周围僵尸（被炸死的僵尸不再连锁爆炸，防止递归清层）
        if (!_bursting && zombie != null && Perks.CorpseBurstRadius > 0f && _spawner != null)
        {
            _bursting = true;
            _spawner.DamageArea(zombie.transform.position, Perks.CorpseBurstRadius,
                                Perks.CorpseBurstDamage, zombie, 6);
            _bursting = false;
            CombatFX.Explosion(zombie.ChestWorld, Perks.CorpseBurstRadius * 0.55f, CombatFX.ExplosionColor);
            GameSfx.PlayExplosion();
        }
    }

    /// <summary>时缓力场：紫环扩散，范围内僵尸减速 50% 持续 3 秒。</summary>
    void FireTimeField()
    {
        Vector3 center = _rig != null ? _rig.transform.position : transform.position;
        int slowed = 0;
        if (_spawner != null)
        {
            var zs = _spawner.ZombiesInRange(center, Perks.TimeFieldRadius, 12);
            for (int i = 0; i < zs.Count; i++)
            {
                zs[i].ApplySlow(Perks.TimeFieldSlow, Perks.TimeFieldDuration, false);
                slowed++;
            }
        }
        Vector3 fxCenter = center + Vector3.up * 0.9f;
        CombatFX.ShockRing(fxCenter, Perks.TimeFieldRadius, CombatFX.TimeColor, 0.12f, 0.42f);
        CombatFX.ShockRing(fxCenter, Perks.TimeFieldRadius * 0.66f,
                           Color.Lerp(CombatFX.TimeColor, Color.white, 0.4f), 0.07f, 0.30f, 0.06f);
        if (slowed > 0) CombatFX.Sparks(fxCenter, CombatFX.TimeColor, 6, 2.0f, 0.06f, 0.30f);
        ShooterRig.Pulse(XRNode.LeftHand, 0.35f, 0.10f);
        GameSfx.PlayShockwave();
    }

    /// <summary>冰霜新星：被咬时向四周爆开冰环，范围内僵尸减速 60%，冷却 1.5 秒。</summary>
    void FireFrostNova()
    {
        Vector3 center = _rig != null ? _rig.transform.position : transform.position;
        if (_spawner != null)
        {
            var zs = _spawner.ZombiesInRange(center, Perks.FrostNovaRadius, 12);
            for (int i = 0; i < zs.Count; i++)
                zs[i].ApplySlow(Perks.FrostNovaSlow, Perks.FrostNovaDuration, false);
        }
        Vector3 fxCenter = center + Vector3.up * 0.9f;
        CombatFX.ShockRing(fxCenter, Perks.FrostNovaRadius, CombatFX.FrostColor, 0.11f, 0.34f);
        CombatFX.FrostBurst(fxCenter, 1.8f);
        ShooterRig.Pulse(XRNode.LeftHand, 0.4f, 0.10f);
        GameSfx.PlayShockwave();
    }

    /// <summary>天火陨石：从场上随机挑一只 22m 内的僵尸作为落点，开始下落演出。</summary>
    bool TryStartMeteor()
    {
        Vector3 center = _rig != null ? _rig.transform.position : transform.position;
        var list = Zombie.Active;
        Zombie target = null;
        int count = 0;
        float maxD2 = 22f * 22f;
        for (int i = 0; i < list.Count; i++)
        {
            var z = list[i];
            if (z == null || z.IsDead || !z.gameObject.activeSelf) continue;
            if ((z.transform.position - center).sqrMagnitude > maxD2) continue;
            count++;
            if (Random.Range(0f, count) < 1f) target = z;   // 蓄水池抽样：均匀随机
        }
        if (target == null) return false;
        StartCoroutine(MeteorRoutine(target.transform.position));
        return true;
    }

    IEnumerator MeteorRoutine(Vector3 target)
    {
        const float fall = 0.45f;
        CombatFX.MeteorFall(target, 14f, fall);
        yield return new WaitForSeconds(fall);

        float radius = Perks.MeteorRadius;
        if (_spawner != null)
            _spawner.DamageArea(target, radius, Perks.MeteorDamage, null, 8);
        CombatFX.Explosion(target + Vector3.up * 0.3f, radius * 0.9f, CombatFX.MeteorColor);
        CombatFX.ShockRing(target + Vector3.up * 0.08f, radius * 1.3f, CombatFX.ExplosionColor, 0.12f, 0.38f);
        ShooterRig.Pulse(XRNode.RightHand, 0.4f, 0.12f);
        GameSfx.PlayExplosion();
    }

    /// <summary>震荡波：对周围僵尸造成伤害并向四周震退，金白冲击环 + 双手震动。</summary>
    void FireShockwave()
    {
        Vector3 center = _rig != null ? _rig.transform.position : transform.position;
        if (_spawner != null)
        {
            var hit = _spawner.DamageArea(center, Perks.ShockwaveRadius, Perks.ShockwaveDamage, null, 12);
            if (hit != null)
            {
                for (int i = 0; i < hit.Count; i++)
                {
                    Vector3 dir = hit[i].transform.position - center;
                    dir.y = 0f;
                    if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
                    hit[i].Knockback(dir.normalized, Perks.ShockwaveKnockback);
                }
            }
        }
        float r = Perks.ShockwaveRadius;
        Vector3 fxCenter = center + Vector3.up * 0.9f;
        CombatFX.ShockRing(fxCenter, r, CombatFX.ShockColor, 0.13f, 0.42f);
        CombatFX.ShockRing(fxCenter, r * 0.68f, Color.Lerp(CombatFX.ShockColor, Color.white, 0.4f),
                           0.07f, 0.30f, 0.05f);
        ShooterRig.Pulse(XRNode.LeftHand, 0.55f, 0.12f);
        ShooterRig.Pulse(XRNode.RightHand, 0.55f, 0.12f);
        GameSfx.PlayShockwave();
    }

    /// <summary>荆棘词条用：玩家受击时对攻击者反弹伤害。</summary>
    public int ThornsDamage { get { return Perks.ThornsDamage; } }

    void EndRun(bool victory)
    {
        _runActive = false;
        _phase = Phase.Settle;
        CoopBridge.ReportRunOver(victory);
        _bossCountdown = false;
        if (_bossCountdownText != null) _bossCountdownText.gameObject.SetActive(false);
        if (_bossBar != null) _bossBar.gameObject.SetActive(false);
        _choiceUI.ClearNow();
        if (_backpack != null) _backpack.Hide();

        _settleVictory = victory;
        _remoteReceived = false;
        _remote = default;

        // 结算信息统一收敛到结算面板，避免旧横幅大段文字与面板叠在一起
        if (_banner != null) _banner.gameObject.SetActive(false);
        if (_settle != null)
        {
            _settleSummary = (_bossRun ? "隐藏关卡 " : "") + (victory ? "通关" : "阵亡")
                + "\n分数 " + _score + "   击杀 " + _kills
                + "\n第 " + Mathf.Min(_layer + 1, Layers.Length) + " 层   用时 " + TimeText();
            _settle.Show(_settleSummary);
        }

        // 上报本局成绩（异步）：在线则结算后补上线上排名，离线则缓存待补传
        if (BackendClient.Instance != null)
        {
            // 隐藏关按终层战绩记录；hidden/bossCleared 让网页能单独统计隐藏关参与与通关
            int reportedDepth = _bossRun ? Layers.Length : Mathf.Min(_layer + 1, Layers.Length);
            BackendClient.SubmitRun(reportedDepth, _kills,
                Mathf.FloorToInt(_runTime), Mathf.Max(0, Mathf.CeilToInt(_health)),
                _score, _bossRun, _bossRun && victory,
                CollectPerkIds(), WeaponPathKey());
        }
    }

    /// <summary>后端结算结果回来：仍是结算界面就刷新横幅。</summary>
    void OnRemoteResult(BackendClient.RemoteResult r)
    {
        if (_phase != Phase.Settle) return;
        _remote = r;
        _remoteReceived = true;
        if (_banner != null) _banner.text = SettleText(_settleVictory);
        // 线上结果异步回来：追加到结算面板摘要（横幅此时已隐藏）
        if (_settle != null)
        {
            string extra = "";
            if (r.ok)
            {
                extra = "\n线上排名 #" + r.rank + " / 共 " + r.totalPlayers + " 人"
                      + "\n最高分 " + r.bestScore;
            }
            else if (r.offline)
            {
                extra = "\n离线模式 · 成绩已缓存";
            }
            if (!string.IsNullOrEmpty(extra))
            {
                _settleSummary += extra;
                _settle.SetSummary(_settleSummary);
            }
        }
    }

    /// <summary>结算横幅文本：本地结算 + 线上排名（异步结果到达后追加）。</summary>
    string SettleText(bool victory)
    {
        string text = (_bossRun ? "隐藏关卡 " : "") + (victory ? "通关" : "阵亡")
            + "\n分数 " + _score
            + (ZombieBuffs.ScoreMul > 1.001f
                ? "  (强化×" + ZombieBuffs.ScoreMul.ToString("F2") + ")"
                : "")
            + (_bossRun
                ? "\nBOSS 伤害 " + Mathf.RoundToInt(_bossDamage) + " / " + Mathf.RoundToInt(BossTotalHealth)
                  + "\n伤害积分 " + _score
                : "\n第 " + Mathf.Min(_layer + 1, Layers.Length) + " 层 /" + Layers.Length)
            + "\n击杀 " + _kills
            + "\n用时 " + TimeText();
        if (_remoteReceived)
        {
            if (_remote.ok)
            {
                text += "\n线上排名 #" + _remote.rank + " / 共 " + _remote.totalPlayers + " 人"
                      + "\n最高分 " + _remote.bestScore;
                if (!string.IsNullOrEmpty(BackendClient.TopLine))
                    text += "\n" + BackendClient.TopLine;
            }
            else if (_remote.offline)
            {
                text += "\n离线模式 · 成绩已缓存";
            }
        }
        return text + "\n\n按任意键重开";
    }

    string[] CollectPerkIds()
    {
        var list = new List<string>();
        foreach (var id in Perks.Acquired) list.Add(id.ToString());
        return list.ToArray();
    }

    string WeaponPathKey()
    {
        switch (_loadout)
        {
            case Loadout.SwordOnly: return "sword";
            case Loadout.GunOnly: return "rifle";
            default: return "both";
        }
    }
}
