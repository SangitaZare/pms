# PMS Backend: Swagger Test Checklist

Manual acceptance test for the whole API, done in Swagger UI. **251 checks**. Each has an ID (A1, B3 ...) so a
failure can be reported as "B3 failed: got 500".

How to read a line: `- [ ] **ID** action → expected result`. Tick the box when it behaves as written.

---

## 0. Before you start

**Start the API**

```bash
cd backend/src/Pms.Api
dotnet run --launch-profile https
```

Open **https://localhost:7148/swagger**. (If the browser warns about the certificate, run `dotnet dev-certs https --trust`
once, or continue past the warning.)

**Start from clean data (recommended).** Stop the API, then:

```bash
cd backend
dotnet ef database drop -p src/Pms.Infrastructure -s src/Pms.Api --force
```

Start the API again. It recreates the database, the Admin account and the demo data.

**Demo logins**

| Who | Email | Password | Role |
|---|---|---|---|
| Admin | `admin@pms.local` | `Admin@12345` | Admin (forced password change at first login) |
| Priya Shah | `priya.shah@company.com` | `Demo@2026` | HR |
| Rahul Patil | `rahul.patil@company.com` | `Demo@2026` | Employee |
| Sneha, Arjun, Divya, Karan, Anita | `first.last@company.com` | `Demo@2026` | Employee |
| Mohit Rao | `mohit.rao@company.com` | `Demo@2026` | Inactive |

**How to sign in inside Swagger**

1. Run `POST /api/auth/login` with the email and password. Copy the `accessToken` from the response.
2. Click **Authorize** (top right), paste the token **on its own** (Swagger adds "Bearer"), click Authorize, then Close.
3. To switch person, click Authorize → **Logout**, then paste the next token.
4. A token lasts **30 minutes**. If you start getting 401, log in again.

**IDs you will need.** Employee ids, leave ids and notification ids depend on your database. Look them up with
`GET /api/employees`, `GET /api/leaves/my`, `GET /api/notifications`. Department ids: `GET /api/departments`
(normally Engineering 1, Sales 2, Finance 3, Human Resources 4). Leave type ids: `GET /api/leave-types`
(normally Casual 1, Sick 2, Earned 3, Unpaid 4).

**Dates.** Demo data is dated from today, so use dates relative to **today** (`GET /api/attendance/today` shows today's date
in the `date` field). Write "next Monday", "next Tuesday" below as real `YYYY-MM-DD` values. Times in responses end in `Z`
(UTC); Swagger shows UTC, and the app will show IST (UTC + 5:30).

**What a good error looks like.** Every error should be JSON with `status`, `title`, `detail`, and for validation problems an
`errors` object keyed by field name (camelCase). **A 500 anywhere is always a bug. Report it.**

**Not testable by hand in Swagger** (covered by the automated tests instead): behaviour that depends on the real clock hitting
11:59 PM IST, weekend-only rules when today is a weekday, and "the same moment" races. A simulation of the 11:59 PM job is given
in section 6.

---

## 1. Swagger and security basics

- [ ] **A1** Open `/swagger`. The page loads, and shows groups: Auth, Employees, Departments, Attendance, Leaves, Calendar, Notifications, Dashboard, Settings.
- [ ] **A2** An **Authorize** button is present and accepts a pasted token.
- [ ] **A3** With **no token**, run `GET /api/auth/me` → **401**.
- [ ] **A4** With no token, run `GET /api/employees` → **401**. (Every endpoint except login and refresh needs a token.)
- [ ] **A5** With no token, run `GET /api/departments` → **401**.
- [ ] **A6** With no token, `POST /api/auth/login` with a correct login → **200** (login is open).
- [ ] **A7** Authorize with the text `garbage` and run `GET /api/auth/me` → **401**.
- [ ] **A8** Send a request with malformed JSON (e.g. `{` as the body of `POST /api/auth/login`) → **400**, not 500.
- [ ] **A9** In the response of any call, times such as `checkInUtc` or `appliedAtUtc` end with **`Z`**.

---

## 2. Auth

### Login and profile
- [ ] **B1** Login as Rahul → **200**. Response has `accessToken`, `refreshToken`, expiry times, and `user` with `employeeCode` `EMP0014`, `role` `Employee`, `department` `Engineering`, `mustChangePassword` `false`.
- [ ] **B2** Login with `RAHUL.PATIL@COMPANY.COM` (capitals) and the right password → **200** (email is not case-sensitive).
- [ ] **B3** Login with a wrong password → **401** `Invalid email or password.`
- [ ] **B4** Login with an email that does not exist → **401** with **exactly the same message** as B3 (no hint which part was wrong).
- [ ] **B5** Login with empty email and password → **400**, `errors` has both `email` and `password`.
- [ ] **B6** Login with `not-an-email` → **400**, `errors.email` is set.
- [ ] **B7** Login as inactive Mohit with the right password → **403**, `code` `account_inactive`, message mentions contacting HR.
- [ ] **B8** Authorize as Rahul, `GET /api/auth/me` → **200** with his profile.

### Forced password change (Admin's first login)
- [ ] **B9** Login as `admin@pms.local` / `Admin@12345` → **200**, `mustChangePassword` is **true**.
- [ ] **B10** Authorize as Admin. `GET /api/auth/me` → **200** (allowed).
- [ ] **B11** Still as Admin (before changing the password), `GET /api/employees` → **403**, `code` `password_change_required`.
- [ ] **B12** `POST /api/auth/change-password` with a **wrong** `currentPassword` → **400**, `errors.currentPassword`.
- [ ] **B13** Change password with `newPassword` `weak` → **400**, `errors.newPassword` lists several hints (length, uppercase, number, special).
- [ ] **B14** Change password with `confirmPassword` different from `newPassword` → **400**, `errors.confirmPassword`.
- [ ] **B15** Change password with `newPassword` equal to the current one → **400**, `errors.newPassword`.
- [ ] **B16** Change password correctly (e.g. `Admin@Final2026`) → **200**, new tokens returned and `mustChangePassword` is **false**.
- [ ] **B17** Authorize with the **new** `accessToken`. `GET /api/employees` → **200** now.
- [ ] **B18** Login with the **old** password → **401**. Login with the new one → **200**.

