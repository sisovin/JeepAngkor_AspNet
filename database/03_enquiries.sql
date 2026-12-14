-- S3 / D3: new table for the contact and booking forms (the legacy forms stored nothing).
-- Additive only: no legacy table is changed. Run after 01_schema.sql and 02_data.sql.
CREATE TABLE IF NOT EXISTS `enquiries` (
  `id` BIGINT NOT NULL AUTO_INCREMENT,
  `kind` ENUM('contact','booking') NOT NULL,
  `title` VARCHAR(10) NOT NULL,
  `full_name` VARCHAR(100) NOT NULL,
  `email` VARCHAR(150) NOT NULL,
  `country` VARCHAR(60) NOT NULL,
  `subject` VARCHAR(150) NULL,
  `city` VARCHAR(100) NULL,
  `arrival_date` DATE NULL,
  `departure_date` DATE NULL,
  `persons` TINYINT UNSIGNED NULL,
  `message` TEXT NULL,
  `tour_item_id` INT NULL COMMENT 'Db_Tourlist.ID at the time of booking',
  `tour_category_id` INT NULL COMMENT 'Db_Tour.ID at the time of booking',
  `tour_name` VARCHAR(255) NULL COMMENT 'copied from Db_Tourlist.Title, not from the browser',
  `tour_price` VARCHAR(255) NULL COMMENT 'copied from Db_Tourlist.TourPrice, not from the browser',
  `created_utc` DATETIME NOT NULL,
  `handled` TINYINT(1) NOT NULL DEFAULT 0,
  PRIMARY KEY (`id`),
  KEY `ix_enquiries_created` (`created_utc`),
  CONSTRAINT `ck_enquiries_booking` CHECK (`kind` <> 'booking' OR (`tour_item_id` IS NOT NULL AND `persons` BETWEEN 1 AND 99)),
  CONSTRAINT `ck_enquiries_dates` CHECK (`departure_date` IS NULL OR `arrival_date` IS NULL OR `departure_date` >= `arrival_date`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
