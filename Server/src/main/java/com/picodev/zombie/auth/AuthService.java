package com.picodev.zombie.auth;

import com.picodev.zombie.auth.AuthDtos.AuthResp;
import com.picodev.zombie.auth.AuthDtos.DeviceLoginReq;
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
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;

import java.security.SecureRandom;
import java.util.List;
import java.util.UUID;

@Service
public class AuthService {

    private static final int PAIR_TTL_MINUTES = 5;

    private final PlayerDao playerDao;
    private final JwtService jwtService;
    private final JdbcTemplate jdbc;
    private final TransactionTemplate txTemplate;
    private final PasswordEncoder encoder = new BCryptPasswordEncoder();
    private final SecureRandom random = new SecureRandom();

    public AuthService(PlayerDao playerDao, JwtService jwtService, JdbcTemplate jdbc,
                       PlatformTransactionManager txManager) {
        this.playerDao = playerDao;
        this.jwtService = jwtService;
        this.jdbc = jdbc;
        this.txTemplate = new TransactionTemplate(txManager);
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
     * 头显设备免密登录：同一个 deviceId 永远对应同一个玩家。
     * 首次出现时在一个事务里建玩家（随机不可知密码）并登记设备绑定；
     * 并发首登撞唯一键时回滚后重查已绑定账号。
     */
    public AuthResp deviceLogin(DeviceLoginReq req) {
        String deviceId = req.deviceId().trim();
        Long existing = findDevicePlayer(deviceId);
        if (existing != null) {
            return deviceSession(existing);
        }
        try {
            Long playerId = txTemplate.execute(status -> {
                Long again = findDevicePlayer(deviceId);
                if (again != null) {
                    return again;
                }
                String username = generateDeviceUsername();
                // 设备号不走密码登录，写一段随机 UUID 的 bcrypt 占位
                long id = playerDao.insert(username, encoder.encode(UUID.randomUUID().toString()));
                jdbc.update("INSERT INTO device_accounts (device_id, player_id) VALUES (?, ?)",
                        deviceId, id);
                return id;
            });
            if (playerId == null) {
                throw new ApiException(500, "设备登录失败，请重试");
            }
            return deviceSession(playerId);
        } catch (DuplicateKeyException e) {
            // 同一设备并发首登：另一个请求已经建好，直接取它
            Long playerId = findDevicePlayer(deviceId);
            if (playerId == null) {
                throw e;
            }
            return deviceSession(playerId);
        }
    }

    private Long findDevicePlayer(String deviceId) {
        List<Long> ids = jdbc.query(
                "SELECT player_id FROM device_accounts WHERE device_id = ?",
                (rs, i) -> rs.getLong(1), deviceId);
        return ids.isEmpty() ? null : ids.get(0);
    }

    private AuthResp deviceSession(long playerId) {
        jdbc.update("UPDATE device_accounts SET last_login_at = NOW() WHERE player_id = ?", playerId);
        PlayerRow row = playerDao.findById(playerId)
                .orElseThrow(() -> ApiException.notFound("玩家不存在"));
        return new AuthResp(jwtService.issue(row.id()), row.id(), row.username());
    }

    private String generateDeviceUsername() {
        for (int i = 0; i < 12; i++) {
            String name = String.format("玩家_%04X", random.nextInt(0x10000));
            Boolean taken = jdbc.queryForObject(
                    "SELECT EXISTS(SELECT 1 FROM players WHERE username = ?)", Boolean.class, name);
            if (!Boolean.TRUE.equals(taken)) {
                return name;
            }
        }
        throw new ApiException(500, "账号生成失败，请重试");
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
