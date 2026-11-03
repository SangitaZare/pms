# PMS

Attendance, leave and company calendar app (Phase 1).

- `backend/` ASP.NET Core 10 Web API, clean architecture (Api, Application, Domain, Infrastructure, Tests)
- `frontend/` Angular app (added later)

## Run the backend

Needs the .NET 10 SDK and SQL Server (the default connection string uses SQL Server Express, `.\SQLEXPRESS`).

```bash
cd backend/src/Pms.Api
dotnet run --launch-profile https
```

In Development the API creates and migrates the `PmsDb` database on start, seeds the roles, departments, leave types and
settings, and creates demo data. Swagger UI is at `https://localhost:7148/swagger`.

Run the tests: `dotnet test` from `backend/` (490 tests).

## Demo logins (Development only)

| Who | Email | Password | Role |
|---|---|---|---|
| Admin | `admin@pms.local` | `Admin@12345` | Admin (must change the password at first login) |
| Priya Shah | `priya.shah@company.com` | `Demo@2026` | HR |
| Rahul Patil | `rahul.patil@company.com` | `Demo@2026` | Employee |
| Sneha Kulkarni, Arjun Mehta, Divya Nair, Karan Shah, Anita Desai | `first.last@company.com` | `Demo@2026` | Employee |
| Mohit Rao | `mohit.rao@company.com` | `Demo@2026` | Inactive: cannot sign in |

The demo data matches the design mockups and is dated relative to the day it is created: Rahul's recent days (Full Day,
Short Day, On Leave, Missed Checkout), his leave balances (Casual 10, Sick 5, Earned 12), five pending leave requests for HR,
people away today, the holidays and the notifications. It is created once and never touched again.

To start over, drop the `PmsDb` database and start the API again.

## Settings that must be supplied outside Development

`Jwt:Key` (at least 32 characters; the API refuses to start without it), `ConnectionStrings:Default`, `Cors:AllowedOrigins`,
and, for the first Admin, `Seed:AdminEmail` and `Seed:AdminPassword`. Demo data is created only when `Seed:SampleData` is true,
which is set in `appsettings.Development.json` only.
