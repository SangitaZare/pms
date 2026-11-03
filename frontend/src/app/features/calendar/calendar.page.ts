import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { CalendarItem } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { CalendarService } from '../../core/calendar.service';
import { NotifyService } from '../../core/notify.service';
import { HeaderActionsDirective, PageHeaderService } from '../../layout/page-header.service';
import { IconComponent } from '../../shared/icon.component';
import { fromIsoDate, monthLabel, shiftMonth, todayIst, toIsoDate } from '../../shared/dates';
import { PIPES } from '../../shared/pipes';
import { CalendarEventDialogComponent } from './calendar-event-dialog.component';

interface Cell { date: string; day: number; inMonth: boolean; weekend: boolean; today: boolean; items: CalendarItem[]; }

// Colour by kind, as in the design: holiday red, event blue, leave green; birthdays purple and anniversaries orange.
const TAG: Record<string, [string, string]> = {
  Holiday: ['#FEE2E2', '#B91C1C'], Event: ['#DBEAFE', '#1D4ED8'], Leave: ['#DCFCE7', '#15803D'],
  Birthday: ['#F3E8FF', '#7E22CE'], Anniversary: ['#FFEDD5', '#C2410C']
};
const MAX_TAGS = 3;

@Component({
  selector: 'app-calendar',
  imports: [MatProgressSpinnerModule, IconComponent, HeaderActionsDirective, PIPES],
  template: `
    @if (canEdit) {
      <ng-template appHeaderActions>
        <button type="button" class="btn btn-primary btn-sm" (click)="add()"><app-icon name="plus" [size]="15" /> Add event</button>
      </ng-template>
    }

    <div class="page">
      <div class="row row-start">
        <div class="card" style="flex: 2.2; min-width: 320px; overflow: hidden">
          <div class="bar">
            <div class="months">
              <button type="button" class="step" (click)="move(-1)" aria-label="Previous month"><app-icon name="chevron-left" [size]="16" /></button>
              <p class="title" style="font-size: 15px; min-width: 130px; text-align: center">{{ label() }}</p>
              <button type="button" class="step" (click)="move(1)" aria-label="Next month"><app-icon name="chevron-right" [size]="16" /></button>
              @if (month() !== currentMonth) { <button type="button" class="link" (click)="goToToday()">Today</button> }
            </div>
            <div class="legend">
              <span><i style="background:#FEE2E2;border-color:#FCA5A5"></i>Holiday</span>
              <span><i style="background:#DBEAFE;border-color:#93C5FD"></i>Event</span>
              <span><i style="background:#DCFCE7;border-color:#86EFAC"></i>On leave</span>
              <span><i style="background:#F3E8FF;border-color:#D8B4FE"></i>Birthday</span>
              <span><i style="background:#FFEDD5;border-color:#FDBA74"></i>Anniversary</span>
            </div>
          </div>

          <div class="scroll">
            <div class="grid">
              @for (d of weekdays; track d) { <div class="dow" [class.wk]="d === 'SAT' || d === 'SUN'">{{ d }}</div> }
              @for (c of cells(); track c.date) {
                <div class="cell" [class.weekend]="c.weekend" [class.other]="!c.inMonth" [class.today]="c.today" [class.clickable]="canEdit" (click)="cellClick(c)">
                  <span class="num">{{ c.day }}</span>
                  @for (item of c.items.slice(0, maxTags); track $index) {
                    <button type="button" class="tag" [style.background]="colors(item)[0]" [style.color]="colors(item)[1]" [attr.title]="tagText(item)" (click)="open(item, $event)">{{ tagText(item) }}</button>
                  }
                  @if (c.items.length > maxTags) { <span class="more">+{{ c.items.length - maxTags }} more</span> }
                </div>
              }
            </div>
          </div>
          @if (loading()) { <div class="loading"><mat-spinner diameter="22" /></div> }
        </div>

        <div class="stack" style="flex: 1; min-width: 280px">
          <div class="card card-pad">
            <p class="title" style="margin-bottom: 14px">Upcoming</p>
            @for (u of upcoming(); track u.id) {
              <div class="up">
                <span class="strip" [style.background]="u.kind === 'Holiday' ? '#DC2626' : '#2563EB'"></span>
                <div>
                  <p class="strong" style="font-size: 13px">{{ u.title }}</p>
                  <p class="faint" style="font-size: 12px">{{ u.start | weekdayDate }} &middot; {{ u.kind }}</p>
                </div>
              </div>
            } @empty { <p class="faint" style="font-size: 13px">No upcoming holidays or events.</p> }
          </div>

          <div class="card card-pad">
            <p class="title" style="margin-bottom: 12px">Birthdays this month</p>
            @for (b of birthdays(); track b.employeeId) {
              <div class="person"><span>{{ b.title }}</span><span class="faint">{{ b.start | dayMonth }}</span></div>
            } @empty { <p class="faint" style="font-size: 13px">No birthdays this month.</p> }
          </div>

          @if (anniversaries().length) {
            <div class="card card-pad">
              <p class="title" style="margin-bottom: 12px">Work anniversaries</p>
              @for (a of anniversaries(); track a.employeeId) {
                <div class="person"><span>{{ a.title }} <span class="faint">&middot; {{ a.subtitle }}</span></span><span class="faint">{{ a.start | dayMonth }}</span></div>
              }
            </div>
          }
        </div>
      </div>
    </div>
  `,
  styles: [`
    .bar { padding: 14px 18px; display: flex; justify-content: space-between; align-items: center; border-bottom: 1px solid var(--divider); gap: 12px; flex-wrap: wrap; }
    .months { display: flex; align-items: center; gap: 8px; }
    .step { display: inline-flex; border: 1px solid var(--border-strong); background: #fff; border-radius: 8px; padding: 6px; cursor: pointer; color: var(--text-2); }
    .step:hover { background: var(--bg); }
    .legend { display: flex; gap: 14px; font-size: 12px; color: var(--muted); flex-wrap: wrap; }
    .legend span { display: flex; align-items: center; gap: 5px; }
    .legend i { width: 8px; height: 8px; border-radius: 2px; border: 1px solid; display: inline-block; }
    .scroll { overflow-x: auto; }
    .grid { display: grid; grid-template-columns: repeat(7, minmax(92px, 1fr)); border-left: 1px solid var(--divider); min-width: 650px; }
    .dow { padding: 8px; font-size: 11px; font-weight: 600; color: var(--faint); text-align: center; }
    .dow.wk { background: #FAFAFA; }
    .cell { border-top: 1px solid var(--divider); border-right: 1px solid var(--divider); min-height: 96px; padding: 8px 6px; font-size: 12.5px; display: flex; flex-direction: column; gap: 3px; min-width: 0; }
    .cell.weekend { background: #FAFAFA; }
    .cell.other { opacity: .45; }
    .cell.today { outline: 2px solid var(--primary); outline-offset: -2px; }
    .cell.clickable { cursor: pointer; }
    .cell.clickable:hover { background: var(--primary-tint); }
    .num { font-weight: 600; padding-left: 2px; }
    .tag { display: block; width: 100%; text-align: left; border: 0; font-family: inherit; font-size: 10.5px; font-weight: 600; padding: 2px 6px; border-radius: 5px; line-height: 1.3;
           white-space: nowrap; overflow: hidden; text-overflow: ellipsis; cursor: pointer; }
    .tag:hover { filter: brightness(.96); }
    .more { font-size: 10.5px; color: var(--faint); padding-left: 4px; }
    .loading { display: flex; justify-content: center; padding: 8px; border-top: 1px solid var(--divider); }
    .up { display: flex; gap: 10px; padding: 8px 0; border-bottom: 1px solid var(--divider); }
    .up:last-child { border-bottom: 0; }
    .strip { width: 5px; border-radius: 3px; flex-shrink: 0; }
    .person { display: flex; justify-content: space-between; padding: 7px 0; font-size: 13px; gap: 8px; }
  `]
})
export class CalendarComponent {
  private readonly api = inject(CalendarService);
  private readonly auth = inject(AuthService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);

