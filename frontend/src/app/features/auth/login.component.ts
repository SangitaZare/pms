import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { ApiError, applyFieldErrors, toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { IconComponent } from '../../shared/icon.component';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, MatProgressSpinnerModule, FieldErrorComponent, IconComponent],
  template: `
    <div class="login">
      <div class="brand-pane">
        <div class="ring ring-a"></div>
        <div class="ring ring-b"></div>
        <div class="brand"><div class="logo">P</div><span>PMS</span></div>
        <div class="pitch">
          <h1>Attendance, leave and the company calendar — in one place.</h1>
          <p>Check in, take breaks, apply for leave and track your hours without spreadsheets or group messages.</p>
        </div>
        <p class="copy">&copy; 2026 PMS · Internal use only</p>
      </div>

      <div class="form-pane">
        <form class="card box" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <h2>Sign in</h2>
          <p class="sub">Use the email and password HR gave you.</p>

          @if (expired()) { <div class="notice">Your session has ended. Please sign in again.</div> }
          @if (error(); as e) { <div class="form-error" role="alert">{{ e }}</div> }

          <label class="lbl" for="email">Work email</label>
          <input id="email" class="input" type="email" formControlName="email" placeholder="rahul.patil@company.com" autocomplete="username"
                 [class.invalid]="form.controls.email.touched && form.controls.email.invalid" />
          <app-field-error [control]="form.controls.email" label="Email" />

          <label class="lbl" for="password" style="margin-top: 18px">Password</label>
          <div class="pw">
            <input id="password" class="input" [type]="show() ? 'text' : 'password'" formControlName="password" placeholder="••••••••" autocomplete="current-password"
                   [class.invalid]="form.controls.password.touched && form.controls.password.invalid" />
            <button type="button" class="eye" (click)="show.set(!show())" [attr.aria-label]="show() ? 'Hide password' : 'Show password'">
              <app-icon [name]="show() ? 'eye-off' : 'eye'" [size]="18" />
            </button>
          </div>
          <app-field-error [control]="form.controls.password" label="Password" />

          <div class="options">
            <label class="checkbox"><input type="checkbox" formControlName="remember" />Remember me</label>
            <button type="button" class="link" (click)="forgot.set(!forgot())">Forgot password?</button>
          </div>
          @if (forgot()) { <div class="card-tint" style="margin-bottom: 16px">Ask HR to reset your password. They will give you a new temporary one.</div> }

          <button class="btn btn-primary btn-block" type="submit" [disabled]="loading()">
            @if (loading()) { <mat-spinner diameter="18" /> } Sign in
          </button>

          <p class="foot">Don't have an account? <span class="strong">Contact HR</span></p>
        </form>
      </div>
    </div>
  `,
  styles: [`
    .login { min-height: 100vh; display: flex; flex-wrap: wrap; }
    .brand-pane { flex: 1 1 440px; min-width: 360px; background: #12122B; position: relative; overflow: hidden; display: flex; flex-direction: column;
                  justify-content: space-between; padding: 48px; color: #fff; }
    .ring { position: absolute; border-radius: 50%; border: 1px solid rgba(255, 255, 255, .08); }
    .ring-a { width: 360px; height: 360px; top: -120px; right: -140px; }
    .ring-b { width: 220px; height: 220px; bottom: 40px; right: -80px; }
    .brand { display: flex; align-items: center; gap: 10px; font-weight: 700; font-size: 18px; letter-spacing: .2px; position: relative; }
    .logo { width: 34px; height: 34px; border-radius: 8px; background: var(--primary); display: flex; align-items: center; justify-content: center; font-weight: 700; }
    .pitch { max-width: 380px; position: relative; }
    .pitch h1 { font-size: 34px; line-height: 1.25; font-weight: 700; margin-bottom: 14px; }
    .pitch p { font-size: 15px; line-height: 1.6; color: rgba(255, 255, 255, .72); }
    .copy { font-size: 13px; color: rgba(255, 255, 255, .45); position: relative; }
    .form-pane { flex: 1 1 480px; min-width: 340px; display: flex; align-items: center; justify-content: center; padding: 40px; }
    .box { width: 100%; max-width: 380px; padding: 36px; box-shadow: 0 1px 2px rgba(15, 23, 42, .04); }
    h2 { font-size: 22px; font-weight: 700; margin-bottom: 6px; }
    .sub { font-size: 14px; color: var(--muted); margin-bottom: 28px; }
    .notice { background: var(--primary-tint); border: 1px solid var(--primary-tint-border); color: var(--primary-dark); border-radius: 8px; padding: 10px 14px; font-size: 13px; margin-bottom: 16px; }
    .pw { position: relative; }
    .pw .input { padding-right: 42px; }
    .eye { position: absolute; right: 6px; top: 50%; transform: translateY(-50%); border: 0; background: none; color: var(--faint); cursor: pointer; padding: 6px; display: flex; }
    .eye:hover { color: var(--muted); }
    .options { display: flex; align-items: center; justify-content: space-between; margin: 12px 0 22px; }
    .foot { text-align: center; font-size: 12.5px; color: var(--faint); margin-top: 22px; }
    .foot .strong { color: var(--primary); }
    @media (max-width: 760px) { .brand-pane { padding: 28px; flex-basis: 100%; min-height: 220px; } .pitch h1 { font-size: 24px; } .form-pane { padding: 24px 16px; } }
  `]
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly show = signal(false);
  protected readonly forgot = signal(false);
  protected readonly expired = signal(this.route.snapshot.queryParamMap.has('expired'));

  protected readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
    remember: [true]
  });

  protected submit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.loading()) return;

    this.loading.set(true);
    this.error.set(null);
    const { email, password, remember } = this.form.getRawValue();

    this.auth.login(email, password, remember).subscribe({
      next: response => {
        const target = response.user.mustChangePassword
          ? '/change-password'
          : this.route.snapshot.queryParamMap.get('returnUrl') ?? '/dashboard';
        this.router.navigateByUrl(target);
      },
      error: err => {
        this.loading.set(false);
        const api: ApiError = toApiError(err);
        const leftover = applyFieldErrors(this.form, api);
        this.error.set(leftover[0] ?? api.detail);
      }
    });
  }
}
