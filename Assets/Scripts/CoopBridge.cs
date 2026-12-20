using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 联机战斗桥：主机权威 + 队友影子僵尸。
/// 主机负责生成僵尸、推进波次、结算伤害；队友看到的是由 zsync 驱动的影子僵尸，
/// 射击命中通过 zhit 回传主机，主机广播结果，所有人共享同一份分数和波次。
/// </summary>
public static class CoopBridge
{
    static readonly Dictionary<int, Zombie> NetZombies = new Dictionary<int, Zombie>();
    static readonly Dictionary<int, Vector3> Wanted = new Dictionary<int, Vector3>();
    static readonly Dictionary<int, float> Yaw = new Dictionary<int, float>();
    static int _nextId;
    static float _nextSync;
    static int _lastScore = -1;
    static int _lastKills = -1;
    static bool _inited;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (_inited) return;
        _inited = true;
        CoopClient.OnEvent += OnEvent;
    }

    public static void ResetRun()
    {
        NetZombies.Clear();
        Wanted.Clear();
        Yaw.Clear();
        _nextId = 0;
        _lastScore = -1;
        _lastKills = -1;
    }

    // ---------- 主机上报 ----------

    public static void ReportSpawn(Zombie z)
    {
        if (!CoopClient.IsHost || z == null || z.NetworkGhost) return;
        z.NetId = ++_nextId;
        NetZombies[z.NetId] = z;
        CoopClient.SendEvent("zspawn", new CoopClient.EventData
        {
            id = z.NetId,
            type = (int)z.Type,
            p = V(z.transform.position),
            speed = z.SpeedForSync,
            hp = z.HealthForSync,
        });
    }

    public static void ReportHit(Zombie z, float damage, bool headshot, Vector3 point)
    {
        if (z == null || z.NetId <= 0 || !CoopClient.Connected) return;
        CoopClient.SendEvent("zhit", new CoopClient.EventData
        {
            id = z.NetId,
            dmg = damage,
            head = headshot,
            p = V(point),
        });
    }

    public static void ReportDeath(Zombie z)
    {
        if (!CoopClient.IsHost || z == null || z.NetId <= 0) return;
        CoopClient.SendEvent("zdead", new CoopClient.EventData { id = z.NetId });
    }

    public static void ReportLayer(int layer, int count, float speed, float hp)
    {
        if (!CoopClient.IsHost) return;
        CoopClient.SendEvent("layer", new CoopClient.EventData
        {
            layer = layer, count = count, speed = speed, hp = hp,
        });
    }

    /// <summary>主机判定队伍平均血量达标，通知队友一起进入隐藏关卡。</summary>
    public static void ReportBossStart()
    {
        if (!CoopClient.IsHost) return;
        CoopClient.SendEvent("boss", new CoopClient.EventData { head = true });
    }

    public static void ReportRunOver(bool victory)
    {
        if (!CoopClient.IsHost) return;
        CoopClient.SendEvent("runover", new CoopClient.EventData { head = victory });
    }

    // ---------- 每帧 ----------

    public static void Tick()
    {
        CoopAvatars.Tick();
        if (!CoopClient.Connected) return;

        if (CoopClient.IsHost)
        {
            if (Time.realtimeSinceStartup >= _nextSync)
            {
                _nextSync = Time.realtimeSinceStartup + 0.1f;   // 10Hz 位置同步
                var packed = new List<float>(Zombie.Active.Count * 5);
                for (int i = 0; i < Zombie.Active.Count; i++)
                {
                    var z = Zombie.Active[i];
                    if (z == null || z.NetId <= 0 || z.IsDead || !z.gameObject.activeSelf) continue;
                    Vector3 p = z.transform.position;
                    packed.Add(z.NetId); packed.Add(p.x); packed.Add(p.y); packed.Add(p.z);
                    packed.Add(z.transform.eulerAngles.y);
                }
                if (packed.Count > 0)
                    CoopClient.SendEvent("zsync", new CoopClient.EventData { z = packed.ToArray() });
            }

            var mgr = Object.FindObjectOfType<ZombieGameManager>();
            if (mgr != null && (mgr.Score != _lastScore || mgr.Kills != _lastKills))
            {
                _lastScore = mgr.Score;
                _lastKills = mgr.Kills;
                CoopClient.SendEvent("score", new CoopClient.EventData
                {
                    score = _lastScore, kills = _lastKills,
                });
            }
        }
        else
        {
            // 影子僵尸插值到主机给的位置，避免 10Hz 数据造成抖动
            float t = 1f - Mathf.Exp(-14f * Time.deltaTime);
            foreach (var kv in NetZombies)
            {
                var z = kv.Value;
                if (z == null || z.IsDead) continue;
                Vector3 want;
                if (!Wanted.TryGetValue(kv.Key, out want)) continue;
                z.transform.position = Vector3.Lerp(z.transform.position, want, t);
                float yaw;
                if (Yaw.TryGetValue(kv.Key, out yaw))
                {
                    var e = z.transform.eulerAngles;
                    e.y = Mathf.LerpAngle(e.y, yaw, t);
                    z.transform.eulerAngles = e;
                }
            }
        }
    }

    // ---------- 接收事件 ----------

    static void OnEvent(CoopClient.CoopEvent e)
    {
        if (e == null || e.d == null) return;
        var d = e.d;
        switch (e.k)
        {
            case "zspawn":
                if (CoopClient.IsClient)
                {
                    var spawner = Object.FindObjectOfType<ZombieSpawner>();
                    if (spawner == null) break;
                    Zombie z = spawner.SpawnRemote(d.id, (ZombieType)d.type,
                        V(d.p), d.speed, d.hp);
                    NetZombies[d.id] = z;
                    Wanted[d.id] = z.transform.position;
                }
                break;

            case "zsync":
                if (CoopClient.IsClient && d.z != null)
                {
                    for (int i = 0; i + 4 < d.z.Length; i += 5)
                    {
                        int id = Mathf.RoundToInt(d.z[i]);
                        Wanted[id] = new Vector3(d.z[i + 1], d.z[i + 2], d.z[i + 3]);
                        Yaw[id] = d.z[i + 4];
                    }
                }
                break;

            case "zhit":
                // 自己开的枪本地已经结算过，跳过回显，避免双倍伤害
                if (e.from == CoopClient.LocalId) break;
                {
                    Zombie z;
                    if (NetZombies.TryGetValue(d.id, out z) && z != null && !z.IsDead)
                        z.TakeDamage(d.dmg, d.head, V(d.p), true);
                }
                break;

            case "zdead":
                {
                    Zombie z;
                    if (NetZombies.TryGetValue(d.id, out z) && z != null)
                        z.DieFromNetwork();
                    NetZombies.Remove(d.id);
                    Wanted.Remove(d.id);
                    Yaw.Remove(d.id);
                }
                break;

            case "layer":
                if (CoopClient.IsClient)
                {
                    var mgr = Object.FindObjectOfType<ZombieGameManager>();
                    if (mgr != null) mgr.ApplyRemoteLayer(d.layer);
                }
                break;

            case "score":
                if (CoopClient.IsClient)
                {
                    var mgr = Object.FindObjectOfType<ZombieGameManager>();
                    if (mgr != null) mgr.ApplyRemoteScore(d.score, d.kills);
                }
                break;

            case "boss":
                if (CoopClient.IsClient)
                {
                    var mgr = Object.FindObjectOfType<ZombieGameManager>();
                    if (mgr != null) mgr.ApplyRemoteBossStart();
                }
                break;

            case "runover":
                if (CoopClient.IsClient)
                {
                    var mgr = Object.FindObjectOfType<ZombieGameManager>();
                    if (mgr != null) mgr.ApplyRemoteRunOver(d.head);
                }
                break;
        }
    }

    static float[] V(Vector3 p) { return new[] { p.x, p.y, p.z }; }
    static Vector3 V(float[] a)
    {
        return a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : Vector3.zero;
    }
}
