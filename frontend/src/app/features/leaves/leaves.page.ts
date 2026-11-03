import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { combineLatest, debounceTime, filter, of, startWith, switchMap, catchError } from 'rxjs';
import { HalfDaySession, LeaveBalance, LeaveCalculation, LeaveRequest, LeaveType } from '../../core/api.models';
import { applyFieldErrors, toApiError } from '../../core/api-error';
import { LeavesService } from '../../core/leaves.service';
import { NotifyService } from '../../core/notify.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { DateFieldComponent } from '../../shared/date-field.component';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { toIsoDate } from '../../shared/dates';
import { PIPES } from '../../shared/pipes';
import { StatusBadgeComponent } from '../../shared/status-badge.component';

const notBeforeFrom = (control: AbstractControl): ValidationErrors | null => {
  const from = control.parent?.get('fromDate')?.value as Date | null;
  const to = control.value as Date | null;
  return from && to && to < from ? { message: 'The to date must be on or after the from date.' } : null;
};

@Component({
  selector: 'app-leaves',
  imports: [ReactiveFormsModule, MatProgressSpinnerModule, DateFieldComponent, FieldErrorComponent, StatusBadgeComponent, PIPES],
  template: `
    <div class="page">
      <div class="row">
        @for (b of balances(); track b.leaveTypeId) {
          <div class="card bal grow">
            <p class="bl">{{ b.leaveType }}</p>
            @if (b.available === null) {
              <p class="bv">{{ b.used }} <span class="stat-unit">days used</span></p>
            } @else {
              <p class="bv">{{ b.available }} <span class="stat-unit">/ {{ b.quota }} left</span></p>
              @if (b.pending > 0) { <p class="bp">{{ b.pending }} pending</p> }
            }
          </div>
        } @empty {
          @for (n of [1, 2, 3, 4]; track n) { <div class="card bal grow"><div class="skeleton"></div></div> }
        }
      </div>

      <div class="row row-start">
        <form class="card card-pad grow" style="flex: 1; min-width: 320px; padding: 24px" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <p class="title" style="font-size: 14.5px; margin-bottom: 18px">Apply for leave</p>

          @if (error(); as e) { <div class="form-error" role="alert">{{ e }}</div> }

          <label class="lbl" for="type">Leave type</label>
          <select id="type" class="input" formControlName="leaveTypeId" style="margin-bottom: 16px">
            @for (t of types(); track t.id) { <option [ngValue]="t.id">{{ t.name }}</option> }
          </select>

          <div class="field-row" style="margin-bottom: 16px">
            <div class="field">
              <label class="lbl" for="from">From date</label>
              <app-date-field inputId="from" label="From date" [control]="form.controls.fromDate" [min]="minDate()" placeholder="10 Nov 2026" />
            </div>
            <div class="field">
              <label class="lbl" for="to">To date</label>
              <app-date-field inputId="to" label="To date" [control]="form.controls.toDate" [min]="form.controls.fromDate.value ?? minDate()" placeholder="11 Nov 2026" />
            </div>
          </div>

          <label class="checkbox" style="margin-bottom: 6px">
            <input type="checkbox" formControlName="isHalfDay" />Half day only
          </label>
          @if (!halfAllowed()) { <p class="faint" style="font-size: 12px; margin-bottom: 10px">{{ selectedType()?.name }} cannot be taken as a half day.</p> }
          @if (form.controls.isHalfDay.value) {
            <div style="margin: 10px 0 4px">
              <label class="lbl" for="session">Which half?</label>
              <select id="session" class="input" formControlName="halfDaySession">
                <option [ngValue]="null" disabled>Choose…</option>
                <option value="FirstHalf">First half</option>
                <option value="SecondHalf">Second half</option>
              </select>
              <app-field-error [control]="form.controls.halfDaySession" label="Half" />
            </div>
          }

          <label class="lbl" for="reason" style="margin-top: 12px">Reason</label>
          <textarea id="reason" class="input" rows="3" formControlName="reason" placeholder="Family function" style="margin-bottom: 4px"
                    [class.invalid]="form.controls.reason.touched && form.controls.reason.invalid"></textarea>
          <div style="display: flex; justify-content: space-between; margin-bottom: 14px">
            <app-field-error [control]="form.controls.reason" label="Reason" />
            <span class="faint" style="font-size: 11.5px; margin-left: auto">{{ form.controls.reason.value.length }}/500</span>
          </div>

          @if (calc(); as c) {
            <div class="calc" [class.bad]="c.workingDays === 0 || c.exceedsBalance || c.exceedsMaxDays">
              @if (c.workingDays === 0) {
                These dates fall on weekends or holidays, so no leave is needed.
              } @else {
                <strong>{{ c.workingDays }} working {{ c.workingDays === 1 ? 'day' : 'days' }}</strong>
                @if (c.availableAfter !== null && !c.exceedsBalance) { &middot; balance after: {{ c.availableAfter }} of {{ selectedBalance()?.quota }} {{ selectedType()?.name }} }
                @else if (c.exceedsBalance) { &middot; not enough {{ selectedType()?.name }} balance ({{ c.availableBefore }} available) }
                @else { &middot; no limit for {{ selectedType()?.name }} }
                @if (c.exceedsMaxDays) { <br />A single request can cover at most 30 working days. }
              }
            </div>
          } @else if (calculating()) {
            <div class="calc muted">Counting working days…</div>
          }

          <button type="submit" class="btn btn-primary btn-block" [disabled]="form.invalid || loading() || (calc()?.workingDays === 0)">
            @if (loading()) { <mat-spinner diameter="18" /> } Submit request
          </button>
        </form>

        <div class="card grow" style="flex: 1.3; min-width: 340px; padding: 0; overflow: hidden">
          <p class="title" style="font-size: 14.5px; padding: 20px 22px; border-bottom: 1px solid var(--divider)">My requests</p>
          @if (requests(); as list) {
            @for (r of list; track r.id) {
              <div class="req">
                <div style="min-width: 0">
                  <p class="strong" style="font-size: 13.5px; margin-bottom: 4px">{{ r.leaveType }} &middot; {{ r.fromDate | dateRange: r.toDate }}</p>
                  <p class="faint" style="font-size: 12.5px">
                    {{ r.isHalfDay ? 'Half day' : r.totalDays + (r.totalDays === 1 ? ' day' : ' days') }}
                    @switch (r.status) {
                      @case ('Pending') { &middot; applied {{ r.appliedAtUtc | istDayMonth }} }
                      @case ('Approved') { &middot; approved by {{ r.reviewedBy }} }
                      @case ('Cancelled') { &middot; {{ r.reviewedBy ? 'cancelled by HR' : 'cancelled' }} }
                    }
                  </p>
                  @if (r.status === 'Rejected' && r.reviewComment) { <p class="quote">"{{ r.reviewComment }}" &mdash; {{ r.reviewedBy }}</p> }
                  @if (r.status === 'Approved' && r.reviewComment) { <p class="note">"{{ r.reviewComment }}"</p> }
                </div>
                <div class="side">
                  <app-status-badge [status]="r.status" />
                  @if (r.canCancel) { <button type="button" class="link" (click)="cancel(r)">Cancel</button> }
                </div>
              </div>
            } @empty {
              <div class="empty">No leave requests yet</div>
            }
          } @else {
            <div class="spinner-wrap"><mat-spinner diameter="28" /></div>
          }
        </div>
      </div>
    </div>
  `,
  styles: [`
    .bal { padding: 16px 18px; min-width: 170px; }
    .bl { font-size: 12px; color: var(--muted); font-weight: 600; margin-bottom: 6px; }
    .bv { font-size: 20px; font-weight: 700; }
    .bp { font-size: 11.5px; color: #B45309; margin-top: 4px; font-weight: 600; }
    .skeleton { height: 44px; border-radius: 8px; background: linear-gradient(90deg, var(--divider), #fff, var(--divider)); }
    .calc { background: var(--primary-tint); border: 1px solid var(--primary-tint-border); border-radius: 12px; padding: 12px 14px; font-size: 12.5px; color: var(--primary-dark); margin-bottom: 18px; line-height: 1.5; }
    .calc.bad { background: #FEF2F2; border-color: #FECACA; color: #B91C1C; }
    .calc.muted { background: var(--bg); border-color: var(--border); color: var(--muted); }
    .req { padding: 16px 22px; border-bottom: 1px solid var(--divider); display: flex; justify-content: space-between; gap: 12px; }
    .req:last-child { border-bottom: 0; }
    .side { display: flex; flex-direction: column; align-items: flex-end; gap: 8px; }
    .quote { font-size: 12px; color: #B91C1C; margin-top: 4px; }
    .note { font-size: 12px; color: var(--muted); margin-top: 4px; }
  `]
})
export class LeavesComponent {
  private readonly api = inject(LeavesService);
  private readonly fb = inject(FormBuilder);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);

  protected readonly types = signal<LeaveType[]>([]);
  protected readonly balances = signal<LeaveBalance[]>([]);
  protected readonly requests = signal<LeaveRequest[] | null>(null);
  protected readonly calc = signal<LeaveCalculation | null>(null);
  protected readonly calculating = signal(false);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = this.fb.group({
    leaveTypeId: this.fb.control<number | null>(null, Validators.required),
    fromDate: this.fb.control<Date | null>(null, Validators.required),
    toDate: this.fb.control<Date | null>(null, [Validators.required, notBeforeFrom]),
    isHalfDay: this.fb.nonNullable.control(false),
    halfDaySession: this.fb.control<HalfDaySession | null>(null),
    reason: this.fb.nonNullable.control('', [Validators.required, Validators.minLength(10), Validators.maxLength(500)])
  });

  private readonly typeId = toSignal(this.form.controls.leaveTypeId.valueChanges, { initialValue: null as number | null });
  protected readonly selectedType = computed(() => this.types().find(t => t.id === this.typeId()) ?? null);
  protected readonly selectedBalance = computed(() => this.balances().find(b => b.leaveTypeId === this.typeId()) ?? null);
  protected readonly halfAllowed = computed(() => this.selectedType()?.allowHalfDay ?? true);

  /** Sick Leave can go back a few days; everything else starts today. */
  protected readonly minDate = computed(() => {
    const back = this.selectedType()?.maxBackDays ?? 0;
    const d = new Date();
    d.setHours(0, 0, 0, 0);
    d.setDate(d.getDate() - back);
    return d;
  });

  constructor() {
    inject(PageHeaderService).set('Leaves');
    this.api.types().subscribe(types => {
      this.types.set(types);
      this.form.controls.leaveTypeId.setValue(types[0]?.id ?? null);
    });
    this.reload();
    this.wireForm();
  }

  private reload(): void {
    this.api.balance().subscribe({ next: r => this.balances.set(r.balances), error: err => this.notify.error(toApiError(err).detail) });
    this.api.my().subscribe({ next: r => this.requests.set(r), error: err => { this.requests.set([]); this.notify.error(toApiError(err).detail); } });
  }

  private wireForm(): void {
    const f = this.form.controls;

    // A half day is one date: the to date follows the from date, and the session becomes required.
    f.isHalfDay.valueChanges.subscribe(half => {
      f.halfDaySession.setValidators(half ? [Validators.required] : []);
      if (!half) f.halfDaySession.setValue(null);
      else if (f.fromDate.value) f.toDate.setValue(f.fromDate.value);
      f.halfDaySession.updateValueAndValidity();
    });
    f.fromDate.valueChanges.subscribe(from => {
      if (f.isHalfDay.value && from) f.toDate.setValue(from);
      f.toDate.updateValueAndValidity({ emitEvent: false });
    });
    // Switching to a type that has no half days turns the box off.
    f.leaveTypeId.valueChanges.subscribe(() => {
      if (!this.halfAllowed() && f.isHalfDay.value) f.isHalfDay.setValue(false);
    });

    // The live "2 working days, balance after" line.
    combineLatest([
      f.leaveTypeId.valueChanges.pipe(startWith(f.leaveTypeId.value)),
      f.fromDate.valueChanges.pipe(startWith(f.fromDate.value)),
      f.toDate.valueChanges.pipe(startWith(f.toDate.value)),
      f.isHalfDay.valueChanges.pipe(startWith(f.isHalfDay.value))
    ])
      .pipe(
        debounceTime(250),
        filter(() => {
          const ready = !!f.fromDate.value && !!f.toDate.value && f.toDate.value >= f.fromDate.value;
          if (!ready) this.calc.set(null);
          return ready;
        }),
        switchMap(() => {
          this.calculating.set(true);
          return this.api.calculate(toIsoDate(f.fromDate.value!), toIsoDate(f.toDate.value!), f.isHalfDay.value, f.leaveTypeId.value)
            .pipe(catchError(() => of(null)));
        }))
      .subscribe(result => { this.calculating.set(false); this.calc.set(result); });
  }

  protected submit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.loading()) return;

    const v = this.form.getRawValue();
    this.loading.set(true);
    this.error.set(null);
    this.api.apply({
      leaveTypeId: v.leaveTypeId!, fromDate: toIsoDate(v.fromDate!), toDate: toIsoDate(v.toDate!),
      isHalfDay: v.isHalfDay, halfDaySession: v.isHalfDay ? v.halfDaySession : null, reason: v.reason.trim()
    }).subscribe({
      next: () => {
        this.loading.set(false);
        this.notify.success('Leave request submitted. HR has been notified.');
        this.form.patchValue({ fromDate: null, toDate: null, isHalfDay: false, halfDaySession: null, reason: '' });
        this.form.markAsUntouched();
        this.calc.set(null);
        this.reload();
      },
      error: err => {
        this.loading.set(false);
        const api = toApiError(err);
        const leftover = applyFieldErrors(this.form, api);
        this.error.set(leftover[0] ?? (Object.keys(api.errors).length ? null : api.detail));
      }
    });
  }

  protected cancel(request: LeaveRequest): void {
    this.confirm.ask({ title: 'Cancel this request?', message: `Your ${request.leaveType} request will be withdrawn and the days returned to your balance.`, confirmLabel: 'Cancel request', cancelLabel: 'Keep it', tone: 'danger' })
      .pipe(filter(answer => answer !== null), switchMap(() => this.api.cancel(request.id)))
      .subscribe({
        next: () => { this.notify.success('Request cancelled'); this.reload(); },
        error: err => this.notify.error(toApiError(err).detail)
      });
  }
}
