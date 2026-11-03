import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Router, RouterLink } from '@angular/router';
import { applyFieldErrors, toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { NotifyService } from '../../core/notify.service';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { IconComponent } from '../../shared/icon.component';

/** The password policy from the spec, shared by the hints and the validator. */
export const passwordChecks = (value: string) => ({
  length: value.length >= 8,
  letters: /[A-Z]/.test(value) && /[a-z]/.test(value),
  numberAndSpecial: /[0-9]/.test(value) && /[^A-Za-z0-9]/.test(value)
});

export const strongPassword = (control: AbstractControl): ValidationErrors | null => {
  const checks = passwordChecks(control.value ?? '');
  return checks.length && checks.letters && checks.numberAndSpecial ? null : { message: 'Password does not meet the rules below.' };
};

const matchesNewPassword = (control: AbstractControl): ValidationErrors | null => {
  const group = control.parent;
  return group && control.value !== group.get('newPassword')?.value ? { message: 'Passwords do not match.' } : null;
};

@Component({
  selector: 'app-change-password',
  imports: [ReactiveFormsModule, RouterLink, MatProgressSpinnerModule, FieldErrorComponent, IconComponent],
  template: `
    <div class="wrap">
      <form class="card box" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="lock"><app-icon name="lock" [size]="20" /></div>
        <h1>{{ first() ? 'Set a new password' : 'Change your password' }}</h1>
        <p class="sub">
          {{ first() ? 'This is your first login — choose a new password to continue.' : 'Choose a new password. You will stay signed in on this device.' }}
        </p>

        @if (error(); as e) { <div class="form-error" role="alert">{{ e }}</div> }

        <label class="lbl" for="current">{{ first() ? 'Current (temporary) password' : 'Current password' }}</label>
        <input id="current" class="input" type="password" formControlName="currentPassword" placeholder="••••••••" autocomplete="current-password"
               [class.invalid]="form.controls.currentPassword.touched && form.controls.currentPassword.invalid" />
        <app-field-error [control]="form.controls.currentPassword" label="Current password" />

        <label class="lbl" for="new" style="margin-top: 16px">New password</label>
        <input id="new" class="input" type="password" formControlName="newPassword" placeholder="••••••••" autocomplete="new-password"
               [class.invalid]="form.controls.newPassword.touched && form.controls.newPassword.invalid" />
        <app-field-error [control]="form.controls.newPassword" label="New password" />

        <div class="hints">
          <span [class.ok]="checks().length"><i>{{ checks().length ? '✓' : '○' }}</i> At least 8 characters</span>
          <span [class.ok]="checks().letters"><i>{{ checks().letters ? '✓' : '○' }}</i> One uppercase &amp; one lowercase letter</span>
          <span [class.ok]="checks().numberAndSpecial"><i>{{ checks().numberAndSpecial ? '✓' : '○' }}</i> One number and one special character</span>
        </div>

        <label class="lbl" for="confirm">Confirm new password</label>
        <input id="confirm" class="input" type="password" formControlName="confirmPassword" placeholder="••••••••" autocomplete="new-password"
               [class.invalid]="form.controls.confirmPassword.touched && form.controls.confirmPassword.invalid" />
        <app-field-error [control]="form.controls.confirmPassword" label="Confirmation" />

        <button class="btn btn-primary btn-block" type="submit" style="margin-top: 24px" [disabled]="form.invalid || loading()">
          @if (loading()) { <mat-spinner diameter="18" /> } Update password
        </button>
        @if (!first()) { <a class="btn btn-outline btn-block" routerLink="/profile" style="margin-top: 10px">Cancel</a> }
        @else { <button type="button" class="signout link" (click)="auth.logout()">Sign out</button> }
      </form>
    </div>
  `,
  styles: [`
    .wrap { min-height: 100vh; display: flex; align-items: center; justify-content: center; padding: 40px 16px; }
    .box { width: 100%; max-width: 420px; padding: 36px; box-shadow: 0 1px 2px rgba(15, 23, 42, .04); }
    .lock { width: 40px; height: 40px; border-radius: 10px; background: var(--primary-soft); color: var(--primary-dark); display: flex; align-items: center; justify-content: center; margin-bottom: 16px; }
    h1 { font-size: 20px; font-weight: 700; margin-bottom: 6px; }
    .sub { font-size: 13.5px; color: var(--muted); margin-bottom: 26px; }
    .hints { display: flex; flex-direction: column; gap: 5px; margin: 10px 0 16px; }
    .hints span { font-size: 12px; color: var(--faint); display: flex; align-items: center; gap: 6px; }
    .hints span.ok { color: var(--success); }
    .hints i { font-style: normal; width: 12px; }
    .signout { display: block; margin: 16px auto 0; }
  `]
})
export class ChangePasswordComponent {
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly notify = inject(NotifyService);
  protected readonly auth = inject(AuthService);

  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly first = this.auth.mustChangePassword;

  protected readonly form = this.fb.nonNullable.group({
    currentPassword: ['', [Validators.required]],
    newPassword: ['', [Validators.required, strongPassword]],
    confirmPassword: ['', [Validators.required, matchesNewPassword]]
  });

  private readonly newValue = toSignal(this.form.controls.newPassword.valueChanges, { initialValue: '' });
  protected readonly checks = computed(() => passwordChecks(this.newValue()));

  constructor() {
    // The confirmation has to be checked again whenever the new password changes.
    this.form.controls.newPassword.valueChanges.subscribe(() => this.form.controls.confirmPassword.updateValueAndValidity());
  }

  protected submit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.loading()) return;

    this.loading.set(true);
    this.error.set(null);
    this.auth.changePassword(this.form.getRawValue()).subscribe({
      next: () => {
        this.notify.success('Password updated');
        this.router.navigate(['/dashboard']);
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
