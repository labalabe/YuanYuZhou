-- ============================================================
-- 已有数据库升级：新增设备账号绑定表（设备免密登录）
-- init.sql 已包含同样定义；已初始化过的库执行本文件即可（幂等）
-- 用法：docker exec -i zombie-forest-vr-mysql-1 mysql -uroot -p zombie_forest < migration_device_accounts.sql
-- ============================================================

USE zombie_forest;

CREATE TABLE IF NOT EXISTS device_accounts (
  device_id     VARCHAR(64)     NOT NULL COMMENT '头显设备唯一标识',
  player_id     BIGINT UNSIGNED NOT NULL,
  created_at    DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  last_login_at DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (device_id),
  UNIQUE KEY uk_device_player (player_id),
  CONSTRAINT fk_device_player FOREIGN KEY (player_id) REFERENCES players (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='设备账号绑定';

SELECT 'migration_device_accounts 完成' AS result;
