CREATE TABLE IF NOT EXISTS equipment_reading (
  id BIGINT NOT NULL AUTO_INCREMENT,
  received_at DATETIME NOT NULL,
  equipment_code SMALLINT UNSIGNED NOT NULL,
  current_product_code SMALLINT UNSIGNED NOT NULL,
  next_product_code SMALLINT UNSIGNED NOT NULL,
  production_qty INT UNSIGNED NOT NULL,
  target_qty INT UNSIGNED NOT NULL,
  running TINYINT(1) NOT NULL,
  current_spm SMALLINT UNSIGNED NOT NULL,
  target_spm SMALLINT UNSIGNED NOT NULL,
  PRIMARY KEY (id),
  KEY ix_equipment_reading_received_at (received_at)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS equipment_status (
  equipment_code SMALLINT UNSIGNED NOT NULL,
  last_received_at DATETIME NULL,
  PRIMARY KEY (equipment_code)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS code_master (
  code_type VARCHAR(10) NOT NULL,
  code_value SMALLINT UNSIGNED NOT NULL,
  name VARCHAR(100) NULL,
  part_no VARCHAR(50) NULL,
  PRIMARY KEY (code_type, code_value)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS admin_user (
  user_id VARCHAR(50) NOT NULL,
  password VARCHAR(100) NOT NULL,
  PRIMARY KEY (user_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS production_plan (
  row_no TINYINT UNSIGNED NOT NULL,
  start_hour TINYINT UNSIGNED NOT NULL,
  start_minute TINYINT UNSIGNED NOT NULL,
  end_hour TINYINT UNSIGNED NOT NULL,
  end_minute TINYINT UNSIGNED NOT NULL,
  product_code SMALLINT UNSIGNED NOT NULL,
  target_qty INT UNSIGNED NOT NULL,
  updated_at DATETIME NOT NULL,
  PRIMARY KEY (row_no)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS equipment_setting (
  equipment_code SMALLINT UNSIGNED NOT NULL,
  increase_per_sec SMALLINT UNSIGNED NOT NULL,
  run_minutes SMALLINT UNSIGNED NOT NULL,
  stop_minutes SMALLINT UNSIGNED NOT NULL,
  target_spm SMALLINT UNSIGNED NOT NULL,
  updated_at DATETIME NOT NULL,
  PRIMARY KEY (equipment_code)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS user_session (
  session_id VARCHAR(64) NOT NULL,
  user_id VARCHAR(50) NOT NULL,
  created_at DATETIME NOT NULL,
  expires_at DATETIME NOT NULL,
  client_ip VARCHAR(45) NULL,
  PRIMARY KEY (session_id),
  KEY ix_user_session_user_id (user_id),
  KEY ix_user_session_expires_at (expires_at)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
