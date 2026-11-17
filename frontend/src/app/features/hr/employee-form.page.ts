import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Router, RouterLink } from '@angular/router';
import { Department, Employee, Role } from '../../core/api.models';
import { applyFieldErrors, toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { EmployeesService } from '../../core/employees.service';
import { NotifyService } from '../../core/notify.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { DateFieldComponent } from '../../shared/date-field.component';
import { fromIsoDate, toIsoDate } from '../../shared/dates';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { IconComponent } from '../../shared/icon.component';
import { PhotoEditorComponent } from '../../shared/photo-editor.component';
import { StatusBadgeComponent } from '../../shared/status-badge.component';
import { TempPasswordDialogComponent } from './temp-password-dialog.component';

const NAME = /^(?=(?:.*\p{L}){2})[\p{L} .']+$/u;
const squash = (v: string) => v.trim().replace(/\s{2,}/g, ' ');

const name = (label: string) => (c: AbstractControl): ValidationErrors | null => {
  const v = squash(c.value ?? '');
  if (v.length < 2 || v.length > 50) return { message: `${label} must be 2-50 characters.` };
  return NAME.test(v) ? null : { message: 'Use letters, spaces, dots or apostrophes only.' };
};

/** Indian mobile: 10 digits starting 6-9; spaces and hyphens typed for readability are ignored. */
const mobile = (c: AbstractControl): ValidationErrors | null =>
  /^[6-9]\d{9}$/.test((c.value ?? '').replace(/[ -]/g, '')) ? null : { message: 'Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.' };

const atLeast18 = (c: AbstractControl): ValidationErrors | null => {
  const dob = c.value as Date | null;
  if (!dob) return null;
  const limit = new Date();
  limit.setFullYear(limit.getFullYear() - 18);
  return dob <= limit ? null : { message: 'Employee must be at least 18 years old.' };
};

const notFarAhead = (c: AbstractControl): ValidationErrors | null => {
  const joined = c.value as Date | null;
  if (!joined) return null;
  const limit = new Date();
  limit.setDate(limit.getDate() + 30);
  return joined <= limit ? null : { message: 'Date of joining cannot be more than 30 days in the future.' };
};

@Component({
  selector: 'app-employee-form',
  imports: [ReactiveFormsModule, RouterLink, MatProgressSpinnerModule, DateFieldComponent, FieldErrorComponent, IconComponent, PhotoEditorComponent, StatusBadgeComponent],
  template: `
    <div class="page" style="max-width: 800px">
      <a class="back" routerLink="/hr/employees"><app-icon name="back" [size]="16" /> Back to employees</a>

      @if (!isNew && !employee()) {
        <div class="spinner-wrap"><mat-spinner diameter="30" /></div>
      } @else {
        <form class="card" style="padding: 28px" [formGroup]="form" (ngSubmit)="save()" novalidate>
          @if (readOnly()) { <div class="card-tint" style="margin-bottom: 20px">Only an Admin can change an HR or Admin account. You can view the details here.</div> }
          @if (error(); as e) { <div class="form-error" role="alert">{{ e }}</div> }

          <p class="section-label">Personal details</p>
          <div class="field-row">
            <div class="field"><label class="lbl" for="firstName">First name</label>
              <input id="firstName" class="input" formControlName="firstName" placeholder="Aisha" [class.invalid]="bad('firstName')" />
              <app-field-error [control]="form.controls.firstName" label="First name" /></div>
            <div class="field"><label class="lbl" for="lastName">Last name</label>
              <input id="lastName" class="input" formControlName="lastName" placeholder="Khan" [class.invalid]="bad('lastName')" />
              <app-field-error [control]="form.controls.lastName" label="Last name" /></div>
          </div>
          <div class="field-row">
            <div class="field"><label class="lbl" for="dob">Date of birth</label>
              <app-date-field inputId="dob" label="Date of birth" [control]="form.controls.dateOfBirth" [max]="maxBirth" placeholder="15 Mar 1999" /></div>
            <div class="field"><label class="lbl" for="mobile">Mobile number</label>
              <input id="mobile" class="input" formControlName="mobile" placeholder="98765 43210" inputmode="numeric" [class.invalid]="bad('mobile')" />
              <app-field-error [control]="form.controls.mobile" label="Mobile number" /></div>
          </div>

          <p class="section-label" style="border-top: 1px solid var(--divider); padding-top: 22px">Employment details</p>
          <div class="field-row">
            <div class="field"><label class="lbl" for="code">Employee code</label>
              <input id="code" class="input" [value]="employee()?.employeeCode ?? 'Generated on save'" disabled /></div>
            <div class="field"><label class="lbl" for="department">Department</label>
              <select id="department" class="input" formControlName="departmentId" [class.invalid]="bad('departmentId')">
                <option [ngValue]="null" disabled>Choose…</option>
                @for (d of departments(); track d.id) { <option [ngValue]="d.id">{{ d.name }}</option> }
              </select>
              <app-field-error [control]="form.controls.departmentId" label="Department" /></div>
          </div>
          <div class="field-row">
            <div class="field"><label class="lbl" for="designation">Designation</label>
              <input id="designation" class="input" formControlName="designation" placeholder="Product Designer" [class.invalid]="bad('designation')" />
              <app-field-error [control]="form.controls.designation" label="Designation" /></div>
            <div class="field"><label class="lbl" for="doj">Date of joining</label>
              <app-date-field inputId="doj" label="Date of joining" [control]="form.controls.dateOfJoining" placeholder="3 Nov 2026" /></div>
          </div>
          <div class="field-row">
            <div class="field"><label class="lbl" for="role">Role</label>
              <select id="role" class="input" formControlName="role">
                <option value="Employee">Employee</option>
                @if (isAdmin || form.controls.role.value === 'HR') { <option value="HR">HR</option> }
                @if (form.controls.role.value === 'Admin') { <option value="Admin">Admin</option> }
              </select>
              @if (!isAdmin) { <p class="faint" style="font-size: 11.5px; margin-top: 5px">Only an Admin can create HR accounts.</p> }
            </div>
            <div class="field"></div>
          </div>

          <p class="section-label" style="border-top: 1px solid var(--divider); padding-top: 22px">Account</p>
          <div class="field-row">
            <div class="field" style="flex: 1 1 100%"><label class="lbl" for="email">Work email (used as login)</label>
              <input id="email" class="input" type="email" formControlName="email" placeholder="aisha.khan@company.com" autocomplete="off" [class.invalid]="bad('email')" />
              <app-field-error [control]="form.controls.email" label="Email" /></div>
          </div>

          @if (isNew) {
            <div class="card-tint" style="margin-bottom: 22px">A temporary password will be generated when you save, shown once so you can share it with the employee.</div>
          }

          @if (!readOnly()) {
            <div class="buttons">
              <a class="btn btn-outline" routerLink="/hr/employees">Cancel</a>
              <button type="submit" class="btn btn-primary" [disabled]="form.invalid || loading()">
                @if (loading()) { <mat-spinner diameter="18" /> } {{ isNew ? 'Create employee' : 'Save changes' }}
              </button>
            </div>
          }
        </form>

        @if (employee(); as e) {
          @if (!readOnly() || isSelf()) {
            <div class="card" style="padding: 24px">
              <p class="title" style="margin-bottom: 14px">Profile picture</p>
              <app-photo-editor [employeeId]="e.id" [name]="e.fullName" [version]="e.photoVersion" [size]="64" (changed)="photoChanged($event)" />
            </div>
          }

          <div class="card" style="padding: 24px">
            <div class="between">
              <p class="title">Account status</p>
              <div style="display: flex; gap: 6px">
                <app-status-badge [status]="e.isActive ? 'Active' : 'Inactive'" />
                @if (e.isLocked) { <app-status-badge status="Locked" /> }
              </div>
            </div>

            @if (isSelf()) {
              <p class="faint" style="font-size: 13px; margin-top: 12px">This is your own account. Use Change password on your profile to change your password.</p>
            } @else if (!readOnly()) {
              <p class="muted" style="font-size: 13px; margin: 8px 0 16px">
                {{ e.isActive ? 'They can sign in and use PMS.' : 'They cannot sign in. Their history is kept.' }}
                @if (e.mustChangePassword) { They have not yet replaced their temporary password. }
              </p>
              <div class="actions">
                <button type="button" class="btn btn-outline btn-sm" [disabled]="acting()" (click)="resetPassword()">Reset password</button>
                @if (e.isLocked) { <button type="button" class="btn btn-outline btn-sm" [disabled]="acting()" (click)="unlock()">Unlock account</button> }
                <button type="button" class="btn btn-outline btn-sm" [class.danger]="e.isActive" [disabled]="acting()" (click)="toggleStatus()">{{ e.isActive ? 'Deactivate' : 'Activate' }}</button>
              </div>
            }
          </div>
        }
      }
    </div>
  `,
  styles: [`
    .back { display: inline-flex; align-items: center; gap: 6px; color: var(--muted); font-size: 13px; font-weight: 600; width: fit-content; }
    .back:hover { color: var(--primary-dark); }
    .buttons { display: flex; gap: 10px; flex-wrap: wrap; }
    .between { display: flex; justify-content: space-between; align-items: center; }
    .actions { display: flex; gap: 10px; flex-wrap: wrap; }
    .danger { color: #B91C1C; border-color: #FECACA; }
  `]
})
export class EmployeeFormComponent {
  /** The route's :id, when editing. */
  readonly id = input<string>();

  private readonly api = inject(EmployeesService);
  private readonly auth = inject(AuthService);
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly confirm = inject(ConfirmService);
  private readonly notify = inject(NotifyService);
  private readonly header = inject(PageHeaderService);

  protected readonly employee = signal<Employee | null>(null);
  protected readonly departments = signal<Department[]>([]);
  protected readonly loading = signal(false);
  protected readonly acting = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly isAdmin = this.auth.role() === 'Admin';
  protected isNew = true;
  protected readonly isSelf = computed(() => this.employee()?.id === this.auth.user()?.employeeId);
  /** HR manage plain employees; HR and Admin accounts need an Admin. */
  protected readonly readOnly = computed(() => {
    const e = this.employee();
    return !!e && !this.isAdmin && e.role !== 'Employee';
  });

  protected readonly maxBirth = (() => { const d = new Date(); d.setFullYear(d.getFullYear() - 18); return d; })();

  protected readonly form = this.fb.group({
    firstName: this.fb.nonNullable.control('', [Validators.required, name('First name')]),
    lastName: this.fb.nonNullable.control('', [Validators.required, name('Last name')]),
    dateOfBirth: this.fb.control<Date | null>(null, [Validators.required, atLeast18]),
    mobile: this.fb.nonNullable.control('', [Validators.required, mobile]),
    departmentId: this.fb.control<number | null>(null, Validators.required),
    designation: this.fb.nonNullable.control('', [Validators.required, Validators.minLength(2), Validators.maxLength(100)]),
    dateOfJoining: this.fb.control<Date | null>(null, [Validators.required, notFarAhead]),
    role: this.fb.nonNullable.control<Role>('Employee'),
    email: this.fb.nonNullable.control('', [Validators.required, Validators.email, Validators.maxLength(256)])
  });

  constructor() {
    this.api.departments().subscribe(d => this.departments.set(d));

    effect(() => {
      const id = this.id();
      this.isNew = !id;
      this.header.set(id ? 'Edit employee' : 'Add employee');
      if (id) this.load(Number(id));
    });
  }

  protected photoChanged(version: number | null): void {
    this.employee.update(e => (e ? { ...e, photoVersion: version } : e));
    if (this.isSelf()) this.auth.setPhotoVersion(version);
  }

  protected bad(field: 'firstName' | 'lastName' | 'mobile' | 'departmentId' | 'designation' | 'email'): boolean {
    const c = this.form.controls[field];
    return c.touched && c.invalid;
  }

  private load(id: number): void {
    this.api.get(id).subscribe({
      next: e => {
        this.employee.set(e);
        this.form.patchValue({
          firstName: e.firstName, lastName: e.lastName, dateOfBirth: fromIsoDate(e.dateOfBirth), mobile: e.mobile,
          departmentId: e.departmentId, designation: e.designation, dateOfJoining: fromIsoDate(e.dateOfJoining), role: e.role, email: e.email
        });
        if (this.readOnly()) this.form.disable();
      },
      error: err => { this.notify.error(toApiError(err).detail); this.router.navigate(['/hr/employees']); }
    });
  }

  protected save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.loading()) return;

    const v = this.form.getRawValue();
    const body = {
      firstName: squash(v.firstName), lastName: squash(v.lastName), email: v.email.trim(), mobile: v.mobile.replace(/[ -]/g, ''),
      departmentId: v.departmentId!, designation: squash(v.designation), dateOfJoining: toIsoDate(v.dateOfJoining!),
      dateOfBirth: toIsoDate(v.dateOfBirth!), role: v.role
    };

    this.loading.set(true);
    this.error.set(null);

    if (this.isNew) {
      this.api.create(body).subscribe({
        next: r => {
          this.loading.set(false);
          this.notify.success(`${r.employee.fullName} created`);
          this.dialog.open(TempPasswordDialogComponent, {
            disableClose: true,
            data: { title: 'Employee created', employeeName: r.employee.fullName, email: r.employee.email, password: r.temporaryPassword }
          }).afterClosed().subscribe(() => this.router.navigate(['/hr/employees']));
        },
        error: err => this.failed(err)
      });
    } else {
      this.api.update(this.employee()!.id, body).subscribe({
        next: e => { this.loading.set(false); this.employee.set(e); this.notify.success('Changes saved'); },
        error: err => this.failed(err)
      });
    }
  }

  private failed(err: unknown): void {
    this.loading.set(false);
    const api = toApiError(err);
    const leftover = applyFieldErrors(this.form, api);
    this.error.set(leftover[0] ?? (Object.keys(api.errors).length ? null : api.detail));
  }

  protected resetPassword(): void {
    const e = this.employee()!;
    this.confirm.ask({ title: 'Reset password?', message: `${e.fullName} will be signed out everywhere and must choose a new password with the temporary one you share.`, confirmLabel: 'Reset password' })
      .subscribe(answer => {
        if (answer === null) return;
        this.acting.set(true);
        this.api.resetPassword(e.id).subscribe({
          next: r => {
            this.acting.set(false);
            this.dialog.open(TempPasswordDialogComponent, { disableClose: true, data: { title: 'Password reset', employeeName: e.fullName, email: e.email, password: r.temporaryPassword } });
            this.load(e.id);
          },
          error: err => { this.acting.set(false); this.notify.error(toApiError(err).detail); }
        });
      });
  }

  protected unlock(): void {
    this.acting.set(true);
    this.api.unlock(this.employee()!.id).subscribe({
      next: e => { this.acting.set(false); this.employee.set(e); this.notify.success('Account unlocked'); },
      error: err => { this.acting.set(false); this.notify.error(toApiError(err).detail); }
    });
  }

  protected toggleStatus(): void {
    const e = this.employee()!;
    if (!e.isActive) {
      this.setStatus(e, true);
      return;
    }
    this.confirm.ask({ title: `Deactivate ${e.fullName}?`, message: "They will be signed out and will not be able to sign in. Their attendance and leave history is kept.", confirmLabel: "Deactivate", tone: "danger" })
      .subscribe(answer => { if (answer !== null) this.setStatus(e, false); });
  }

  private setStatus(e: Employee, active: boolean): void {
    this.acting.set(true);
    this.api.setStatus(e.id, active).subscribe({
      next: updated => { this.acting.set(false); this.employee.set(updated); this.notify.success(active ? "Account activated" : "Account deactivated"); },
      error: err => { this.acting.set(false); this.notify.error(toApiError(err).detail); }
    });
  }
}
