import { Component, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { startWith } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { WorkRulesService } from '../../core/work-rules.service';
import { HeaderActionsDirective, PageHeaderService } from '../../layout/page-header.service';
import { IconComponent } from '../../shared/icon.component';
import { DEFAULT_RULES, HelpSection, helpSections } from './help-content';
import { TourService } from './tour.service';

@Component({
  selector: 'app-help',
  imports: [ReactiveFormsModule, IconComponent, HeaderActionsDirective],
  template: `
    <ng-template appHeaderActions>
      <button type="button" class="btn btn-outline btn-sm" (click)="tour.open()">Take the tour</button>
    </ng-template>

    <div class="page">
      <div class="search">
        <app-icon name="search" [size]="15" />
        <input class="input" [formControl]="search" placeholder="Search help, e.g. break, leave, password" aria-label="Search help" />
      </div>

      @if (!query()) {
        <div class="chips">
          @for (s of sections(); track s.id) { <button type="button" class="chip" (click)="jump(s.id)">{{ s.title }}</button> }
        </div>
      }

      @for (s of visible(); track s.id) {
        <section class="card" [id]="'help-' + s.id">
          <div class="head">
            <h2>{{ s.title }}</h2>
            <p class="muted">{{ s.summary }}</p>
          </div>
          @for (item of s.items; track item.question) {
            <details [open]="!!query()">
              <summary>{{ item.question }}</summary>
              <p>{{ item.answer }}</p>
            </details>
          }
        </section>
      } @empty {
        <div class="card card-pad empty">Nothing matches "{{ query() }}". Try a shorter word, or ask HR.</div>
      }
    </div>
  `,
  styles: [`
    .page { max-width: 860px; }
    .search { position: relative; }
    .search app-icon { position: absolute; left: 12px; top: 50%; transform: translateY(-50%); color: var(--faint); }
    .search .input { padding-left: 36px; }
    .chips { display: flex; flex-wrap: wrap; gap: 8px; }
    .chip { border: 1px solid var(--border-strong); background: #fff; border-radius: 999px; padding: 6px 14px; font-size: 13px; font-family: inherit; color: var(--text-2); cursor: pointer; }
    .chip:hover { background: var(--primary-tint); border-color: var(--primary); color: var(--primary); }
    section { scroll-margin-top: 80px; overflow: hidden; }
    .head { padding: 20px 24px 14px; border-bottom: 1px solid var(--divider); }
    h2 { font-size: 16px; font-weight: 700; margin-bottom: 2px; }
    .head p { font-size: 13px; }
    details { border-top: 1px solid var(--divider); }
    details:first-of-type { border-top: 0; }
    summary { cursor: pointer; padding: 14px 24px; font-size: 14px; font-weight: 600; list-style: none; display: flex; justify-content: space-between; gap: 12px; }
    summary::-webkit-details-marker { display: none; }
    summary::after { content: '+'; color: var(--faint); font-weight: 400; font-size: 18px; line-height: 1; }
    details[open] summary::after { content: '\\2212'; }
    summary:hover { background: var(--bg); }
    details p { padding: 0 24px 16px; font-size: 13.5px; line-height: 1.65; color: var(--text-2); }
    .empty { text-align: center; color: var(--muted); font-size: 14px; }
  `]
})
export class HelpComponent {
  protected readonly tour = inject(TourService);
  private readonly auth = inject(AuthService);

  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly query = toSignal(this.search.valueChanges.pipe(startWith('')), { initialValue: '' });
  private readonly rules = signal(DEFAULT_RULES);

  protected readonly sections = computed(() => helpSections(this.auth.role() ?? 'Employee', this.rules()));

  /** With a search, only the questions whose text matches; sections with no match are hidden. */
  protected readonly visible = computed<HelpSection[]>(() => {
    const q = this.query().trim().toLowerCase();
    if (!q) return this.sections();
    return this.sections()
      .map(s => ({ ...s, items: s.items.filter(i => (i.question + ' ' + i.answer + ' ' + s.title).toLowerCase().includes(q)) }))
      .filter(s => s.items.length > 0);
  });

  constructor() {
    inject(PageHeaderService).set('Help');
    // The numbers in the text are the company's real settings; if they cannot be read the defaults are shown.
    inject(WorkRulesService).get().subscribe({ next: r => this.rules.set(r), error: () => undefined });
  }

  protected jump(id: string): void {
    document.getElementById('help-' + id)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }
}
