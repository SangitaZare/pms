import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, ValidationErrors, Validators, AbstractControl } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { CalendarEventType, CalendarItem } from '../../core/api.models';
import { applyFieldErrors, toApiError } from '../../core/api-error';
import { CalendarService } from '../../core/calendar.service';
import { NotifyService } from '../../core/notify.service';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { DateFieldComponent } from '../../shared/date-field.component';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { formatDate, formatRange, fromIsoDate, toIsoDate } from '../../shared/dates';

export interface CalendarDialogData {
  mode: 'create' | 'edit' | 'view';
  item?: CalendarItem;
  /** The day that was clicked, to start a new event on. */
  date?: string;
}

const endNotBeforeStart = (control: AbstractControl): ValidationErrors | null => {
  const start = control.parent?.get('startDate')?.value as Date | null;
  const end = control.value as Date | null;
  return start && end && end < start ? { message: 'End date must be on or after the start date.' } : null;
};

/** Add or edit a holiday or event (HR and Admin), or just read the details of anything on the calendar. */
@Component({
  selector: 'app-calendar-event-dialog',
  imports: [ReactiveFormsModule, MatProgressSpinnerModule, DateFieldComponent, FieldErrorComponent],
  template: `
    <div class="box">
      @if (data.mode === 'view') {
        <h2>{{ data.item?.title }}</h2>
        <p class="muted" style="margin: 6px 0 14px; font-size: 13.5px">{{ range() }}</p>
        @if (data.item?.subtitle) { <p style="font-size: 13.5px; margin-bottom: 8px">{{ data.item?.subtitle }}</p> }
        @if (data.item?.description) { <p class="muted" style="font-size: 13.5px; line-height: 1.55">{{ data.item?.description }}</p> }
        <div class="foot"><button type="button" class="btn btn-outline" (click)="ref.close()">Close</button></div>
      } @else {
        <h2>{{ data.mode === 'create' ? 'Add holiday or event' : 'Edit ' + (type.value === 'Holiday' ? 'holiday' : 'event') }}</h2>

        <form [formGroup]="form" (ngSubmit)="save()" novalidate style="margin-top: 16px">
          @if (error(); as e) { <div class="form-error" role="alert">{{ e }}</div> }

          <label class="lbl" for="ev-title">Title</label>
          <input id="ev-title" class="input" formControlName="title" placeholder="Christmas" [class.invalid]="form.controls.title.touched && form.controls.title.invalid" />
          <app-field-error [control]="form.controls.title" label="Title" />

          <div class="field-row" style="margin-top: 14px">
            <div class="field">
              <label class="lbl" for="ev-type">Type</label>
              <select id="ev-type" class="input" [formControl]="type">
                <option value="Holiday">Holiday</option>
                <option value="Event">Event</option>
              </select>
            </div>
          </div>

          @if (locked) { <div class="card-tint" style="margin-bottom: 14px">This holiday has already started, so only its title and description can change.</div> }

          <div class="field-row">
            <div class="field"><label class="lbl" for="ev-start">Start date</label><app-date-field inputId="ev-start" label="Start date" [control]="form.controls.startDate" /></div>
            <div class="field"><label class="lbl" for="ev-end">End date</label><app-date-field inputId="ev-end" label="End date" [control]="form.controls.endDate" [min]="form.controls.startDate.value" /></div>
          </div>

          <label class="lbl" for="ev-desc">Description <span class="faint">(optional)</span></label>
          <textarea id="ev-desc" class="input" rows="3" formControlName="description" placeholder="Anything people should know"></textarea>
          <app-field-error [control]="form.controls.description" label="Description" />

          <div class="foot">
            @if (data.mode === 'edit' && !locked) { <button type="button" class="btn btn-outline danger" (click)="remove()" [disabled]="loading()">Delete</button> }
            <span style="flex: 1"></span>
            <button type="button" class="btn btn-outline" (click)="ref.close()">Cancel</button>
            <button type="submit" class="btn btn-primary" [disabled]="form.invalid || loading()">
              @if (loading()) { <mat-spinner diameter="16" /> } {{ data.mode === 'create' ? 'Add' : 'Save' }}
            </button>
          </div>
        </form>
      }
    </div>
  `,
  styles: [`
    .box { padding: 24px; width: min(480px, 92vw); }
    h2 { font-size: 17px; font-weight: 700; }
    .foot { display: flex; gap: 10px; margin-top: 22px; justify-content: flex-end; }
    .danger { color: #B91C1C; border-color: #FECACA; }
  `]
})
export class CalendarEventDialogComponent {
  protected readonly data = inject<CalendarDialogData>(MAT_DIALOG_DATA);
  protected readonly ref = inject<MatDialogRef<CalendarEventDialogComponent, 'saved' | 'deleted' | undefined>>(MatDialogRef);
  private readonly api = inject(CalendarService);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);
  private readonly fb = inject(FormBuilder);

  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly item = this.data.item;
  /** A holiday that has started keeps its dates (attendance and leave counts depend on them). */
  protected readonly locked = this.data.mode === 'edit' && this.item?.kind === 'Holiday' && this.item.start <= new Date().toISOString().slice(0, 10);

  protected readonly type = this.fb.nonNullable.control<CalendarEventType>(this.item?.kind === 'Event' ? 'Event' : 'Holiday');

  protected readonly form = this.fb.group({
    title: this.fb.nonNullable.control(this.item?.title ?? '', [Validators.required, Validators.minLength(3), Validators.maxLength(100)]),
    startDate: this.fb.control<Date | null>(this.item ? fromIsoDate(this.item.start) : this.data.date ? fromIsoDate(this.data.date) : null, Validators.required),
    endDate: this.fb.control<Date | null>(this.item ? fromIsoDate(this.item.end) : this.data.date ? fromIsoDate(this.data.date) : null, [Validators.required, endNotBeforeStart]),
    description: this.fb.nonNullable.control(this.item?.description ?? '', Validators.maxLength(1000))
  });

  constructor() {
    if (this.locked) {
      this.form.controls.startDate.disable();
      this.form.controls.endDate.disable();
      this.type.disable();
    }
    this.form.controls.startDate.valueChanges.subscribe(() => this.form.controls.endDate.updateValueAndValidity());
  }

  protected range(): string {
    const i = this.data.item;
    return i ? (i.start === i.end ? formatDate(i.start) : `${formatDate(i.start)} – ${formatDate(i.end)}`) : '';
  }

  protected save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.loading()) return;

    const v = this.form.getRawValue();
    const body = {
      title: v.title.trim(), type: this.type.getRawValue(), startDate: toIsoDate(v.startDate!), endDate: toIsoDate(v.endDate!),
      description: v.description.trim() || null
    };
    this.loading.set(true);
    this.error.set(null);

    const request = this.data.mode === 'edit' ? this.api.update(this.item!.id!, body) : this.api.create(body);
    request.subscribe({
      next: () => {
        this.notify.success(this.data.mode === 'edit' ? 'Saved' : 'Added to the calendar. Everyone has been notified.');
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

  protected remove(): void {
    this.confirm.ask({ title: 'Delete from the calendar?', message: `"${this.item!.title}" (${formatRange(this.item!.start, this.item!.end)}) will be removed for everyone.`, confirmLabel: 'Delete', tone: 'danger' })
      .subscribe(answer => {
        if (answer === null) return;
        this.loading.set(true);
        this.api.delete(this.item!.id!).subscribe({
          next: () => { this.notify.success('Deleted'); this.ref.close('deleted'); },
          error: err => { this.loading.set(false); this.error.set(toApiError(err).detail); }
        });
      });
  }
}
