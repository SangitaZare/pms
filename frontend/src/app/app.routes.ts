import { Routes } from '@angular/router';
import { authGuard, guestGuard, roleGuard, roleMatch, signedInGuard } from './core/guards';

const employeeDashboard = () => import('./features/dashboard/employee-dashboard.component').then(m => m.EmployeeDashboardComponent);

export const routes: Routes = [
  { path: 'login', canActivate: [guestGuard], loadComponent: () => import('./features/auth/login.component').then(m => m.LoginComponent) },
  { path: 'change-password', canActivate: [signedInGuard], loadComponent: () => import('./features/auth/change-password.component').then(m => m.ChangePasswordComponent) },

  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layout/shell.component').then(m => m.ShellComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },

      // One address, a different dashboard for each kind of person.
      { path: 'dashboard', canMatch: [roleMatch('Employee')], loadComponent: employeeDashboard },
      { path: 'dashboard', canMatch: [roleMatch('HR', 'Admin')], loadComponent: () => import('./features/dashboard/hr-dashboard.component').then(m => m.HrDashboardComponent) },
      { path: 'my-dashboard', canActivate: [roleGuard('HR')], loadComponent: employeeDashboard },

      { path: 'attendance', canActivate: [roleGuard('Employee', 'HR')], loadComponent: () => import('./features/attendance/attendance.page').then(m => m.AttendanceComponent) },
      { path: 'leaves/apply', redirectTo: 'leaves' },
      { path: 'leaves', canActivate: [roleGuard('Employee', 'HR')], loadComponent: () => import('./features/leaves/leaves.page').then(m => m.LeavesComponent) },
      { path: 'announcements', loadComponent: () => import('./features/announcements/announcements.page').then(m => m.AnnouncementsComponent) },
      { path: 'calendar', loadComponent: () => import('./features/calendar/calendar.page').then(m => m.CalendarComponent) },
      { path: 'notifications', loadComponent: () => import('./features/notifications/notifications.page').then(m => m.NotificationsComponent) },
      { path: 'help', loadComponent: () => import('./features/help/help.page').then(m => m.HelpComponent) },
      { path: 'profile', loadComponent: () => import('./features/profile/profile.page').then(m => m.ProfileComponent) },

      { path: 'hr/employees', canActivate: [roleGuard('HR', 'Admin')], loadComponent: () => import('./features/hr/employees.page').then(m => m.EmployeesComponent) },
      { path: 'hr/employees/new', canActivate: [roleGuard('HR', 'Admin')], loadComponent: () => import('./features/hr/employee-form.page').then(m => m.EmployeeFormComponent) },
      { path: 'hr/employees/:id', canActivate: [roleGuard('HR', 'Admin')], loadComponent: () => import('./features/hr/employee-form.page').then(m => m.EmployeeFormComponent) },
      { path: 'hr/attendance', canActivate: [roleGuard('HR', 'Admin')], loadComponent: () => import('./features/hr/hr-attendance.page').then(m => m.HrAttendanceComponent) },
      { path: 'hr/corrections', canActivate: [roleGuard('HR', 'Admin')], loadComponent: () => import('./features/hr/hr-corrections.page').then(m => m.HrCorrectionsComponent) },
      { path: 'hr/leaves', canActivate: [roleGuard('HR', 'Admin')], loadComponent: () => import('./features/hr/hr-leaves.page').then(m => m.HrLeavesComponent) },
      { path: 'admin/settings', canActivate: [roleGuard('Admin')], loadComponent: () => import('./features/admin/settings.page').then(m => m.SettingsComponent) }
    ]
  },

  { path: '**', redirectTo: 'dashboard' }
];
