using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Wave spawning and zombie object pooling.
/// </summary>
public class ZombieSpawner : MonoBehaviour
{
    public ZombieGameManager Game;
    public Transform Player;
    public Transform View;          // 当前视角（相机），刷怪方向以它为准；为空则退回 Player.forward
    public int AliveCount { get; private set; }
    public int SpawnedThisWave { get; private set; }

    readonly List<Zombie> _pool = new List<Zombie>();
    int _toSpawn;
    float _spawnTimer;
    float _currentSpeed;
    float _currentHealth;
    bool _spawning;

    public void StartWave(int count, float speed, float health)
    {
        _toSpawn = count;
        SpawnedThisWave = 0;
        AliveCount = 0;
        _currentSpeed = speed;
        _currentHealth = health;
        _spawnTimer = 0.35f;
        _spawning = true;
    }

    /// <summary>隐藏关卡 BOSS 与玩家的水平距离（左右各一只）。</summary>
    public const float BossSpawnDistance = 15f;

    /// <summary>
    /// 隐藏关卡：以玩家朝向的左右两侧各刷一只 BOSS，不再逐个随机刷小怪。
    /// 血量由 Manager 给定（普通僵尸体力的 6 倍），BOSS 自身不再叠类型系数。
    /// </summary>
    public void StartBossWave(float speed, float health)
    {
        _toSpawn = 0;
        _spawning = false;
        SpawnedThisWave = 0;
        AliveCount = 0;
        _currentSpeed = speed;
        _currentHealth = health;

        Vector3 origin = Player != null ? Player.position : Vector3.zero;
        Vector3 right = Player != null ? Player.right : Vector3.right;
        right.y = 0f;
        if (right.sqrMagnitude < 0.01f) right = Vector3.right;
        right.Normalize();

        SpawnBoss(origin - right * BossSpawnDistance, -right);   // 左侧
        SpawnBoss(origin + right * BossSpawnDistance, right);    // 右侧
    }

    void SpawnBoss(Vector3 want, Vector3 dir)
    {
        var pos = BossSpawnPoint(want, dir);
        var z = GetFromPool();
        z.Init(Game, Player, _currentSpeed, _currentHealth, pos, ZombieType.Boss);
        AliveCount++;
        SpawnedThisWave++;
        CoopBridge.ReportSpawn(z);
    }

