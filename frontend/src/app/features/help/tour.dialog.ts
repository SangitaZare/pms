import { Component, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { IconComponent } from '../../shared/icon.component';
import { TourStep } from './tour-steps';

/** A short stepped walkthrough. Closing it any way (Done, Skip, Escape) counts as seen. */
@Component({
  selector: 'app-tour-dialog',
  imports: [IconComponent],
  template: `
    <div class="tour" role="group" aria-label="Welcome tour">
      <div class="badge-icon"><app-icon [name]="current().icon" [size]="26" /></div>
      <h2>{{ current().title }}</h2>
      <p>{{ current().body }}</p>

      <div class="dots" aria-hidden="true">
        @for (s of steps; track $index) { <span [class.on]="$index === index()"></span> }
      </div>
      <p class="count faint">Step {{ index() + 1 }} of {{ steps.length }}</p>

      <div class="actions">
        @if (!last()) { <button type="button" class="link" (click)="ref.close()">Skip tour</button> } @else { <span></span> }
        <div class="nav">
          @if (index() > 0) { <button type="button" class="btn btn-outline" (click)="index.set(index() - 1)">Back</button> }
          @if (last()) { <button type="button" class="btn btn-primary" (click)="ref.close()">Got it</button> }
          @else { <button type="button" class="btn btn-primary" (click)="index.set(index() + 1)">Next</button> }
        </div>
      </div>
    </div>`,
  styles: [`
    .tour { padding: 28px 28px 22px; width: min(440px, 88vw); }
    .badge-icon { width: 52px; height: 52px; border-radius: 14px; background: var(--primary-tint); color: var(--primary); display: flex; align-items: center; justify-content: center; margin-bottom: 16px; }
    h2 { font-size: 18px; font-weight: 700; margin-bottom: 8px; }
    p { font-size: 14px; line-height: 1.6; color: var(--text-2); min-height: 66px; }
    .dots { display: flex; gap: 6px; margin: 18px 0 6px; }
    .dots span { width: 7px; height: 7px; border-radius: 50%; background: var(--border-strong); }
    .dots span.on { background: var(--primary); width: 20px; border-radius: 4px; }
    .count { font-size: 12px; min-height: 0; margin: 0 0 18px; }
    .actions { display: flex; justify-content: space-between; align-items: center; }
    .nav { display: flex; gap: 10px; }
  `]
})
export class TourDialogComponent {
  protected readonly steps = inject<TourStep[]>(MAT_DIALOG_DATA);
  protected readonly ref = inject<MatDialogRef<TourDialogComponent>>(MatDialogRef);

  protected readonly index = signal(0);
  protected readonly current = computed(() => this.steps[this.index()]);
  protected readonly last = computed(() => this.index() === this.steps.length - 1);
}
