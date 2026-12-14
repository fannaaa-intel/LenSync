-- =====================================================================================================
-- LENSYNC - upgrade an existing lensync_db to the December 2026 panel revisions (run ONCE, MariaDB/XAMPP).
-- A fresh install does not need this: schema.sql + seed.sql already contain these changes.
-- Safe to run again (IF NOT EXISTS / only fills empty values).
--
--   C:\xampp\mysql\bin\mysql.exe -u root --default-character-set=utf8mb4 lensync_db
--       -e "source database/migrations/2026-12-11/002_terms-of-payment.sql"
--
-- Item 10 (Terms of payment): bookings.downpayment_at = when the downpayment was recorded. Existing
-- downpayments were taken when the booking was saved, so they get the booking's created_at.
-- Billing-only bookings (items 1-4, 6-8) are in 003_billing-only.sql: run it after this file.
-- =====================================================================================================

USE lensync_db;
SET NAMES utf8mb4;
START TRANSACTION;

ALTER TABLE bookings
    ADD COLUMN IF NOT EXISTS downpayment_at DATETIME NULL AFTER downpayment_ref;

UPDATE bookings
   SET downpayment_at = created_at
 WHERE downpayment > 0 AND downpayment_at IS NULL;

COMMIT;
