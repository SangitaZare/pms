import { AfterViewInit, Component, DestroyRef, ElementRef, computed, effect, inject, signal, viewChild } from '@angular/core';
import { Calendar, EventInput } from '@fullcalendar/core';
import dayGridPlugin from '@fullcalendar/daygrid';
import interactionPlugin from '@fullcalendar/interaction';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { CalendarItem } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { CalendarService } from '../../core/calendar.service';
import { NotifyService } from '../../core/notify.service';
import { HeaderActionsDirective, PageHeaderService } from '../../layout/page-header.service';
import { IconComponent } from '../../shared/icon.component';
import { fromIsoDate, monthLabel, todayIst, toIsoDate } from '../../shared/dates';
import { PIPES } from '../../shared/pipes';
import { CalendarEventDialogComponent } from './calendar-event-dialog.component';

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
        <button type="button" class="btn btn-primary btn-sm" aria-label="Add event" (click)="add()"><app-icon name="plus" [size]="15" /> <span class="btn-label">Add event</span></button>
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

          <div class="scroll"><div #host class="fc-host"></div></div>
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
    .fc-host { min-width: 650px; }
    :host ::ng-deep .fc { --fc-border-color: var(--divider); --fc-today-bg-color: transparent; --fc-neutral-bg-color: #FAFAFA; font-size: 12.5px; }
    :host ::ng-deep .fc-theme-standard td, :host ::ng-deep .fc-theme-standard th { border-color: var(--divider); }
    :host ::ng-deep .fc .fc-col-header-cell-cushion { padding: 8px; font-size: 11px; font-weight: 600; color: var(--faint); text-decoration: none; }
    :host ::ng-deep .fc .fc-daygrid-day.weekend, :host ::ng-deep .fc .fc-col-header-cell.weekend { background: #FAFAFA; }
    :host ::ng-deep .fc .fc-daygrid-day.fc-day-other .fc-daygrid-day-frame { opacity: .45; }
    :host ::ng-deep .fc .fc-daygrid-day.fc-day-today { outline: 2px solid var(--primary); outline-offset: -2px; }
    :host ::ng-deep .fc .fc-daygrid-day.clickable { cursor: pointer; }
    :host ::ng-deep .fc .fc-daygrid-day.clickable:hover { background: var(--primary-tint); }
    :host ::ng-deep .fc .fc-daygrid-day-frame { min-height: 96px; }
    :host ::ng-deep .fc .fc-daygrid-day-number { font-weight: 600; padding: 8px 8px 2px; color: inherit; text-decoration: none; }
    :host ::ng-deep .fc .fc-daygrid-event { border: 0; border-radius: 5px; font-size: 10.5px; font-weight: 600; line-height: 1.3; margin: 1px 4px; padding: 2px 6px; cursor: pointer; }
    :host ::ng-deep .fc .fc-event-main { color: inherit; overflow: hidden; }
    :host ::ng-deep .fc .fc-event-title { display: block; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-weight: 600; }
    :host ::ng-deep .fc .fc-daygrid-more-link { font-size: 10.5px; color: var(--faint); padding-left: 6px; }
    .loading { display: flex; justify-content: center; padding: 8px; border-top: 1px solid var(--divider); }
    .up { display: flex; gap: 10px; padding: 8px 0; border-bottom: 1px solid var(--divider); }
    .up:last-child { border-bottom: 0; }
    .strip { width: 5px; border-radius: 3px; flex-shrink: 0; }
    .person { display: flex; justify-content: space-between; padding: 7px 0; font-size: 13px; gap: 8px; }
  `]
})
export class CalendarComponent implements AfterViewInit {
  private readonly api = inject(CalendarService);
  private readonly auth = inject(AuthService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);

  protected readonly maxTags = MAX_TAGS;
  protected readonly currentMonth = todayIst().slice(0, 7);
  protected readonly canEdit = this.auth.role() === 'HR' || this.auth.role() === 'Admin';

  protected readonly month = signal(this.currentMonth);
  protected readonly items = signal<CalendarItem[]>([]);
  protected readonly upcoming = signal<CalendarItem[]>([]);
  protected readonly loading = signal(false);
  protected readonly label = computed(() => monthLabel(this.month()));

  protected readonly birthdays = computed(() => this.items().filter(i => i.kind === 'Birthday' && i.start.startsWith(this.month())));
  protected readonly anniversaries = computed(() => this.items().filter(i => i.kind === 'Anniversary' && i.start.startsWith(this.month())));

  private readonly host = viewChild.required<ElementRef<HTMLElement>>('host');
  private calendar?: Calendar;
  private readonly destroyRef = inject(DestroyRef);

  constructor() {
    inject(PageHeaderService).set('Company Calendar');
    this.loadUpcoming();

    // Push the loaded items into FullCalendar; an item spanning days is one event (its end is inclusive here, exclusive there).
    effect(() => {
      const events: EventInput[] = this.items().map((item, i) => {
        const [bg, fg] = this.colors(item);
        return {
          id: `${item.kind}-${item.id ?? item.employeeId}-${i}`, title: this.tagText(item), start: item.start, end: toIsoDate(addDay(item.end)),
          allDay: true, backgroundColor: bg, textColor: fg, extendedProps: { item }
        };
      });
      this.calendar?.removeAllEvents();
      this.calendar?.addEventSource(events);
    });
  }

  ngAfterViewInit(): void {
    this.calendar = new Calendar(this.host().nativeElement, {
      plugins: [dayGridPlugin, interactionPlugin],
      initialView: 'dayGridMonth',
      initialDate: this.currentMonth + '-01',
      now: todayIst(),
      firstDay: 1,
      headerToolbar: false,
      height: 'auto',
      fixedWeekCount: false,
      showNonCurrentDates: true,
      dayMaxEvents: MAX_TAGS,
      dayHeaderFormat: { weekday: 'short' },
      dayHeaderContent: arg => arg.text.toUpperCase(),
      dayHeaderClassNames: arg => (arg.dow === 0 || arg.dow === 6 ? ['weekend'] : []),
      dayCellClassNames: arg => [...(arg.dow === 0 || arg.dow === 6 ? ['weekend'] : []), ...(this.canEdit ? ['clickable'] : [])],
      moreLinkContent: arg => `+${arg.num} more`,
      eventOrder: (a, b) => order(itemOf(a)) - order(itemOf(b)),
      eventDidMount: arg => arg.el.setAttribute('title', arg.event.title),
      dateClick: arg => { if (this.canEdit) this.add(arg.dateStr); },
      eventClick: arg => this.open(arg.event.extendedProps['item'] as CalendarItem, arg.jsEvent),
      datesSet: arg => {
        this.month.set(toIsoDate(arg.view.currentStart).slice(0, 7));
        this.loadRange(toIsoDate(arg.start), toIsoDate(new Date(arg.end.getTime() - 1)));
      }
    });
    this.calendar.render();
    this.destroyRef.onDestroy(() => this.calendar?.destroy());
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

  protected move(by: number): void { if (by < 0) this.calendar?.prev(); else this.calendar?.next(); }
  protected goToToday(): void { this.calendar?.today(); }

  private reload(): void {
    const view = this.calendar?.view;
    if (view) this.loadRange(toIsoDate(view.activeStart), toIsoDate(new Date(view.activeEnd.getTime() - 1)));
  }

  private loadRange(from: string, to: string): void {
    this.loading.set(true);
    this.api.items(from, to).subscribe({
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

  protected open(item: CalendarItem, event: Event): void {
    event.stopPropagation();
    const editable = this.canEdit && (item.kind === 'Holiday' || item.kind === 'Event');
    this.dialog.open(CalendarEventDialogComponent, { data: { mode: editable ? 'edit' : 'view', item } }).afterClosed().subscribe(r => this.refreshAfter(r));
  }

  private refreshAfter(result: unknown): void {
    if (result === 'saved' || result === 'deleted') { this.reload(); this.loadUpcoming(); }
  }
}

/** Holidays first, then events, then leave, then people. */
function order(item: CalendarItem): number {
  return ['Holiday', 'Event', 'Leave', 'Birthday', 'Anniversary'].indexOf(item.kind);
}

function addDay(iso: string): Date {
  const d = fromIsoDate(iso);
  d.setDate(d.getDate() + 1);
  return d;
}

function itemOf(event: unknown): CalendarItem {
  return (event as { extendedProps: { item: CalendarItem } }).extendedProps.item;
}
