-- ============================================================
-- 尸潮森林 VR · 数据库初始化脚本
-- 目标：MySQL 9.x  /  utf8mb4
-- 用法：mysql -uroot -p < init.sql
-- ============================================================

CREATE DATABASE IF NOT EXISTS zombie_forest
  DEFAULT CHARACTER SET utf8mb4
  DEFAULT COLLATE utf8mb4_0900_ai_ci;

-- 应用专用账号（避免业务代码直连 root）
CREATE USER IF NOT EXISTS 'zombie_app'@'localhost' IDENTIFIED BY 'Zombie@2026';
ALTER USER 'zombie_app'@'localhost' IDENTIFIED BY 'Zombie@2026';
GRANT ALL PRIVILEGES ON zombie_forest.* TO 'zombie_app'@'localhost';
FLUSH PRIVILEGES;

USE zombie_forest;

-- ------------------------------------------------------------
-- 1. 玩家
-- ------------------------------------------------------------
CREATE TABLE IF NOT EXISTS players (
  id          BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  username    VARCHAR(32)     NOT NULL,
  pass_hash   CHAR(60)        NOT NULL COMMENT 'bcrypt',
  created_at  DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (id),
  UNIQUE KEY uk_username (username)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='玩家账号';

-- ------------------------------------------------------------
-- 2. 单局战绩
-- ------------------------------------------------------------
CREATE TABLE IF NOT EXISTS runs (
  id          BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  player_id   BIGINT UNSIGNED NOT NULL,
  seed        BIGINT UNSIGNED NOT NULL COMMENT '服务端签发，用于复现整局',
  depth       TINYINT         NOT NULL COMMENT '阵亡层数 1-4',
  kills       INT             NOT NULL DEFAULT 0,
  duration_s  INT             NOT NULL DEFAULT 0,
  score       INT             NOT NULL DEFAULT 0,
  hidden      TINYINT(1)      NOT NULL DEFAULT 0 COMMENT '是否进入隐藏BOSS关',
  boss_cleared TINYINT(1)     NOT NULL DEFAULT 0 COMMENT '是否击败隐藏BOSS',
  finished_at DATETIME        NULL COMMENT 'NULL 表示进行中的局',
  PRIMARY KEY (id),
  KEY idx_player_time (player_id, finished_at),
  CONSTRAINT fk_runs_player FOREIGN KEY (player_id) REFERENCES players (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='单局战绩';

-- ------------------------------------------------------------
-- 3. 本局 Build（词条组合）
-- ------------------------------------------------------------
CREATE TABLE IF NOT EXISTS run_builds (
  run_id      BIGINT UNSIGNED NOT NULL,
  perk_ids    JSON            NOT NULL COMMENT '词条 id 数组',
  weapon_path VARCHAR(16)     NOT NULL COMMENT 'sword / rifle / both',
  PRIMARY KEY (run_id),
  CONSTRAINT fk_build_run FOREIGN KEY (run_id) REFERENCES runs (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='本局词条组合';

-- ------------------------------------------------------------
-- 4. 局外解锁
-- ------------------------------------------------------------
CREATE TABLE IF NOT EXISTS unlocks (
  player_id   BIGINT UNSIGNED NOT NULL,
  unlock_key  VARCHAR(32)     NOT NULL,
  unlocked_at DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (player_id, unlock_key),
  CONSTRAINT fk_unlock_player FOREIGN KEY (player_id) REFERENCES players (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='局外解锁状态';

-- ------------------------------------------------------------
-- 5. 配对码（头显显示码 → 网页端输码绑定 → 头显轮询取 token）
-- ------------------------------------------------------------
CREATE TABLE IF NOT EXISTS pair_codes (
  code         CHAR(6)         NOT NULL,
  device_token CHAR(32)        NOT NULL COMMENT '头显侧凭证，绑定后凭它轮询',
  player_id    BIGINT UNSIGNED NULL COMMENT '绑定前为 NULL',
  status       VARCHAR(8)      NOT NULL DEFAULT 'PENDING' COMMENT 'PENDING / BOUND',
  expires_at   DATETIME        NOT NULL,
  created_at   DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (code),
  KEY idx_expires (expires_at),
  CONSTRAINT fk_pair_player FOREIGN KEY (player_id) REFERENCES players (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='设备配对码';

-- ------------------------------------------------------------
-- 6. 设备账号绑定（头显免密登录：按 device_id 找/建玩家）
-- ------------------------------------------------------------
CREATE TABLE IF NOT EXISTS device_accounts (
  device_id     VARCHAR(64)     NOT NULL COMMENT '头显设备唯一标识',
  player_id     BIGINT UNSIGNED NOT NULL,
  created_at    DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  last_login_at DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (device_id),
  UNIQUE KEY uk_device_player (player_id),
  CONSTRAINT fk_device_player FOREIGN KEY (player_id) REFERENCES players (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='设备账号绑定';

-- ------------------------------------------------------------
-- 7. 排行榜视图
-- ------------------------------------------------------------
CREATE OR REPLACE VIEW v_leaderboard AS
SELECT p.id               AS player_id,
       p.username         AS username,
       MAX(r.score)       AS best_score,
       COUNT(r.id)        AS total_runs,
       MAX(r.depth)       AS max_depth,
       MAX(r.finished_at) AS last_played,
       SUM(CASE WHEN r.hidden = 1 THEN 1 ELSE 0 END)       AS hidden_runs,
       SUM(CASE WHEN r.boss_cleared = 1 THEN 1 ELSE 0 END) AS boss_clears
FROM players p
JOIN runs r ON r.player_id = p.id
WHERE r.finished_at IS NOT NULL
GROUP BY p.id, p.username
ORDER BY best_score DESC;

SELECT 'init.sql 执行完成' AS result;
