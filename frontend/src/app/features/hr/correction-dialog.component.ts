import { Component, inject, signal } from '@angular/core';
import { FormArray, FormBuilder, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { AttendanceDetail, BreakType } from '../../core/api.models';
import { applyFieldErrors, toApiError } from '../../core/api-error';
import { AttendanceService } from '../../core/attendance.service';
import { NotifyService } from '../../core/notify.service';
import { formatDate, formatDuration, istInstant, istTimeInput } from '../../shared/dates';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { IconComponent } from '../../shared/icon.component';
import { PIPES } from '../../shared/pipes';

type BreakGroup = FormGroup<{ type: FormControl<BreakType>; start: FormControl<string>; end: FormControl<string> }>;

/** HR corrects check-in, check-out and breaks for a day, with a required reason. The old values are kept and the employee is told. */
@Component({
  selector: 'app-correction-dialog',
  imports: [ReactiveFormsModule, MatProgressSpinnerModule, FieldErrorComponent, IconComponent, PIPES],
  template: `
    <div class="box">
      @if (detail(); as d) {
        <h2>Correct attendance</h2>
        <p class="muted" style="font-size: 13.5px; margin: 4px 0 16px">{{ d.employeeName }} &middot; {{ date(d.date) }} &middot; currently {{ d.status === 'MissedCheckout' ? 'Missed Checkout' : (d.workedMinutes | duration) + ' worked' }}</p>

        @if (d.status === 'InProgress') {
          <div class="card-tint">This day is still running. Correct it after the employee checks out.</div>
          <div class="foot"><button type="button" class="btn btn-outline" (click)="ref.close()">Close</button></div>
        } @else {
          <form [formGroup]="form" (ngSubmit)="save()" novalidate>
            @if (error(); as e) { <div class="form-error" role="alert">{{ e }}</div> }

            <div class="field-row" style="margin-bottom: 8px">
              <div class="field"><label class="lbl" for="ci">Check in</label>
                <input id="ci" class="input" type="time" formControlName="checkIn" [class.invalid]="form.controls.checkIn.touched && form.controls.checkIn.invalid" />
                <app-field-error [control]="form.controls.checkIn" label="Check-in time" /></div>
              <div class="field"><label class="lbl" for="co">Check out</label>
                <input id="co" class="input" type="time" formControlName="checkOut" [class.invalid]="form.controls.checkOut.touched && form.controls.checkOut.invalid" />
                <app-field-error [control]="form.controls.checkOut" label="Check-out time" /></div>
            </div>

            <div class="between"><p class="lbl" style="margin: 8px 0">Breaks</p><button type="button" class="link" (click)="addBreak()">+ Add break</button></div>
            @for (b of breaks.controls; track $index) {
              <div class="brk" [formGroup]="b">
                <select class="input" formControlName="type" aria-label="Break type">
                  <option value="Lunch">Lunch</option><option value="Tea">Tea</option><option value="Personal">Personal</option>
                </select>
                <input class="input" type="time" formControlName="start" aria-label="Break start" />
                <input class="input" type="time" formControlName="end" aria-label="Break end" />
                <button type="button" class="x" (click)="breaks.removeAt($index)" aria-label="Remove break"><app-icon name="close" [size]="15" /></button>
              </div>
            } @empty { <p class="faint" style="font-size: 12.5px; margin-bottom: 4px">No breaks recorded.</p> }

            <label class="lbl" for="why" style="margin-top: 14px">Reason <span class="faint">(required, kept with the record)</span></label>
            <textarea id="why" class="input" rows="3" formControlName="reason" placeholder="Forgot to check out, confirmed with manager" [class.invalid]="form.controls.reason.touched && form.controls.reason.invalid"></textarea>
            <app-field-error [control]="form.controls.reason" label="Reason" />

            @if (d.corrections.length) {
              <p class="lbl" style="margin: 16px 0 6px">Earlier corrections</p>
              @for (c of d.corrections; track c.id) {
                <p class="faint" style="font-size: 12px; margin-bottom: 4px">{{ c.correctedBy }} &middot; {{ c.correctedAtUtc | istDayMonth }}: {{ c.reason }}</p>
              }
            }

            <div class="foot">
              <button type="button" class="btn btn-outline" (click)="ref.close()">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="form.invalid || loading()">
                @if (loading()) { <mat-spinner diameter="16" /> } Save correction
              </button>
            </div>
          </form>
        }
      } @else {
        <div class="spinner-wrap"><mat-spinner diameter="28" /></div>
      }
    </div>
  `,
  styles: [`
    .box { padding: 24px; width: min(560px, 94vw); max-height: 88vh; overflow-y: auto; }
    h2 { font-size: 17px; font-weight: 700; }
    .between { display: flex; justify-content: space-between; align-items: center; }
    .brk { display: grid; grid-template-columns: 1.2fr 1fr 1fr auto; gap: 8px; margin-bottom: 8px; align-items: center; }
    .x { border: 0; background: none; color: var(--faint); cursor: pointer; padding: 6px; display: flex; }
    .x:hover { color: #B91C1C; }
    .foot { display: flex; gap: 10px; justify-content: flex-end; margin-top: 22px; }
  `]
})
export class CorrectionDialogComponent {
  protected readonly ref = inject(MatDialogRef<CorrectionDialogComponent, boolean>);
  private readonly recordId = inject<{ recordId: number }>(MAT_DIALOG_DATA).recordId;
  private readonly api = inject(AttendanceService);
  private readonly notify = inject(NotifyService);
  private readonly fb = inject(FormBuilder);

  protected readonly detail = signal<AttendanceDetail | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly date = formatDate;

  protected readonly breaks = new FormArray<BreakGroup>([]);
  protected readonly form = this.fb.group({
    checkIn: this.fb.nonNullable.control('', Validators.required),
    checkOut: this.fb.nonNullable.control('', Validators.required),
    breaks: this.breaks,
    reason: this.fb.nonNullable.control('', [Validators.required, Validators.minLength(10), Validators.maxLength(500)])
  });

  constructor() {
    this.api.detail(this.recordId).subscribe({
      next: d => {
        this.detail.set(d);
        this.form.patchValue({ checkIn: istTimeInput(d.checkInUtc), checkOut: d.checkOutUtc ? istTimeInput(d.checkOutUtc) : '' });
        for (const b of d.breaks) this.breaks.push(this.breakGroup(b.type, istTimeInput(b.startUtc), b.endUtc ? istTimeInput(b.endUtc) : ''));
      },
      error: err => { this.notify.error(toApiError(err).detail); this.ref.close(false); }
    });
  }

  private breakGroup(type: BreakType = 'Personal', start = '', end = '') {
    return this.fb.nonNullable.group({
      type: this.fb.nonNullable.control<BreakType>(type, Validators.required),
      start: this.fb.nonNullable.control(start, Validators.required),
      end: this.fb.nonNullable.control(end, Validators.required)
    });
  }

  protected addBreak(): void { this.breaks.push(this.breakGroup()); }

  protected save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.loading()) return;

    const d = this.detail()!;
    const v = this.form.getRawValue();
    this.loading.set(true);
    this.error.set(null);

    this.api.correct(this.recordId, {
      checkIn: istInstant(d.date, v.checkIn),
      checkOut: istInstant(d.date, v.checkOut),
      breaks: v.breaks.map(b => ({ type: b.type, start: istInstant(d.date, b.start), end: istInstant(d.date, b.end) })),
      reason: v.reason.trim()
    }).subscribe({
      next: result => {
        this.loading.set(false);
        this.notify.success(`Corrected: ${formatDuration(result.workedMinutes)} worked, ${result.status === 'FullDay' ? 'Full Day' : result.status}. The employee has been notified.`);
        this.ref.close(true);
      },
      error: err => {
        this.loading.set(false);
        const api = toApiError(err);
        const leftover = applyFieldErrors(this.form, api);
        // Break problems have no single field, so they are shown together at the top.
        this.error.set(leftover[0] ?? (api.errors['breaks']?.[0] ?? (Object.keys(api.errors).length ? null : api.detail)));
      }
    });
  }
}

