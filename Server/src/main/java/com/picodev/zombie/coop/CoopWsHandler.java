package com.picodev.zombie.coop;

import com.fasterxml.jackson.core.type.TypeReference;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.picodev.zombie.auth.PlayerDao;
import com.picodev.zombie.config.JwtService;
import org.springframework.stereotype.Component;
import org.springframework.web.socket.CloseStatus;
import org.springframework.web.socket.TextMessage;
import org.springframework.web.socket.WebSocketSession;
import org.springframework.web.socket.handler.TextWebSocketHandler;

import java.io.IOException;
import java.net.URI;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ThreadLocalRandom;

/**
 * 实时合作联机中继：/ws/coop?token=<JWT>
 *
 * 客户端消息（text JSON）：
 *   {"t":"quick"}                       自动加入人数最少的房间，没有则创建
 *   {"t":"create"} / {"t":"join","room":"1234"}
 *   {"t":"leave"}
 *   {"t":"state","p":{...}}             位姿/血量/击杀等状态，转发给房内其他人
 *   {"t":"ev","k":"zspawn","d":{...}}   游戏事件（生成僵尸/命中/击杀/进层），转发
 *   {"t":"ping"}
 *
 * 服务端消息：
 *   {"t":"welcome","id":1,"name":"...","room":"1234","host":true,"peers":[...]}
 *   {"t":"room","code":"1234","host":1,"members":[...],"layer":1}
 *   {"t":"peer","from":1,"p":{...}}
 *   {"t":"ev","from":1,"k":"...","d":{...}}
 *   {"t":"bye","from":1}
 *   {"t":"error","msg":"..."}
 *   {"t":"pong"}
 */
@Component
public class CoopWsHandler extends TextWebSocketHandler {

    private static final ObjectMapper JSON = new ObjectMapper();
    private static final TypeReference<Map<String, Object>> MAP_TYPE = new TypeReference<>() {};
    private static final CloseStatus BAD_TOKEN = new CloseStatus(1008, "invalid token");

    private final ConcurrentHashMap<String, CoopRoom> rooms = new ConcurrentHashMap<>();
    private final JwtService jwt;
    private final PlayerDao players;

    public CoopWsHandler(JwtService jwt, PlayerDao players) {
        this.jwt = jwt;
        this.players = players;
    }

    public List<Map<String, Object>> roomList() {
        List<Map<String, Object>> list = new ArrayList<>();
        rooms.values().forEach(r -> {
            if (r.isEmpty() || r.isFull()) return;
            Map<String, Object> m = new HashMap<>();
            m.put("code", r.code);
            m.put("count", r.members().size());
            m.put("layer", r.layer());
            list.add(m);
        });
        return list;
    }

    @Override
    public void afterConnectionEstablished(WebSocketSession session) {
        String token = queryParam(session.getUri(), "token");
        long playerId;
        try {
            playerId = jwt.parsePlayerId(token);
        } catch (Exception e) {
            try { session.close(BAD_TOKEN); } catch (IOException ignored) {}
            return;
        }
        String name = players.findById(playerId)
                .map(PlayerDao.PlayerRow::username).orElse("玩家_" + playerId);
        session.getAttributes().put("pid", playerId);
        session.getAttributes().put("name", name);
        session.getAttributes().put("room", "");
        send(session, map("t", "welcome", "id", playerId, "name", name, "room", null, "host", false));
    }

    @Override
    protected void handleTextMessage(WebSocketSession session, TextMessage message) {
        Long pid = (Long) session.getAttributes().get("pid");
        if (pid == null) return;
        try {
            Map<String, Object> msg = JSON.readValue(message.getPayload(), MAP_TYPE);
            String t = str(msg.get("t"));
            switch (t) {
                case "ping" -> send(session, map("t", "pong"));
                case "quick" -> joinRoom(session, pid, null);
                case "join" -> joinRoom(session, pid, str(msg.get("room")));
                case "create" -> {
                    // joinRoom 的 wanted 分支只处理「加入已存在的房间」，直接传 newCode()
                    // 会因该房间尚未登记而命中「房间不存在或已满」报错。先把新房间登记进
                    // rooms，再走 joinRoom 正常入房 + welcome 广播流程。
                    CoopRoom created = new CoopRoom(newCode(), pid);
                    rooms.put(created.code, created);
                    joinRoom(session, pid, created.code);
                }
                case "leave" -> leaveRoom(session, pid);
                case "state" -> {
                    CoopRoom room = currentRoom(session);
                    if (room == null || !room.contains(pid)) return;
                    Object p = msg.get("p");
                    if (p instanceof Map<?, ?> raw) {
                        @SuppressWarnings("unchecked") Map<String, Object> state = (Map<String, Object>) raw;
                        state.putIfAbsent("name", session.getAttributes().get("name"));
                        room.saveState(pid, state);
                    }
                    relay(room, pid, map("t", "peer", "from", pid, "p", p));
                }
                case "ev" -> {
                    CoopRoom room = currentRoom(session);
                    if (room == null || !room.contains(pid)) return;
                    String k = str(msg.get("k"));
                    if (k.isEmpty()) return;
                    // 关键事件只接受主机，避免客户端伪造波次/僵尸
                    if (isAuthoritative(k) && room.hostId() != pid) return;
                    if ("layer".equals(k) && msg.get("d") instanceof Map<?, ?> d) {
                        Object layer = ((Map<?, ?>) d).get("layer");
                        if (layer instanceof Number n) room.setLayer(n.intValue());
                    }
                    relay(room, pid, map("t", "ev", "from", pid, "k", k, "d", msg.get("d")));
                }
                default -> send(session, map("t", "error", "msg", "unknown message: " + t));
            }
        } catch (Exception e) {
            send(session, map("t", "error", "msg", "bad message"));
        }
    }

