import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Announcement } from '../../core/api.models';
import { applyFieldErrors, toApiError } from '../../core/api-error';
import { AnnouncementsService } from '../../core/announcements.service';
import { NotifyService } from '../../core/notify.service';
import { DateFieldComponent } from '../../shared/date-field.component';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { fromIsoDate, todayIst, toIsoDate } from '../../shared/dates';

export interface AnnouncementDialogData { announcement?: Announcement; }

const MAX_BODY = 2000;

/** Post a new announcement, or edit one (HR and Admin). */
@Component({
  selector: 'app-announcement-dialog',
  imports: [ReactiveFormsModule, MatProgressSpinnerModule, DateFieldComponent, FieldErrorComponent],
  template: `
    <div class="box">
      <h2>{{ editing ? 'Edit announcement' : 'New announcement' }}</h2>

      <form [formGroup]="form" (ngSubmit)="save()" novalidate style="margin-top: 16px">
        @if (error(); as e) { <div class="form-error" role="alert">{{ e }}</div> }

        <label class="lbl" for="an-title">Title</label>
        <input id="an-title" class="input" formControlName="title" placeholder="Office closed on Friday" maxlength="100"
               [class.invalid]="form.controls.title.touched && form.controls.title.invalid" />
        <app-field-error [control]="form.controls.title" label="Title" />

        <label class="lbl" for="an-body" style="margin-top: 14px">Announcement</label>
        <textarea id="an-body" class="input" rows="6" formControlName="body" placeholder="Write what everyone needs to know"
                  [class.invalid]="form.controls.body.touched && form.controls.body.invalid"></textarea>
        <div class="count" [class.over]="remaining() < 0">{{ remaining() }} characters left</div>
        <app-field-error [control]="form.controls.body" label="Announcement" />

        <div class="field-row" style="margin-top: 6px">
          <div class="field">
            <label class="lbl" for="an-end">Show until <span class="faint">(optional)</span></label>
            <app-date-field inputId="an-end" label="Show until" placeholder="No end date" [control]="form.controls.expiresOn" [min]="minDate" />
            @if (form.controls.expiresOn.value) { <button type="button" class="link clear" (click)="form.controls.expiresOn.setValue(null)">No end date</button> }
          </div>
        </div>

        <label class="check"><input type="checkbox" formControlName="isPinned" /> Pin to the top</label>

        @if (!editing) { <p class="faint note">Everyone will be notified when you post.</p> }
        @else { <p class="faint note">People are not notified again when you edit.</p> }

        <div class="foot">
          <button type="button" class="btn btn-outline" (click)="ref.close()">Cancel</button>
          <button type="submit" class="btn btn-primary" [disabled]="form.invalid || loading()">
            @if (loading()) { <mat-spinner diameter="16" /> } {{ editing ? 'Save' : 'Post' }}
          </button>
        </div>
      </form>
    </div>
  `,
  styles: [`
    .box { padding: 24px; width: min(520px, 92vw); }
    h2 { font-size: 17px; font-weight: 700; }
    textarea { resize: vertical; min-height: 120px; }
    .count { font-size: 12px; color: var(--faint); text-align: right; margin-top: 4px; }
    .count.over { color: var(--danger); }
    .clear { font-size: 12.5px; margin-top: 6px; }
    .check { display: flex; align-items: center; gap: 8px; font-size: 13.5px; margin-top: 14px; cursor: pointer; }
    .note { font-size: 12.5px; margin-top: 10px; }
    .foot { display: flex; gap: 10px; margin-top: 20px; justify-content: flex-end; }
  `]
})
export class AnnouncementDialogComponent {
  protected readonly data = inject<AnnouncementDialogData>(MAT_DIALOG_DATA);
  protected readonly ref = inject<MatDialogRef<AnnouncementDialogComponent, 'saved' | undefined>>(MatDialogRef);
  private readonly api = inject(AnnouncementsService);
  private readonly notify = inject(NotifyService);
  private readonly fb = inject(FormBuilder);

  protected readonly editing = !!this.data.announcement;
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  // An announcement that has already expired keeps its old end date, so HR can still fix its title or text.
  // Any other date has to be today or later.
  protected readonly minDate = this.earlier(fromIsoDate(todayIst()), this.data.announcement?.expiresOn);

  protected readonly form = this.fb.group({
    title: this.fb.nonNullable.control(this.data.announcement?.title ?? '', [Validators.required, Validators.minLength(3), Validators.maxLength(100)]),
    body: this.fb.nonNullable.control(this.data.announcement?.body ?? '', [Validators.required, Validators.maxLength(MAX_BODY)]),
    expiresOn: this.fb.control<Date | null>(this.data.announcement?.expiresOn ? fromIsoDate(this.data.announcement.expiresOn) : null),
    isPinned: this.fb.nonNullable.control(this.data.announcement?.isPinned ?? false)
  });

  private earlier(today: Date, existingEnd: string | null | undefined): Date {
    const end = existingEnd ? fromIsoDate(existingEnd) : null;
    return end && end < today ? end : today;
  }

  protected readonly remaining = () => MAX_BODY - this.form.controls.body.value.length;

  protected save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.loading()) return;

    const v = this.form.getRawValue();
    if (!v.title.trim() || !v.body.trim()) {
      this.error.set('Write a title and the announcement.');
      return;
    }
    const body = { title: v.title.trim(), body: v.body.trim(), isPinned: v.isPinned, expiresOn: v.expiresOn ? toIsoDate(v.expiresOn) : null };

    this.loading.set(true);
    this.error.set(null);
    const request = this.editing ? this.api.update(this.data.announcement!.id, body) : this.api.create(body);
    request.subscribe({
      next: () => {
        this.notify.success(this.editing ? 'Saved' : 'Posted. Everyone has been notified.');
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
