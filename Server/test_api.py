#!/usr/bin/env python3
"""尸潮森林 VR 后端冒烟测试。零依赖，仅用标准库。

用法：
    python test_api.py                       # 默认 http://127.0.0.1:8080
    python test_api.py http://192.168.1.10:8080
"""
import json
import random
import string
import sys
import urllib.error
import urllib.request

BASE = sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:8080"

# 绕过系统代理（WorkBuddy 注入的 http_proxy 会让 127.0.0.1 请求走向外部代理）
_opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))

passed = 0
failed = 0


def call(method, path, body=None, token=None):
    data = json.dumps(body).encode("utf-8") if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method)
    req.add_header("Content-Type", "application/json")
    if token:
        req.add_header("Authorization", "Bearer " + token)
    try:
        with _opener.open(req, timeout=10) as resp:
            raw = resp.read().decode("utf-8")
            return resp.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read().decode("utf-8")
        try:
            return e.code, json.loads(raw) if raw else None
        except json.JSONDecodeError:
            return e.code, raw
    except urllib.error.URLError as e:
        print(f"\n[致命] 无法连接 {BASE} —— {e.reason}")
        print("请确认后端已启动（双击 run.bat）")
        sys.exit(2)


def step(name, ok, detail=""):
    global passed, failed
    if ok:
        passed += 1
        print(f"  [PASS] {name}" + (f"  {detail}" if detail else ""))
    else:
        failed += 1
        print(f"  [FAIL] {name}  {detail}")
    return ok