    private static boolean isAuthoritative(String k) {
        return "zspawn".equals(k) || "layer".equals(k) || "wave".equals(k) || "zdead".equals(k);
    }

    @Override
    public void afterConnectionClosed(WebSocketSession session, CloseStatus status) {
        Long pid = (Long) session.getAttributes().get("pid");
        if (pid != null) leaveRoom(session, pid);
    }

    @Override
    public void handleTransportError(WebSocketSession session, Throwable exception) {
        Long pid = (Long) session.getAttributes().get("pid");
        if (pid != null) leaveRoom(session, pid);
    }

    // ---------- 房间管理 ----------

    private void joinRoom(WebSocketSession session, long pid, String wanted) {
        CoopRoom room;
        if (wanted != null && !wanted.isEmpty()) {
            room = rooms.get(wanted);
            if (room == null || room.isFull()) {
                send(session, map("t", "error", "msg", "房间不存在或已满: " + wanted));
                return;
            }
        } else {
            room = rooms.values().stream()
                    .filter(r -> !r.isFull() && !r.isEmpty())
                    .min((a, b) -> Integer.compare(a.members().size(), b.members().size()))
                    .orElseGet(() -> {
                        CoopRoom created = new CoopRoom(newCode(), pid);
                        rooms.put(created.code, created);
                        return created;
                    });
        }

        leaveRoom(session, pid);
        room.add(pid, session);
        session.getAttributes().put("room", room.code);

        Map<String, Object> peers = new HashMap<>();
        peers.put("t", "welcome");
        peers.put("id", pid);
        peers.put("name", session.getAttributes().get("name"));
        peers.put("room", room.code);
        peers.put("host", room.hostId() == pid);
        peers.put("peers", room.peerStates(pid));
        send(session, peers);
        broadcastRoom(room);
    }

    private void leaveRoom(WebSocketSession session, long pid) {
        CoopRoom room = currentRoom(session);
        if (room == null) return;
        room.remove(pid);
        session.getAttributes().put("room", "");
        relay(room, 0L, map("t", "bye", "from", pid));
        if (room.isEmpty()) rooms.remove(room.code, room);
        else broadcastRoom(room);
    }

    private CoopRoom currentRoom(WebSocketSession session) {
        Object code = session.getAttributes().get("room");
        return code == null || code.toString().isEmpty() ? null : rooms.get(code.toString());
    }

    private void broadcastRoom(CoopRoom room) {
        Map<String, Object> m = map("t", "room", "code", room.code,
                "host", room.hostId(), "members", room.memberList(), "layer", room.layer());
        room.members().values().forEach(s -> send(s, m));
        if (room.isEmpty()) rooms.remove(room.code, room);
    }

    private void relay(CoopRoom room, long from, Map<String, Object> msg) {
        room.members().forEach((id, s) -> {
            if (id != from) send(s, msg);
        });
    }

    private String newCode() {
        for (int i = 0; i < 100; i++) {
            String code = String.format("%04d", ThreadLocalRandom.current().nextInt(1000, 10000));
            if (!rooms.containsKey(code)) return code;
        }
        return String.valueOf(System.nanoTime()).substring(6, 10);
    }

    // ---------- 工具 ----------

    private static String queryParam(URI uri, String key) {
        if (uri == null) return null;
        String q = uri.getQuery();
        if (q == null) return null;
        for (String part : q.split("&")) {
            String[] kv = part.split("=", 2);
            if (kv.length == 2 && kv[0].equals(key)) return java.net.URLDecoder.decode(kv[1], java.nio.charset.StandardCharsets.UTF_8);
        }
        return null;
    }

    private static String str(Object o) {
        return o == null ? "" : o.toString();
    }

    private static Map<String, Object> map(Object... kv) {
        Map<String, Object> m = new HashMap<>();
        for (int i = 0; i + 1 < kv.length; i += 2) m.put((String) kv[i], kv[i + 1]);
        return m;
    }

    private static void send(WebSocketSession session, Map<String, Object> msg) {
        if (session == null || !session.isOpen()) return;
        try {
            synchronized (session) {
                session.sendMessage(new TextMessage(JSON.writeValueAsBytes(msg)));
            }
        } catch (IOException ignored) {
            // 客户端断线会在 afterConnectionClosed 中清理
        }
    }
}
