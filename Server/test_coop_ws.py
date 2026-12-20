"""实时合作联机房间服务冒烟测试（需后端已在 8080 运行）。"""
import json
import time
import urllib.request

import websocket

BASE = "http://127.0.0.1:8080"


def login(device_id):
    data = json.dumps({"deviceId": device_id}).encode()
    req = urllib.request.Request(BASE + "/api/auth/device-login", data=data,
                                 headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=5) as r:
        return json.load(r)["token"]


def recv(ws, expected, timeout=4):
    end = time.time() + timeout
    while time.time() < end:
        raw = ws.recv()
        if not raw:
            continue
        try:
            msg = json.loads(raw)
        except Exception:
            print("NON-JSON:", repr(raw))
            continue
        if msg.get("t") == expected:
            return msg
    raise AssertionError("no " + expected)


t1 = login("coop_smoke_1")
t2 = login("coop_smoke_2")
w1 = websocket.create_connection("ws://127.0.0.1:8080/ws/coop?token=" + t1, timeout=5)
w2 = websocket.create_connection("ws://127.0.0.1:8080/ws/coop?token=" + t2, timeout=5)
print("welcome1:", recv(w1, "welcome"))
print("welcome2:", recv(w2, "welcome"))

w1.send(json.dumps({"t": "quick"}))
a = recv(w1, "welcome")
print("room1:", a["room"], "host:", a["host"])
code = a["room"]
w2.send(json.dumps({"t": "join", "room": code}))
b = recv(w2, "welcome")
print("room2:", b["room"], "host:", b["host"])

# 双方都收到房间成员变化（跳过自己建房时那条旧 room 广播）
r1 = recv(w1, "room")
while len(r1["members"]) < 2:
    r1 = recv(w1, "room")
r2 = recv(w2, "room")
while len(r2["members"]) < 2:
    r2 = recv(w2, "room")
assert len(r1["members"]) == 2 and len(r2["members"]) == 2, (r1, r2)
assert r1["host"] == a["id"] and a["host"] is True and b["host"] is False

# 位姿广播
w1.send(json.dumps({"t": "state", "p": {"p": [1, 2, 3], "l": [0, 1, 0], "r": [2, 1, 0], "n": "P1"}}))
peer = recv(w2, "peer")
assert peer["p"]["p"] == [1, 2, 3], peer
print("peer state OK")

# 主机事件可达；非主机事件被拒
w1.send(json.dumps({"t": "ev", "k": "layer", "d": {"layer": 3, "count": 12}}))
ev = recv(w2, "ev")
assert ev["d"]["layer"] == 3, ev
w2.send(json.dumps({"t": "ev", "k": "layer", "d": {"layer": 99}}))
try:
    bogus = recv(w2, "ev", timeout=1)
    raise AssertionError("non-host event leaked: " + str(bogus))
except websocket.WebSocketTimeoutException:
    pass
print("host authority OK")

with urllib.request.urlopen(BASE + "/api/rooms", timeout=5) as r:
    rooms = json.load(r)
print("rooms:", rooms)
assert any(x["code"] == code for x in rooms), rooms

w1.close()
w2.close()
time.sleep(0.5)
with urllib.request.urlopen(BASE + "/api/rooms", timeout=5) as r:
    rooms = json.load(r)
assert not any(x["code"] == code for x in rooms), rooms
print("ALL OK")
