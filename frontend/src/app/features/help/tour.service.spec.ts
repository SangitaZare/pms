import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthService } from '../../core/auth.service';
import { TourDialogComponent } from './tour.dialog';
import { TourService } from './tour.service';

class MemoryStorage {
  private data = new Map<string, string>();
  getItem(key: string) { return this.data.get(key) ?? null; }
  setItem(key: string, value: string) { this.data.set(key, String(value)); }
}

describe('TourService', () => {
  const dialog = { open: vi.fn() };
  let user: { employeeId: number; role: 'Employee' | 'HR' | 'Admin' } | null;

  const service = () => TestBed.inject(TourService);

  beforeEach(() => {
    dialog.open.mockReset();
    user = { employeeId: 14, role: 'Employee' };
    vi.stubGlobal('localStorage', new MemoryStorage());
    TestBed.configureTestingModule({
      providers: [{ provide: MatDialog, useValue: dialog }, { provide: AuthService, useValue: { user: () => user } }]
    });
  });

  it('shows the tour the first time and not again for the same person', () => {
    service().showOnFirstLogin();
    service().showOnFirstLogin();

    expect(dialog.open).toHaveBeenCalledTimes(1);
    expect(dialog.open.mock.calls[0][0]).toBe(TourDialogComponent);
  });

  it('shows it separately to each person on the same browser', () => {
    service().showOnFirstLogin();
    user = { employeeId: 15, role: 'HR' };
    service().showOnFirstLogin();

    expect(dialog.open).toHaveBeenCalledTimes(2);
  });

  it('gives each role its own steps', () => {
    user = { employeeId: 1, role: 'Admin' };
    service().open();

    const steps = dialog.open.mock.calls[0][1].data as { title: string }[];
    expect(steps.map(s => s.title)).toContain('Company settings');
  });

  it('lets someone replay the tour from Help even after seeing it', () => {
    service().showOnFirstLogin();
    service().open();

    expect(dialog.open).toHaveBeenCalledTimes(2);
  });

  it('shows nothing when nobody is signed in', () => {
    user = null;
    service().showOnFirstLogin();
    service().open();

    expect(dialog.open).not.toHaveBeenCalled();
  });

  it('still works when browser storage is unavailable', () => {
    vi.stubGlobal('localStorage', { getItem: () => { throw new Error('blocked'); }, setItem: () => { throw new Error('blocked'); } });

    expect(() => service().showOnFirstLogin()).not.toThrow();
    expect(dialog.open).toHaveBeenCalledTimes(1);
  });
});
