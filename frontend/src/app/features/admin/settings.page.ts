import { Component, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { forkJoin, of } from 'rxjs';
import { LeaveType, WorkSettings } from '../../core/api.models';
import { applyFieldErrors, toApiError } from '../../core/api-error';
import { EmployeesService, SettingsService } from '../../core/employees.service';
import { LeavesService } from '../../core/leaves.service';
import { NotifyService } from '../../core/notify.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { formatDuration, parseDuration } from '../../shared/dates';
import { FieldErrorComponent } from '../../shared/field-error.component';

const minutes = (label: string, min: number, max: number) => (c: AbstractControl): ValidationErrors | null => {
  const value = parseDuration(c.value);
  if (value === null) return { message: `Enter ${label} like 8h 00m, 8:00 or 45 min.` };
  return value < min || value > max ? { message: `${label[0].toUpperCase() + label.slice(1)} must be between ${formatDuration(min)} and ${formatDuration(max)}.` } : null;
};

/** A cut-off at midnight means late marks are off (nobody can check in after it). */
const LATE_MARKS_OFF = 1440;
const EARLIEST_LATE_TIME = 360;

const timeToMinutes = (time: string): number => { const [h, m] = time.split(':').map(Number); return h * 60 + m; };
const minutesToTime = (minutes: number): string => `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`;

const lateTime = (c: AbstractControl): ValidationErrors | null =>
  !c.value || timeToMinutes(c.value) < EARLIEST_LATE_TIME ? { message: 'Choose a time between 6:00 AM and 11:59 PM.' } : null;

interface TypeRow { type: LeaveType; quota: string; allowHalfDay: boolean; maxBackDays: number; isActive: boolean; }

@Component({
  selector: 'app-settings',
  imports: [ReactiveFormsModule, MatProgressSpinnerModule, FieldErrorComponent],
  template: `
    <div class="page" style="max-width: 800px">
      @if (loaded()) {
        <form class="stack" [formGroup]="form" (ngSubmit)="save()" novalidate>
          @if (error(); as e) { <div class="form-error" role="alert">{{ e }}</div> }

          <div class="card" style="padding: 24px">
            <p class="title" style="margin-bottom: 4px">Work hours &amp; day status</p>
            <p class="muted" style="font-size: 12.5px; margin-bottom: 18px">These thresholds decide how a day is marked. Changes apply from the next check-out; days already closed keep their status.</p>
            <div class="field-row" style="margin-bottom: 0">
              <div class="field"><label class="lbl" for="req">Required work hours</label>
                <input id="req" class="input" formControlName="requiredWorkMinutes" [class.invalid]="bad('requiredWorkMinutes')" />
                <app-field-error [control]="form.controls.requiredWorkMinutes" label="Required work hours" /></div>
              <div class="field"><label class="lbl" for="short">Short Day threshold</label>
                <input id="short" class="input" formControlName="shortDayMinutes" [class.invalid]="bad('shortDayMinutes')" />
                <app-field-error [control]="form.controls.shortDayMinutes" label="Short Day threshold" /></div>
              <div class="field"><label class="lbl" for="half">Half Day threshold</label>
                <input id="half" class="input" formControlName="halfDayMinutes" [class.invalid]="bad('halfDayMinutes')" />
                <app-field-error [control]="form.controls.halfDayMinutes" label="Half Day threshold" /></div>
            </div>
            <p class="faint" style="font-size: 12px; margin-top: 12px">A day with at least the required hours is a Full Day; Short Day and Half Day need at least their threshold; below the Half Day threshold is Absent.</p>
          </div>

          <div class="card" style="padding: 24px">
            <p class="title" style="margin-bottom: 4px">Break limits</p>
            <p class="muted" style="font-size: 12.5px; margin-bottom: 18px">Going over shows a warning to the employee and is flagged for HR &mdash; it does not block the break.</p>
            <div class="field-row" style="margin-bottom: 0">
              <div class="field"><label class="lbl" for="lunch">Lunch limit</label>
                <input id="lunch" class="input" formControlName="lunchLimitMinutes" [class.invalid]="bad('lunchLimitMinutes')" />
                <app-field-error [control]="form.controls.lunchLimitMinutes" label="Lunch limit" /></div>
              <div class="field"><label class="lbl" for="tea">Tea limit</label>
                <input id="tea" class="input" formControlName="teaLimitMinutes" [class.invalid]="bad('teaLimitMinutes')" />
                <app-field-error [control]="form.controls.teaLimitMinutes" label="Tea limit" /></div>
            </div>
          </div>

          <div class="card" style="padding: 24px">
            <p class="title" style="margin-bottom: 4px">Late arrivals</p>
            <p class="muted" style="font-size: 12.5px; margin-bottom: 18px">A check-in after this time (IST, to the minute) is a late mark, shown on the timesheet and in HR's reports. It does not change the day's status. Applies to check-ins from now on; days already marked keep their mark.</p>
            <label class="check"><input type="checkbox" formControlName="lateMarksOn" /> Mark late arrivals</label>
            <div class="field-row" style="margin: 12px 0 0">
              <div class="field"><label class="lbl" for="late">Late after</label>
                <input id="late" class="input" type="time" formControlName="lateAfter" [class.invalid]="bad('lateAfter')" />
                <app-field-error [control]="form.controls.lateAfter" label="Late-arrival time" /></div>
            </div>
            <p class="faint" style="font-size: 12px; margin-top: 12px">Not marked late: weekend or holiday work, a full day of approved leave, and a day with first-half leave.</p>
          </div>

          <div class="card" style="overflow: hidden">
            <div style="padding: 20px 24px; border-bottom: 1px solid var(--divider)">
              <p class="title" style="margin-bottom: 4px">Leave types &amp; yearly quota</p>
              <p class="muted" style="font-size: 12.5px">Quotas reset every 1 January. A quota change shows in everyone's balance straight away.</p>
            </div>
            <div class="table-scroll">
              <table class="tbl">
                <thead><tr><th>Leave type</th><th>Days / year</th><th>Paid</th><th>Half day</th><th>Back-dated (days)</th><th>Active</th></tr></thead>
                <tbody>
                  @for (row of rows(); track row.type.id) {
                    <tr>
                      <td>{{ row.type.name }}</td>
                      <td>
                        @if (row.type.isPaid) {
                          <input class="input num" type="number" min="0" max="366" step="0.5" [value]="row.quota" (input)="edit(row, 'quota', $any($event.target).value)" [attr.aria-label]="row.type.name + ' days per year'" />
                        } @else { <span class="muted">No limit</span> }
                      </td>
                      <td>{{ row.type.isPaid ? 'Yes' : 'No' }}</td>
                      <td><input type="checkbox" [checked]="row.allowHalfDay" (change)="edit(row, 'allowHalfDay', $any($event.target).checked)" [attr.aria-label]="row.type.name + ' half day'" /></td>
                      <td><input class="input num" type="number" min="0" max="30" [value]="row.maxBackDays" (input)="edit(row, 'maxBackDays', $any($event.target).value)" [attr.aria-label]="row.type.name + ' back-dated days'" /></td>
                      <td><input type="checkbox" [checked]="row.isActive" (change)="edit(row, 'isActive', $any($event.target).checked)" [attr.aria-label]="row.type.name + ' active'" /></td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </div>

          <div>
            <button type="submit" class="btn btn-primary" [disabled]="form.invalid || saving()">
              @if (saving()) { <mat-spinner diameter="18" /> } Save changes
            </button>
          </div>
        </form>
      } @else {
        <div class="spinner-wrap"><mat-spinner diameter="30" /></div>
      }
    </div>
  `,
  styles: [`.num { width: 84px; padding: 7px 10px; } .check { display: flex; align-items: center; gap: 8px; font-size: 13.5px; cursor: pointer; }`]
})
export class SettingsComponent {
  private readonly settings = inject(SettingsService);
  private readonly leaves = inject(LeavesService);
  private readonly notify = inject(NotifyService);
  private readonly fb = inject(FormBuilder);

  protected readonly loaded = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly rows = signal<TypeRow[]>([]);
  private original: TypeRow[] = [];

  protected readonly form = this.fb.nonNullable.group({
    requiredWorkMinutes: ['', [Validators.required, minutes('work hours', 60, 960)]],
    shortDayMinutes: ['', [Validators.required, minutes('a duration', 1, 959)]],
    halfDayMinutes: ['', [Validators.required, minutes('a duration', 1, 958)]],
    lunchLimitMinutes: ['', [Validators.required, minutes('a duration', 5, 240)]],
    teaLimitMinutes: ['', [Validators.required, minutes('a duration', 5, 120)]],
    lateMarksOn: [true],
    lateAfter: ['09:45', [Validators.required, lateTime]]
  });

  constructor() {
    inject(PageHeaderService).set('Settings');
    // The time only matters while late marks are on.
    this.form.controls.lateMarksOn.valueChanges.subscribe(on => (on ? this.form.controls.lateAfter.enable() : this.form.controls.lateAfter.disable()));
    forkJoin({ s: this.settings.get(), types: this.leaves.types() }).subscribe({
      next: ({ s, types }) => {
        this.form.patchValue(toText(s));
        this.rows.set(types.map(t => ({ type: t, quota: t.annualQuota === null ? '' : String(t.annualQuota), allowHalfDay: t.allowHalfDay, maxBackDays: t.maxBackDays, isActive: t.isActive })));
        this.original = structuredClone(this.rows());
        this.loaded.set(true);
      },
      error: err => this.notify.error(toApiError(err).detail)
    });
  }

  protected bad(field: keyof typeof this.form.controls): boolean {
    const c = this.form.controls[field];
    return c.touched && c.invalid;
  }

  protected edit(row: TypeRow, field: 'quota' | 'allowHalfDay' | 'maxBackDays' | 'isActive', value: string | boolean): void {
    this.rows.update(list => list.map(r => (r === row ? { ...r, [field]: field === 'maxBackDays' ? Number(value) : value } : r)));
  }

  protected save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.saving()) return;

    const v = this.form.getRawValue();
    const body: WorkSettings = {
      requiredWorkMinutes: parseDuration(v.requiredWorkMinutes)!, shortDayMinutes: parseDuration(v.shortDayMinutes)!, halfDayMinutes: parseDuration(v.halfDayMinutes)!,
      lunchLimitMinutes: parseDuration(v.lunchLimitMinutes)!, teaLimitMinutes: parseDuration(v.teaLimitMinutes)!,
      lateAfterMinutes: v.lateMarksOn ? timeToMinutes(v.lateAfter) : LATE_MARKS_OFF
    };

    this.saving.set(true);
    this.error.set(null);

    // Only the leave types that were actually edited are sent.
    const changed = this.rows().filter((r, i) => JSON.stringify(r) !== JSON.stringify(this.original[i]));
    const typeSaves = changed.map(r => this.leaves.updateType(r.type.id, {
      name: r.type.name, annualQuota: r.type.isPaid ? Number(r.quota) : null, isPaid: r.type.isPaid, allowHalfDay: r.allowHalfDay, maxBackDays: r.maxBackDays, isActive: r.isActive
    }));

    forkJoin({ saved: this.settings.update(body), types: typeSaves.length ? forkJoin(typeSaves) : of([]) }).subscribe({
      next: ({ saved }) => {
        this.saving.set(false);
        this.form.patchValue(toText(saved));
        this.original = structuredClone(this.rows());
        this.notify.success('Settings saved');
      },
      error: err => {
        this.saving.set(false);
        const api = toApiError(err);
        const leftover = applyFieldErrors(this.form, api);
        this.error.set(leftover[0] ?? (Object.keys(api.errors).length ? null : api.detail));
      }
    });
  }
}

/** Minutes shown as the design does: "8h 00m" for hours, "45 min" for the break limits. */
function toText(s: WorkSettings) {
  return {
    requiredWorkMinutes: formatDuration(s.requiredWorkMinutes), shortDayMinutes: formatDuration(s.shortDayMinutes), halfDayMinutes: formatDuration(s.halfDayMinutes),
    lunchLimitMinutes: `${s.lunchLimitMinutes} min`, teaLimitMinutes: `${s.teaLimitMinutes} min`,
    lateMarksOn: s.lateAfterMinutes < LATE_MARKS_OFF,
    lateAfter: s.lateAfterMinutes < LATE_MARKS_OFF ? minutesToTime(s.lateAfterMinutes) : '09:45'
  };
}
