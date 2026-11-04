import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { Announcement } from '../../core/api.models';
import { AnnouncementsService } from '../../core/announcements.service';
import { AuthService } from '../../core/auth.service';
import { NotifyService } from '../../core/notify.service';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { AnnouncementDialogComponent } from './announcement-dialog.component';
import { AnnouncementsComponent } from './announcements.page';

const item = (over: Partial<Announcement> = {}): Announcement => ({
  id: 1, title: 'Office closed Friday', body: 'Line one\nLine two', isPinned: false, expiresOn: null, isExpired: false,
  createdBy: 'Priya Shah', createdAtUtc: '2026-11-03T04:00:00Z', updatedAtUtc: '2026-11-03T04:00:00Z', ...over
});

describe('AnnouncementsComponent', () => {
  const api = { list: vi.fn(), delete: vi.fn() };
  const dialog = { open: vi.fn() };
  const confirm = { ask: vi.fn() };
  const notify = { success: vi.fn(), error: vi.fn() };
  let role: 'Employee' | 'HR' | 'Admin';

  const render = () => {
    const fixture = TestBed.createComponent(AnnouncementsComponent);
    fixture.detectChanges();
    return fixture;
  };
  const root = (f: { nativeElement: HTMLElement }) => f.nativeElement;
  const titles = (f: { nativeElement: HTMLElement }) => [...root(f).querySelectorAll('article h2')].map(h => h.textContent);
  const text = (f: { nativeElement: HTMLElement }) => (root(f).textContent ?? '').replace(/\s+/g, ' ');

  beforeEach(() => {
    role = 'Employee';
    Object.values(api).forEach(m => m.mockReset());
    dialog.open.mockReset();
    confirm.ask.mockReset();
    notify.success.mockReset();
    notify.error.mockReset();
    api.list.mockReturnValue(of([item()]));
    dialog.open.mockReturnValue({ afterClosed: () => of('saved') });
    TestBed.configureTestingModule({
      providers: [
        { provide: AnnouncementsService, useValue: api },
        { provide: MatDialog, useValue: dialog },
        { provide: ConfirmService, useValue: confirm },
        { provide: NotifyService, useValue: notify },
        { provide: AuthService, useValue: { role: () => role } }
      ]
    });
  });

  it('shows each announcement with its text, author and date, keeping line breaks', () => {
    const f = render();

    expect(titles(f)).toEqual(['Office closed Friday']);
    expect(root(f).querySelector('.body')?.textContent).toBe('Line one\nLine two');
    expect(text(f)).toContain('Posted by Priya Shah on 03 Nov 2026');
  });

  it('marks pinned ones and shows the last day', () => {
    api.list.mockReturnValue(of([item({ isPinned: true, expiresOn: '2026-11-20' })]));
    const f = render();

    expect(text(f)).toContain('Pinned');
    expect(text(f)).toContain('shown until 20 Nov 2026');
  });

  it('gives an employee no way to post, edit, delete or see expired ones', () => {
    const f = render();

    expect(root(f).querySelector('.manage')).toBeNull();
    expect(root(f).querySelector('input[type=checkbox]')).toBeNull();
    expect(api.list).toHaveBeenCalledWith({ includeExpired: false });
  });

  it('says so when there are none', () => {
    api.list.mockReturnValue(of([]));
    const f = render();

    expect(text(f)).toContain('No announcements right now.');
    expect(text(f)).not.toContain('Use New announcement');
  });

  it('offers HR the controls, with a hint when the list is empty', () => {
    role = 'HR';
    api.list.mockReturnValue(of([]));
    const f = render();

    expect(text(f)).toContain('Use New announcement to tell everyone something.');
    expect(root(f).querySelector('input[type=checkbox]')).not.toBeNull();
  });

  it('lets HR show expired ones, marked as expired', () => {
    role = 'HR';
    const f = render();
    api.list.mockReturnValue(of([item({ isExpired: true, expiresOn: '2026-11-01' }), item({ id: 2, title: 'Current' })]));

    const box = root(f).querySelector<HTMLInputElement>('input[type=checkbox]')!;
    box.checked = true;
    box.dispatchEvent(new Event('change'));
    f.detectChanges();

    expect(api.list).toHaveBeenLastCalledWith({ includeExpired: true });
    expect(text(f)).toContain('Expired');
    expect(text(f)).toContain('ended 01 Nov 2026');
  });

  it('opens the editor for an existing one and reloads after it saves', () => {
    role = 'HR';
    const f = render();
    api.list.mockClear();

    [...root(f).querySelectorAll<HTMLButtonElement>('.manage button')].find(b => b.textContent?.trim() === 'Edit')!.click();

    expect(dialog.open).toHaveBeenCalledWith(AnnouncementDialogComponent, { data: { announcement: item() } });
    expect(api.list).toHaveBeenCalledTimes(1);
  });

  it('deletes only after the person confirms, then reloads', () => {
    role = 'HR';
    api.delete.mockReturnValue(of(undefined));
    confirm.ask.mockReturnValue(of(''));
    const f = render();
    api.list.mockClear();

    [...root(f).querySelectorAll<HTMLButtonElement>('.manage button')].find(b => b.textContent?.trim() === 'Delete')!.click();

    expect(api.delete).toHaveBeenCalledWith(1);
    expect(notify.success).toHaveBeenCalledWith('Deleted');
    expect(api.list).toHaveBeenCalledTimes(1);
  });

  it('does nothing when the person cancels the delete', () => {
    role = 'Admin';
    confirm.ask.mockReturnValue(of(null));
    const f = render();

    [...root(f).querySelectorAll<HTMLButtonElement>('.manage button')].find(b => b.textContent?.trim() === 'Delete')!.click();

    expect(api.delete).not.toHaveBeenCalled();
  });

  it('shows the error and a retry when loading fails', () => {
    api.list.mockReturnValue(throwError(() => new Error('down')));
    const f = render();

    expect(text(f)).toContain('Could not load announcements.');
    expect(notify.error).toHaveBeenCalled();

    api.list.mockReturnValue(of([item()]));
    root(f).querySelector<HTMLButtonElement>('.empty button')!.click();
    f.detectChanges();
    expect(titles(f)).toEqual(['Office closed Friday']);
  });
});
