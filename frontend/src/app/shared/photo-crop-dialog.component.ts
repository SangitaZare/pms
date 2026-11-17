import { Component, ElementRef, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { FRAME, Framing, MAX_ZOOM, MIN_ZOOM, baseScale, initialFraming, normalise, zoomTo } from './photo-framing';

export interface PhotoCropData { bitmap: ImageBitmap; }

/** Drag the picture and use the slider to zoom, so the face sits properly inside the circle. Closes with the framing, or null. */
@Component({
  selector: 'app-photo-crop-dialog',
  template: `
    <div class="box">
      <h2>Frame your photo</h2>
      <p class="muted hint">Drag the picture to move it. Use the slider to zoom.</p>

      <canvas #view class="view" [width]="size" [height]="size" tabindex="0"
              aria-label="Photo preview. Use the arrow keys to move the picture."
              (pointerdown)="down($event)" (pointermove)="move($event)" (pointerup)="up($event)" (pointercancel)="up($event)"
              (keydown)="key($event)"></canvas>

      <div class="zoom">
        <span class="faint small" aria-hidden="true">&minus;</span>
        <input type="range" [min]="min" [max]="max" step="0.01" [value]="framing().zoom" aria-label="Zoom" (input)="zoom($event)" />
        <span class="faint small" aria-hidden="true">+</span>
      </div>

      <div class="buttons">
        <button type="button" class="btn btn-outline" (click)="ref.close(null)">Cancel</button>
        <button type="button" class="btn btn-primary" (click)="ref.close(framing())">Save photo</button>
      </div>
    </div>`,
  styles: [`
    .box { padding: 24px; width: min(92vw, 360px); display: flex; flex-direction: column; align-items: center; }
    h2 { font-size: 17px; font-weight: 700; align-self: flex-start; }
    .hint { font-size: 13px; margin: 4px 0 16px; align-self: flex-start; }
    .view { width: 280px; height: 280px; max-width: 100%; border-radius: 50%; background: #fff; cursor: grab; touch-action: none;
            box-shadow: 0 0 0 1px var(--border); outline-offset: 4px; }
    .view:active { cursor: grabbing; }
    .zoom { display: flex; align-items: center; gap: 10px; width: 100%; margin-top: 18px; }
    .zoom input { flex: 1; }
    .small { font-size: 18px; line-height: 1; }
    .buttons { display: flex; gap: 10px; justify-content: flex-end; width: 100%; margin-top: 22px; }
  `]
})
export class PhotoCropDialogComponent {
  protected readonly data = inject<PhotoCropData>(MAT_DIALOG_DATA);
  protected readonly ref = inject<MatDialogRef<PhotoCropDialogComponent, Framing | null>>(MatDialogRef);
  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('view');

  protected readonly size = FRAME;
  protected readonly min = MIN_ZOOM;
  protected readonly max = MAX_ZOOM;
  protected readonly framing = signal<Framing>(initialFraming(this.data.bitmap.width, this.data.bitmap.height));

  private dragging: { pointer: number; startX: number; startY: number; from: Framing } | null = null;

  constructor() {
    afterNextRender(() => this.draw());
  }

  protected down(event: PointerEvent): void {
    this.dragging = { pointer: event.pointerId, startX: event.clientX, startY: event.clientY, from: this.framing() };
    this.canvas().nativeElement.setPointerCapture(event.pointerId);
  }

  protected move(event: PointerEvent): void {
    const drag = this.dragging;
    if (!drag || drag.pointer !== event.pointerId) return;
    // The canvas may be drawn smaller than FRAME on a narrow screen, so convert from screen pixels.
    const ratio = FRAME / this.canvas().nativeElement.getBoundingClientRect().width;
    this.set({ ...drag.from, x: drag.from.x + (event.clientX - drag.startX) * ratio, y: drag.from.y + (event.clientY - drag.startY) * ratio });
  }

  protected up(event: PointerEvent): void {
    if (this.dragging?.pointer === event.pointerId) this.dragging = null;
  }

  protected key(event: KeyboardEvent): void {
    const step = event.shiftKey ? 20 : 6;
    const moves: Record<string, [number, number]> = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] };
    const move = moves[event.key];
    if (!move) return;
    event.preventDefault();
    const f = this.framing();
    this.set({ ...f, x: f.x + move[0], y: f.y + move[1] });
  }

  protected zoom(event: Event): void {
    const { width, height } = this.data.bitmap;
    this.framing.set(zoomTo(width, height, this.framing(), Number((event.target as HTMLInputElement).value)));
    this.draw();
  }

  private set(framing: Framing): void {
    this.framing.set(normalise(this.data.bitmap.width, this.data.bitmap.height, framing));
    this.draw();
  }

  private draw(): void {
    const context = this.canvas().nativeElement.getContext('2d');
    if (!context) return;
    const { bitmap } = this.data;
    const f = this.framing();
    const scale = baseScale(bitmap.width, bitmap.height) * f.zoom;
    context.fillStyle = '#fff';
    context.fillRect(0, 0, FRAME, FRAME);
    context.drawImage(bitmap, f.x, f.y, bitmap.width * scale, bitmap.height * scale);
  }
}
