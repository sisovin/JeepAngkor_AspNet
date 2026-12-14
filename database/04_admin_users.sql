-- S4 / D4: admin accounts for the new site.
-- Additive only: the legacy aspnet_* tables are read, never changed. Safe to run more than once.
-- The web user needs SELECT, UPDATE on admin_users (no INSERT/DELETE needed by the site in S4).

CREATE TABLE IF NOT EXISTS `admin_users` (
  `id`                   INT NOT NULL AUTO_INCREMENT,
  `legacy_user_id`       INT NULL,                       -- aspnet_Users.UserId it was imported from
  `user_name`            VARCHAR(255) NOT NULL,          -- compared without case, as Access did
  `email`                VARCHAR(128) NULL,
  `legacy_role`          VARCHAR(255) NULL,              -- A1Angkor / Customer / User (kept for S5 decisions)
  `is_approved`          TINYINT(1) NOT NULL DEFAULT 1,
  `password_format`      ENUM('legacy_sha1','pbkdf2') NOT NULL,
  `password_hash`        VARCHAR(255) NOT NULL,          -- legacy: Base64(SHA1(salt + UTF-16LE password)); new: ASP.NET Core PasswordHasher V3
  `legacy_salt`          VARCHAR(128) NULL,              -- only while password_format = 'legacy_sha1'
  `failed_count`         INT NOT NULL DEFAULT 0,
  `lockout_end_utc`      DATETIME NULL,
  `last_login_utc`       DATETIME NULL,
  `password_changed_utc` DATETIME NULL,
  `security_stamp`       CHAR(32) NOT NULL,              -- changes when the password changes; old sessions stop working
  `created_utc`          DATETIME NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_admin_users_user_name` (`user_name`),
  UNIQUE KEY `ux_admin_users_legacy_user_id` (`legacy_user_id`),
  CONSTRAINT `ck_admin_users_salt` CHECK (`password_format` = 'pbkdf2' OR `legacy_salt` IS NOT NULL),
  CONSTRAINT `ck_admin_users_failed` CHECK (`failed_count` >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- One-time import of the legacy accounts (applicationName "SampleSite", hashed passwords only).
-- Rows already imported are skipped, so re-running after a fresh legacy export only adds new accounts.
INSERT INTO `admin_users`
  (`legacy_user_id`, `user_name`, `email`, `legacy_role`, `is_approved`, `password_format`, `password_hash`,
   `legacy_salt`, `security_stamp`, `created_utc`)
SELECT u.`UserId`,
       u.`UserName`,
       m.`Email`,
       (SELECT GROUP_CONCAT(r.`RoleName` ORDER BY r.`RoleName` SEPARATOR ',')
          FROM `aspnet_UsersInRoles` ur JOIN `aspnet_Roles` r ON r.`RoleId` = ur.`RoleId`
         WHERE ur.`UserId` = u.`UserId`),
       m.`IsApproved`,
       'legacy_sha1',
       m.`Password`,
       m.`PasswordSalt`,
       REPLACE(UUID(), '-', ''),
       UTC_TIMESTAMP()
  FROM `aspnet_Users` u
  JOIN `aspnet_Membership` m ON m.`UserId` = u.`UserId`
  JOIN `aspnet_Applications` a ON a.`ApplicationId` = u.`ApplicationId` AND a.`ApplicationName` = 'SampleSite'
 WHERE m.`PasswordFormat` = 1
   AND m.`Password` IS NOT NULL AND m.`PasswordSalt` IS NOT NULL
   AND u.`UserName` IS NOT NULL AND TRIM(u.`UserName`) <> ''
   AND NOT EXISTS (SELECT 1 FROM `admin_users` x WHERE x.`legacy_user_id` = u.`UserId`);