    /// <summary>沿指定方向找一块能放下巨型 BOSS 的空地（避开树石与边界）。</summary>
    Vector3 BossSpawnPoint(Vector3 want, Vector3 dir)
    {
        Vector3 origin = Player != null ? Player.position : Vector3.zero;
        for (int a = 0; a < 14; a++)
        {
            float d = BossSpawnDistance - 2f + a * 0.7f;
            float deg = (a % 2 == 0 ? 1f : -1f) * (a / 2) * 9f;
            var d2 = Quaternion.Euler(0f, deg, 0f) * dir;
            float x = origin.x + d2.x * d, z = origin.z + d2.z * d;
            if (Mathf.Abs(x) > ForestBuilder.MoveLimit - 2f ||
                Mathf.Abs(z) > ForestBuilder.MoveLimit - 2f) continue;
            var p = new Vector3(x, ForestBuilder.TerrainHeight(x, z), z);
            if (!ForestBuilder.IsBlocked(p)) return p;
        }
        float cx = Mathf.Clamp(want.x, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
        float cz = Mathf.Clamp(want.z, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
        return new Vector3(cx, ForestBuilder.TerrainHeight(cx, cz), cz);
    }

    void Update()
    {
        if (!_spawning) return;
        _spawnTimer -= Time.deltaTime;
        if (_spawnTimer <= 0f && _toSpawn > 0)
        {
            _spawnTimer = 0.42f;
            SpawnOne();
            _toSpawn--;
            if (_toSpawn <= 0) _spawning = false;
        }
    }

    void SpawnOne()
    {
        var z = GetFromPool();
        var pos = FindSpawnPoint();
        z.Init(Game, Player, _currentSpeed, _currentHealth, pos, PickType());
        AliveCount++;
        SpawnedThisWave++;
        CoopBridge.ReportSpawn(z);
    }

    /// <summary>队友收到主机 zspawn：用同一对象池建一只不跑 AI 的影子僵尸。</summary>
    public Zombie SpawnRemote(int netId, ZombieType type, Vector3 pos, float speed, float health)
    {
        var z = GetFromPool();
        z.Init(Game, Player, speed, health, pos, type);
        z.NetId = netId;
        z.NetworkGhost = true;
        AliveCount++;
        SpawnedThisWave++;
        return z;
    }

    /// <summary>
    /// 三种僵尸的出现权重：护林员最多（基准），伐木工少一些（血厚），背包客最少（快）。
    /// 血量/速度的层级缩放由 Init 里的类型系数叠乘，所以第三层会同时更硬更快。
    /// </summary>
    static ZombieType PickType()
    {
        float r = Random.value;
        if (r < 0.45f) return ZombieType.Ranger;
        if (r < 0.75f) return ZombieType.Lumberjack;
        return ZombieType.Hiker;
    }

    Zombie GetFromPool()
    {
        for (int i = 0; i < _pool.Count; i++)
            if (!_pool[i].gameObject.activeSelf)
                return _pool[i];
        var go = new GameObject("Zombie");
        go.transform.SetParent(transform, false);
        var z = go.AddComponent<Zombie>();
        _pool.Add(z);
        return z;
    }

    /// <summary>前五关刷怪：以当前视角为中心，绝大多数落在前方视野扇形内，背后只留少量。</summary>
    const float FrontSpawnRatio = 0.86f;   // 86% 在前方视野扇形，14% 落在侧后方（保留一点背后压力）
    const float FrontConeDeg = 65f;        // 前方扇形半角 ±65°
    const float SideConeDeg = 120f;        // 侧后方允许到 ±120°（正后方 ±180° 不刷）

    Vector3 FindSpawnPoint()
    {
        Vector3 origin = Player != null ? Player.position : Vector3.zero;
        // 视角水平朝向：优先相机（玩家真正看向哪里），没有就退回 rig forward
        Vector3 fwd = View != null ? View.forward : (Player != null ? Player.forward : Vector3.forward);
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        float baseAngle = Mathf.Atan2(fwd.z, fwd.x);

        // 扩大后的森林（±44m）：在 12~20m 外找空地；玩家靠近边界时多试几次
        for (int attempt = 0; attempt < 20; attempt++)
        {
            bool front = Random.value < FrontSpawnRatio;
            float halfCone = front ? FrontConeDeg : SideConeDeg;
            float deg = Random.Range(-halfCone, halfCone);
            float angle = baseAngle + deg * Mathf.Deg2Rad;
            float dist = Random.Range(12f, 20f);
            float x = origin.x + Mathf.Cos(angle) * dist;
            float z = origin.z + Mathf.Sin(angle) * dist;
            var p = new Vector3(x, ForestBuilder.TerrainHeight(x, z), z);
            if (Mathf.Abs(p.x) > ForestBuilder.MoveLimit ||
                Mathf.Abs(p.z) > ForestBuilder.MoveLimit) continue;
            if (!ForestBuilder.IsBlocked(p)) return p;
        }
        // 兜底：贴着视角正前方 13m 找一块场内空地，避免掉出边界或刷在玩家脸上
        for (int d = 0; d < 8; d++)
        {
            float dist = 12f + d * 0.8f;
            float x = Mathf.Clamp(origin.x + fwd.x * dist, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
            float z = Mathf.Clamp(origin.z + fwd.z * dist, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
            var p = new Vector3(x, ForestBuilder.TerrainHeight(x, z), z);
            if (!ForestBuilder.IsBlocked(p)) return p;
        }
        return new Vector3(origin.x + fwd.x * 12f, ForestBuilder.TerrainHeight(origin.x, origin.z), origin.z + fwd.z * 12f);
    }

    public void NotifyKilled()
    {
        AliveCount = Mathf.Max(0, AliveCount - 1);
    }

    /// <summary>
    /// 范围伤害（CHAIN 词条用）：对 center 周围 radius 内的存活僵尸造成伤害。
    /// 跳过 exclude（刚死的那只）并限制目标数，避免一次击杀连带清场。
    /// </summary>
    /// <summary>
    /// 对中心附近最多 maxTargets 只僵尸造成伤害，返回被击中的列表
    /// （连锁词条拿它来画放电电弧；连锁击杀本身不再触发连锁）。
    /// </summary>
    public List<Zombie> DamageArea(Vector3 center, float radius, float damage, Zombie exclude, int maxTargets)
    {
        var hitList = new List<Zombie>(Mathf.Max(1, maxTargets));
        float r2 = radius * radius;
        for (int i = 0; i < _pool.Count; i++)
        {
            var z = _pool[i];
            if (z == null || z == exclude || z.IsDead || !z.gameObject.activeSelf) continue;
            if ((z.transform.position - center).sqrMagnitude > r2) continue;
            z.TakeDamage(damage, false, z.transform.position + Vector3.up * 0.9f);
            hitList.Add(z);
            if (hitList.Count >= maxTargets) break;
        }
        return hitList;
    }

    /// <summary>返回 center 周围 radius 内最多 maxTargets 只存活僵尸（只查询、不造成伤害；时缓/冰封等技能用）。</summary>
    public List<Zombie> ZombiesInRange(Vector3 center, float radius, int maxTargets)
    {
        var list = new List<Zombie>(Mathf.Max(1, maxTargets));
        float r2 = radius * radius;
        for (int i = 0; i < _pool.Count; i++)
        {
            var z = _pool[i];
            if (z == null || z.IsDead || !z.gameObject.activeSelf) continue;
            if ((z.transform.position - center).sqrMagnitude > r2) continue;
            list.Add(z);
            if (list.Count >= maxTargets) break;
        }
        return list;
    }

    public bool WaveFinished()
    {
        return !_spawning && AliveCount == 0;
    }

    /// <summary>退回主菜单/重开前清场：停用所有存活僵尸、停止刷怪、重置波次计数。</summary>
    public void DespawnAll()
    {
        _spawning = false;
        _toSpawn = 0;
        AliveCount = 0;
        SpawnedThisWave = 0;
        // 用快照遍历，Deactivate 可能会改动 Active 列表
        var snapshot = new List<Zombie>(Zombie.Active);
        for (int i = 0; i < snapshot.Count; i++)
            if (snapshot[i] != null) snapshot[i].Deactivate();
        for (int i = 0; i < _pool.Count; i++)
            if (_pool[i] != null && _pool[i].gameObject.activeSelf) _pool[i].Deactivate();
    }
}
