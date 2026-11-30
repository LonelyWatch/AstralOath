CREATE TABLE IF NOT EXISTS hero_growth_star_limit_config (
    stars TINYINT UNSIGNED NOT NULL PRIMARY KEY,
    level_cap TINYINT UNSIGNED NOT NULL,
    CONSTRAINT hero_growth_stars_supported CHECK (stars BETWEEN 1 AND 6),
    CONSTRAINT hero_growth_cap_supported CHECK (
        level_cap BETWEEN 1 AND (CASE WHEN stars = 1 THEN 15 ELSE stars * 10 END))
) ENGINE=InnoDB;

INSERT INTO hero_growth_star_limit_config (stars, level_cap)
VALUES (1,15),(2,20),(3,30),(4,40),(5,50),(6,60)
ON DUPLICATE KEY UPDATE stars=hero_growth_star_limit_config.stars;
