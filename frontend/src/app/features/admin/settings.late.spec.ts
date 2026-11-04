import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { WorkSettings } from '../../core/api.models';
import { SettingsService } from '../../core/employees.service';
import { LeavesService } from '../../core/leaves.service';
import { NotifyService } from '../../core/notify.service';
import { SettingsComponent } from './settings.page';

const settings = (over: Partial<WorkSettings> = {}): WorkSettings =>
  ({ requiredWorkMinutes: 480, shortDayMinutes: 360, halfDayMinutes: 240, lunchLimitMinutes: 45, teaLimitMinutes: 15, lateAfterMinutes: 585, ...over });

describe('SettingsComponent late arrivals', () => {
  const settingsApi = { get: vi.fn(), update: vi.fn() };
  const leaves = { types: vi.fn(), updateType: vi.fn() };
  const notify = { success: vi.fn(), error: vi.fn() };

  const render = (loaded: WorkSettings = settings()) => {
    settingsApi.get.mockReturnValue(of(loaded));
    const fixture = TestBed.createComponent(SettingsComponent);
    fixture.detectChanges();
    return fixture;
  };
  const el = (f: { nativeElement: HTMLElement }) => f.nativeElement;
  const text = (f: { nativeElement: HTMLElement }) => (el(f).textContent ?? '').replace(/\s+/g, ' ');
  const time = (f: { nativeElement: HTMLElement }) => el(f).querySelector<HTMLInputElement>('#late')!;
  const toggle = (f: { nativeElement: HTMLElement }) => el(f).querySelector<HTMLInputElement>('input[formcontrolname=lateMarksOn]')!;
  const save = (f: ReturnType<typeof render>) => { el(f).querySelector('form')!.dispatchEvent(new Event('submit')); f.detectChanges(); };
  const saveButton = (f: ReturnType<typeof render>) => el(f).querySelector<HTMLButtonElement>('button[type=submit]')!;
  const setTime = (f: ReturnType<typeof render>, value: string) => { time(f).value = value; time(f).dispatchEvent(new Event('input')); f.detectChanges(); };

  beforeEach(() => {
    Object.values(settingsApi).forEach(m => m.mockReset());
    leaves.types.mockReset();
    leaves.types.mockReturnValue(of([]));
    notify.success.mockReset();
    settingsApi.update.mockImplementation((body: WorkSettings) => of(body));
    TestBed.configureTestingModule({
      providers: [
        { provide: SettingsService, useValue: settingsApi }, { provide: LeavesService, useValue: leaves }, { provide: NotifyService, useValue: notify }
      ]
    });
  });

  it('shows the current late-arrival time and that late marks are on', () => {
    const f = render();

    expect(text(f)).toContain('Late arrivals');
    expect(toggle(f).checked).toBe(true);
    expect(time(f).value).toBe('09:45');
    expect(time(f).disabled).toBe(false);
  });

  it('saves a changed time as minutes after midnight', () => {
    const f = render();
    setTime(f, '10:30');

    save(f);

    expect(settingsApi.update).toHaveBeenCalledWith(expect.objectContaining({ lateAfterMinutes: 630 }));
    expect(notify.success).toHaveBeenCalledWith('Settings saved');
  });

  it('turns late marks off by sending midnight, and disables the time', () => {
    const f = render();

    toggle(f).checked = false;
    toggle(f).dispatchEvent(new Event('change'));
    f.detectChanges();
    expect(time(f).disabled).toBe(true);

    save(f);

    expect(settingsApi.update).toHaveBeenCalledWith(expect.objectContaining({ lateAfterMinutes: 1440 }));
  });

  it('opens with late marks off when the saved value is midnight', () => {
    const f = render(settings({ lateAfterMinutes: 1440 }));

    expect(toggle(f).checked).toBe(false);
    expect(time(f).disabled).toBe(true);
  });

  it('can be turned back on, and keeps a time to start from', () => {
    const f = render(settings({ lateAfterMinutes: 1440 }));

    toggle(f).checked = true;
    toggle(f).dispatchEvent(new Event('change'));
    f.detectChanges();

    expect(time(f).disabled).toBe(false);
    expect(time(f).value).toBe('09:45');
  });

  it('refuses a time before 6:00 AM or an empty time', () => {
    const f = render();

    setTime(f, '05:30');
    expect(saveButton(f).disabled).toBe(true);
    expect(settingsApi.update).not.toHaveBeenCalled();

    setTime(f, '');
    expect(saveButton(f).disabled).toBe(true);

    setTime(f, '06:00');
    expect(saveButton(f).disabled).toBe(false);
  });

  it('does not block saving the other settings while late marks are off, whatever the time field holds', () => {
    const f = render(settings({ lateAfterMinutes: 1440 }));

    expect(saveButton(f).disabled).toBe(false);
  });
});
