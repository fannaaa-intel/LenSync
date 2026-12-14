-- =====================================================================================================
-- LENSYNC - upgrade an existing lensync_db for the emailed admin code (Phase 8, December 2026, item 17).
-- A fresh install does not need this: schema.sql already contains it.
-- Run AFTER the other 2026-11/2026-12 migrations. Safe to run again; keeps all data.
--
--   C:\xampp\mysql\bin\mysql.exe -u root --default-character-set=utf8mb4 lensync_db
--       -e "source database/migrations/2026-12-11/004_admin-code.sql"
--
-- password_resets now also holds the 6-digit code emailed to the logged-in Admin before another Admin is
-- created (or a user is promoted to Admin). Same rules as forgot password: hashed, 10 minutes, 5 tries, single use.
-- =====================================================================================================

USE lensync_db;
SET NAMES utf8mb4;

ALTER TABLE password_resets
    ADD COLUMN IF NOT EXISTS purpose VARCHAR(20) NOT NULL DEFAULT 'PasswordReset' AFTER user_id;

ALTER TABLE password_resets DROP CONSTRAINT IF EXISTS ck_pr_purpose;
ALTER TABLE password_resets ADD CONSTRAINT ck_pr_purpose CHECK (purpose IN ('PasswordReset', 'AdminGrant'));
