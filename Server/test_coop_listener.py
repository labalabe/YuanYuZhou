"""加入指定房间并打印收到的联机事件，用于验证 Unity 主机广播。"""
import json
import sys
import time
import urllib.request

import websocket

BASE = "http://127.0.0.1:8080"
room = sys.argv[1] if len(sys.argv) > 1 else ""
seconds = float(sys.argv[2]) if len(sys.argv) > 2 else 20.0

data = json.dumps({"deviceId": "coop_listener_" + str(int(time.time()))}).encode()
req = urllib.request.Request(BASE + "/api/auth/device-login", data=data,
                             headers={"Content-Type": "application/json"})
with urllib.request.urlopen(req, timeout=5) as r:
    token = json.load(r)["token"]

ws = websocket.create_connection("ws://127.0.0.1:8080/ws/coop?token=" + token, timeout=5)
ws.send(json.dumps({"t": "join", "room": room}) if room else json.dumps({"t": "quick"}))
end = time.time() + seconds
counts = {}
while time.time() < end:
    try:
        msg = json.loads(ws.recv())
    except websocket.WebSocketTimeoutException:
        continue
    t = msg.get("t")
    if t == "welcome" and msg.get("room"):
        print("JOINED", msg["room"], "host=", msg["host"], flush=True)
    elif t == "ev":
        k = msg.get("k")
        counts[k] = counts.get(k, 0) + 1
        if k in ("zspawn", "layer", "score", "runover", "zdead"):
            print("EV", k, json.dumps(msg.get("d"), ensure_ascii=False)[:200], flush=True)
    elif t == "peer":
        counts["peer"] = counts.get("peer", 0) + 1
ws.close()
print("SUMMARY", json.dumps(counts, ensure_ascii=False), flush=True)
