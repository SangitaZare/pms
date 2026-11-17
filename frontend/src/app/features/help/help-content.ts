import { Role, WorkSettings } from '../../core/api.models';
import { formatDuration } from '../../shared/dates';

export interface HelpItem { question: string; answer: string; }
export interface HelpSection { id: string; title: string; summary: string; items: HelpItem[]; }

/** Used until the live numbers load, or if they cannot be read; the same as the app's defaults. */
export const DEFAULT_RULES: WorkSettings = {
  requiredWorkMinutes: 480, shortDayMinutes: 360, halfDayMinutes: 240, lunchLimitMinutes: 45, teaLimitMinutes: 15, lateAfterMinutes: 585
};

/**
 * The help articles for one role. Hours and break limits come from the company's real settings, so the text never goes stale.
 * HR use the employee sections for their own attendance and leave, plus the team sections for running the company.
 * Admin does not clock in or take leave, so gets only the team sections and the settings.
 */
/** 585 minutes after midnight as "9:45 AM". */
function clockLabel(minutes: number): string {
  const h = Math.floor(minutes / 60), m = minutes % 60;
  return `${h % 12 === 0 ? 12 : h % 12}:${String(m).padStart(2, '0')} ${h < 12 ? 'AM' : 'PM'}`;
}

export function helpSections(role: Role, rules: WorkSettings): HelpSection[] {
  const lateOff = rules.lateAfterMinutes >= 1440;
  const lateAt = clockLabel(rules.lateAfterMinutes);
  const hours = formatDuration(rules.requiredWorkMinutes);
  const short = formatDuration(rules.shortDayMinutes);
  const half = formatDuration(rules.halfDayMinutes);

  const own: HelpSection[] = [
    {
      id: 'start', title: 'Getting started', summary: 'What PMS is for and where things are.',
      items: [
        { question: 'What is PMS?', answer: 'PMS records your working day (check-in, breaks, check-out), handles leave requests, and shows the company calendar with holidays, events and who is away.' },
        { question: 'Where do I find things?', answer: 'Use the menu on the left (the menu button at the top on a phone). Dashboard is your day at a glance, Attendance is your timesheet, Leaves is where you apply, Calendar shows holidays and events, and the bell at the top shows your notifications.' },
        { question: 'What time zone is used?', answer: 'Everything is shown in Indian Standard Time (IST), whatever time zone your device is set to.' }
      ]
    },
    {
      id: 'attendance', title: 'Attendance', summary: 'Checking in, breaks, checking out, and how a day is judged.',
      items: [
        { question: 'How do I record my day?', answer: 'On the Dashboard or the Attendance page press Check In when you start and Check Out when you finish. The timer shows your worked time, without your breaks.' },
        { question: 'How do breaks work?', answer: `Press Start Break, choose Lunch, Tea or Personal, and press End Break when you are back. Lunch is limited to ${formatDuration(rules.lunchLimitMinutes)} and Tea to ${formatDuration(rules.teaLimitMinutes)} per break; Personal has no limit. Going over a limit is flagged with a "!" but never blocked.` },
        { question: 'How is my day judged?', answer: `Full Day: ${hours} or more worked. Short Day: ${short} up to just under ${hours}. Half Day: ${half} up to just under ${short}. Less than ${half} counts as Absent. Break time is not counted as worked time.` },
        { question: 'What is a late mark?', answer: lateOff
          ? 'Late marks are switched off at the moment, so arriving late is not recorded.'
          : `If you check in after ${lateAt} (IST, to the minute), the day gets a Late mark: a "Late" tag in your timesheet and on the Today card, and a count of late days for the month. It does not change whether the day is a Full Day, Short Day or Half Day. You are not marked late on a weekend or holiday, on a day of approved leave, or on a day with first-half leave. If a mark is wrong, ask for a correction of your check-in time.` },
        { question: 'What if I check out early?', answer: 'If your worked time would make the day a Short Day or less, PMS asks you to confirm before it checks you out, so it cannot happen by accident.' },
        { question: 'I forgot to check out.', answer: 'A day still open at 11:59 PM IST is closed automatically as Missed Checkout. Open Attendance and press Request correction on that day (see the next question).' },
        { question: 'How do I ask for a correction?', answer: 'Open Attendance and press Request correction on the day. Enter the right check-in and check-out times (IST) and a reason of at least 10 characters, then send. HR is notified, and you get a notification when they approve or reject it (with their comment). You can cancel a request while it is waiting. Your breaks stay as recorded. You can ask about the last 30 days, one request per day at a time, and not for today while you are still checked in. For a day with no attendance record at all, or an older day, tell HR directly.' },
        { question: 'What do the other statuses mean?', answer: 'On Leave: you had approved leave. Weekend or holiday: no work was expected. Extra Day: you worked on a weekend or holiday (no penalty). In progress: today, not finished yet. Today appears in your timesheet as an open row until the day is recorded.' }
      ]
    },
    {
      id: 'leaves', title: 'Leaves', summary: 'Applying, tracking and cancelling leave.',
      items: [
        { question: 'How do I apply for leave?', answer: 'Open Leaves, choose the type and the dates, give a reason of at least 10 characters and submit. HR is notified, and you are told when it is approved or rejected.' },
        { question: 'Can I take half a day?', answer: 'Yes, for leave types that allow it. Choose a single date and pick first half or second half.' },
        { question: 'Are weekends and holidays counted?', answer: 'No. Only working days come off your balance. If every day you pick is a weekend or holiday, PMS tells you no leave is needed.' },
        { question: 'How many days can I take?', answer: 'Your balance for each paid leave type is on the Leaves page and cannot be exceeded. One request can cover at most 30 working days, cannot span two calendar years, and cannot overlap another pending or approved request.' },
        { question: 'Can I change or cancel a request?', answer: 'You can cancel a request while it is still pending. Once it is approved, ask HR to revoke it, which is possible only before the leave starts.' },
        { question: 'Why was my request rejected?', answer: 'HR must write a comment when rejecting. Open the request on the Leaves page, or the notification, to read it.' }
      ]
    },
    {
      id: 'calendar', title: 'Calendar, announcements and notifications', summary: 'Holidays, events, company notices and alerts.',
      items: [
        { question: 'Where do I find company announcements?', answer: 'Open Announcements in the menu. Pinned ones are at the top. The latest few also show on your Dashboard, and you get a notification when a new one is posted. An announcement disappears on its own after the last day HR chose to show it.' },
        { question: 'What does the calendar show?', answer: 'Company holidays (red), events (blue), people on leave (green), birthdays (purple) and work anniversaries (orange). Click an item for details, use the arrows to change month, and press Today to come back.' },
        { question: 'What are notifications?', answer: 'The bell shows decisions on your leave, corrections to your attendance and other updates. The number is how many you have not read. Open Notifications to read them or mark them all as read.' }
      ]
    },
    {
      id: 'account', title: 'Your account', summary: 'Profile, password and signing out.',
      items: [
        { question: 'How do I change my password?', answer: 'Open Profile and choose Change password. The rules for a good password are shown on that page.' },
        { question: 'How do I add or change my profile picture?', answer: 'Open Profile and choose Add photo (or Change photo). Pick a JPG, PNG or WebP picture, then drag it and use the zoom slider to place your face in the circle, and choose Save photo. Large photos are shrunk for you. Your picture then shows next to your name at the top and in employee lists. Choose Remove to go back to your initials. HR can also change an employee\'s picture from their Edit page.' },
        { question: 'I forgot my password or I am locked out.', answer: 'Too many wrong attempts lock the account for a while. Ask HR to unlock it or reset your password; you will be asked to choose a new one when you sign in.' },
        { question: 'Something looks wrong in my attendance.', answer: 'Press Request correction on that day in Attendance. For anything a request cannot cover (older days, breaks), tell HR: they can correct check-in, check-out and breaks with a reason, and you are notified when they do.' }
      ]
    }
  ];

  const team: HelpSection[] = [
    {
      id: 'hr-people', title: 'Managing employees', summary: 'Adding people and looking after their accounts.',
      items: [
        { question: 'How do I add an employee?', answer: 'Employees, then Add employee. Fill in the details and save. PMS shows a temporary password once; give it to the employee, who must choose a new one at first sign-in.' },
        { question: 'How do I reset a password or unlock someone?', answer: 'Open the employee, then choose Reset password (they are signed out everywhere and get a new temporary password) or Unlock if they are locked out.' },
        { question: 'How do I remove someone who has left?', answer: 'Open the employee and choose Deactivate. They are signed out and cannot sign in, and their past records are kept. You can activate them again later.' }
      ]
    },
    {
      id: 'hr-attendance', title: 'Attendance reports', summary: 'Who is in today, reports, exports and corrections.',
      items: [
        { question: 'How do I see who is in today?', answer: 'Attendance, then Live today, shows who has checked in, who is on a break, who is on leave and who has not checked in. The Dashboard shows the same numbers.' },
        { question: 'How do I get a report for a period?', answer: 'Attendance, then Date-range report. Pick the dates (up to 93 days) and optionally an employee or a status. Days with no record appear as Absent or On Leave.' },
        { question: 'How do I see who is arriving late?', answer: lateOff
          ? 'Late marks are switched off in Settings. Turn them on there (Admin) to start recording them.'
          : `Attendance, then Late arrivals, shows for a month how many days each person worked and how many were late (after ${lateAt} IST), most late first. For the individual days, use the Date-range report and tick Late only; the export keeps that filter and has a Late column. Weekend and holiday work is not counted.` },
        { question: 'How do I export it?', answer: 'Press Export CSV on the report. You get every row for your filters, not just the visible page. Worked time is given as h:mm and as decimal hours; add up the decimal column in Excel for totals.' },
        { question: 'How do I correct a record?', answer: 'Press Correct on a row, fix check-in, check-out and breaks, and give a reason. The old and new values are kept, the status is recalculated, and the employee is notified.' },
        { question: 'How do I handle correction requests from employees?', answer: 'Open Correction requests in the menu. Each shows what is recorded, the times the employee asked for, and their reason. Approve to apply the times as a correction (the old and new values are kept, the status is recalculated, and the employee is notified), or Reject with a comment they will read. Breaks stay as recorded; if the requested times would not fit around them, reject it and use Correct to fix the day. You cannot decide your own request: another HR or the Admin does.' }
      ]
    },
    {
      id: 'hr-leaves', title: 'Leave approvals', summary: 'Approving, rejecting and revoking.',
      items: [
        { question: 'How do I approve or reject leave?', answer: 'Leave approvals lists the requests. Approve with an optional comment, or Reject with a required comment. The employee is notified either way.' },
        { question: 'Can I undo an approval?', answer: 'Yes, you can revoke approved leave that has not started yet. Leave that has already started cannot be revoked.' },
        { question: 'What if two people decide at once?', answer: 'The second person sees a message that the request was just updated. Refresh and check its new state.' }
      ]
    },
    {
      id: 'hr-announcements', title: 'Announcements', summary: 'Telling everyone something.',
      items: [
        { question: 'How do I post an announcement?', answer: 'Announcements, then New announcement. Write a title and the text, optionally choose a last day to show it and pin it to the top, and press Post. Everyone else gets a notification straight away.' },
        { question: 'Can I change or remove one?', answer: 'Yes. Use Edit or Delete on the announcement. Editing does not notify people again, so post a new one if the change matters to everyone.' },
        { question: 'What happens when the last day passes?', answer: 'It stops showing for employees automatically. Tick Show expired announcements to see old ones, edit the date to bring one back, or delete it. With no last day it stays until you delete it.' }
      ]
    },
    {
      id: 'hr-calendar', title: 'Calendar events', summary: 'Holidays and company events.',
      items: [
        { question: 'How do I add a holiday or event?', answer: 'On the Calendar press Add event, or click a day. Choose Holiday or Event, set the dates and save. Holidays are not counted as working days for attendance or leave.' },
        { question: 'Can I change or delete one?', answer: 'Click it on the calendar to edit or delete it. A holiday that has already started is locked: only its title and description can change, and it cannot be deleted.' }
      ]
    }
  ];

  const admin: HelpSection = {
    id: 'admin-settings', title: 'Admin settings', summary: 'Work hours and break limits for the whole company.',
    items: [
      { question: 'What can I change?', answer: `Settings sets the required hours (now ${hours}), the Short Day and Half Day thresholds (now ${short} and ${half}) and the Lunch and Tea break limits (now ${formatDuration(rules.lunchLimitMinutes)} and ${formatDuration(rules.teaLimitMinutes)}).` },
      { question: 'How do I set the late-arrival time?', answer: `In Settings, under Late arrivals, choose the time after which a check-in is late (now ${lateOff ? 'switched off' : lateAt}, IST), or untick Mark late arrivals to switch late marks off. It applies to check-ins from then on; days already marked keep their mark.` },
      { question: 'When does a change apply?', answer: 'Work hours and break limits apply from the next check-out; days that are already closed keep the status they were given.' }
    ]
  };

  if (role === 'Employee') return own;
  if (role === 'HR') return [...own, ...team];
  return [...team, admin];
}
