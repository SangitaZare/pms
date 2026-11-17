import { NgTemplateOutlet } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatMenuModule } from '@angular/material/menu';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, timer } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { NotificationsService } from '../core/notifications.service';
import { AvatarComponent } from '../shared/avatar.component';
import { IconComponent, IconName } from '../shared/icon.component';
import { NotificationBellComponent } from './notification-bell.component';
import { TourService } from '../features/help/tour.service';
import { PageHeaderService } from './page-header.service';

interface NavItem { label: string; path: string; icon: IconName; }
interface NavSection { heading: string | null; items: NavItem[]; }

/** The app frame: a sidebar that changes by role, a top bar with the bell and profile menu, and the page itself. */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, NgTemplateOutlet, MatMenuModule, IconComponent, AvatarComponent, NotificationBellComponent],
  template: `
    <div class="shell">
      <aside class="sidebar" [class.open]="drawerOpen()">
        <div>
          <div class="brand">
            <div class="logo">P</div>
            <span>PMS</span>
          </div>

          @for (section of sections(); track $index) {
            @if (section.heading) { <p class="section">{{ section.heading }}</p> }
            <nav class="nav">
              @for (item of section.items; track item.path) {
                <a [routerLink]="item.path" routerLinkActive="navactive" class="navlink" (click)="drawerOpen.set(false)">
                  <app-icon [name]="item.icon" />{{ item.label }}
                </a>
              }
            </nav>
          }
        </div>

        <button type="button" class="navlink signout" (click)="auth.logout()">
          <app-icon name="logout" />Sign out
        </button>
      </aside>

      @if (drawerOpen()) { <div class="scrim" (click)="drawerOpen.set(false)"></div> }

      <div class="main">
        <header class="topbar">
          <button type="button" class="menu-btn" (click)="drawerOpen.set(true)" aria-label="Open menu"><app-icon name="menu" [size]="20" /></button>

          <div class="heading">
            <h1>{{ header.title() }}</h1>
            @if (header.subtitle(); as sub) { <p>{{ sub }}</p> }
          </div>

          <div class="right">
            @if (header.actions(); as actions) { <ng-container [ngTemplateOutlet]="actions" /> }
            <app-notification-bell />
            <button type="button" class="user" [matMenuTriggerFor]="userMenu">
              <app-avatar [name]="user()?.fullName ?? ''" [employeeId]="user()?.employeeId" [photoVersion]="user()?.photoVersion" />
              <span class="user-name">{{ user()?.fullName }}</span>
            </button>
            <mat-menu #userMenu="matMenu" xPosition="before">
              <div class="menu-head">
                <p class="strong">{{ user()?.fullName }}</p>
                <p class="faint" style="font-size: 12px">{{ user()?.designation }} &middot; {{ user()?.role }}</p>
              </div>
              <a mat-menu-item routerLink="/profile"><app-icon name="user" [size]="16" />&nbsp; Profile</a>
              <button mat-menu-item (click)="auth.logout()"><app-icon name="logout" [size]="16" />&nbsp; Sign out</button>
            </mat-menu>
          </div>
        </header>

        <main><router-outlet /></main>
      </div>
    </div>
  `,
  styles: [`
    .shell { display: flex; min-height: 100vh; background: var(--bg); }
    .sidebar { flex: 0 0 250px; width: 250px; background: #fff; border-right: 1px solid var(--border); padding: 22px 14px;
               display: flex; flex-direction: column; justify-content: space-between; position: sticky; top: 0; height: 100vh; overflow-y: auto; z-index: 30; }
    .brand { display: flex; align-items: center; gap: 10px; padding: 0 10px 22px; font-weight: 700; font-size: 15.5px; }
    .logo { width: 30px; height: 30px; border-radius: 8px; background: var(--primary); color: #fff; display: flex; align-items: center; justify-content: center; font-weight: 700; font-size: 14px; }
    .section { font-size: 10.5px; font-weight: 700; color: var(--faint); letter-spacing: 0.06em; padding: 0 10px; margin: 4px 0 8px; }
    .nav { display: flex; flex-direction: column; gap: 2px; margin-bottom: 14px; }
    .navlink { display: flex; align-items: center; gap: 10px; padding: 9px 12px; border-radius: 8px; font-size: 13.5px; font-weight: 500; color: #475569;
               border: 0; background: none; cursor: pointer; font-family: inherit; width: 100%; text-align: left; }
    .navlink:hover { background: #F1F5F9; }
    .navactive { background: var(--primary-soft); color: var(--primary-dark); font-weight: 600; }
    .signout { border-top: 1px solid var(--divider); border-radius: 0 0 8px 8px; padding-top: 14px; margin-top: 8px; }

    .main { flex: 1 1 0; min-width: 0; display: flex; flex-direction: column; }
    .topbar { height: 64px; flex: 0 0 64px; background: #fff; border-bottom: 1px solid var(--border); display: flex; align-items: center;
              justify-content: space-between; padding: 0 28px; gap: 12px; position: sticky; top: 0; z-index: 20; }
    .heading { min-width: 0; flex: 1; }
    .heading h1 { font-size: 16px; font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .heading p { font-size: 12.5px; color: var(--faint); }
    .right { display: flex; align-items: center; gap: 12px; }
    .user { display: flex; align-items: center; gap: 9px; border: 0; background: none; cursor: pointer; padding: 4px 6px; border-radius: 8px; font-family: inherit; }
    .user:hover { background: #F1F5F9; }
    .user-name { font-size: 13.5px; font-weight: 600; color: var(--text); }
    .menu-head { padding: 10px 16px 8px; border-bottom: 1px solid var(--divider); margin-bottom: 4px; font-size: 13.5px; }
    .menu-btn { display: none; border: 0; background: none; cursor: pointer; padding: 6px; border-radius: 8px; color: #475569; }
    .scrim { position: fixed; inset: 0; background: rgba(15, 23, 42, .4); z-index: 25; }

    @media (max-width: 900px) {
      .sidebar { position: fixed; left: 0; top: 0; transform: translateX(-100%); transition: transform .2s ease; }
      .sidebar.open { transform: translateX(0); box-shadow: 0 10px 30px rgba(15, 23, 42, .15); }
      .menu-btn { display: inline-flex; }
      .topbar { padding: 0 12px; gap: 6px; }
      .right { gap: 4px; }
      .user-name { display: none; }
    }
  `]
})
export class ShellComponent {
  protected readonly auth = inject(AuthService);
  protected readonly header = inject(PageHeaderService);
  private readonly notifications = inject(NotificationsService);
  private readonly router = inject(Router);

