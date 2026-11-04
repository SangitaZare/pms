import { Role } from '../../core/api.models';
import { IconName } from '../../shared/icon.component';

export interface TourStep { icon: IconName; title: string; body: string; }

const HELP_STEP: TourStep = {
  icon: 'help', title: 'Help is always there',
  body: 'Open Help in the menu any time for step-by-step answers, and to see this tour again.'
};

/** The first-login tour: a few short steps for what each kind of person does most. */
export function tourSteps(role: Role): TourStep[] {
  if (role === 'Employee') {
    return [
      { icon: 'grid', title: 'Welcome to PMS', body: 'PMS keeps your attendance, your leave and the company calendar in one place. This takes about a minute.' },
      { icon: 'clock', title: 'Check in and check out', body: 'Press Check In when you start work and Check Out when you finish. Start a break for lunch, tea or a personal break and end it when you are back. Your timesheet is under Attendance, where you can also ask HR to correct a day (for example a forgotten check-out).' },
      { icon: 'leaves', title: 'Apply for leave', body: 'Open Leaves, pick the type and dates, and give a short reason. You can see your balance there, and you are notified when HR decides.' },
      { icon: 'calendar', title: 'Calendar and announcements', body: 'The Calendar shows holidays, events and who is away. Announcements has company notices from HR, and the bell at the top tells you about new ones, leave decisions and attendance corrections.' },
      HELP_STEP
    ];
  }

  if (role === 'HR') {
    return [
      { icon: 'grid', title: 'Welcome to PMS', body: 'You have two roles here: running attendance and leave for the company, and your own attendance like everyone else. This takes about a minute.' },
      { icon: 'building', title: 'Your team today', body: 'The Dashboard shows who has checked in, who is away and what needs your attention. Employees is where you add people, reset passwords and deactivate accounts. Announcements lets you post a notice that everyone is notified about.' },
      { icon: 'clock', title: 'Attendance reports', body: 'Attendance has a live view for today and a date-range report. You can correct a record with a reason, decide correction requests from employees under Correction requests, and export the report to CSV for payroll.' },
      { icon: 'approvals', title: 'Leave approvals', body: 'Leave approvals lists pending requests. Approve, or reject with a comment; the employee is notified either way.' },
      { icon: 'user', title: 'Your own attendance', body: 'Under My own attendance you check in and apply for leave just like any employee.' },
      HELP_STEP
    ];
  }

  return [
    { icon: 'grid', title: 'Welcome to PMS', body: 'You are the Admin. You can see everything HR sees, and you also control the company settings. This takes about a minute.' },
    { icon: 'building', title: 'People and attendance', body: 'Employees lets you add people and manage their accounts. Attendance gives the live view and date-range reports, with CSV export, Leave approvals shows every request, and Correction requests lists what employees have asked to fix.' },
    { icon: 'settings', title: 'Company settings', body: 'Settings holds the required working hours, the Short Day and Half Day thresholds, and the lunch and tea break limits. A change applies from the next check-out.' },
    HELP_STEP
  ];
}
