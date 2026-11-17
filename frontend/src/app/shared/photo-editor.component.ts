import { Component, inject, input, output, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { firstValueFrom } from 'rxjs';
import { toApiError } from '../core/api-error';
import { NotifyService } from '../core/notify.service';
import { PhotoError, PhotoService } from '../core/photo.service';
import { AvatarComponent } from './avatar.component';
import { PhotoCropDialogComponent } from './photo-crop-dialog.component';
import { Framing } from './photo-framing';

/** Shows a person's picture with Change and Remove buttons. Tells the parent the new version (null once removed). */
@Component({
  selector: 'app-photo-editor',
  imports: [AvatarComponent],
  template: `
    <div class="wrap" [class.stacked]="stacked()">
      <app-avatar [name]="name()" [employeeId]="employeeId()" [photoVersion]="version()" [size]="size()" />
      <div class="side">
        <div class="btns">
          <button type="button" class="btn btn-outline btn-sm" [disabled]="busy()" (click)="picker.click()">{{ version() != null ? 'Change photo' : 'Add photo' }}</button>
          @if (version() != null) {
            <button type="button" class="btn btn-outline btn-sm danger" [disabled]="busy()" (click)="remove()">Remove</button>
          }
          <input #picker type="file" hidden accept="image/jpeg,image/png,image/webp" (change)="chosen($event)" aria-label="Choose a picture" />
        </div>
        <p class="faint hint">JPG, PNG or WebP.</p>
      </div>
    </div>
  `,
  styles: [`
    .wrap { display: flex; align-items: center; gap: 16px; }
    .wrap.stacked { flex-direction: column; gap: 12px; }
    .btns { display: flex; gap: 8px; flex-wrap: wrap; justify-content: center; }
    .hint { font-size: 11.5px; margin-top: 6px; text-align: center; }
    .danger { color: #B91C1C; border-color: #FECACA; }
  `]
})
export class PhotoEditorComponent {
  readonly employeeId = input.required<number>();
  readonly name = input.required<string>();
  readonly version = input<number | null | undefined>(null);
  readonly size = input(72);
  readonly stacked = input(false);
  readonly changed = output<number | null>();

  private readonly photos = inject(PhotoService);
  private readonly notify = inject(NotifyService);
  private readonly dialog = inject(MatDialog);
  protected readonly busy = signal(false);

  protected async chosen(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = ''; // so choosing the same file again still fires
    if (!file || this.busy()) return;

    this.busy.set(true);
    let bitmap: ImageBitmap | null = null;
    try {
      bitmap = await this.photos.read(file);
      const framing = await firstValueFrom(
        this.dialog.open<PhotoCropDialogComponent, { bitmap: ImageBitmap }, Framing | null>(PhotoCropDialogComponent, { data: { bitmap }, autoFocus: false }).afterClosed());
      if (!framing) { this.busy.set(false); return; } // cancelled

      const picture = await this.photos.render(bitmap, framing);
      this.photos.upload(this.employeeId(), picture).subscribe({
        next: version => { this.busy.set(false); this.changed.emit(version); this.notify.success('Picture updated'); },
        error: err => { this.busy.set(false); this.notify.error(toApiError(err).detail); }
      });
    } catch (e) {
      this.busy.set(false);
      this.notify.error(e instanceof PhotoError ? e.message : 'The picture could not be prepared.');
    } finally {
      bitmap?.close();
    }
  }

  protected remove(): void {
    if (this.busy()) return;
    this.busy.set(true);
    this.photos.remove(this.employeeId()).subscribe({
      next: () => { this.busy.set(false); this.changed.emit(null); this.notify.success('Picture removed'); },
      error: err => { this.busy.set(false); this.notify.error(toApiError(err).detail); }
    });
  }
}
