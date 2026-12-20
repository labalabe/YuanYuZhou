package com.picodev.zombie.coop;

import org.springframework.web.socket.WebSocketSession;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;

/**
 * 一个合作房间：最多 4 人，创建者是主机（僵尸生成/波次推进的权威）。
 * 成员的最新状态会缓存在服务端，中途加入的人能立刻看到场上其他玩家。
 */
public class CoopRoom {

    public static final int MAX_PLAYERS = 4;

    public final String code;
    private final Map<Long, WebSocketSession> members = new ConcurrentHashMap<>();
    private final Map<Long, Map<String, Object>> lastStates = new ConcurrentHashMap<>();
    private volatile long hostId;
    private volatile int layer = 1;

    public CoopRoom(String code, long hostId) {
        this.code = code;
        this.hostId = hostId;
    }

    public Map<Long, WebSocketSession> members() {
        return members;
    }

    public boolean isFull() {
        return members.size() >= MAX_PLAYERS;
    }

    public boolean isEmpty() {
        return members.isEmpty();
    }

    public long hostId() {
        return hostId;
    }

    public int layer() {
        return layer;
    }

    public void setLayer(int layer) {
        this.layer = layer;
    }

    public void add(long playerId, WebSocketSession session) {
        members.put(playerId, session);
        if (members.size() == 1 || hostId == 0) hostId = playerId;
    }

    /** 移除成员；主机离开时把主机转移给剩余成员中的第一个。 */
    public Long remove(long playerId) {
        members.remove(playerId);
        lastStates.remove(playerId);
        if (hostId == playerId) {
            hostId = members.keySet().stream().findFirst().orElse(0L);
            return hostId;
        }
        return null;
    }

    public boolean contains(long playerId) {
        return members.containsKey(playerId);
    }

    public void saveState(long playerId, Map<String, Object> state) {
        lastStates.put(playerId, state);
    }

    public List<Map<String, Object>> peerStates(long excludeId) {
        List<Map<String, Object>> list = new ArrayList<>();
        lastStates.forEach((id, state) -> {
            if (id == excludeId) return;
            Map<String, Object> copy = new java.util.HashMap<>(state);
            copy.put("id", id);
            list.add(copy);
        });
        return list;
    }

    public List<Map<String, Object>> memberList() {
        List<Map<String, Object>> list = new ArrayList<>();
        members.keySet().forEach(id -> {
            Map<String, Object> m = new java.util.HashMap<>();
            m.put("id", id);
            m.put("host", id == hostId);
            Map<String, Object> st = lastStates.get(id);
            if (st != null) {
                if (st.get("name") != null) m.put("name", st.get("name"));
                if (st.get("kills") != null) m.put("kills", st.get("kills"));
                if (st.get("hp") != null) m.put("hp", st.get("hp"));
            }
            list.add(m);
        });
        return list;
    }
}
