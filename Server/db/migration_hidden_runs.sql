-- ============================================================
-- 尸潮森林 VR · 隐藏关战绩迁移
-- 目标：已有数据库在执行 init.sql 之后追加隐藏关统计字段
-- 用法：mysql -uroot -p zombie_forest < migration_hidden_runs.sql
-- 幂等：可重复执行（MySQL 不支持 ADD COLUMN IF NOT EXISTS）
-- ============================================================

USE zombie_forest;

SET @s = (SELECT IF(
  (SELECT COUNT(*) FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = 'zombie_forest' AND TABLE_NAME = 'runs' AND COLUMN_NAME = 'hidden') = 0,
  'ALTER TABLE runs ADD COLUMN hidden TINYINT(1) NOT NULL DEFAULT 0 COMMENT "是否进入隐藏BOSS关" AFTER score',
  'SELECT 1'
));
PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;

SET @s = (SELECT IF(
  (SELECT COUNT(*) FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = 'zombie_forest' AND TABLE_NAME = 'runs' AND COLUMN_NAME = 'boss_cleared') = 0,
  'ALTER TABLE runs ADD COLUMN boss_cleared TINYINT(1) NOT NULL DEFAULT 0 COMMENT "是否击败隐藏BOSS" AFTER hidden',
  'SELECT 1'
));
PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;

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

SELECT '隐藏关战绩迁移完成' AS result;
