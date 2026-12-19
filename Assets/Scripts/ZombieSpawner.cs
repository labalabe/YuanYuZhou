using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Wave spawning and zombie object pooling.
/// </summary>
public class ZombieSpawner : MonoBehaviour
{
    public ZombieGameManager Game;
    public Transform Player;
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

    Vector3 FindSpawnPoint()
    {
        Vector3 origin = Player != null ? Player.position : Vector3.zero;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(11f, 17f);
            float x = origin.x + Mathf.Cos(angle) * dist;
            float z = origin.z + Mathf.Sin(angle) * dist;
            var p = new Vector3(x, ForestBuilder.TerrainHeight(x, z), z);
            if (Mathf.Abs(p.x) > ForestBuilder.HalfSize - 2f ||
                Mathf.Abs(p.z) > ForestBuilder.HalfSize - 2f) continue;
            if (!ForestBuilder.IsBlocked(p)) return p;
        }
        float fx = origin.x + 12f, fz = origin.z + 12f;
        return new Vector3(fx, ForestBuilder.TerrainHeight(fx, fz), fz);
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

    public bool WaveFinished()
    {
        return !_spawning && AliveCount == 0;
    }
}
