"""隐藏关卡血量门槛的联机链路冒烟测试（需后端已在 8080 运行）。

验证：
1) Unity 客户端发的嵌套 state（含 hp 百分比）能被服务端保存并转发成 peer；
2) /api/rooms 的成员列表带上 hp，新成员 welcome.peers 也能拿到队友血量；
3) 主机的 boss 事件能中继给队友。
"""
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


t1 = login("boss_gate_1")
t2 = login("boss_gate_2")
w1 = websocket.create_connection("ws://127.0.0.1:8080/ws/coop?token=" + t1, timeout=5)
w2 = websocket.create_connection("ws://127.0.0.1:8080/ws/coop?token=" + t2, timeout=5)
recv(w1, "welcome")
recv(w2, "welcome")

w1.send(json.dumps({"t": "quick"}))
a = recv(w1, "welcome")
code = a["room"]
w2.send(json.dumps({"t": "join", "room": code}))
b = recv(w2, "welcome")
assert a["host"] is True and b["host"] is False

# Unity CoopClient.SendState 的格式：{"t":"state","p":<State 对象>}
state = {"t": "state", "from": 0, "n": "P1", "hp": 87, "k": 3, "w": "dual",
         "p": [1, 2, 3], "l": [0, 1, 0], "r": [2, 1, 0]}
w1.send(json.dumps({"t": "state", "p": state}))
peer = recv(w2, "peer")
assert peer["p"]["hp"] == 87 and peer["p"]["p"] == [1, 2, 3], peer
assert peer["from"] == a["id"], peer
print("peer hp OK:", peer["p"]["hp"])

# 第三名玩家加入：welcome.peers / room 广播应带主机已缓存的 hp=87
t3 = login("boss_gate_3")
w3 = websocket.create_connection("ws://127.0.0.1:8080/ws/coop?token=" + t3, timeout=5)
recv(w3, "welcome")
w3.send(json.dumps({"t": "join", "room": code}))
c = recv(w3, "welcome")
assert any(p.get("hp") == 87 for p in c.get("peers", [])), c
print("welcome peer hp OK:", c["peers"])
room = recv(w1, "room")
while len(room["members"]) < 3:
    room = recv(w1, "room")
assert any(m.get("hp") == 87 for m in room["members"]), room
print("room member hp OK:", room["members"])

# 主机广播 boss 事件，队友能收到
w1.send(json.dumps({"t": "ev", "k": "boss", "d": {"head": True}}))
ev = recv(w2, "ev")
assert ev["k"] == "boss" and ev["d"]["head"] is True, ev
print("boss event relay OK")

w1.close()
w2.close()
w3.close()
time.sleep(0.5)
print("ALL OK")
