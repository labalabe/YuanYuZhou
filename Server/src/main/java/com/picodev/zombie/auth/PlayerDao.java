package com.picodev.zombie.auth;

import org.springframework.dao.DuplicateKeyException;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.jdbc.support.GeneratedKeyHolder;
import org.springframework.jdbc.support.KeyHolder;
import org.springframework.stereotype.Repository;

import java.sql.PreparedStatement;
import java.sql.Statement;
import java.util.List;
import java.util.Optional;

@Repository
public class PlayerDao {

    public record PlayerRow(long id, String username, String passHash) {
    }

    private final JdbcTemplate jdbc;

    public PlayerDao(JdbcTemplate jdbc) {
        this.jdbc = jdbc;
    }

    public Optional<PlayerRow> findByUsername(String username) {
        List<PlayerRow> rows = jdbc.query(
                "SELECT id, username, pass_hash FROM players WHERE username = ?",
                (rs, i) -> new PlayerRow(rs.getLong("id"), rs.getString("username"), rs.getString("pass_hash")),
                username);
        return rows.stream().findFirst();
    }

    public Optional<PlayerRow> findById(long id) {
        List<PlayerRow> rows = jdbc.query(
                "SELECT id, username, pass_hash FROM players WHERE id = ?",
                (rs, i) -> new PlayerRow(rs.getLong("id"), rs.getString("username"), rs.getString("pass_hash")),
                id);
        return rows.stream().findFirst();
    }

    /**
     * @return 新玩家 id；用户名已存在时抛 DuplicateKeyException
     */
    public long insert(String username, String passHash) {
        KeyHolder keyHolder = new GeneratedKeyHolder();
        jdbc.update(conn -> {
            PreparedStatement ps = conn.prepareStatement(
                    "INSERT INTO players (username, pass_hash) VALUES (?, ?)",
                    Statement.RETURN_GENERATED_KEYS);
            ps.setString(1, username);
            ps.setString(2, passHash);
            return ps;
        }, keyHolder);
        Number key = keyHolder.getKey();
        if (key == null) {
            throw new DuplicateKeyException("插入玩家失败");
        }
        return key.longValue();
    }
}