### Refresh and logout
- [ ] **B19** Login as Rahul. `POST /api/auth/refresh` with his `refreshToken` → **200**, a **different** `refreshToken` comes back.
- [ ] **B20** Use the **old** refresh token again (after waiting about 15 seconds) → **401**. (A used token never works twice.)
- [ ] **B21** `POST /api/auth/refresh` with `not-a-real-token` → **401**, not 500.
- [ ] **B22** `POST /api/auth/refresh` with an empty `refreshToken` → **400**.
- [ ] **B23** `POST /api/auth/logout` with Rahul's current refresh token → **204**. Run it again → **204** (harmless).
- [ ] **B24** After logout, `POST /api/auth/refresh` with that token → **401**.

### Lockout
- [ ] **B25** Login as Sneha with a wrong password **5 times** in a row → the 5th answer is **423** with `code` `account_locked` and "Try again in N minute(s)".
- [ ] **B26** Now login as Sneha with the **correct** password → still **423** (locked even for the right password).
- [ ] **B27** As HR (Priya), find Sneha's id (`GET /api/employees?search=sneha`), see `isLocked` is **true**, then `POST /api/employees/{id}/unlock` → **200**, `isLocked` **false**.
- [ ] **B28** Sneha can login again → **200**.

---

## 3. Employees and departments

Sign in as **Priya (HR)** unless it says otherwise.

### Reading
- [ ] **C1** `GET /api/departments` → **200**, 4 active departments, alphabetical.
- [ ] **C2** `GET /api/departments` as **Rahul** → **200** (any signed-in user).
- [ ] **C3** `GET /api/employees` as Priya → **200**, `total` is **9** (8 people plus Admin), items sorted by first name.
- [ ] **C4** `GET /api/employees` as **Rahul** → **403**.
- [ ] **C5** `GET /api/employees?search=rahul` → 1 result. Try `search=EMP0021` and `search=@company.com` (all 8). Search is not case-sensitive.
- [ ] **C6** `GET /api/employees?status=Inactive` → exactly **Mohit Rao**. `status=Active` → the other 8.
- [ ] **C7** `GET /api/employees?departmentId=1` → only Engineering people.
- [ ] **C8** `GET /api/employees?pageSize=3&page=2` → 3 items, correct `total`, no repeats from page 1.
- [ ] **C9** `GET /api/employees?pageSize=0` → **400**. `?pageSize=101` → **400**. `?page=0` → **400**. `?status=Nope` → **400**.
- [ ] **C10** `GET /api/employees/{id}` with Rahul's id → full details. With `999999` → **404**. With `abc` → **404** (not 500).

### Creating
Body used below (change what each check says):
```json
{ "firstName": "Aisha", "lastName": "Khan", "email": "aisha.khan@company.com", "mobile": "98765 43210",
  "departmentId": 1, "designation": "Product Designer", "dateOfJoining": "2026-11-03",
  "dateOfBirth": "1999-03-15", "role": "Employee" }
```
- [ ] **C11** Create with the body above → **201**. Response has `temporaryPassword` (12 characters), `employee.employeeCode` is the next free code, `mobile` is `9876543210` (spaces removed), `email` is lowercase, `mustChangePassword` **true**, `isActive` **true**.
- [ ] **C12** Login as Aisha with the temporary password → **200**, `mustChangePassword` **true**. Any other endpoint she calls → **403**; she must change her password first.
- [ ] **C13** Create the **same email** again (also try `AISHA.KHAN@COMPANY.COM`) → **400**, `errors.email`.
- [ ] **C14** Create with every field wrong at once (empty firstName, `lastName` `x`, email `bad`, mobile `123`, `departmentId` 0, empty designation, `dateOfJoining` 40 days ahead, `dateOfBirth` making them 17, role `Boss`) → **400** and **all** those fields appear in `errors` together.
- [ ] **C15** Mobile `5876543210` (starts with 5) → **400**. Mobile `9876543210` → fine.
- [ ] **C16** First name `Rahul2` → **400**. First name `O'Brien` and `Mary Ann` → fine.
- [ ] **C17** `dateOfBirth` exactly 18 years ago today → accepted. One day later → **400**.
- [ ] **C18** `departmentId` `9999` → **400**, `errors.departmentId`.
- [ ] **C19** `role` `Admin` → **400** (Admin accounts cannot be created here).
- [ ] **C20** As Priya (HR), create with `role` `HR` → **403**. As **Admin**, create with `role` `HR` → **201**.
- [ ] **C21** Create as Rahul → **403**.

