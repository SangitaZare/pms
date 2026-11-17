import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { combineLatest, debounceTime, distinctUntilChanged, startWith } from 'rxjs';
import { Department, Employee } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { EmployeesService } from '../../core/employees.service';
import { NotifyService } from '../../core/notify.service';
import { HeaderActionsDirective, PageHeaderService } from '../../layout/page-header.service';
import { AvatarComponent } from '../../shared/avatar.component';
import { IconComponent } from '../../shared/icon.component';
import { StatusBadgeComponent } from '../../shared/status-badge.component';

const PAGE_SIZE = 15;

@Component({
  selector: 'app-employees',
  imports: [ReactiveFormsModule, RouterLink, MatProgressSpinnerModule, AvatarComponent, IconComponent, StatusBadgeComponent, HeaderActionsDirective],
  template: `
    <ng-template appHeaderActions>
      <a class="btn btn-primary btn-sm" routerLink="/hr/employees/new" aria-label="Add employee"><app-icon name="plus" [size]="15" /> <span class="btn-label">Add employee</span></a>
    </ng-template>

    <div class="page">
      <div class="filters">
        <div class="search"><app-icon name="search" [size]="15" /><input class="input" [formControl]="search" placeholder="Search by name, code or email" aria-label="Search" /></div>
        <select class="input sel" [formControl]="department" aria-label="Department">
          <option [ngValue]="null">All departments</option>
          @for (d of departments(); track d.id) { <option [ngValue]="d.id">{{ d.name }}</option> }
        </select>
        <select class="input sel" [formControl]="status" aria-label="Status">
          <option value="">All status</option>
          <option value="Active">Active</option>
          <option value="Inactive">Inactive</option>
        </select>
      </div>

      <div class="card" style="overflow: hidden">
        @if (result(); as r) {
          <div class="table-scroll">
            <table class="tbl">
              <thead><tr><th>Employee</th><th>Code</th><th>Department</th><th>Designation</th><th>Status</th><th></th></tr></thead>
              <tbody>
                @for (e of r.items; track e.id) {
                  <tr>
                    <td>
                      <div class="who">
                        <app-avatar [name]="e.fullName" [size]="30" [employeeId]="e.id" [photoVersion]="e.photoVersion" />
                        <div><p>{{ e.fullName }}</p><p class="faint" style="font-size: 11.5px">{{ e.email }}</p></div>
                      </div>
                    </td>
                    <td>{{ e.employeeCode }}</td>
                    <td>{{ e.department }}</td>
                    <td>{{ e.designation }}</td>
                    <td>
                      <div class="badges">
                        <app-status-badge [status]="e.isActive ? 'Active' : 'Inactive'" />
                        @if (e.role !== 'Employee') { <app-status-badge [status]="e.role" /> }
                        @if (e.isLocked) { <app-status-badge status="Locked" /> }
                      </div>
                    </td>
                    <td style="text-align: right"><a class="link" [routerLink]="['/hr/employees', e.id]">Edit</a></td>
                  </tr>
                } @empty {
                  <tr><td colspan="6"><div class="empty">No employees match these filters</div></td></tr>
                }
              </tbody>
            </table>
          </div>
        } @else {
          <div class="spinner-wrap"><mat-spinner diameter="28" /></div>
        }
      </div>

      @if (result(); as r) {
        <div class="foot">
          <p class="faint" style="font-size: 12.5px">Showing {{ r.items.length }} of {{ r.total }} employees</p>
          @if (pages() > 1) {
            <div class="pager">
              <button type="button" class="btn btn-outline btn-sm" [disabled]="page() <= 1" (click)="go(page() - 1)">Previous</button>
              <span class="faint" style="font-size: 12.5px">Page {{ page() }} of {{ pages() }}</span>
              <button type="button" class="btn btn-outline btn-sm" [disabled]="page() >= pages()" (click)="go(page() + 1)">Next</button>
            </div>
          }
        </div>
      }
    </div>
  `,
  styles: [`
    .filters { display: flex; gap: 10px; flex-wrap: wrap; }
    .search { position: relative; flex: 1; min-width: 240px; }
    .search app-icon { position: absolute; left: 12px; top: 50%; transform: translateY(-50%); color: var(--faint); }
    .search .input { padding-left: 36px; }
    .sel { width: auto; min-width: 160px; }
    .who { display: flex; align-items: center; gap: 10px; }
    .badges { display: flex; gap: 6px; flex-wrap: wrap; }
    .foot { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 10px; }
    .pager { display: flex; align-items: center; gap: 12px; }
  `]
})
export class EmployeesComponent {
  private readonly api = inject(EmployeesService);
  private readonly notify = inject(NotifyService);

  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly department = new FormControl<number | null>(null);
  protected readonly status = new FormControl<'Active' | 'Inactive' | ''>('', { nonNullable: true });

  protected readonly departments = signal<Department[]>([]);
  protected readonly result = signal<{ items: Employee[]; total: number } | null>(null);
  protected readonly page = signal(1);
  protected readonly pages = computed(() => Math.max(1, Math.ceil((this.result()?.total ?? 0) / PAGE_SIZE)));

  constructor() {
    inject(PageHeaderService).set('Employees');
    this.api.departments().subscribe(d => this.departments.set(d));

    // Any filter change starts again from the first page.
    combineLatest([
      this.search.valueChanges.pipe(startWith(''), debounceTime(300), distinctUntilChanged()),
      this.department.valueChanges.pipe(startWith(null), distinctUntilChanged()),
      this.status.valueChanges.pipe(startWith(''), distinctUntilChanged())
    ]).pipe(takeUntilDestroyed()).subscribe(() => { this.page.set(1); this.load(); });
  }

  protected go(page: number): void {
    this.page.set(page);
    this.load();
  }

  private load(): void {
    this.api.list({ search: this.search.value.trim(), departmentId: this.department.value, status: this.status.value, page: this.page(), pageSize: PAGE_SIZE }).subscribe({
      next: r => this.result.set({ items: r.items, total: r.total }),
      error: err => { this.result.set({ items: [], total: 0 }); this.notify.error(toApiError(err).detail); }
    });
  }
}
