import { Directive, Injectable, OnDestroy, OnInit, TemplateRef, inject, signal } from '@angular/core';

/** What the top bar shows for the current page: a title, an optional line under it, and optional action buttons. */
@Injectable({ providedIn: 'root' })
export class PageHeaderService {
  readonly title = signal('');
  readonly subtitle = signal<string | null>(null);
  readonly actions = signal<TemplateRef<unknown> | null>(null);

  /** Each page calls this first, which also drops the previous page's actions. */
  set(title: string, subtitle: string | null = null): void {
    this.title.set(title);
    this.subtitle.set(subtitle);
    this.actions.set(null);
  }
}

/** Put `<ng-template appHeaderActions>…buttons…</ng-template>` in a page to show buttons on the right of the top bar. */
@Directive({ selector: 'ng-template[appHeaderActions]' })
export class HeaderActionsDirective implements OnInit, OnDestroy {
  private readonly header = inject(PageHeaderService);
  private readonly template = inject(TemplateRef);

  ngOnInit(): void {
    // Wait a tick: the page has just set its title, which clears the actions.
    queueMicrotask(() => this.header.actions.set(this.template));
  }

  ngOnDestroy(): void {
    if (this.header.actions() === this.template) this.header.actions.set(null);
  }
}
