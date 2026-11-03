import { Component, input } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { FieldErrorComponent } from './field-error.component';
import { IconComponent } from './icon.component';

/** A date input styled like the design, showing "03 Nov 2026" and opening Material's calendar. The control holds a Date. */
@Component({
  selector: 'app-date-field',
  imports: [ReactiveFormsModule, MatDatepickerModule, IconComponent, FieldErrorComponent],
  template: `
    <div class="wrap">
      <input class="input" [id]="inputId()" [formControl]="control()" [matDatepicker]="picker" [min]="min()" [max]="max()"
             [placeholder]="placeholder()" readonly autocomplete="off" (click)="picker.open()"
             [class.invalid]="control().touched && control().invalid" />
      <button type="button" class="cal" tabindex="-1" aria-label="Open calendar" (click)="picker.open()"><app-icon name="calendar" [size]="16" /></button>
      <mat-datepicker #picker [touchUi]="touch" />
    </div>
    @if (showErrors()) { <app-field-error [control]="control()" [label]="label()" /> }
  `,
  styles: [`
    .wrap { position: relative; }
    .wrap .input { padding-right: 38px; cursor: pointer; }
    .cal { position: absolute; right: 6px; top: 50%; transform: translateY(-50%); border: 0; background: none; color: var(--faint); padding: 6px; display: flex; cursor: pointer; }
  `]
})
export class DateFieldComponent {
  readonly control = input.required<FormControl<Date | null>>();
  readonly inputId = input('');
  readonly label = input('Date');
  readonly placeholder = input('10 Nov 2026');
  readonly min = input<Date | null>(null);
  readonly max = input<Date | null>(null);
  readonly showErrors = input(true);

  /** A full-screen style picker on phones, a dropdown on larger screens. */
  protected readonly touch = typeof window !== 'undefined' && window.matchMedia('(max-width: 700px)').matches;
}
