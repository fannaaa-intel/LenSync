# LENSYNC (billing) database files

## Latest: December 11, 2026, 9:15 AM (migration 004)

| Newest first | Date and time | File |
|---|---|---|
| **004 (LATEST)** | **Dec 11, 2026, 9:15 AM** | `migrations/2026-12-11/004_admin-code.sql` |
| 003 | Dec 11, 2026, 8:40 AM | `migrations/2026-12-11/003_billing-only.sql` |
| 002 | Dec 11, 2026, 8:20 AM | `migrations/2026-12-11/002_terms-of-payment.sql` |
| 001 | Nov 24, 2026, 8:06 AM | `migrations/2026-11-24/001_panel-revisions.sql` |
| Full install | Dec 11, 2026, 9:15 AM (includes 001-004) | `full_install/2026-12-11/` |

The newest date folder is always the latest; on the same date, the highest number is the latest.
The navy/gold theme of 2026-12-14 changed no tables, so it needs no import.

```
database/
├─ full_install/
│  └─ 2026-12-11/           for a NEW laptop: the whole database, includes migrations 001-004
│     ├─ schema.sql         import 1st
│     └─ seed.sql           import 2nd (default log-in + sample data)
└─ migrations/              for a laptop that ALREADY has lensync_db
   ├─ 2026-11-24/
   │  └─ 001_panel-revisions.sql     tax, void in Billing, cancel/void reasons
   └─ 2026-12-11/
      ├─ 002_terms-of-payment.sql    date of the downpayment
      ├─ 003_billing-only.sql        status Approved, booking source
      └─ 004_admin-code.sql          emailed code for new Admins
```

## Which files do I import?

| This laptop has | Import | Existing data |
|---|---|---|
| No `lensync_db` yet | Newest `full_install` folder: `schema.sql`, then `seed.sql`. **No migrations.** | - |
| `lensync_db`, but an older version | Only the migrations it doesn't have yet, in number order | Kept |
| `lensync_db`, and you want to start over | Newest `full_install` folder, as above | **Erased** |

**Warning:** `schema.sql` erases everything in `lensync_db`. Never import it on a laptop with real records. Other
databases in XAMPP (accounting, SMS) are not affected.

First log-in after a full install: `admin` / `Admin@123` (you must change it right away).

## How to import

**phpMyAdmin:** start MySQL in XAMPP, open phpMyAdmin, click **Import**, choose the file, click **Import**. One file at a
time, in order.

**Command line** (PowerShell, from the project folder; change the path for other files):

```
C:\xampp\mysql\bin\mysql.exe -u root --default-character-set=utf8mb4 -e "source database/full_install/2026-12-11/schema.sql"
C:\xampp\mysql\bin\mysql.exe -u root --default-character-set=utf8mb4 -e "source database/full_install/2026-12-11/seed.sql"
```

## Which migrations does this laptop have?

In phpMyAdmin, click **SQL** and run this. 1 = already there, 0 = missing. Back up first, then import the missing ones in
number order.

```sql
SELECT
 (SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = 'lensync_db'
   AND table_name = 'transactions' AND column_name = 'tax_rate')          AS migration_001,
 (SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = 'lensync_db'
   AND table_name = 'bookings' AND column_name = 'downpayment_at')        AS migration_002,
 (SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = 'lensync_db'
   AND table_name = 'bookings' AND column_name = 'source')                AS migration_003,
 (SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = 'lensync_db'
   AND table_name = 'password_resets' AND column_name = 'purpose')        AS migration_004;
```

## Backing up, or moving your real data to another laptop

The files here hold only the structure and sample data, not your records. To copy your records:

1. phpMyAdmin: click `lensync_db`, **Export**, **Export**. Keep the `.sql` file private: it contains customer details.
2. On the other laptop: create an empty `lensync_db`, click it, then **Import** that file (instead of `full_install`).
3. In LENSYNC there, open Settings > Email and type the Gmail App Password again (it is locked to the old PC), and in
   Settings > Studio set the logo and signature again (they are files, not database records).

Back up often, and always click **Stop** for MySQL in XAMPP before shutting down the laptop: a sudden power-off is what
usually corrupts the database.

## When the database changes (for developers)

1. Add `migrations/<today, yyyy-mm-dd>/NNN_description.sql`. The number keeps counting up across folders. Add its date and time to the Latest table.
2. Make the same change in `schema.sql` and `seed.sql`, and rename their folder to the same date. Keep only **one**
   `full_install` folder; older versions are in git.
3. Update this file: the latest version, the folder list and the check above.
