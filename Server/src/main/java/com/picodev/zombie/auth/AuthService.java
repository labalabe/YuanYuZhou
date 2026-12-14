package com.picodev.zombie.auth;

import com.picodev.zombie.auth.AuthDtos.AuthResp;
import com.picodev.zombie.auth.AuthDtos.LoginReq;
import com.picodev.zombie.auth.AuthDtos.PairPollResp;
import com.picodev.zombie.auth.AuthDtos.PairStartResp;
import com.picodev.zombie.auth.AuthDtos.RegisterReq;
import com.picodev.zombie.auth.PlayerDao.PlayerRow;
import com.picodev.zombie.common.ApiException;
import com.picodev.zombie.config.JwtService;
import org.springframework.dao.DuplicateKeyException;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.security.crypto.bcrypt.BCryptPasswordEncoder;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.stereotype.Service;

import java.security.SecureRandom;
import java.util.List;
import java.util.UUID;

@Service
public class AuthService {

    private static final int PAIR_TTL_MINUTES = 5;

    private final PlayerDao playerDao;
    private final JwtService jwtService;
    private final JdbcTemplate jdbc;
    private final PasswordEncoder encoder = new BCryptPasswordEncoder();
    private final SecureRandom random = new SecureRandom();

    public AuthService(PlayerDao playerDao, JwtService jwtService, JdbcTemplate jdbc) {
        this.playerDao = playerDao;
        this.jwtService = jwtService;
        this.jdbc = jdbc;
    }

    public AuthResp register(RegisterReq req) {
        String username = req.username().trim();
        if (playerDao.findByUsername(username).isPresent()) {
            throw ApiException.conflict("用户名已被占用");
        }
        long id;
        try {
            id = playerDao.insert(username, encoder.encode(req.password()));
        } catch (DuplicateKeyException e) {
            throw ApiException.conflict("用户名已被占用");
        }
        return new AuthResp(jwtService.issue(id), id, username);
    }

    public AuthResp login(LoginReq req) {
        PlayerRow row = playerDao.findByUsername(req.username().trim())
                .orElseThrow(() -> ApiException.unauthorized("用户名或密码错误"));
        if (!encoder.matches(req.password(), row.passHash())) {
            throw ApiException.unauthorized("用户名或密码错误");
        }
        return new AuthResp(jwtService.issue(row.id()), row.id(), row.username());
    }

    /**
     * 头显端调用。返回 6 位码供用户抄到网页端输入，deviceToken 由头显保存用于轮询。
     */
    public PairStartResp requestPair() {
        String deviceToken = UUID.randomUUID().toString().replace("-", "");
        String code = generateUniqueCode();
        jdbc.update("""
                INSERT INTO pair_codes (code, device_token, expires_at)
                VALUES (?, ?, DATE_ADD(NOW(), INTERVAL ? MINUTE))
                """, code, deviceToken, PAIR_TTL_MINUTES);
        return new PairStartResp(code, deviceToken, PAIR_TTL_MINUTES * 60);
    }

    /**
     * 网页端（已登录）输码，把配对码绑定到当前玩家。
     */
    public void bindPair(String code, long playerId) {
        int updated = jdbc.update("""
                UPDATE pair_codes
                   SET player_id = ?, status = 'BOUND'
                 WHERE code = ? AND status = 'PENDING' AND expires_at > NOW()
                """, playerId, code);
        if (updated == 0) {
            throw ApiException.badRequest("配对码无效或已过期");
        }
    }

    /**
     * 头显轮询。未绑定返回 paired=false；已绑定返回 JWT。
     */
    public PairPollResp pollPair(String code, String deviceToken) {
        List<long[]> rows = jdbc.query("""
                SELECT player_id, status FROM pair_codes
                 WHERE code = ? AND device_token = ? AND expires_at > NOW()
                """, (rs, i) -> new long[]{
                        rs.getLong("player_id"),
                        "BOUND".equals(rs.getString("status")) ? 1L : 0L
                }, code, deviceToken);

        if (rows.isEmpty()) {
            throw ApiException.badRequest("配对码无效或已过期");
        }
        long[] row = rows.get(0);
        if (row[1] == 0L) {
            return new PairPollResp(false, null, null, null);
        }
        long playerId = row[0];
        String username = playerDao.findById(playerId)
                .map(PlayerRow::username)
                .orElseThrow(() -> ApiException.notFound("玩家不存在"));
        return new PairPollResp(true, jwtService.issue(playerId), playerId, username);
    }

    private String generateUniqueCode() {
        for (int i = 0; i < 12; i++) {
            String code = String.format("%06d", random.nextInt(1_000_000));
            Boolean taken = jdbc.queryForObject(
                    "SELECT EXISTS(SELECT 1 FROM pair_codes WHERE code = ?)", Boolean.class, code);
            if (!Boolean.TRUE.equals(taken)) {
                return code;
            }
        }
        throw new ApiException(500, "配对码生成失败，请重试");
    }
}
