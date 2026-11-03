import { Component, inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { PageHeaderService } from '../layout/page-header.service';

/** Holds a place in the menu for a screen that is built in a later step. */
@Component({
  selector: 'app-coming-soon',
  template: `
    <div class="page">
      <div class="card empty">This screen is built in the next step.</div>
    </div>`
})
export class ComingSoonComponent {
  constructor() {
    inject(PageHeaderService).set(inject(ActivatedRoute).snapshot.data['title'] ?? '');
  }
}