  protected readonly weekdays = ['MON', 'TUE', 'WED', 'THU', 'FRI', 'SAT', 'SUN'];
  protected readonly maxTags = MAX_TAGS;
  protected readonly currentMonth = todayIst().slice(0, 7);
  protected readonly canEdit = this.auth.role() === 'HR' || this.auth.role() === 'Admin';

  protected readonly month = signal(this.currentMonth);
  protected readonly items = signal<CalendarItem[]>([]);
  protected readonly upcoming = signal<CalendarItem[]>([]);
  protected readonly loading = signal(false);
  protected readonly label = computed(() => monthLabel(this.month()));

  /** The visible weeks: from the Monday on or before the 1st to the Sunday on or after the last day. */
  protected readonly cells = computed<Cell[]>(() => {
    const [y, m] = this.month().split('-').map(Number);
    const first = new Date(y, m - 1, 1);
    const last = new Date(y, m, 0);
    const start = new Date(first);
    start.setDate(first.getDate() - ((first.getDay() + 6) % 7));
    const end = new Date(last);
    end.setDate(last.getDate() + ((7 - last.getDay()) % 7));

    const today = todayIst();
    const byDay = new Map<string, CalendarItem[]>();
    for (const item of this.items()) {
      for (let d = fromIsoDate(item.start); toIsoDate(d) <= item.end; d.setDate(d.getDate() + 1)) {
        const key = toIsoDate(d);
        byDay.set(key, [...(byDay.get(key) ?? []), item]);
      }
    }

    const cells: Cell[] = [];
    for (const d = new Date(start); d <= end; d.setDate(d.getDate() + 1)) {
      const date = toIsoDate(d);
      cells.push({
        date, day: d.getDate(), inMonth: d.getMonth() === m - 1, weekend: d.getDay() === 0 || d.getDay() === 6, today: date === today,
        items: (byDay.get(date) ?? []).sort((a, b) => order(a) - order(b))
      });
    }
    return cells;
  });

