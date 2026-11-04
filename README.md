# PMS

Attendance, leave and company calendar app (Phase 1).

- `backend/` ASP.NET Core 10 Web API, clean architecture (Api, Application, Domain, Infrastructure, Tests)
- `frontend/` Angular 21 app (standalone components, signals, Angular Material)

## Run the backend

Needs the .NET 10 SDK and SQL Server (the default connection string uses SQL Server Express, `.\SQLEXPRESS`).

```bash
cd backend/src/Pms.Api
dotnet run --launch-profile https
```

In Development the API creates and migrates the `PmsDb` database on start, seeds the roles, departments, leave types and
settings, and creates demo data. Swagger UI is at `https://localhost:7148/swagger`.

Run the tests: `dotnet test` from `backend/` (616 tests).

## Run the frontend

Needs Node.js 20+ and the backend running as above.

```bash
cd frontend
npm install
npm start          # http://localhost:4200
```

The dev server proxies `/api` to `https://localhost:7148` (see `frontend/proxy.conf.json`), so there is nothing to configure.
Sign in with one of the demo logins below. Employees, HR and the Admin each get their own dashboard and menu.

New people see a short welcome tour the first time they sign in on a browser, and everyone has a **Help** page in the menu
(answers for their role, a search box, and a button to replay the tour). The numbers it quotes (required hours, break limits) are read
from the company's settings through `GET /api/work-rules`, so they stay correct when the Admin changes them.

Employees can ask HR to correct one of their own days (for example a forgotten check-out) from the Attendance page: they give the right
check-in and check-out and a reason, HR approve or reject under **Correction requests**, and approving applies the same correction HR can
make directly (old and new values kept, status recalculated, employee notified). Breaks stay as recorded, the last 30 days can be asked
about, and nobody decides their own request.

A check-in after the **late-arrival time** (Admin setting, default 9:45 AM IST, to the minute; it can be switched off) is a late mark. It is
stored on the day when the person checks in, so changing the setting later does not rewrite history, and it is worked out again if HR
correct the check-in. It does not change the day's status. Weekend and holiday work, a full day of leave and first-half leave are never
late. Employees see a Late tag and a monthly count; HR see Late tags and a Late only filter in the attendance report (and the CSV, which has
a Late column), and a **Late arrivals** tab with each person's days worked, late days and late rate for a month.

HR and Admin can post **announcements** (title, text, an optional last day to show it, and a pin). Everyone is notified when one is
posted (editing does not notify again), employees see the latest on their dashboard and all of them under Announcements, and an
announcement stops showing by itself after its last day.

Unit tests: `npx ng test --watch=false`. Production build: `npx ng build`.

## Demo logins (Development only)

| Who | Email | Password | Role |
|---|---|---|---|
| Admin | `admin@pms.local` | `Admin@12345` | Admin (must change the password at first login) |
| Priya Shah | `priya.shah@company.com` | `Demo@2026` | HR |
| Rahul Patil | `rahul.patil@company.com` | `Demo@2026` | Employee |
| Sneha Kulkarni, Arjun Mehta, Divya Nair, Karan Shah, Anita Desai | `first.last@company.com` | `Demo@2026` | Employee |
| Mohit Rao | `mohit.rao@company.com` | `Demo@2026` | Inactive: cannot sign in |

The demo data matches the design mockups and is dated relative to the day it is created: Rahul's recent days (Full Day,
Short Day, On Leave, Missed Checkout) plus four earlier weeks of attendance for the team, his leave balances (Casual 10, Sick 5, Earned 12), five pending leave requests for HR,
people away today, the holidays and the notifications. It is created once and never touched again.

To start over, drop the `PmsDb` database and start the API again.

## Settings that must be supplied outside Development

`Jwt:Key` (at least 32 characters; the API refuses to start without it), `ConnectionStrings:Default`, `Cors:AllowedOrigins`,
and, for the first Admin, `Seed:AdminEmail` and `Seed:AdminPassword`. Demo data is created only when `Seed:SampleData` is true,
which is set in `appsettings.Development.json` only.

## Run everything with Docker

Needs Docker with Compose. This starts SQL Server, the API and the web app together, with no demo data.

```bash
cp .env.example .env     # then edit it: SQL password, JWT key (32+ characters), first Admin email and password
docker compose up --build
```

Open http://localhost:8080 and sign in as the Admin you put in `.env` (you must change the password at first login).
The database is created and migrated on first start and kept in the `pms-data` volume. Keep the SQL password free of `;` and `=`,
because it is placed in a connection string.

The web container serves the Angular app and forwards `/api` to the API over plain HTTP. For a real deployment put TLS in front of it
(a load balancer or reverse proxy) and set `WEB_ORIGIN` to the public address.

## Continuous integration

`.github/workflows/ci.yml` runs on every push to `main` and every pull request: backend restore, build and tests (they use an
in-memory database, so no SQL Server is needed), then frontend `npm ci`, unit tests and a production build.
