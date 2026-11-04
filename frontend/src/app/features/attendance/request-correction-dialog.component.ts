import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { AttendanceDay } from '../../core/api.models';
import { applyFieldErrors, toApiError } from '../../core/api-error';
import { CorrectionRequestsService } from '../../core/correction-requests.service';
import { NotifyService } from '../../core/notify.service';
import { formatDate, formatTime, istInstant, istTimeInput } from '../../shared/dates';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { StatusBadgeComponent } from '../../shared/status-badge.component';

export interface RequestCorrectionData { day: AttendanceDay; }

const MAX_REASON = 400;

/** An employee asks HR to correct one of their own days: the right check-in and check-out, and why. Breaks stay as recorded. */
@Component({
  selector: 'app-request-correction-dialog',
  imports: [ReactiveFormsModule, MatProgressSpinnerModule, FieldErrorComponent, StatusBadgeComponent],
  template: `
    <div class="box">
      <h2>Request a correction</h2>
      <p class="muted sub">
        {{ date }} &middot; recorded <strong>{{ recorded() }}</strong> <app-status-badge [status]="data.day.status" />
      </p>

      <form [formGroup]="form" (ngSubmit)="save()" novalidate>
        @if (error(); as e) { <div class="form-error" role="alert">{{ e }}</div> }

        <div class="field-row">
          <div class="field">
            <label class="lbl" for="rc-in">Check in</label>
            <input id="rc-in" class="input" type="time" formControlName="checkIn" [class.invalid]="form.controls.checkIn.touched && form.controls.checkIn.invalid" />
            <app-field-error [control]="form.controls.checkIn" label="Check-in time" />
          </div>
          <div class="field">
            <label class="lbl" for="rc-out">Check out</label>
            <input id="rc-out" class="input" type="time" formControlName="checkOut" [class.invalid]="form.controls.checkOut.touched && form.controls.checkOut.invalid" />
            <app-field-error [control]="form.controls.checkOut" label="Check-out time" />
          </div>
        </div>
        <p class="faint note">Times are in IST, on {{ date }}. Your breaks stay as recorded, so they must fall between these times.</p>

        <label class="lbl" for="rc-why" style="margin-top: 14px">Reason</label>
        <textarea id="rc-why" class="input" rows="3" formControlName="reason" placeholder="I forgot to check out, I left at 6:30 PM"
                  [class.invalid]="form.controls.reason.touched && form.controls.reason.invalid"></textarea>
        <div class="count" [class.over]="remaining() < 0">{{ remaining() }} characters left</div>
        <app-field-error [control]="form.controls.reason" label="Reason" />

        <p class="faint note">HR is notified and decides. You can cancel the request until then.</p>

        <div class="foot">
          <button type="button" class="btn btn-outline" (click)="ref.close()">Cancel</button>
          <button type="submit" class="btn btn-primary" [disabled]="form.invalid || loading()">
            @if (loading()) { <mat-spinner diameter="16" /> } Send request
          </button>
        </div>
      </form>
    </div>
  `,
  styles: [`
    .box { padding: 24px; width: min(480px, 92vw); }
    h2 { font-size: 17px; font-weight: 700; }
    .sub { font-size: 13.5px; margin: 4px 0 16px; display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
    .note { font-size: 12.5px; margin-top: 6px; }
    .count { font-size: 12px; color: var(--faint); text-align: right; margin-top: 4px; }
    .count.over { color: var(--danger); }
    .foot { display: flex; gap: 10px; justify-content: flex-end; margin-top: 20px; }
  `]
})
export class RequestCorrectionDialogComponent {
  protected readonly data = inject<RequestCorrectionData>(MAT_DIALOG_DATA);
  protected readonly ref = inject<MatDialogRef<RequestCorrectionDialogComponent, 'saved' | undefined>>(MatDialogRef);
  private readonly api = inject(CorrectionRequestsService);
  private readonly notify = inject(NotifyService);
  private readonly fb = inject(FormBuilder);

  protected readonly date = formatDate(this.data.day.date);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = this.fb.group({
    checkIn: this.fb.nonNullable.control(this.data.day.checkInUtc ? istTimeInput(this.data.day.checkInUtc) : '', Validators.required),
    checkOut: this.fb.nonNullable.control(this.data.day.checkOutUtc ? istTimeInput(this.data.day.checkOutUtc) : '', Validators.required),
    reason: this.fb.nonNullable.control('', [Validators.required, Validators.minLength(10), Validators.maxLength(MAX_REASON)])
  });

  protected readonly remaining = () => MAX_REASON - this.form.controls.reason.value.length;

  protected recorded(): string {
    const d = this.data.day;
    const inTime = d.checkInUtc ? formatTime(d.checkInUtc) : '—';
    const outTime = d.checkOutUtc ? formatTime(d.checkOutUtc) : 'no check-out';
    return `${inTime} to ${outTime}`;
  }

  protected save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.loading()) return;

    const v = this.form.getRawValue();
    if (v.reason.trim().length < 10) {
      this.error.set('Give a reason of at least 10 characters.');
      return;
    }
    if (v.checkOut <= v.checkIn) {
      this.error.set('Check-out must be after check-in.');
      return;
    }

    this.loading.set(true);
    this.error.set(null);
    this.api.create({
      attendanceRecordId: this.data.day.recordId!,
      checkIn: istInstant(this.data.day.date, v.checkIn),
      checkOut: istInstant(this.data.day.date, v.checkOut),
      reason: v.reason.trim()
    }).subscribe({
      next: () => {
        this.notify.success('Request sent. HR has been notified.');
        this.ref.close('saved');
      },
      error: err => {
        this.loading.set(false);
        const api = toApiError(err);
        const leftover = applyFieldErrors(this.form, api);
        this.error.set(leftover[0] ?? (Object.keys(api.errors).length ? null : api.detail));
      }
    });
  }
}