  protected readonly birthdays = computed(() => this.items().filter(i => i.kind === 'Birthday' && i.start.startsWith(this.month())));
  protected readonly anniversaries = computed(() => this.items().filter(i => i.kind === 'Anniversary' && i.start.startsWith(this.month())));

  constructor() {
    inject(PageHeaderService).set('Company Calendar');
    this.loadMonth();
    this.loadUpcoming();
  }

  protected colors(item: CalendarItem): [string, string] { return TAG[item.kind] ?? TAG['Event']; }

  protected tagText(item: CalendarItem): string {
    switch (item.kind) {
      case 'Leave': return item.isMine ? 'You · on leave' : `${item.title} · leave`;
      case 'Birthday': return `${item.title} · birthday`;
      case 'Anniversary': return `${item.title} · ${item.subtitle}`;
      default: return item.title;
    }
  }

  protected move(by: number): void { this.month.set(shiftMonth(this.month(), by)); this.loadMonth(); }
  protected goToToday(): void { this.month.set(this.currentMonth); this.loadMonth(); }

  private loadMonth(): void {
    const cells = this.cells();
    this.loading.set(true);
    this.api.items(cells[0].date, cells[cells.length - 1].date).subscribe({
      next: items => { this.items.set(items); this.loading.set(false); },
      error: err => { this.loading.set(false); this.notify.error(toApiError(err).detail); }
    });
  }

  private loadUpcoming(): void {
    this.api.upcoming(5).subscribe({ next: u => this.upcoming.set(u), error: () => this.upcoming.set([]) });
  }

  protected add(date?: string): void {
    this.dialog.open(CalendarEventDialogComponent, { data: { mode: 'create', date } }).afterClosed().subscribe(r => this.refreshAfter(r));
  }

  protected cellClick(cell: Cell): void {
    if (this.canEdit) this.add(cell.date);
  }

  protected open(item: CalendarItem, event: Event): void {
    event.stopPropagation();
    const editable = this.canEdit && (item.kind === 'Holiday' || item.kind === 'Event');
    this.dialog.open(CalendarEventDialogComponent, { data: { mode: editable ? 'edit' : 'view', item } }).afterClosed().subscribe(r => this.refreshAfter(r));
  }

  private refreshAfter(result: unknown): void {
    if (result === 'saved' || result === 'deleted') { this.loadMonth(); this.loadUpcoming(); }
  }
}

/** Holidays first, then events, then leave, then people. */
function order(item: CalendarItem): number {
  return ['Holiday', 'Event', 'Leave', 'Birthday', 'Anniversary'].indexOf(item.kind);
}
