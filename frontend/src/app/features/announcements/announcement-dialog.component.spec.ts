import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { Announcement } from '../../core/api.models';
import { AnnouncementsService } from '../../core/announcements.service';
import { NotifyService } from '../../core/notify.service';
import { todayIst } from '../../shared/dates';
import { AnnouncementDialogComponent, AnnouncementDialogData } from './announcement-dialog.component';

// Always in the future, so the form's "not before today" rule never makes the fixture invalid.
const futureEnd = `${Number(todayIst().slice(0, 4)) + 1}-12-01`;

const existing: Announcement = {
  id: 9, title: 'Old title', body: 'Old text', isPinned: true, expiresOn: futureEnd, isExpired: false,
  createdBy: 'Priya Shah', createdAtUtc: '2026-11-03T04:00:00Z', updatedAtUtc: '2026-11-03T04:00:00Z'
};

describe('AnnouncementDialogComponent', () => {
  const api = { create: vi.fn(), update: vi.fn() };
  const ref = { close: vi.fn() };
  const notify = { success: vi.fn(), error: vi.fn() };

  const open = (data: AnnouncementDialogData = {}) => {
    TestBed.configureTestingModule({
      providers: [
        { provide: AnnouncementsService, useValue: api },
        { provide: MatDialogRef, useValue: ref },
        { provide: NotifyService, useValue: notify },
        { provide: MAT_DIALOG_DATA, useValue: data },
        provideNativeDateAdapter()
      ]
    });
    const fixture = TestBed.createComponent(AnnouncementDialogComponent);
    fixture.detectChanges();
    return fixture;
  };
  const el = (f: { nativeElement: HTMLElement }) => f.nativeElement;
  const type = (f: ReturnType<typeof open>, selector: string, value: string) => {
    const input = el(f).querySelector<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    f.detectChanges();
  };
  const submit = (f: ReturnType<typeof open>) => { el(f).querySelector('form')!.dispatchEvent(new Event('submit')); f.detectChanges(); };
  const postButton = (f: ReturnType<typeof open>) => el(f).querySelector<HTMLButtonElement>('button[type=submit]')!;

  beforeEach(() => {
    // The test DOM has no matchMedia, which the date field uses to pick its phone-style picker.
    vi.stubGlobal('matchMedia', () => ({
      matches: false, media: '', addListener: () => undefined, removeListener: () => undefined,
      addEventListener: () => undefined, removeEventListener: () => undefined
    }));
    Object.values(api).forEach(m => m.mockReset());
    ref.close.mockReset();
    notify.success.mockReset();
    api.create.mockReturnValue(of(existing));
    api.update.mockReturnValue(of(existing));
  });

  it('starts empty for a new one and cannot be posted until it is filled in', () => {
    const f = open();

    expect(el(f).textContent).toContain('New announcement');
    expect(el(f).textContent).toContain('Everyone will be notified when you post.');
    expect(postButton(f).disabled).toBe(true);

    type(f, '#an-title', 'Office closed');
    type(f, '#an-body', 'This Friday.');
    expect(postButton(f).disabled).toBe(false);
  });

  it('posts the tidied text and closes, saying everyone was notified', () => {
    const f = open();
    type(f, '#an-title', '  Office closed  ');
    type(f, '#an-body', '  This Friday.  ');

    submit(f);

    expect(api.create).toHaveBeenCalledWith({ title: 'Office closed', body: 'This Friday.', isPinned: false, expiresOn: null });
    expect(notify.success).toHaveBeenCalledWith('Posted. Everyone has been notified.');
    expect(ref.close).toHaveBeenCalledWith('saved');
  });

  it('refuses a title or text that is only spaces', () => {
    const f = open();
    type(f, '#an-title', 'Office closed');
    type(f, '#an-body', '     ');

    submit(f);

    expect(api.create).not.toHaveBeenCalled();
    expect(el(f).textContent).toContain('Write a title and the announcement.');
  });

  it('counts down the characters left and blocks too long text', () => {
    const f = open();
    type(f, '#an-title', 'Office closed');
    type(f, '#an-body', 'x'.repeat(1990));
    expect(el(f).textContent).toContain('10 characters left');
    expect(postButton(f).disabled).toBe(false);

    type(f, '#an-body', 'x'.repeat(2001));
    expect(el(f).textContent).toContain('-1 characters left');
    expect(postButton(f).disabled).toBe(true);
  });

  it('fills in an existing one, saves changes and says nobody is notified again', () => {
    const f = open({ announcement: existing });

    expect(el(f).textContent).toContain('Edit announcement');
    expect(el(f).textContent).toContain('People are not notified again when you edit.');
    expect(el(f).querySelector<HTMLInputElement>('#an-title')!.value).toBe('Old title');
    expect(el(f).querySelector<HTMLInputElement>('input[type=checkbox]')!.checked).toBe(true);

    type(f, '#an-title', 'New title');
    submit(f);

    expect(api.update).toHaveBeenCalledWith(9, { title: 'New title', body: 'Old text', isPinned: true, expiresOn: futureEnd });
    expect(notify.success).toHaveBeenCalledWith('Saved');
    expect(ref.close).toHaveBeenCalledWith('saved');
  });

  it('lets HR fix the text of an announcement that has already expired, keeping its old end date', () => {
    const expired: Announcement = { ...existing, expiresOn: '2020-01-31', isExpired: true };
    const f = open({ announcement: expired });

    type(f, '#an-title', 'Corrected title');
    submit(f);

    expect(api.update).toHaveBeenCalledWith(9, { title: 'Corrected title', body: 'Old text', isPinned: true, expiresOn: '2020-01-31' });
    expect(ref.close).toHaveBeenCalledWith('saved');
  });

  it('can clear the end date', () => {
    const f = open({ announcement: existing });

    el(f).querySelector<HTMLButtonElement>('.clear')!.click();
    f.detectChanges();
    submit(f);

    expect(api.update).toHaveBeenCalledWith(9, expect.objectContaining({ expiresOn: null }));
  });

  it('shows what the server rejects, next to the field, and stays open', () => {
    api.create.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 400, error: { title: 'Validation failed', detail: 'x', errors: { expiresOn: ['The last day shown cannot be in the past.'] } }
    })));
    const f = open();
    type(f, '#an-title', 'Office closed');
    type(f, '#an-body', 'This Friday.');

    submit(f);

    expect(ref.close).not.toHaveBeenCalled();
    expect(el(f).textContent).toContain('The last day shown cannot be in the past.');
  });

  it('shows a general error when the server fails', () => {
    api.create.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500, error: { title: 'Oops', detail: 'Something broke.' } })));
    const f = open();
    type(f, '#an-title', 'Office closed');
    type(f, '#an-body', 'This Friday.');

    submit(f);

    expect(el(f).querySelector('[role=alert]')?.textContent).toContain('Something broke.');
    expect(ref.close).not.toHaveBeenCalled();
  });
});