### Editing and managing
- [ ] **C22** `PUT /api/employees/{id}` for Rahul: change `designation` → **200**, change visible in `GET`.
- [ ] **C23** `PUT` changing Rahul's `email` to a new one → **200**. Login with the **new** email works, the old one gives **401**.
- [ ] **C24** `PUT` using another employee's email → **400**, `errors.email`.
- [ ] **C25** As HR, `PUT` an **HR** or **Admin** account → **403**. (HR manages only plain Employees; Admin manages everyone.)
- [ ] **C26** As HR, `PUT` Rahul with `role` `HR` → **403** (only Admin changes roles). As Admin → **200**, and Rahul's old sessions stop working.
- [ ] **C27** `PATCH /api/employees/{id}/status` `{"isActive": false}` for Karan → **200**, `isActive` false. Karan can no longer login (**403**). Set it back to `true` → he can.
- [ ] **C28** HR deactivating **themselves** (Priya's own id) → **422**. HR deactivating the Admin → **403**.
- [ ] **C29** `POST /api/employees/{id}/reset-password` for Rahul → **200**, new `temporaryPassword`. The old password stops working; the new one works but forces a change.
- [ ] **C30** HR reset-password on the **Admin** → **403**. On themselves → **422**.
- [ ] **C31** `POST .../unlock` on a not-locked person → **200** (harmless).

---

## 4. Attendance

Sign in as **Rahul** for the employee actions. Rahul's demo history is already there, but **today starts clean**.

### The employee's day
- [ ] **D1** `GET /api/attendance/today` → **200**, `state` `NotCheckedIn`, `requiredMinutes` **480**, `remainingMinutes` **480**.
- [ ] **D2** `POST /api/attendance/check-in` → **200**, `state` `Working`, `status` `InProgress`, `checkInUtc` filled, ends with `Z`.
- [ ] **D3** `POST /api/attendance/check-in` again → **422**, `code` `already_checked_in`.
- [ ] **D4** `POST /api/attendance/breaks/end` while no break runs → **422**, `code` `no_running_break`.
- [ ] **D5** `POST /api/attendance/breaks/start` with `{"type": "Lunch"}` → **200**, `state` `OnBreak`, the break has `isRunning` true and `limitMinutes` **45**.
- [ ] **D6** Start another break `{"type": "Tea"}` while one runs → **422**, `code` `break_running`.
- [ ] **D7** `breaks/start` with `{"type": "Nap"}` → **400**. With `{}` → **400** or **422** (never silently a default).
- [ ] **D8** `POST /api/attendance/breaks/end` → **200**, `state` `Working`, the break is no longer running and has `minutes`.
- [ ] **D9** Start `Personal` break, then `GET /api/attendance/today` twice a few seconds apart: `workedSeconds` does **not** grow while on break. End the break; it grows again.
- [ ] **D10** `GET /api/attendance/today` while working shows `expectedLeaveTimeUtc` and `remainingMinutes` that fit (about 8h from check-in plus break time).
- [ ] **D11** `POST /api/attendance/check-out` with an **empty body** straight away → **409**, `code` `confirmation_required`, `detail` reads like: *"You have worked 0m. Today will be marked Absent. Check out anyway?"*, plus `workedMinutes` and `projectedStatus`.
- [ ] **D12** `GET /api/attendance/today` again → still `Working` (asking changed nothing).
- [ ] **D13** `POST /api/attendance/check-out` with `{"confirmShortDay": true}` → **200**, `state` `CheckedOut`, `status` `Absent`, `checkOutUtc` filled.
- [ ] **D14** Check in again → **422**. Start a break → **422**, `code` `already_checked_out`. Check out again → **422**.

(Day status limits to try with a second person, if you can wait: under 4h = Absent, 4h to under 6h = Half Day, 6h to under 8h = Short Day, 8h or more = Full Day with **no** confirmation question.)

- [ ] **D15** As **Admin**, `GET /api/attendance/today` → **403** (Admin does not clock in).
- [ ] **D16** As Priya (HR), check in and out works like for an employee → **200**.

### Timesheet
- [ ] **D17** `GET /api/attendance/my?month=YYYY-MM` (current month), as Rahul → rows newest first, with today's row, weekends shown as `HolidayWeekend`, a summary with counts and `totalWorkedMinutes`.
- [ ] **D18** The previous month (the demo days live there if today is early in the month) shows **FullDay, ShortDay, OnLeave, MissedCheckout, FullDay** for the seeded days. A Full Day shows worked `483` (8h 03m) with `breakMinutes` `62`.
- [ ] **D19** The **MissedCheckout** row has `checkOutUtc` **null** and `workedMinutes` **null**.
- [ ] **D20** `my?month=2026-13`, `my?month=abc`, `my?month=2026-1` → **400**, `errors.month`.
- [ ] **D21** `my` with no month → current month. A far-future month (`2030-01`) → empty rows.

### HR views (sign in as Priya)
- [ ] **D22** `GET /api/attendance/live` → **200**. `summary` has `activeEmployees` **7**, and the counts add up. **System Admin is not in the rows.**
- [ ] **D23** Rahul's row shows `CheckedOut` (after D13). `?search=sneha` → 1 row. `?departmentId=1` → Engineering people only.
- [ ] **D24** `GET /api/attendance/live` as Rahul → **403**.
- [ ] **D25** `GET /api/attendance/report?from=<10 days ago>&to=<today>&pageSize=100` → rows include seeded `FullDay`, `ShortDay`, `MissedCheckout`, and also `Absent`/`OnLeave` days that have **no record** (their `recordId` is null).
- [ ] **D26** Report with `status=MissedCheckout` → only those. With `employeeId=<Rahul>` → only his.
- [ ] **D27** Report with `from` after `to` → **400**. A range longer than **93 days** → **400**. No dates → **400**. As Rahul → **403**.
- [ ] **D27a** `GET /api/attendance/export?from=<10 days ago>&to=<today>` as Priya → **200**, `Content-Type` `text/csv`, downloads `attendance_<from>_to_<to>.csv`. It opens in Excel with the header `Employee code, Employee, Date, Check in (IST), Check out (IST), Break (h:mm), Worked (h:mm), Worked (hours), Status, Corrected by HR, Break limit exceeded`, and the **same number of rows as the D25 report total** (not just one page). Times are IST.
- [ ] **D27b** Export with `status=Absent` or `employeeId=<Rahul>` → only those rows. A range longer than **93 days** or `from` after `to` → **400**. As Rahul → **403**. Without a token → **401**.
- [ ] **D28** `GET /api/attendance/{id}` with a record id (from the report) → breaks and `corrections` list. Unknown id → **404**.

### Corrections (as Priya)
Use the **MissedCheckout** record from D25. Body:
```json
{ "checkIn": "<that day>T09:20:00+05:30", "checkOut": "<that day>T18:20:00+05:30",
  "breaks": [{ "type": "Lunch", "start": "<that day>T13:00:00+05:30", "end": "<that day>T13:40:00+05:30" }],
  "reason": "Forgot to check out, confirmed with manager" }
```
- [ ] **D29** `PUT /api/attendance/{id}/correction` with the body → **200**, `isCorrected` true, `status` recomputed (`FullDay`), `workedMinutes` **500**, one entry in `corrections` showing the old and new values and the reason.
- [ ] **D30** Priya's correction notified Rahul: as Rahul, `GET /api/notifications` has *"Your check-out on … was corrected to 6:20 PM"* (or a general "corrected by HR" message if several things changed).
- [ ] **D31** Send the **same** correction again → **422**, `code` `no_changes`.
- [ ] **D32** Reason `short` → **400**, `errors.reason`. Empty reason → **400**.
- [ ] **D33** `checkOut` before `checkIn` → **400**. `checkOut` in the future → **400**. A day longer than 24h → **400**.
- [ ] **D34** Two **overlapping** breaks, or a break outside check-in/out → **400**, `errors.breaks`.
- [ ] **D35** `checkIn` on a **different date** than the record → **400**, `errors.checkIn` ("Check-in must be on …").
- [ ] **D36** As **Rahul** → **403**. As **Admin** → allowed.
- [ ] **D37** As Priya, try to correct **Priya's own** attendance record → **403** ("You cannot correct your own attendance").
- [ ] **D38** Correcting **today's still-running** day (check in with another person, do not check out) → **422**, `code` `day_in_progress`.

---

## 5. Leaves

IDs: leave types normally Casual 1, Sick 2, Earned 3, Unpaid 4. Use **future weekdays** for the dates ("next Mon").

### Types and balance
- [ ] **E1** `GET /api/leave-types` as Rahul → 4 types. Casual 12, Sick 6 with `maxBackDays` 7, Earned 12 with `allowHalfDay` false, Unpaid `annualQuota` null.
- [ ] **E2** `GET /api/leaves/balance` as Rahul (before you have applied for anything) → Casual `available` **10**, Sick **5**, Earned **12**, Unpaid `available` null. `year` is the current year.
- [ ] **E3** `balance?year=1999` → **400**. `balance?year=2025` → **200** (zero used).
- [ ] **E4** `GET /api/leaves/balance` as **Admin** → **403**.

### Calculating
- [ ] **E5** `GET /api/leaves/calculate?from=<Friday>&to=<next Monday>&halfDay=false&leaveTypeId=1` → `workingDays` **2**, `skippedDays` **2**, `availableAfter` = available − 2.
- [ ] **E6** `calculate` with `halfDay=true` on one weekday → `workingDays` **0.5**. On a Saturday → `workingDays` **0**.
- [ ] **E7** `calculate` with `to` before `from` → **400**. With no dates → **400**.
- [ ] **E8** `calculate` over many weeks with `leaveTypeId=1` → `exceedsBalance` **true**; over 30+ working days → `exceedsMaxDays` **true**.

### Applying (as Rahul)
Body:
```json
{ "leaveTypeId": 1, "fromDate": "<future weekday>", "toDate": "<future weekday>", "isHalfDay": false,
  "halfDaySession": null, "reason": "Family function next week" }
```
- [ ] **E9** Apply for 2 working days → **201**, `status` `Pending`, `totalDays` 2, `canCancel` true.
- [ ] **E10** As HR, `GET /api/notifications` shows *"Rahul Patil applied for 2 days Casual Leave (… )"*.
- [ ] **E11** Apply for dates that **overlap** E9 → **422**, `code` `leave_overlap`.
- [ ] **E12** Apply with a **past** date for Casual Leave → **400**, `errors.fromDate`.
- [ ] **E13** Sick Leave (`leaveTypeId` 2) dated a **weekday 1 to 2 days ago** that is not Rahul's existing demo sick day (see `GET /api/leaves/my`) → **201**. Dated **10 days ago** → **400** ("can be applied up to 7 days back").
- [ ] **E14** Apply for **a weekend only** → **400**.
- [ ] **E15** More working days than the balance (e.g. 15 Casual) → **422**, `code` `insufficient_balance`, message states days available and days needed.
- [ ] **E16** Unpaid Leave (`leaveTypeId` 4) of **31** working days → **400** (max 30). Exactly 30 → **201**.
- [ ] **E17** `fromDate` Dec 29 to `toDate` Jan 2 (across a year) → **400** "cannot span two calendar years".
- [ ] **E18** Half day: `"isHalfDay": true`, same from/to, `"halfDaySession": "FirstHalf"` → **201**, `totalDays` **0.5**.
- [ ] **E19** Half day **without** a session → **400**. Half day with different from/to → **400**. Half day for **Earned** (type 3) → **400**.
- [ ] **E20** Reason shorter than 10 characters → **400**. Longer than 500 → **400**.
- [ ] **E21** Unknown `leaveTypeId` (99) → **400**. Empty body → **400**.
- [ ] **E22** `GET /api/leaves/balance` now shows the pending days under `pending` and a lower `available`.
- [ ] **E23** `GET /api/leaves/my` → only Rahul's requests, newest first. With `?year=2025` → filtered.

### Cancelling (as Rahul)
- [ ] **E24** `POST /api/leaves/{id}/cancel` on a pending request → **200**, `status` `Cancelled`, the days return to the balance.
- [ ] **E25** Cancel it again → **422**, `code` `not_pending`. Cancel an **approved** request → **422**.
- [ ] **E26** As **Sneha**, cancel Rahul's request → **403**. Unknown id → **404**.
- [ ] **E27** As HR, `GET /api/notifications` shows *"Rahul Patil cancelled their leave for …"*.

### HR decisions (as Priya)
- [ ] **E28** `GET /api/leaves?status=Pending` → the 5 demo requests (plus any you made), **oldest first**.
- [ ] **E29** `GET /api/leaves?status=Pending` as Rahul → **403**. `?pageSize=0` → **400**. `?status=Nope` → **400**. `?employeeId=<Rahul>` filters.
- [ ] **E30** `POST /api/leaves/{id}/reject` with `{}` → **400**, `errors.comment`. With no body → **400**.
- [ ] **E31** Reject with `{"comment": "project deadline"}` → **200**, `status` `Rejected`, `reviewedBy` `Priya Shah`.
- [ ] **E32** As the employee, `GET /api/notifications` shows *"Your leave for … was rejected: project deadline"*, and the balance days are back.
- [ ] **E33** `POST /api/leaves/{id}/approve` with `{"comment": "Enjoy"}` → **200**, `status` `Approved`. The employee gets *"Your Casual Leave for … was approved"*.
- [ ] **E34** Approve with **no body** → works (comment is optional) on a pending request.
- [ ] **E35** Approve or reject an already-decided request → **422**, `code` `not_pending`.
- [ ] **E36** As **Rahul**, approve anything → **403**.
- [ ] **E37** As Priya, apply for her own leave, then try to approve it → **403**, `code` `own_leave`. As **Admin**, approve it → **200**. (The Admin was also notified when Priya applied.)
- [ ] **E38** `POST /api/leaves/{id}/revoke` on an **approved, future** leave → **200**, `status` `Cancelled`. The employee is told *"… was cancelled by HR"* (with your optional comment).
- [ ] **E39** Revoke a **pending** request → **422** `not_approved`. Revoke leave that **starts today or earlier** → **422** `leave_started`. Revoke your **own** leave → **403**.

### Leave types (Admin)
- [ ] **E40** `PUT /api/leave-types/1` as Priya → **403**.
- [ ] **E41** As Admin, `PUT /api/leave-types/1` with `{"name":"Casual Leave","annualQuota":15,"isPaid":true,"allowHalfDay":true,"maxBackDays":0,"isActive":true}` → **200**. Rahul's `GET /api/leaves/balance` now shows quota **15** straight away.
- [ ] **E42** Paid type with `annualQuota` null → **400**. Quota `-1`, `400`, or `12.3` → **400** (half-day steps only).
- [ ] **E43** Name equal to another type (any case) → **400**. Unknown id → **404**.
- [ ] **E44** Set Earned Leave `isActive` false → Rahul's `GET /api/leave-types` no longer lists it, Admin's still does. Set it back to true afterwards.
- [ ] **E45** Put Casual back to quota **12**.

---

## 6. The 11:59 PM missed-checkout job (simulation)

The job closes any day still open after 11:59 PM IST. To see it work without waiting for midnight:

1. As **Sneha**, `POST /api/attendance/check-in`, then start a `Personal` break (leave it running).
2. Run in SQL (replace the id with Sneha's `AttendanceRecords.Id`; `sqlcmd -S .\SQLEXPRESS -d PmsDb -E -C -I`):
   ```sql
   UPDATE AttendanceRecords SET WorkDate = DATEADD(day,-1,WorkDate), CheckInUtc = DATEADD(day,-1,CheckInUtc) WHERE EmployeeId = <Sneha id> AND Status = 'InProgress';
   UPDATE AttendanceBreaks SET StartUtc = DATEADD(day,-1,StartUtc) WHERE EndUtc IS NULL;
   ```
3. Wait up to **1 minute** (the job runs every minute).

- [ ] **F1** Sneha's record now has `status` `MissedCheckout` (`GET /api/attendance/my` for her), `checkOutUtc` and `workedMinutes` empty.
- [ ] **F2** The running break was **ended** (it is no longer running) at the cutoff time.
- [ ] **F3** Sneha has a notification *"You did not check out on …"*.
- [ ] **F4** Priya (HR) has *"Sneha Kulkarni did not check out on …"*.
- [ ] **F5** Wait another minute: **no duplicate** notifications.
- [ ] **F6** As Sneha, `GET /api/attendance/today` → `NotCheckedIn` (a clean new day). She can check in.
- [ ] **F7** HR can fix it with a correction (see D29).

---

## 7. Calendar

### Reading
- [ ] **G1** `GET /api/calendar?from=<1st of this month>&to=<last day>` as Rahul → **200**. Includes holidays/events and **birthdays** and **work anniversaries** of other people.
- [ ] **G2** **Privacy:** in that response, **no** `dateOfBirth` field and **no birth year** anywhere. Birthdays have the date in **this** year.
- [ ] **G3** Rahul sees **only his own** approved leave (items of kind `Leave`, all with his `employeeId`). Sign in as Sneha: only hers. As **Priya (HR)** and as **Admin**: everyone's approved leave. **Pending, rejected and cancelled leave never appears** for anyone.
- [ ] **G4** `from` after `to` → **400**. Range longer than 93 days → **400**. No dates → **400**. `from=garbage` → **400**.
- [ ] **G5** `GET /api/calendar/upcoming?take=5` → holidays and events, soonest first, none in the past, no leave or birthdays.
- [ ] **G6** `upcoming?kind=Holiday` → holidays only. `kind=Leave` → **400**. `take=0` → **400**. `take=21` → **400**.

### Adding, editing, deleting (as Priya)
Body:
```json
{ "title": "Founders Day", "type": "Holiday", "startDate": "<future date>", "endDate": "<future date>", "description": "Company holiday" }
```
- [ ] **G7** `POST /api/calendar/events` as **Rahul** → **403**.
- [ ] **G8** As Priya → **201**, `createdBy` `Priya Shah`, `datesLocked` false.
- [ ] **G9** Everyone **except Priya** got a notification *"New holiday: Founders Day, …"* (check Rahul, Sneha, and Admin; Priya has none).
- [ ] **G10** Add the **same** item again (also with different capitals) → **400**, `errors.title`.
- [ ] **G11** Title `ab` → **400**. Title of 101 characters → **400**. `endDate` before `startDate` → **400**. `type` `Party` → **400**. A range over 60 days → **400**. Empty body → **400**.
- [ ] **G12** **Holiday changes leave counts:** Rahul has a pending 2-day Casual leave (e.g. next Mon–Tue). Add a holiday on that Tuesday → `GET /api/leaves/my` now shows `totalDays` **1** and the balance gives the day back. Move or delete that holiday → back to **2**.
- [ ] **G13** `PUT /api/calendar/events/{id}` as Priya (change title/description) → **200**. As Rahul → **403**. Unknown id → **404**.
- [ ] **G14** `DELETE /api/calendar/events/{id}` on an upcoming holiday → **204**. Again → **404**. As Rahul → **403**.
- [ ] **G15** **Started holidays are protected:** add a holiday dated **yesterday** → **201**, `datesLocked` **true**. Try to change its dates, or delete it → **422**, `code` `holiday_started`. Changing just its **title** → **200**.
- [ ] **G16** After G15, the timesheet of any employee shows yesterday as `HolidayWeekend`, not `Absent`.

---

## 8. Notifications

Use Rahul (he has 2 unread from the demo data, more from your tests).

- [ ] **H1** `GET /api/notifications/unread-count` → a number that matches what you see unread. Without a token → **401**.
- [ ] **H2** `GET /api/notifications` → newest first, each with `type`, `title`, `message`, `link`, `isRead`, `createdAtUtc` (`Z`). Only **Rahul's own**.
- [ ] **H3** `?unreadOnly=true` → only unread. `?pageSize=2&page=2` → no overlap with page 1, correct `total`. A page beyond the end → empty list, **200**.
- [ ] **H4** `?pageSize=0`, `?page=0`, `?unreadOnly=maybe` → **400**.
- [ ] **H5** `POST /api/notifications/{id}/read` → **200**, `isRead` true, unread count drops by 1. Run it again → **200**, count unchanged.
- [ ] **H6** Mark **someone else's** notification (take an id from Priya's list) as Rahul → **404** (same as an unknown id), and it stays unread for her.
- [ ] **H7** `POST /api/notifications/999999/read` → **404**. `.../abc/read` → **404**.
- [ ] **H8** `POST /api/notifications/read-all` → **200**, `marked` equals how many were unread; unread count is **0**; the list **still has** all the history.
- [ ] **H9** `read-all` again → `marked` **0**.
- [ ] **H10** Admin has a bell too: `GET /api/notifications` as Admin → **200**.
- [ ] **H11** Producers: confirm these each created the right notification for the right person: leave applied (HR), approved/rejected (employee), cancelled by employee (HR), revoked (employee), attendance corrected (employee), missed checkout (employee + HR), holiday added (everyone but the author).

---

## 9. Dashboards

### Employee dashboard (Rahul)
- [ ] **I1** `GET /api/dashboard/employee` → **200**. Contains `today`, `week`, `leaveBalances`, `totalLeaveAvailable`, `pendingLeaveRequests`, `upcomingHolidays`, `recentLeaveRequests`.
- [ ] **I2** `today` matches `GET /api/attendance/today` (same state).
- [ ] **I3** `week` runs **Monday to Friday** of this week (5 days). Past days have a status, **today** has `isToday` true, future days have `isFuture` true and no status. `targetMinutes` is 480 a day; a holiday or leave day has target **0**.
- [ ] **I4** `totalLeaveAvailable` equals the sum of Casual + Sick + Earned availability. `pendingLeaveRequests` matches the pending count in `GET /api/leaves/my`.
- [ ] **I5** `upcomingHolidays` has at most **3** and only **holidays** (no events).
- [ ] **I6** `recentLeaveRequests` has at most **5**, newest first.
- [ ] **I7** As **Admin** → **403**. As **Priya (HR)** → **200** (HR use it for their own attendance). No token → **401**.

### HR dashboard (Priya)
- [ ] **I8** `GET /api/dashboard/hr` → **200**. Contains `tiles`, `liveAttendance`, `pendingRequests`, `onLeaveToday`, `onLeaveThisWeek`, `upcomingHolidays`, `upcomingBirthdays`, `upcomingAnniversaries`, `myToday`.
- [ ] **I9** `tiles`: `activeEmployees` **7**, and `pendingLeaveRequests` equals the Pending total in `GET /api/leaves?status=Pending`.
- [ ] **I10** `pendingRequests` has at most **5**, oldest first, while the tile shows the full count.
- [ ] **I11** On a weekday, `onLeaveToday` shows the people with approved leave today (demo: Divya Nair and Anita Desai). On a **weekend or holiday** it is **empty**, and `tiles.isNonWorkingDay` is true.
- [ ] **I12** `?search=sneha` → `liveAttendance` has 1 row, but the **tiles are unchanged**. `?departmentId=999` → empty table, **200**. `?search=` + 101 characters → **400**.
- [ ] **I13** `myToday` is present for Priya, and **null** when called as **Admin** (Admin gets **200**).
- [ ] **I14** As **Rahul** → **403**.

---

## 10. Settings (Admin only)

- [ ] **J1** `GET /api/settings` without a token → **401**; as Rahul → **403**; as Priya → **403**.
- [ ] **J2** As Admin → **200** with the defaults `{ requiredWorkMinutes: 480, shortDayMinutes: 360, halfDayMinutes: 240, lunchLimitMinutes: 45, teaLimitMinutes: 15 }`.
- [ ] **J3** `PUT /api/settings` with `{ "requiredWorkMinutes": 420, "shortDayMinutes": 300, "halfDayMinutes": 180, "lunchLimitMinutes": 60, "teaLimitMinutes": 10 }` → **200**, values returned, and a later `GET` shows them.
- [ ] **J4** Effect is immediate: as an employee, `GET /api/attendance/today` shows `requiredMinutes` **420**, and a newly started Tea break shows `limitMinutes` **10** (and Lunch **60**).
- [ ] **J5** `shortDayMinutes` equal to or above `requiredWorkMinutes` → **400** on `shortDayMinutes`.
- [ ] **J6** `halfDayMinutes` equal to or above `shortDayMinutes` → **400** on `halfDayMinutes`.
- [ ] **J7** `requiredWorkMinutes` 5000 (or below 60) → **400**. `lunchLimitMinutes` 0 or 241 → **400**. `teaLimitMinutes` 0 or 121 → **400**.
- [ ] **J8** `{}` as the body → **400** listing every field. Text where a number is expected → **400**. No body → **400**.
- [ ] **J9** After the failed updates, `GET /api/settings` is **unchanged** from J3.
- [ ] **J10** Restore the defaults (J2 values) → **200**.

---

## 11. Cross-cutting checks

- [ ] **K1a** `GET /api/work-rules` as Rahul, Priya and the Admin → **200** with `requiredWorkMinutes`, `shortDayMinutes`, `halfDayMinutes`, `lunchLimitMinutes`, `teaLimitMinutes` (the same values as `GET /api/settings`, which stays **403** for Rahul and Priya). Without a token → **401**. After the Admin changes a value in `PUT /api/settings`, the Help page quotes the new number.
- [ ] **K1** **Roles at a glance** (each must be 403 for the wrong person): Employee on `/api/employees`, `/api/attendance/live`, `/api/attendance/report`, `/api/leaves` (list), `/api/dashboard/hr`, `POST /api/calendar/events`; HR on `/api/settings` and `PUT /api/leave-types/{id}`; Admin on `/api/attendance/today`, `/api/leaves/balance`, `/api/dashboard/employee`.
- [ ] **K2** **Not found:** unknown ids on `GET /api/employees/{id}`, `GET /api/attendance/{id}`, leave approve/reject/revoke/cancel, calendar `PUT/DELETE`, notification `read` → all **404**, never 500.
- [ ] **K3** **Validation shape:** pick five different 400 responses. Each is JSON with `errors.<fieldName>` in camelCase and a readable message under it.
- [ ] **K4** **Rate limit:** send `POST /api/auth/login` about **70 times in a minute** with an email that does **not exist** (so no real account gets locked; use a quick script or repeat the call) → eventually **429** "Too many attempts". After a minute it works again. (In Development the limit is 60 per minute.)
- [ ] **K5** **Logs:** open the newest file in `backend/src/Pms.Api/logs/`. After everything above there should be **no `[ERR]` lines** except any deliberate ones you caused. Expected problems (400, 403, 404, 409, 422) appear as normal information lines, not errors.
- [ ] **K6** **Restart safety:** stop and start the API. Your data is still there, the demo data was **not** created a second time (still 9 employees plus anything you added), and you can login again.
- [ ] **K7** **Swagger text:** read the summary line under at least 10 endpoints. Each explains in plain words what it does and who can call it.

---

## 12. Announcements

Log in as Priya (HR) unless it says otherwise. Delete what you create when you finish.

- [ ] **L1** `GET /api/announcements` as Rahul with nothing posted → **200** and `[]`.
- [ ] **L2** `POST /api/announcements` as Priya with `{ "title": "Office closed Friday", "body": "Closed for maintenance.
Work from home.", "isPinned": false, "expiresOn": null }` → **201**. `createdBy` is `Priya Shah`, `isExpired` false, and the line break in `body` is kept.
- [ ] **L3** As Rahul, `GET /api/notifications` → a new `Announcement` notification, title `New announcement`, message `New announcement: Office closed Friday`, link `/announcements`. Priya (the author) got **none**. An inactive employee got none.
- [ ] **L4** `POST` a second one with `"isPinned": true`. `GET /api/announcements` → the **pinned one comes first**, then newest first. `take=1` returns only the first. `take=0` or `take=101` → **400**.
- [ ] **L5** `POST` with `expiresOn` set to **yesterday** → **400** with `errors.expiresOn`. With **today** → **201**. A title of 2 characters → **400** `errors.title`. An empty or spaces-only `body` → **400** `errors.body`. A `body` over 2000 characters → **400**.
- [ ] **L6** `PUT /api/announcements/{id}` as Priya (or the Admin, even for one Priya posted) changes the text, `isPinned` and `expiresOn` (set it back to `null` to clear the end date) → **200**. **No new notification** is created. Unknown id → **404**.
- [ ] **L7** **Expiry:** an announcement with `expiresOn` = today is still listed today and disappears the next day (IST). As Priya, `GET /api/announcements?includeExpired=true` also lists the expired ones with `isExpired` true. As Rahul the same request **ignores** `includeExpired` and lists only current ones.
- [ ] **L8** `DELETE /api/announcements/{id}` as Priya → **204**, and it is gone from the list. Unknown id → **404**. As Rahul, `POST`, `PUT` and `DELETE` → **403**. Without a token → **401**.

---

## 13. Correction requests

Employees (and HR, for their own days) ask for a day to be corrected; HR or Admin decides. Use Rahul for the employee steps and Priya for HR.
You need a finished day of Rahul's from the last 30 days: use its `recordId` from `GET /api/attendance/my`.

- [ ] **M1** `POST /api/correction-requests` as Rahul with `{ "attendanceRecordId": <id>, "checkIn": "<day>T09:30:00+05:30", "checkOut": "<day>T18:30:00+05:30", "reason": "Forgot to check out, left at 6:30 PM" }` → **201**, `status` `Pending`, `originalCheckInUtc`/`originalCheckOutUtc` are what the day had, `requestedCheckOutUtc` is what you sent. The day itself is **unchanged**.
- [ ] **M2** As Priya, `GET /api/notifications` → `CorrectionRequested`: "Rahul Patil asked to correct their attendance on <d MMM>", link `/hr/corrections`. The Admin got **none** (the Admin is told only when HR make a request). Rahul got none.
- [ ] **M3** Rules, each → the code shown: the same day again → **422** `request_pending`; today's still-open day → **422** `day_in_progress`; a day more than 30 days old → **422** `too_old`; the exact times already recorded → **422** `no_changes`; someone else's record → **403**; unknown record → **404**; check-in on a different date, check-out before check-in or in the future, a reason under 10 or over 400 characters → **400** with `errors.<field>`; times that leave a recorded break outside them → **400** `errors.checkOut`. An 11th waiting request → **422** `too_many_pending`.
- [ ] **M4** `GET /api/correction-requests/my` as Rahul → his requests only, newest first. `POST /api/correction-requests/{id}/cancel` on a pending one → **200** `Cancelled`; again → **422** `not_pending`; as someone else → **403**. After a cancel he can ask for that day again.
- [ ] **M5** As Priya, `GET /api/correction-requests?status=Pending` → the queue, **oldest first**, with `employeeName`, the original and requested times, `recordStatus` and the `reason`. `pageSize` 0 or 101, or an unknown `status` → **400**. As Rahul → **403**.
- [ ] **M6** `POST /api/correction-requests/{id}/approve` as Priya (optional `{ "comment": "Checked the door log" }`) → **200** `Approved`, `reviewedBy` Priya. Now `GET /api/attendance/{recordId}`: the day has the requested times, the **same breaks**, `workedMinutes` and `status` recalculated, `isCorrected` true, and one `corrections` entry whose reason starts `Employee request:`. As Rahul, `GET /api/notifications` → exactly one new notice, `CorrectionApproved` ("Your correction request for <d MMM> was approved: Checked the door log"), and **no** extra "Attendance corrected".
- [ ] **M7** Approve again → **422** `not_pending`. If HR have moved a break outside the requested times, approving → **422** `breaks_outside_times`; if the day already has exactly those times → **422** `no_changes`. In both cases the request stays `Pending` and the day is unchanged. Unknown id → **404**.
- [ ] **M8** `POST .../reject` with `{ "comment": "The door log shows you left at 5 PM" }` → **200** `Rejected`, the day is **unchanged**, and Rahul gets `CorrectionRejected` with that comment. A missing, blank or 2-character comment → **400** `errors.comment`.
- [ ] **M9** **Not your own:** make a request as Priya for one of Priya's finished days, then as Priya approve or reject it → **403** `own_request`; as the Admin approve it → **200**. The Admin is the one who got the notification when Priya asked.
- [ ] **M10** Roles: Rahul on the list, approve and reject → **403**; the Admin on create, `my` and cancel → **403** (the Admin does not clock in); no token → **401**.

---

## 14. Late arrivals

A check-in after the cut-off time of day (IST, to the minute; default 9:45 AM) is a late mark. It is stored on the day at check-in.

- [ ] **N1** `GET /api/settings` as the Admin and `GET /api/work-rules` as anyone signed in include `lateAfterMinutes` (default **585**, which is 9:45 AM). `PUT /api/settings` with `lateAfterMinutes` **630** → **200** and it reads back; **359** or **1441** → **400** `errors.lateAfterMinutes`; **1440** (midnight) → **200**, which turns late marks off.
- [ ] **N2** As Rahul, check in **after** the cut-off (set `lateAfterMinutes` to a time earlier than now, or use a day when you are past 9:45 AM): `GET /api/attendance/today` has `isLate` **true**. Check in **before** it: `isLate` false. A check-in at exactly 9:45 (any seconds) is **not** late; 9:46 is.
- [ ] **N3** Never late: a check-in on a **weekend or holiday**, on a day of **approved full-day leave**, or on a day with **approved first-half leave**. A day with **second-half** leave is still late if you arrive after the cut-off.
- [ ] **N4** `GET /api/attendance/my?month=...` as Rahul: late days have `isLate` true, and `summary.lateDays` is the count.
- [ ] **N5** As Priya, `GET /api/attendance/report?from=...&to=...` rows carry `isLate`. Add `lateOnly=true` → **only** late rows, and no Absent/On Leave days worked out from the calendar. `GET /api/attendance/export` with the same `lateOnly` → a CSV with a `Late` column (after `Status`) and only those rows.
- [ ] **N6** `GET /api/attendance/late-summary?month=2026-11` as Priya → one row per employee with attendance that month: `daysWorked`, `lateDays`, `department`, most late days first; `lateAfterMinutes` is the current cut-off. Weekend/holiday work (Extra Day) is not counted. No `month` → the current month. `month=November` → **400**. As Rahul → **403**. Without a token → **401**.
- [ ] **N7** A mark is decided at check-in: change `lateAfterMinutes` afterwards and **existing days keep their mark**. When HR correct a day (`PUT /api/attendance/{id}/correction`) or approve a correction request, the mark is worked out again from the **new check-in time** with the current setting.

---

## 15. Profile pictures

One picture per employee, JPG, PNG or WebP, up to 2 MB. In Swagger, `PUT /api/employees/{employeeId}/photo` takes a multipart form field named `file`. The type is read from the file's first bytes, not from its name or the label the browser sends.

- [ ] **O1** As Rahul, `GET /api/employees/{Meera's id}/photo` when she has no picture → **404**. Without a token, all of `GET`, `PUT` and `DELETE` on `/api/employees/{id}/photo` → **401**.
- [ ] **O2** As Rahul, `PUT /api/employees/{Rahul's id}/photo` with a real JPG → **200** `{ "photoVersion": <number> }`. Then `GET` the same URL → **200**, the image, `Content-Type` `image/jpeg`, header `X-Content-Type-Options: nosniff`. A PNG and a WebP are also **200** and come back with their own `Content-Type`.
- [ ] **O3** The version is carried everywhere: `GET /api/auth/me` (as Rahul), `GET /api/employees/{id}` and the `GET /api/employees` list (as Priya) all show `photoVersion` equal to the number from O2. Someone with no picture has `photoVersion` **null**. The list's `total` is unchanged.
- [ ] **O4** Refused with **400** and `errors.photo`: an SVG file; a GIF; a text file renamed to `x.jpg`; a file with no bytes; a file over **2 MB** (a body over about 2.06 MB may be refused earlier with **413**). Nothing is stored after any of them: `GET` still shows the old picture, or **404** if there was none. `PUT` with no `file` field → **400**.
- [ ] **O5** Who may change which picture: Rahul for Meera → **403**; Priya for Rahul → **200**; Priya for her own → **200**; Priya for the Admin or another HR user → **403** `Only an Admin can change an HR or Admin picture.`; the Admin for anyone → **200**. An id that does not exist → **404**.
- [ ] **O6** Replace: `PUT` again for Rahul → **200** with a **different** `photoVersion`, and `GET` returns the new image. Only one picture is kept.
- [ ] **O7** `DELETE /api/employees/{Rahul's id}/photo` as Rahul → **204**; `GET` → **404**; `photoVersion` is null again; a second `DELETE` → **204** (no error). Deactivated employees keep their picture, and any signed-in person can still `GET` it.

---

## Sign-off

| Section | Checks | Passed | Failed (IDs) |
|---|---|---|---|
| 1 Swagger and security | A1-A9 | | |
| 2 Auth | B1-B28 | | |
| 3 Employees and departments | C1-C31 | | |
| 4 Attendance | D1-D38 | | |
| 5 Leaves | E1-E45 | | |
| 6 Missed-checkout job | F1-F7 | | |
| 7 Calendar | G1-G16 | | |
| 8 Notifications | H1-H11 | | |
| 9 Dashboards | I1-I14 | | |
| 10 Settings | J1-J10 | | |
| 11 Cross-cutting | K1-K7 | | |
| 12 Announcements | L1-L8 | | |
| 13 Correction requests | M1-M10 | | |
| 14 Late arrivals | N1-N7 | | |
| 15 Profile pictures | O1-O7 | | |

**Release rule:** no check may fail with a **500**. Any failed check is reported with its ID, the request you sent, and the
response, and is fixed on its own branch before the frontend starts.
