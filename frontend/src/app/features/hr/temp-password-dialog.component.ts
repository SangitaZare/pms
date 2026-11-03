import { Component, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { IconComponent } from '../../shared/icon.component';

export interface TempPasswordData {
  title: string;
  employeeName: string;
  email: string;
  password: string;
}

/** Shows a temporary password exactly once. It is never stored in readable form, so it cannot be looked up again. */
@Component({
  selector: 'app-temp-password-dialog',
  imports: [IconComponent],
  template: `
    <div class="box">
      <div class="ok"><app-icon name="check" [size]="20" /></div>
      <h2>{{ data.title }}</h2>
      <p class="muted" style="font-size: 13.5px; line-height: 1.55; margin: 6px 0 18px">
        Share this temporary password with <strong>{{ data.employeeName }}</strong> ({{ data.email }}). They will be asked to choose a new one when they sign in.
      </p>

      <div class="pw">
        <code>{{ data.password }}</code>
        <button type="button" class="btn btn-outline btn-sm" (click)="copy()">{{ copied() ? 'Copied' : 'Copy' }}</button>
      </div>

      <div class="card-tint" style="margin: 16px 0 20px">This is the only time the password is shown. If it is lost, use Reset password to make a new one.</div>
      <button type="button" class="btn btn-primary btn-block" (click)="ref.close()">Done</button>
    </div>
  `,
  styles: [`
    .box { padding: 28px; width: min(440px, 92vw); }
    .ok { width: 40px; height: 40px; border-radius: 10px; background: #DCFCE7; color: #15803D; display: flex; align-items: center; justify-content: center; margin-bottom: 14px; }
    h2 { font-size: 18px; font-weight: 700; }
    .pw { display: flex; align-items: center; justify-content: space-between; gap: 12px; background: var(--bg); border: 1px dashed var(--border-strong); border-radius: 10px; padding: 14px 16px; }
    code { font-family: ui-monospace, 'Cascadia Mono', Consolas, monospace; font-size: 18px; font-weight: 700; letter-spacing: .5px; user-select: all; word-break: break-all; }
  `]
})
export class TempPasswordDialogComponent {
  protected readonly data = inject<TempPasswordData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<TempPasswordDialogComponent>);
  protected readonly copied = signal(false);

  protected copy(): void {
    navigator.clipboard?.writeText(this.data.password).then(() => this.copied.set(true), () => undefined);
  }
}
