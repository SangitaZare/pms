import { Component, Injectable, inject } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialog, MatDialogRef } from '@angular/material/dialog';
import { Observable, map } from 'rxjs';
import { FieldErrorComponent } from './field-error.component';

export interface ConfirmOptions {
  title: string;
  message: string;
  confirmLabel?: string;
  cancelLabel?: string;
  tone?: 'primary' | 'danger';
  /** Ask for a short text as well (for example the reason for rejecting a request). */
  inputLabel?: string;
  inputRequired?: boolean;
  inputPlaceholder?: string;
}

/** A confirmation (and optionally a short comment) before something risky. */
@Component({
  selector: 'app-confirm-dialog',
  imports: [ReactiveFormsModule, FieldErrorComponent],
  template: `
    <div style="padding: 24px; max-width: 440px">
      <h2 style="font-size: 17px; font-weight: 700; margin-bottom: 8px">{{ data.title }}</h2>
      <p class="muted" style="font-size: 13.5px; line-height: 1.55">{{ data.message }}</p>

      @if (data.inputLabel) {
        <div style="margin-top: 16px">
          <label class="lbl" for="confirm-text">{{ data.inputLabel }}</label>
          <textarea id="confirm-text" class="input" rows="3" [formControl]="text" [placeholder]="data.inputPlaceholder ?? ''"
                    [class.invalid]="text.touched && text.invalid"></textarea>
          <app-field-error [control]="text" [label]="data.inputLabel" />
        </div>
      }

      <div style="display: flex; justify-content: flex-end; gap: 10px; margin-top: 22px">
        <button type="button" class="btn btn-outline" (click)="ref.close(null)">{{ data.cancelLabel ?? 'Cancel' }}</button>
        <button type="button" class="btn" [class.btn-primary]="data.tone !== 'danger'" [class.btn-reject]="data.tone === 'danger'"
                [style.background]="data.tone === 'danger' ? '#DC2626' : null" [style.color]="data.tone === 'danger' ? '#fff' : null"
                (click)="confirm()">{{ data.confirmLabel ?? 'Confirm' }}</button>
      </div>
    </div>`
})
export class ConfirmDialogComponent {
  protected readonly data = inject<ConfirmOptions>(MAT_DIALOG_DATA);
  protected readonly ref = inject<MatDialogRef<ConfirmDialogComponent, { text: string } | null>>(MatDialogRef);
  protected readonly text = new FormControl('', {
    nonNullable: true,
    validators: this.data.inputRequired ? [Validators.required, Validators.minLength(3)] : []
  });

  protected confirm(): void {
    if (this.data.inputLabel) {
      this.text.markAsTouched();
      if (this.text.invalid) return;
    }
    this.ref.close({ text: this.text.value.trim() });
  }
}

@Injectable({ providedIn: 'root' })
export class ConfirmService {
  private readonly dialog = inject(MatDialog);

  /** Emits the typed comment (empty when none was asked for) if the user confirms; emits null if they cancel. */
  ask(options: ConfirmOptions): Observable<string | null> {
    return this.dialog
      .open<ConfirmDialogComponent, ConfirmOptions, { text: string } | null>(ConfirmDialogComponent, { data: options, autoFocus: 'dialog' })
      .afterClosed()
      .pipe(map(result => (result ? result.text : null)));
  }
}
