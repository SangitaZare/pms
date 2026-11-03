import { Routes } from '@angular/router';
import { authGuard, guestGuard, roleGuard, roleMatch, signedInGuard } from './core/guards';

const comingSoon = () => import('./features/coming-soon.component').then(m => m.ComingSoonComponent);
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
      { path: 'dashboard', canMatch: [roleMatch('HR', 'Admin')], loadComponent: comingSoon, data: { title: 'HR Dashboard' } },
      { path: 'my-dashboard', canActivate: [roleGuard('HR')], loadComponent: employeeDashboard },

      { path: 'attendance', canActivate: [roleGuard('Employee', 'HR')], loadComponent: () => import('./features/attendance/attendance.page').then(m => m.AttendanceComponent) },
      { path: 'leaves/apply', redirectTo: 'leaves' },
      { path: 'leaves', canActivate: [roleGuard('Employee', 'HR')], loadComponent: () => import('./features/leaves/leaves.page').then(m => m.LeavesComponent) },
      { path: 'calendar', loadComponent: () => import('./features/calendar/calendar.page').then(m => m.CalendarComponent) },
      { path: 'notifications', loadComponent: () => import('./features/notifications/notifications.page').then(m => m.NotificationsComponent) },
      { path: 'profile', loadComponent: () => import('./features/profile/profile.page').then(m => m.ProfileComponent) },

      { path: 'hr/employees', canActivate: [roleGuard('HR', 'Admin')], loadComponent: comingSoon, data: { title: 'Employees' } },
      { path: 'hr/attendance', canActivate: [roleGuard('HR', 'Admin')], loadComponent: comingSoon, data: { title: 'Attendance' } },
      { path: 'hr/leaves', canActivate: [roleGuard('HR', 'Admin')], loadComponent: comingSoon, data: { title: 'Leave approvals' } },
      { path: 'admin/settings', canActivate: [roleGuard('Admin')], loadComponent: comingSoon, data: { title: 'Settings' } }
    ]
  },

  { path: '**', redirectTo: 'dashboard' }
];