def main():
    print(f"\n目标: {BASE}\n")

    suffix = "".join(random.choices(string.digits, k=6))
    username = f"tester_{suffix}"
    password = "Test@2026"

    print("1. 注册")
    st, body = call("POST", "/api/auth/register", {"username": username, "password": password})
    if not step("POST /api/auth/register", st == 200 and body and "token" in body, f"status={st}"):
        print(f"  响应: {body}")
        return
    token = body["token"]
    player_id = body["playerId"]
    print(f"  playerId={player_id}")

    print("\n2. 重复注册应被拒绝")
    st, body = call("POST", "/api/auth/register", {"username": username, "password": password})
    step("重复用户名返回 409", st == 409, f"status={st}")

    print("\n3. 登录")
    st, body = call("POST", "/api/auth/login", {"username": username, "password": password})
    step("POST /api/auth/login", st == 200 and "token" in body, f"status={st}")

    print("\n4. 错误密码应被拒绝")
    st, _ = call("POST", "/api/auth/login", {"username": username, "password": "wrongpass"})
    step("错误密码返回 401", st == 401, f"status={st}")

    print("\n5. 无 token 访问受保护接口")
    st, _ = call("POST", "/api/runs/start")
    step("无凭证返回 401", st == 401, f"status={st}")

    print("\n6. 开局（服务端签发 seed）")
    st, body = call("POST", "/api/runs/start", token=token)
    if not step("POST /api/runs/start", st == 200 and "seed" in body, f"status={st}"):
        print(f"  响应: {body}")
        return
    run_id = body["runId"]
    seed = body["seed"]
    layers = body["layers"]
    print(f"  runId={run_id}  seed={seed}  层数={len(layers)}")
    for lc in layers:
        print(f"    第{lc['layer']}层: {lc['zombieCount']}只  速度{lc['speed']}  血量{lc['zombieHp']}  Boss{lc['bossHp']}")

    print("\n7. 结算（score 由服务端重算）")
    st, body = call("POST", "/api/runs/finish", {
        "runId": run_id,
        "depth": 2,
        "kills": 20,
        "durationS": 120,
        "remainingHp": 40,
        "perkIds": ["pierce", "vampire"],
        "weaponPath": "both",
    }, token=token)
    if not step("POST /api/runs/finish", st == 200 and "score" in body, f"status={st}"):
        print(f"  响应: {body}")
        return
    expected = 20 * 100 + 2 * 500 + 40 * 10 + (600 - 120) * 2
    step(f"服务端算分 == {expected}", body["score"] == expected, f"实际={body['score']}")
    print(f"  bestScore={body['bestScore']}  totalRuns={body['totalRuns']}  解锁={body['newUnlocks']}")

    print("\n8. 重复结算应被拒绝")
    st, _ = call("POST", "/api/runs/finish", {
        "runId": run_id, "depth": 2, "kills": 20,
        "durationS": 120, "remainingHp": 40,
    }, token=token)
    step("重复结算返回 409", st == 409, f"status={st}")

    print("\n9. 排行榜（公开）")
    st, body = call("GET", "/api/leaderboard?top=5")
    ok = step("GET /api/leaderboard", st == 200 and isinstance(body, list), f"status={st}")
    if ok and body:
        first = body[0]
        step("排行榜条目含 rank / camelCase 字段",
             "rank" in first and "bestScore" in first and "username" in first,
             f"keys={sorted(first.keys())}")
        ranks = [r.get("rank") for r in body]
        step("rank 从 1 连续递增", ranks == list(range(1, len(body) + 1)), f"ranks={ranks}")
        scores = [r.get("bestScore") for r in body]
        step("bestScore 降序", scores == sorted(scores, reverse=True), f"scores={scores}")
    if isinstance(body, list):
        for i, row in enumerate(body[:3], 1):
            print(f"  #{row.get('rank')} {row.get('username')}  {row.get('bestScore')}分  {row.get('totalRuns')}局")

    print("\n10. 个人统计")
    st, body = call("GET", "/api/player/me/stats", token=token)
    step("GET /api/player/me/stats", st == 200 and "bestScore" in body, f"status={st}")
    if st == 200:
        print(f"  最高分={body['bestScore']}  总局数={body['totalRuns']}  总击杀={body['totalKills']}"
              f"  排名={body.get('rank')}/{body.get('totalPlayers')}")
        step("stats 含我的排名 rank 与 totalPlayers",
             body.get("rank", 0) >= 1 and body.get("totalPlayers", 0) >= 1,
             f"rank={body.get('rank')} totalPlayers={body.get('totalPlayers')}")

    print("\n11. 我的排名（需登录）")
    st, body = call("GET", "/api/leaderboard/me", token=token)
    step("GET /api/leaderboard/me", st == 200 and body.get("rank", 0) >= 1, f"status={st} body={body}")
    st, _ = call("GET", "/api/leaderboard/me")
    step("我的排名无凭证返回 401", st == 401, f"status={st}")

    print("\n12. 健康检查（公开）")
    st, body = call("GET", "/api/health")
    step("GET /api/health", st == 200 and body.get("status") == "ok", f"status={st}")

    print("\n13. 设备免密登录")
    device_id = "test-device-" + "".join(random.choices(string.ascii_lowercase + string.digits, k=16))
    st, body = call("POST", "/api/auth/device-login", {"deviceId": device_id})
    ok = step("首次设备登录自动建号", st == 200 and body.get("token") and body.get("username"),
              f"status={st} body={body}")
    if ok:
        dev_token = body["token"]
        dev_player = body["playerId"]
        dev_name = body["username"]
        print(f"  设备账号={dev_name}  playerId={dev_player}")
        step("设备账号名格式 玩家_XXXX", dev_name.startswith("玩家_") and len(dev_name) == 7, dev_name)

        st, body = call("POST", "/api/auth/device-login", {"deviceId": device_id})
        step("同一设备再次登录返回同一账号",
             st == 200 and body.get("playerId") == dev_player and body.get("username") == dev_name,
             f"status={st} body={body}")

        st, body = call("POST", "/api/auth/device-login", {"deviceId": device_id + "-other"})
        step("不同设备登录创建不同账号",
             st == 200 and body.get("playerId") != dev_player, f"status={st}")

        st, body = call("POST", "/api/auth/device-login", {"deviceId": "short"})
        step("非法 deviceId 返回 400", st == 400, f"status={st}")

        # 设备号拿到的 JWT 可以正常开局/结算/上榜
        st, body = call("POST", "/api/runs/start", token=dev_token)
        ok_start = step("设备账号可开局", st == 200 and "runId" in body, f"status={st}")
        if ok_start:
            step("start 返回五层配置", len(body.get("layers", [])) == 5,
                 f"layers={len(body.get('layers', []))}")
            run_id2 = body["runId"]
            st, body = call("POST", "/api/runs/finish", {
                "runId": run_id2, "depth": 5, "kills": 30,
                "durationS": 200, "remainingHp": 50,
                "perkIds": ["Pierce"], "weaponPath": "both",
            }, token=dev_token)
            ok_fin = step("设备账号可结算（depth=5）",
                          st == 200 and body.get("rank", 0) >= 1, f"status={st} body={body}")
            if ok_fin:
                expected2 = 30 * 100 + 5 * 500 + 50 * 10 + (600 - 200) * 2
                step(f"五层结算服务端算分 == {expected2}", body["score"] == expected2,
                     f"实际={body['score']}")
                step("finish 返回 rank / totalPlayers",
                     body.get("rank", 0) >= 1 and body.get("totalPlayers", 0) >= 1,
                     f"rank={body.get('rank')} totalPlayers={body.get('totalPlayers')}")

    print("\n14. 配对码流程")
    st, body = call("POST", "/api/auth/pair/request")
    ok = step("头显申请配对码", st == 200 and "code" in body, f"status={st}")
    if ok:
        code = body["code"]
        device_token = body["deviceToken"]
        print(f"  配对码={code}（5 分钟内有效）")

        st, body = call("GET", f"/api/auth/pair/poll?code={code}&deviceToken={device_token}")
        step("轮询：绑定前 paired=false", st == 200 and body.get("paired") is False, f"status={st}")

        st, _ = call("POST", "/api/pair/bind", {"code": code}, token=token)
        step("网页端输码绑定", st == 200, f"status={st}")

        st, body = call("GET", f"/api/auth/pair/poll?code={code}&deviceToken={device_token}")
        step("轮询：绑定后拿到 token",
             st == 200 and body.get("paired") is True and body.get("token"),
             f"status={st}")

        st, _ = call("POST", "/api/pair/bind", {"code": code}, token=token)
        step("重复绑定返回 400", st == 400, f"status={st}")

    print("\n" + "=" * 46)
    print(f"  通过 {passed} 项，失败 {failed} 项")
    print("=" * 46 + "\n")
    sys.exit(0 if failed == 0 else 1)


if __name__ == "__main__":
    main()
