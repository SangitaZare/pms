# PMS: Attendance, Leave and Company Calendar

[![CI](https://github.com/SangitaZare/pms/actions/workflows/ci.yml/badge.svg)](https://github.com/SangitaZare/pms/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Angular 21](https://img.shields.io/badge/Angular-21-DD0031)
![SQL Server](https://img.shields.io/badge/SQL%20Server-EF%20Core%2010-CC2927)

PMS is a web app for a mid-sized company to track **attendance**, manage **leave**, and share a **company calendar**. Employees check
in, take breaks and check out; HR approve leave and keep the records right; the Admin controls the company rules.

- **Backend:** ASP.NET Core 10 Web API (clean architecture), SQL Server, JWT sign-in.
- **Frontend:** Angular 21 with Angular Material, FullCalendar for the calendar.
- **Status:** the core product (Phase 1) is complete, plus several extras listed under [What is built](#what-is-built). Nothing here has run
  in production yet; see [Not built yet](#not-built-yet-and-known-limits).

![HR dashboard: today's attendance at a glance and pending leave requests to approve](docs/screenshots/hr-dashboard.png)

| Employee timesheet | Company calendar |
|---|---|
| ![Monthly timesheet with Full Day, Short Day, On Leave and Missed Checkout statuses](docs/screenshots/employee-timesheet.png) | ![Month calendar with a holiday, a birthday and the employee's own leave](docs/screenshots/calendar.png) |

<sub>Screenshots use the seeded demo data; the people are fictional.</sub>

## Problem it solves

Without a shared system, attendance, leave balances and the holiday list live in separate spreadsheets and chat messages, and HR
spend their time reconciling them. PMS puts check-in, leave and the calendar in one place, applies the company's rules the same way
for everyone (day status, late marks, leave quotas), and keeps an audit trail of every correction.

## Technology

| Layer | Technology |
|---|---|
| **Frontend framework** | **Angular 21** (standalone components, signals, lazy-loaded routes), **TypeScript 5.9**, **RxJS** |
| **UI** | **Angular Material** and the Angular CDK, **FullCalendar 6** for the month calendar, responsive down to phone width |
| **Backend** | **ASP.NET Core 10** Web API on **.NET 10**, clean architecture |
| **Data** | **SQL Server** with **Entity Framework Core 10** and migrations |
| **Sign-in and security** | **ASP.NET Core Identity**, **JWT** access tokens with rotating refresh tokens |
| **Validation and logging** | **FluentValidation**, **Serilog**, Swagger / OpenAPI (Development) |
| **Testing** | **xUnit** (backend), **Vitest** with jsdom (frontend), GitHub Actions for CI |
| **Packaging** | **Docker** and Docker Compose (SQL Server, API, and the web app served by nginx) |

---

## Contents

1. [What is built](#what-is-built)
2. [How the main rules work](#how-the-main-rules-work)
3. [Run it on your computer](#run-it-on-your-computer)
4. [Demo logins](#demo-logins)
5. [Configuration](#configuration)
6. [Run everything with Docker](#run-everything-with-docker)
7. [Tests and quality checks](#tests-and-quality-checks)
8. [How it is built](#how-it-is-built)
9. [API overview](#api-overview)
10. [Security](#security)
11. [Design decisions](#design-decisions)
12. [Not built yet, and known limits](#not-built-yet-and-known-limits)
13. [Working on the project](#working-on-the-project)

---

## What is built

There are three roles. **Employee** and **HR** both check in and take leave; **HR** and **Admin** also manage people and approvals. The
**Admin** does not clock in or take leave.

### Employees
| Area | What they can do |
|---|---|
| **Check in and out** | Check in, start and end breaks (Lunch, Tea, Personal), check out. A live timer pauses during breaks and shows the expected leave time. |
| **Attendance** | A monthly timesheet with each day's status, worked time, breaks and a **Late** tag. |
| **Leave** | See balances, apply for leave (full or half day), cancel a pending request, read HR's decision and comment. |
| **Correction requests** | Ask HR to correct one of their own days (for example a forgotten check-out) and follow the request. |
| **Calendar** | Company holidays and events, their own approved leave, birthdays and work anniversaries. |
| **Announcements, notifications, help** | Company notices, an in-app bell, a Help page and a first-login welcome tour. |

### HR and Admin
| Area | What they can do |
|---|---|
| **Dashboard** | Today at a glance: present, on break, on leave, not checked in, and what is waiting for approval. |
| **Employees** | Add, edit, deactivate and reactivate people; reset passwords; unlock accounts. HR create the first credentials. |
| **Attendance** | A live view of today; a date-range report with filters (including **Late only**); **CSV export**; correcting a day with a required reason; a monthly **Late arrivals** summary. |
| **Leave approvals** | Approve, reject (comment required) or revoke approved leave that has not started. |
| **Correction requests** | Approve or reject employees' requests; approving applies the correction. |
| **Calendar and announcements** | Add holidays and events; post company announcements. |
| **Settings (Admin)** | Required work hours, Short Day and Half Day thresholds, break limits, the late-arrival time, and each leave type's yearly quota. |

### Behind the scenes
- A background job closes any day still open at **11:59 PM IST** as *Missed Checkout*.
- Every important change keeps an audit trail (attendance corrections keep the old and new values, who changed them and why).
- Times are stored in UTC and shown in **IST** (India has no daylight saving).

---

## How the main rules work

| Topic | Rule |
|---|---|
| **Day status** | From worked time (breaks excluded): **Full Day** at 8h or more, **Short Day** from 6h, **Half Day** from 4h, **Absent** below that. These thresholds are Admin settings. With half-day leave, every threshold is halved. |
| **Other statuses** | *On Leave* (approved leave), *Weekend/Holiday* (no work expected), *Extra Day* (worked on a weekend or holiday, no penalty), *Missed Checkout* (never checked out), *In progress* (today, not finished). |
| **Breaks** | Lunch limit 45 min and Tea limit 15 min by default; Personal has no limit. Going over is flagged, never blocked. |
| **Late mark** | A check-in after the late-arrival time (default **9:45 AM IST**, to the minute) is marked **Late**. It is stored at check-in, so changing the setting later does not rewrite history, and it is worked out again if HR correct the check-in. It does not change the day's status. Never late on a weekend or holiday, a full day of leave, or a day with first-half leave. Can be switched off. |
| **Leave** | Types: Casual (12 days), Sick (6), Earned (12), Unpaid (no limit). Day counts skip weekends and company holidays. Half-day leave where the type allows it. No overlapping requests; a reason of at least 10 characters. Only a pending request can be cancelled by the employee; HR revoke approved leave that has not started. |
| **Approvals** | HR and Admin decide. **Nobody decides their own** request or leave: another HR or the Admin does. |
| **Correction requests** | For the last **30 days**, one waiting request per day, at most 10 waiting per person, only for days that have an attendance record. Employees give check-in, check-out and a reason; breaks stay as recorded. Approving applies the same correction HR can make directly. |
| **Announcements** | HR and Admin post a title and text, with an optional last day to show it and a pin. Everyone is notified when one is posted (not when it is edited). |
| **Accounts** | Password needs 8+ characters with upper, lower, digit and a special character. **5 wrong attempts lock the account for 15 minutes** (HR can unlock). New and reset accounts must change the password at first sign-in. |

---

## Run it on your computer

### What you need
- **.NET 10 SDK** (the version is pinned in `backend/global.json`)
- **SQL Server**: the default connection string uses SQL Server Express, `.\SQLEXPRESS`
- **Node.js 22 or newer** (CI uses 24) and npm

### 1. Start the API
```bash
cd backend/src/Pms.Api
dotnet run --launch-profile https
```
In Development the API creates and migrates the `PmsDb` database on start, seeds the roles, departments, leave types and settings, and
creates demo data. It listens on **https://localhost:7148**; Swagger UI is at **https://localhost:7148/swagger**.

### 2. Start the web app
```bash
cd frontend
npm install
npm start
```
Open **http://localhost:4200**. The dev server forwards `/api` to the API (see `frontend/proxy.conf.json`), so there is nothing to
configure. Sign in with one of the [demo logins](#demo-logins).

### Starting over
Stop the API, drop the `PmsDb` database, and start the API again to get fresh demo data.

---

## Demo logins

Development only. The demo data is created once, dated relative to the day it is created.

| Who | Email | Password | Role |
|---|---|---|---|
| Admin | `admin@pms.local` | `Admin@12345` | Admin (must change the password at first sign-in) |
| Priya Shah | `priya.shah@company.com` | `Demo@2026` | HR |
| Rahul Patil | `rahul.patil@company.com` | `Demo@2026` | Employee |
| Sneha Kulkarni, Arjun Mehta, Divya Nair, Karan Shah, Anita Desai | `first.last@company.com` | `Demo@2026` | Employee |
| Mohit Rao | `mohit.rao@company.com` | `Demo@2026` | Inactive: cannot sign in |

The demo data includes Rahul's recent days (Full Day, Short Day, On Leave, Missed Checkout), four earlier weeks of attendance for the
team, leave balances, pending leave requests for HR, people away today, holidays and notifications.

---

## Configuration

Settings live in `backend/src/Pms.Api/appsettings.json`, with development values in `appsettings.Development.json`. Outside
Development, supply these (as environment variables, for example `Jwt__Key`):

| Setting | Purpose |
|---|---|
| `ConnectionStrings:Default` | SQL Server connection string. |
| `Jwt:Key` | Token signing key, **at least 32 characters**. The API refuses to start without it. |
| `Cors:AllowedOrigins` | Web addresses allowed to call the API. |
| `Seed:AdminEmail`, `Seed:AdminPassword` | The first Admin. No default password is ever invented. |
| `Database:MigrateAndSeedOnStartup` | `true` to create and migrate the database on start (on in Development, off otherwise). |
| `Seed:SampleData` | `true` to create demo data. Set in `appsettings.Development.json` only. |

Other defaults: access tokens last 30 minutes, refresh tokens 7 days (they rotate), and sign-in is rate-limited.

To use your own values on your computer instead of the ones in `appsettings.Development.json`, keep them out of the repository with
.NET user secrets:

```bash
cd backend/src/Pms.Api
dotnet user-secrets init                     # once: adds a UserSecretsId to Pms.Api.csproj
dotnet user-secrets set "Jwt:Key" "<random string, at least 32 characters>"
dotnet user-secrets set "ConnectionStrings:Default" "Server=.\SQLEXPRESS;Database=PmsDb;Trusted_Connection=True;TrustServerCertificate=True"
```

**Company rules** (work hours, break limits, late-arrival time, leave quotas) are not in config files. The Admin changes them in the app,
under **Settings**.

---

## Run everything with Docker

Needs Docker with Compose. This starts SQL Server, the API and the web app together, with no demo data.

```bash
cp .env.example .env        # then edit it: SQL password, JWT key (32+ characters), first Admin email and password
docker compose up --build
```

Open **http://localhost:8080** and sign in as the Admin from your `.env` (you must change the password at first sign-in). The database is
created on first start and kept in the `pms-data` volume. Keep the SQL password free of `;` and `=`, because it goes into a connection
string.

The web container serves the app and forwards `/api` to the API over plain HTTP. For a real deployment put TLS in front (a load balancer
or reverse proxy) and set `WEB_ORIGIN` to the public address. The compose file is validated, but the container build has not been run
end to end in the author's environment, so try it before relying on it.

---

## Tests and quality checks

| What | How | Size |
|---|---|---|
| **Backend unit tests** | `dotnet test` from `backend/` | 631 tests, in-memory database, no SQL Server needed |
| **Frontend unit tests** | `npx ng test --watch=false` from `frontend/` | 197 tests |
| **Production build** | `npx ng build` from `frontend/` | |
| **API acceptance checklist** | `docs/SWAGGER-TEST-CHECKLIST.md`, done by hand in Swagger UI | 251 checks, each with an ID |
| **Continuous integration** | `.github/workflows/ci.yml` runs the backend build and tests, then the frontend install, tests and build, on every push to `main` and every pull request | |

Rules that matter are tested at the service level (status calculation, leave counting, late marks, corrections, approvals and their
edge cases), and the screens are tested with their services mocked.

---

## How it is built

```mermaid
flowchart LR
    UI["Angular 21 app<br/>(Material, FullCalendar)"] -- "HTTPS /api + JWT" --> API
    subgraph Backend["ASP.NET Core 10"]
        API["Pms.Api<br/>controllers, auth, rate limits"] --> APP["Pms.Application<br/>interfaces, DTOs, validators"]
        API --> INF["Pms.Infrastructure<br/>EF Core, Identity, services,<br/>missed-checkout job"]
        INF --> APP
        APP --> DOM["Pms.Domain<br/>entities, business rules"]
        INF --> DOM
    end
    INF --> DB[("SQL Server")]
```

### Backend (`backend/`)
Clean architecture in four projects, each depending only on the ones below it:

| Project | Holds |
|---|---|
| `Pms.Api` | Controllers, authentication, error handling, rate limiting, Swagger, startup. |
| `Pms.Application` | Interfaces, DTOs and validators (FluentValidation). No database code. |
| `Pms.Infrastructure` | Entity Framework Core (SQL Server) and migrations, identity, the service implementations, the missed-checkout job, seeding. |
| `Pms.Domain` | Entities, enums and the pure business rules (day status, late marks, working-day counts, IST time). |
| `tests/Pms.Tests` | xUnit tests for all of the above. |

Notable choices: validation runs before an action and returns a consistent error shape (`errors.<field>`); concurrent changes to the
same attendance day, leave request or correction request are blocked by row versions; a filtered unique index allows only one waiting
correction request per day.

### Frontend (`frontend/`)
Angular 21 with standalone components and signals, Angular Material, and FullCalendar for the month view.

| Folder | Holds |
|---|---|
| `src/app/core` | API services, authentication and token handling, models, error helpers. |
| `src/app/layout` | The app shell: role-based sidebar, top bar, notification bell. |
| `src/app/features` | One folder per area: `attendance`, `leaves`, `calendar`, `dashboard`, `hr`, `admin`, `announcements`, `notifications`, `profile`, `help`, `auth`. |
| `src/app/shared` | Reusable pieces: date helpers, status badges, dialogs, form fields. |

Routes are guarded by role. The layout works down to phone width.

### Repository layout
```
pms/
├── backend/            ASP.NET Core API (src/ and tests/)
├── frontend/           Angular app
├── docs/               SWAGGER-TEST-CHECKLIST.md
├── docker-compose.yml  SQL Server + API + web
├── .env.example        Settings for Docker
└── .github/workflows/  CI
```

---

## API overview

Everything is under `/api`, and every endpoint except sign-in needs a token. Swagger UI lists each endpoint with who can call it.

| Group | Examples |
|---|---|
| **Auth** | sign in, refresh, change password, sign out |
| **Employees and departments** | list, create (returns a temporary password), update, deactivate, reset password, unlock |
| **Attendance** | `today`, `check-in`, `breaks/start`, `breaks/end`, `check-out`, `my` (timesheet), `live`, `report`, `export` (CSV), `late-summary`, `{id}/correction` |
| **Correction requests** | create, `my`, `cancel`, list, `approve`, `reject` |
| **Leaves** | apply, `my`, `balance`, cancel, list, `approve`, `reject`, `revoke`; leave types |
| **Calendar** | month items, upcoming, create/update/delete events and holidays |
| **Announcements** | list, create, update, delete |
| **Notifications** | list, unread count, mark read |
| **Dashboards** | employee and HR |
| **Settings** | `settings` (Admin: edit the company rules) and `work-rules` (everyone: read them) |

---

## Security

- **JWT access tokens** with **rotating refresh tokens**; refresh tokens are stored hashed and revoked on sign-out or password reset.
- **Roles** are enforced on the server for every endpoint, not just hidden in the interface.
- Password policy, account lockout and **forced password change** at first sign-in (see [How the main rules work](#how-the-main-rules-work)).
- **Rate limiting** on sign-in, CORS limited to configured origins, HTTPS redirection and HSTS outside Development.
- Secrets are not in the repository: the JWT key and database password come from configuration, and Swagger is Development-only.
- CSV exports neutralise text that spreadsheets would run as formulas.

---

## Design decisions

- **Business rules live in `Pms.Domain` with no database code**, so day status, late marks and working-day counts are plain functions
  that the 631 backend tests check directly, without SQL Server.
- **A late mark is stored at check-in, not calculated when read.** If the Admin later changes the late-arrival time, past days keep
  the mark they had; it is only worked out again if HR correct that check-in.
- **Row versions (optimistic concurrency)** on attendance days, leave requests and correction requests, so two HR users approving or
  correcting the same record at once cannot silently overwrite each other.
- **Times are stored in UTC and shown in IST**, so reports and the midnight missed-checkout job do not depend on the server's time zone.

---

## Not built yet, and known limits

**Not built yet**
- **Email notifications and reminders** (for example "not checked in by 10 AM"). Notifications are in-app only; email needs SMTP details.
- **Overtime tracking** beyond the required hours (weekend and holiday work is recorded as Extra Day, but not as overtime).
- **Excel and PDF export** (attendance export is CSV only).
- **Correction requests for days with no attendance record** (someone who forgot to check in at all). Only existing records can be corrected.
- **A Manager role.** Approvals are HR and Admin only, so there is no "manager first, then HR" chain or team-scoped view.
- **Leave carry-forward and accrual**, bulk import of employees, and a general audit-log screen.
- **The performance side** (monthly score, goals/KPIs, appraisals).

**Known limits**
- Check-in is on trust: there is no location, network or biometric check.
- One company and one set of holidays (no per-office calendars).
- The demo and Docker setups are for trying the app out. A real rollout also needs hosting with HTTPS, database backups, and a plan for who
  maintains it.

---

## Working on the project

The workflow used here for every change, however small:

1. Create a feature branch from `main` (for example `feature/late-marks`).
2. Build the change, think through the edge cases, and write tests.
3. Run the backend tests, the frontend tests and the production build; check the screens in a browser.
4. Merge into `main` with `--no-ff`, push, and delete the branch.
5. Check that CI passes.

When a change touches the API, also update `docs/SWAGGER-TEST-CHECKLIST.md`; when it changes behaviour a user would notice, update the
Help text in `frontend/src/app/features/help/help-content.ts`.
