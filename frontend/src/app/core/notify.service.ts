import { Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { ApiError } from './api-error';

/** Success and error toasts after every action. */
@Injectable({ providedIn: 'root' })
export class NotifyService {
  private readonly snackBar = inject(MatSnackBar);

  success(message: string): void {
    this.snackBar.open(message, 'OK', { duration: 3500, panelClass: 'toast-success', horizontalPosition: 'end', verticalPosition: 'top' });
  }

  error(message: string): void {
    this.snackBar.open(message, 'Close', { duration: 6000, panelClass: 'toast-error', horizontalPosition: 'end', verticalPosition: 'top' });
  }

  apiError(error: ApiError): void {
    this.error(error.detail || error.title);
  }
}
