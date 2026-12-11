-- =====================================================================================================
-- LENSYNC - upgrade an existing lensync_db to billing-only bookings (Phase 8, December 2026).
-- A fresh install does not need this: schema.sql + seed.sql already contain these changes.
-- Run AFTER 2026-11-24_panel-revisions.sql and 2026-12_panel-revisions.sql. Safe to run again; keeps all data.
--
--   C:\xampp\mysql\bin\mysql.exe -u root --default-character-set=utf8mb4 lensync_db
--       -e "source database/migrations/2026-12-11_billing-only.sql"
--
-- Items 1 and 3 of docs/REVISIONS-2026-12.md:
-- 1. Status 'Approved' (ready to bill) replaces 'Unpaid'. Existing Unpaid rows become Approved.
--    'Pending' rows belong to the separate booking system: they stay Pending and LENSYNC no longer shows them.
-- 3. bookings.source = 'Booking system' (default; every existing row) or 'Walk-in' (Billing > Walk-in bill).
-- =====================================================================================================

USE lensync_db;
SET NAMES utf8mb4;

ALTER TABLE bookings
    ADD COLUMN IF NOT EXISTS source VARCHAR(20) NOT NULL DEFAULT 'Booking system' AFTER status;

-- The old check doesn't allow 'Approved': drop it, move the rows, then add the new one.
ALTER TABLE bookings DROP CONSTRAINT IF EXISTS ck_bookings_status;
UPDATE bookings SET status = 'Approved' WHERE status = 'Unpaid';
ALTER TABLE bookings ADD CONSTRAINT ck_bookings_status CHECK (status IN ('Pending', 'Approved', 'Paid', 'Cancelled', 'Voided'));
ALTER TABLE bookings MODIFY COLUMN status VARCHAR(10) NOT NULL DEFAULT 'Approved';

ALTER TABLE bookings DROP CONSTRAINT IF EXISTS ck_bookings_source;
ALTER TABLE bookings ADD CONSTRAINT ck_bookings_source CHECK (source IN ('Booking system', 'Walk-in'));

INSERT INTO audit_logs (user_id, action, entity, details)
SELECT NULL, 'MIGRATION', 'system', '2026-12-11 billing-only bookings: Unpaid -> Approved, bookings.source'
 WHERE NOT EXISTS (SELECT 1 FROM audit_logs WHERE action = 'MIGRATION' AND details LIKE '2026-12-11 billing-only%');