  protected readonly user = this.auth.user;
  protected readonly drawerOpen = signal(false);

  protected readonly sections = computed<NavSection[]>(() => {
    const role = this.auth.role();
    const common: NavItem[] = [
      { label: 'Notifications', path: '/notifications', icon: 'bell' },
      { label: 'Profile', path: '/profile', icon: 'user' },
      { label: 'Help', path: '/help', icon: 'help' }
    ];

    if (role === 'Employee') {
      return [{
        heading: null,
        items: [
          { label: 'Dashboard', path: '/dashboard', icon: 'grid' },
          { label: 'Attendance', path: '/attendance', icon: 'clock' },
          { label: 'Leaves', path: '/leaves', icon: 'leaves' },
          { label: 'Calendar', path: '/calendar', icon: 'calendar' },
          { label: 'Announcements', path: '/announcements', icon: 'megaphone' },
          ...common
        ]
      }];
    }

    const hr: NavItem[] = [
      { label: 'Dashboard', path: '/dashboard', icon: 'grid' },
      { label: 'Employees', path: '/hr/employees', icon: 'building' },
      { label: 'Attendance', path: '/hr/attendance', icon: 'clock' },
      { label: 'Leave approvals', path: '/hr/leaves', icon: 'approvals' },
      { label: 'Correction requests', path: '/hr/corrections', icon: 'edit' },
      { label: 'Calendar', path: '/calendar', icon: 'calendar' },
      { label: 'Announcements', path: '/announcements', icon: 'megaphone' },
      ...(role === 'Admin' ? [{ label: 'Settings', path: '/admin/settings', icon: 'settings' as IconName }] : [])
    ];

    // HR are employees too; Admin does not clock in or take leave.
    const own: NavSection = role === 'HR'
      ? {
          heading: 'MY OWN ATTENDANCE',
          items: [
            { label: 'My dashboard', path: '/my-dashboard', icon: 'user' },
            { label: 'My attendance', path: '/attendance', icon: 'clock' },
            { label: 'My leaves', path: '/leaves', icon: 'leaves' },
            ...common
          ]
        }
      : { heading: 'ACCOUNT', items: common };

    return [{ heading: role === 'Admin' ? 'ADMIN' : 'HR WORKSPACE', items: hr }, own];
  });

  constructor() {
    // First sign-in on this browser: a short welcome tour, once the page behind it has drawn.
    const tour = inject(TourService);
    setTimeout(() => tour.showOnFirstLogin(), 600);

    // The bell count refreshes every 60 seconds while the app is open.
    timer(0, 60_000).pipe(takeUntilDestroyed()).subscribe(() => this.notifications.refreshCount());

    const destroyRef = inject(DestroyRef);
    const sub = this.router.events.pipe(filter(e => e instanceof NavigationEnd)).subscribe(() => this.drawerOpen.set(false));
    destroyRef.onDestroy(() => sub.unsubscribe());
  }
}
