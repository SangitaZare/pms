import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { CurrentUser } from '../../core/api.models';
import { AuthService } from '../../core/auth.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { PhotoEditorComponent } from '../../shared/photo-editor.component';
import { PIPES } from '../../shared/pipes';

/** The signed-in person's own details. Changing them is HR's job; changing the password is theirs. */
@Component({
  selector: 'app-profile',
  imports: [RouterLink, MatProgressSpinnerModule, PhotoEditorComponent, PIPES],
  template: `
    <div class="page">
      @if (me(); as u) {
        <div class="row row-start">
          <div class="card" style="flex: 1; min-width: 280px; padding: 28px; text-align: center">
            <app-photo-editor [employeeId]="u.employeeId" [name]="u.fullName" [version]="u.photoVersion" [size]="88" [stacked]="true" (changed)="photoChanged($event)" style="display: block; margin-bottom: 14px" />
            <p style="font-size: 16px; font-weight: 700">{{ u.fullName }}</p>
            <p class="faint" style="font-size: 13px; margin: 4px 0 14px">{{ u.designation }} &middot; {{ u.department }}</p>
            <span class="badge b-green">Active</span>
            <div class="side">
              <p class="k">Employee code</p><p class="v">{{ u.employeeCode }}</p>
              <p class="k">Role</p><p class="v">{{ u.role }}</p>
              <p class="k">Date of joining</p><p class="v" style="margin-bottom: 0">{{ u.dateOfJoining | dateOnly }}</p>
            </div>
          </div>

          <div class="stack" style="flex: 2; min-width: 320px">
            <div class="card card-pad" style="padding: 24px">
              <p class="title" style="margin-bottom: 18px">Contact details</p>
              <div class="details">
                <div><p class="k">Work email</p><p class="v">{{ u.email }}</p></div>
                <div><p class="k">Mobile</p><p class="v">+91 {{ mobile(u.mobile) }}</p></div>
                <div><p class="k">Department</p><p class="v">{{ u.department }}</p></div>
                <div><p class="k">Designation</p><p class="v">{{ u.designation }}</p></div>
                <div><p class="k">Date of birth</p><p class="v">{{ u.dateOfBirth | dateOnly }}</p></div>
              </div>
              <p class="faint" style="font-size: 12px; margin-top: 4px">To change any of these details, contact HR.</p>
            </div>

            <div class="card card-pad" style="padding: 24px">
              <p class="title" style="margin-bottom: 6px">Security</p>
              <p class="muted" style="font-size: 13px; margin-bottom: 16px">Keep your account secure with a strong password.</p>
              <a class="btn btn-outline" routerLink="/change-password">Change password</a>
            </div>
          </div>
        </div>
      } @else {
        <div class="spinner-wrap"><mat-spinner diameter="30" /></div>
      }
    </div>
  `,
  styles: [`
    .side { border-top: 1px solid var(--divider); margin-top: 22px; padding-top: 18px; text-align: left; }
    .k { font-size: 11.5px; font-weight: 600; color: var(--faint); text-transform: uppercase; letter-spacing: .04em; margin-bottom: 4px; }
    .v { font-size: 14px; font-weight: 600; margin-bottom: 14px; }
    .details { display: flex; flex-wrap: wrap; gap: 6px 40px; }
    .details > div { min-width: 200px; }
  `]
})
export class ProfileComponent {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  protected readonly me = signal<CurrentUser | null>(null);

  constructor() {
    inject(PageHeaderService).set('My Profile');
    this.http.get<CurrentUser>('/api/auth/me').subscribe({ next: u => this.me.set(u), error: () => this.me.set(null) });
  }

  protected photoChanged(version: number | null): void {
    this.me.update(u => (u ? { ...u, photoVersion: version } : u));
    this.auth.setPhotoVersion(version);
  }

  /** "9876543210" shown as "98765 43210". */
  protected mobile(value: string): string {
    return value.length === 10 ? `${value.slice(0, 5)} ${value.slice(5)}` : value;
  }
}
