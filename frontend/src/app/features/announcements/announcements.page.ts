import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Announcement } from '../../core/api.models';
import { AnnouncementsService } from '../../core/announcements.service';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { NotifyService } from '../../core/notify.service';
import { HeaderActionsDirective, PageHeaderService } from '../../layout/page-header.service';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { istDateOf } from '../../shared/dates';
import { IconComponent } from '../../shared/icon.component';
import { PIPES } from '../../shared/pipes';
import { AnnouncementDialogComponent } from './announcement-dialog.component';

@Component({
  selector: 'app-announcements',
  imports: [MatProgressSpinnerModule, IconComponent, HeaderActionsDirective, PIPES],
  template: `
    @if (canManage) {
      <ng-template appHeaderActions>
        <button type="button" class="btn btn-primary btn-sm" aria-label="New announcement" (click)="add()">
          <app-icon name="plus" [size]="15" /> <span class="btn-label">New announcement</span>
        </button>
      </ng-template>
    }

    <div class="page">
      @if (canManage) {
        <label class="check"><input type="checkbox" [checked]="showExpired()" (change)="toggleExpired($any($event.target).checked)" /> Show expired announcements</label>
      }

      @if (items(); as list) {
        @for (a of list; track a.id) {
          <article class="card" [class.expired]="a.isExpired">
            @if (a.isPinned || a.isExpired || canManage) {
              <div class="top">
                <div class="tags">
                  @if (a.isPinned) { <span class="badge b-indigo">Pinned</span> }
                  @if (a.isExpired) { <span class="badge b-slate">Expired</span> }
                </div>
                @if (canManage) {
                  <div class="manage">
                    <button type="button" class="link" (click)="edit(a)">Edit</button>
                    <button type="button" class="link danger" (click)="remove(a)">Delete</button>
                  </div>
                }
              </div>
            }
            <h2>{{ a.title }}</h2>
            <p class="body">{{ a.body }}</p>
            <p class="meta faint">
              Posted by {{ a.createdBy }} on {{ postedOn(a) | dateOnly }}
              @if (a.expiresOn) { &middot; {{ a.isExpired ? 'ended' : 'shown until' }} {{ a.expiresOn | dateOnly }} }
            </p>
          </article>
        } @empty {
          <div class="card empty">
            <app-icon name="megaphone" [size]="28" />
            <p>No announcements right now.</p>
            @if (canManage) { <p class="faint">Use New announcement to tell everyone something.</p> }
          </div>
        }
      } @else if (failed()) {
        <div class="card empty">Could not load announcements. <button type="button" class="link" (click)="load()">Try again</button></div>
      } @else {
        <div class="spinner-wrap"><mat-spinner diameter="28" /></div>
      }
    </div>
  `,
  styles: [`
    .page { max-width: 780px; }
    .check { display: flex; align-items: center; gap: 8px; font-size: 13.5px; cursor: pointer; color: var(--text-2); }
    article { padding: 22px 24px; }
    article.expired { opacity: .7; }
    .top { display: flex; justify-content: space-between; align-items: center; min-height: 22px; gap: 12px; }
    .tags { display: flex; gap: 8px; }
    .manage { display: flex; gap: 14px; font-size: 13px; }
    .danger { color: #B91C1C; }
    h2 { font-size: 17px; font-weight: 700; margin: 6px 0 8px; overflow-wrap: anywhere; }
    .body { font-size: 14px; line-height: 1.65; color: var(--text-2); white-space: pre-wrap; overflow-wrap: anywhere; }
    .meta { font-size: 12.5px; margin-top: 14px; }
    .empty { display: flex; flex-direction: column; align-items: center; gap: 6px; padding: 40px 20px; text-align: center; color: var(--muted); font-size: 14px; }
  `]
})
export class AnnouncementsComponent {
  private readonly api = inject(AnnouncementsService);
  private readonly dialog = inject(MatDialog);
  private readonly confirm = inject(ConfirmService);
  private readonly notify = inject(NotifyService);

  protected readonly canManage = ['HR', 'Admin'].includes(inject(AuthService).role() ?? '');
  protected readonly items = signal<Announcement[] | null>(null);
  protected readonly failed = signal(false);
  protected readonly showExpired = signal(false);

  constructor() {
    inject(PageHeaderService).set('Announcements');
    this.load();
  }

  protected load(): void {
    this.failed.set(false);
    this.api.list({ includeExpired: this.showExpired() }).subscribe({
      next: list => this.items.set(list),
      error: err => { this.failed.set(true); this.notify.error(toApiError(err).detail); }
    });
  }

  protected toggleExpired(on: boolean): void {
    this.showExpired.set(on);
    this.load();
  }

  protected postedOn(a: Announcement): string { return istDateOf(a.createdAtUtc); }

  protected add(): void {
    this.dialog.open(AnnouncementDialogComponent, { data: {} }).afterClosed().subscribe(r => { if (r === 'saved') this.load(); });
  }

  protected edit(a: Announcement): void {
    this.dialog.open(AnnouncementDialogComponent, { data: { announcement: a } }).afterClosed().subscribe(r => { if (r === 'saved') this.load(); });
  }

  protected remove(a: Announcement): void {
    this.confirm.ask({ title: 'Delete this announcement?', message: `"${a.title}" will be removed for everyone.`, confirmLabel: 'Delete', tone: 'danger' })
      .subscribe(answer => {
        if (answer === null) return;
        this.api.delete(a.id).subscribe({
          next: () => { this.notify.success('Deleted'); this.load(); },
          error: err => this.notify.error(toApiError(err).detail)
        });
      });
  }
}
