import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { PhotoService } from '../core/photo.service';

// Pastel pairs used by the design's avatars: background, text.
const PALETTE: [string, string][] = [
  ['#E0E7FF', '#4338CA'], ['#FEF3C7', '#B45309'], ['#DCFCE7', '#15803D'], ['#F1F5F9', '#64748B'], ['#FCE7F3', '#BE185D'], ['#DBEAFE', '#1D4ED8']
];

/**
 * The person's picture when they have one (pass their employee id and photo version), otherwise initials in a coloured
 * circle. The same name always gets the same colour.
 */
@Component({
  selector: 'app-avatar',
  template: `
    @if (src(); as url) {
      <img class="avatar" [src]="url" alt="" [style.width.px]="size()" [style.height.px]="size()" />
    } @else {
      <span class="avatar" [style.width.px]="size()" [style.height.px]="size()" [style.background]="colors().bg"
            [style.color]="colors().fg" [style.font-size.px]="size() * 0.38">{{ initials() }}</span>
    }`,
  styles: [`.avatar { display: inline-flex; align-items: center; justify-content: center; border-radius: 50%; font-weight: 700; flex-shrink: 0; object-fit: cover; }`]
})
export class AvatarComponent {
  readonly name = input.required<string>();
  readonly size = input(32);
  readonly employeeId = input<number | null | undefined>(null);
  /** Changes whenever the picture does; null or missing means no picture. */
  readonly photoVersion = input<number | null | undefined>(null);

  private readonly photos = inject(PhotoService);
  protected readonly src = signal<string | null>(null);

  constructor() {
    effect(onCleanup => {
      const id = this.employeeId();
      const version = this.photoVersion();
      this.src.set(null);
      if (id == null || version == null) return;
      const sub = this.photos.url(id, version).subscribe(url => this.src.set(url));
      onCleanup(() => sub.unsubscribe());
    });
  }

  protected readonly initials = computed(() => {
    const parts = this.name().trim().split(/\s+/).filter(Boolean);
    if (parts.length === 0) return '?';
    return ((parts[0][0] ?? '') + (parts.length > 1 ? parts[parts.length - 1][0] : '')).toUpperCase();
  });

  protected readonly colors = computed(() => {
    let hash = 0;
    for (const ch of this.name()) hash = (hash * 31 + ch.charCodeAt(0)) >>> 0;
    const [bg, fg] = PALETTE[hash % PALETTE.length];
    return { bg, fg };
  });
}
