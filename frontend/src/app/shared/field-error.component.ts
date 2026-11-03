import { Component, input } from '@angular/core';
import { AbstractControl } from '@angular/forms';

/**
 * The message under a form field: the server's message for that field if it sent one, otherwise the first
 * thing wrong that the browser can tell. Shown once the field has been touched.
 */
@Component({
  selector: 'app-field-error',
  template: `@if (message(); as text) { <p class="field-error" role="alert">{{ text }}</p> }`
})
export class FieldErrorComponent {
  readonly control = input.required<AbstractControl | null>();
  /** Used in messages such as "First name is required." */
  readonly label = input('This field');
  readonly patternMessage = input('Enter a valid value.');

  // A form control's errors are not signals, so this is read fresh on every change-detection pass.
  protected message(): string | null {
    const control = this.control();
    const errors = control?.errors;
    if (!control || !control.touched || !errors) return null;

    const label = this.label();
    if (errors['server']) return errors['server'] as string;
    if (errors['message']) return errors['message'] as string;
    if (errors['required']) return `${label} is required.`;
    if (errors['email']) return 'Enter a valid email address.';
    if (errors['minlength']) return `${label} must be at least ${errors['minlength'].requiredLength} characters.`;
    if (errors['maxlength']) return `${label} can be at most ${errors['maxlength'].requiredLength} characters.`;
    if (errors['pattern']) return this.patternMessage();
    if (errors['min']) return `${label} must be at least ${errors['min'].min}.`;
    if (errors['max']) return `${label} must be at most ${errors['max'].max}.`;
    if (errors['matDatepickerParse']) return 'Enter a valid date, like 10 Nov 2026.';
    return `${label} is not valid.`;
  }
}
