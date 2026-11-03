import { Routes } from '@angular/router';
import { authGuard, guestGuard, roleGuard, signedInGuard } from './core/guards';

const comingSoon = () => import('./features/coming-soon.component').then(m => m.ComingSoonComponent);

export const routes: Routes = [
  { path: 'login', canActivate: [guestGuard], loadComponent: () => import('./features/auth/login.component').then(m => m.LoginComponent) },
  { path: 'change-password', canActivate: [signedInGuard], loadComponent: () => import('./features/auth/change-password.component').then(m => m.ChangePasswordComponent) },

  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layout/shell.component').then(m => m.ShellComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      { path: 'dashboard', loadComponent: comingSoon, data: { title: 'Dashboard' } },
      { path: 'my-dashboard', canActivate: [roleGuard('HR')], loadComponent: comingSoon, data: { title: 'My dashboard' } },
      { path: 'attendance', canActivate: [roleGuard('Employee', 'HR')], loadComponent: comingSoon, data: { title: 'My Attendance' } },
      { path: 'leaves', canActivate: [roleGuard('Employee', 'HR')], loadComponent: comingSoon, data: { title: 'Leaves' } },
      { path: 'calendar', loadComponent: comingSoon, data: { title: 'Company Calendar' } },
      { path: 'notifications', loadComponent: comingSoon, data: { title: 'Notifications' } },
      { path: 'profile', loadComponent: comingSoon, data: { title: 'My Profile' } },
      { path: 'hr/employees', canActivate: [roleGuard('HR', 'Admin')], loadComponent: comingSoon, data: { title: 'Employees' } },
      { path: 'hr/attendance', canActivate: [roleGuard('HR', 'Admin')], loadComponent: comingSoon, data: { title: 'Attendance' } },
      { path: 'hr/leaves', canActivate: [roleGuard('HR', 'Admin')], loadComponent: comingSoon, data: { title: 'Leave approvals' } },
      { path: 'admin/settings', canActivate: [roleGuard('Admin')], loadComponent: comingSoon, data: { title: 'Settings' } }
    ]
  },

  { path: '**', redirectTo: 'dashboard' }
];
