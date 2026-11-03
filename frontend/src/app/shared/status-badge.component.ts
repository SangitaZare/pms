import { Component, computed, input } from '@angular/core';

type Tone = 'green' | 'amber' | 'red' | 'indigo' | 'blue' | 'slate';

const STATUS: Record<string, [string, Tone]> = {
  // attendance days
  InProgress: ['In progress', 'green'], FullDay: ['Full Day', 'green'], ShortDay: ['Short Day', 'amber'],
  HalfDay: ['Half Day', 'amber'], Absent: ['Absent', 'red'], OnLeave: ['On Leave', 'indigo'],
  HolidayWeekend: ['Weekend', 'slate'], ExtraDay: ['Extra Day', 'blue'], MissedCheckout: ['Missed Checkout', 'red'],
  // live and today
  NotCheckedIn: ['Not checked in', 'red'], Working: ['Working', 'green'], OnBreak: ['On break', 'amber'],
  CheckedOut: ['Checked out', 'slate'], NonWorkingDay: ['Off today', 'slate'],
  // leave requests
  Pending: ['Pending', 'amber'], Approved: ['Approved', 'green'], Rejected: ['Rejected', 'red'], Cancelled: ['Cancelled', 'slate'],
  // people
  Active: ['Active', 'green'], Inactive: ['Inactive', 'slate'], HR: ['HR', 'indigo'], Admin: ['Admin', 'blue'], Employee: ['Employee', 'slate'],
  Locked: ['Locked', 'red']
};

/** One coloured pill for any status the API sends, with the design's colours. */
@Component({
  selector: 'app-status-badge',
  template: `<span class="badge" [class]="'b-' + view().tone">{{ view().label }}</span>`
})
export class StatusBadgeComponent {
  readonly status = input.required<string | null | undefined>();
  /** Shown instead of the standard wording, e.g. "Holiday" for a weekday holiday. */
  readonly label = input<string | null>(null);

  protected readonly view = computed(() => {
    const [text, tone] = STATUS[this.status() ?? ''] ?? [this.status() ?? '', 'slate' as Tone];
    return { label: this.label() ?? text, tone };
  });
}
