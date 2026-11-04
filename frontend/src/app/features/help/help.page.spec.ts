import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthService } from '../../core/auth.service';
import { WorkRulesService } from '../../core/work-rules.service';
import { HelpComponent } from './help.page';
import { TourService } from './tour.service';

describe('HelpComponent', () => {
  const tour = { open: vi.fn() };
  const rules = { get: vi.fn() };
  let role: 'Employee' | 'HR' | 'Admin';

  const render = () => {
    const fixture = TestBed.createComponent(HelpComponent);
    fixture.detectChanges();
    return fixture;
  };
  const root = (f: { nativeElement: HTMLElement }) => f.nativeElement;
  const titles = (f: { nativeElement: HTMLElement }) => [...root(f).querySelectorAll('section h2')].map(h => h.textContent);
  const type = (f: ReturnType<typeof render>, value: string) => {
    const input = root(f).querySelector<HTMLInputElement>('input')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    f.detectChanges();
  };

  beforeEach(() => {
    role = 'Employee';
    tour.open.mockReset();
    rules.get.mockReset();
    rules.get.mockReturnValue(of({ requiredWorkMinutes: 540, shortDayMinutes: 420, halfDayMinutes: 270, lunchLimitMinutes: 60, teaLimitMinutes: 20, lateAfterMinutes: 585 }));
    TestBed.configureTestingModule({
      providers: [
        { provide: TourService, useValue: tour },
        { provide: WorkRulesService, useValue: rules },
        { provide: AuthService, useValue: { role: () => role } }
      ]
    });
  });

  it('shows the sections for the role with the real numbers of the company', () => {
    const f = render();

    expect(titles(f)).toEqual(['Getting started', 'Attendance', 'Leaves', 'Calendar, announcements and notifications', 'Your account']);
    expect(root(f).textContent).toContain('Full Day: 9h 00m or more');
  });

  it('falls back to the default numbers when the live ones cannot be read', () => {
    rules.get.mockReturnValue(throwError(() => new Error('403')));
    const f = render();

    expect(root(f).textContent).toContain('Full Day: 8h 00m or more');
  });

  it('shows Admin the team sections and settings but not the employee-only ones', () => {
    role = 'Admin';
    const f = render();

    expect(titles(f)).toContain('Admin settings');
    expect(titles(f)).not.toContain('Leaves');
  });

  it('searches questions and answers, opens the matches, and hides sections with none', () => {
    const f = render();
    type(f, 'password');

    expect(titles(f)).toEqual(['Your account']);
    expect([...root(f).querySelectorAll('details')].every(d => d.open)).toBe(true);
    expect(root(f).querySelector('.chips')).toBeNull();
  });

  it('says so when nothing matches', () => {
    const f = render();
    type(f, 'zzzz-not-a-thing');

    expect(root(f).querySelectorAll('section').length).toBe(0);
    expect(root(f).textContent).toContain('Nothing matches "zzzz-not-a-thing"');
  });
});
