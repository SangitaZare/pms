import { describe, expect, it } from 'vitest';
import { DEFAULT_RULES, helpSections } from './help-content';
import { tourSteps } from './tour-steps';

type Role = 'Employee' | 'HR' | 'Admin';
const ids = (role: Role) => helpSections(role, DEFAULT_RULES).map(s => s.id);
const text = (role: Role, rules = DEFAULT_RULES) =>
  helpSections(role, rules).flatMap(s => s.items.map(i => i.question + ' ' + i.answer)).join(' ');

describe('help content', () => {
  it('gives employees their own sections and nothing about running the company', () => {
    expect(ids('Employee')).toEqual(['start', 'attendance', 'leaves', 'calendar', 'account']);
  });

  it('gives HR the employee sections and the team sections', () => {
    expect(ids('HR')).toEqual(expect.arrayContaining(['attendance', 'leaves', 'hr-people', 'hr-attendance', 'hr-leaves', 'hr-announcements', 'hr-calendar']));
    expect(ids('HR')).not.toContain('admin-settings');
  });

  it('gives Admin the team sections and settings, but nothing about clocking in or applying for leave', () => {
    expect(ids('Admin')).toEqual(['hr-people', 'hr-attendance', 'hr-leaves', 'hr-announcements', 'hr-calendar', 'admin-settings']);
  });

  it('quotes the real hours and break limits of the company', () => {
    const custom = { requiredWorkMinutes: 540, shortDayMinutes: 420, halfDayMinutes: 270, lunchLimitMinutes: 60, teaLimitMinutes: 20, lateAfterMinutes: 585 };
    const employee = text('Employee', custom);

    expect(employee).toContain('Full Day: 9h 00m or more');
    expect(employee).toContain('Short Day: 7h 00m up to just under 9h 00m');
    expect(employee).toContain('Half Day: 4h 30m up to just under 7h 00m');
    expect(employee).toContain('Lunch is limited to 1h 00m and Tea to 20m');
    expect(text('Admin', custom)).toContain('required hours (now 9h 00m)');
  });

  it('explains late marks with the real cut-off time, to employees and HR', () => {
    const custom = { requiredWorkMinutes: 480, shortDayMinutes: 360, halfDayMinutes: 240, lunchLimitMinutes: 45, teaLimitMinutes: 15, lateAfterMinutes: 630 };

    expect(text('Employee', custom)).toContain('check in after 10:30 AM (IST, to the minute)');
    expect(text('HR', custom)).toContain('after 10:30 AM IST');
    expect(text('Admin', custom)).toContain('now 10:30 AM, IST');
  });

  it('says late marks are off when they are switched off', () => {
    const off = { ...DEFAULT_RULES, lateAfterMinutes: 1440 };

    expect(text('Employee', off)).toContain('Late marks are switched off at the moment');
    expect(text('HR', off)).toContain('Late marks are switched off in Settings');
    expect(text('Admin', off)).toContain('now switched off');
  });

  it('uses the app defaults before the live numbers load', () => {
    expect(text('Employee')).toContain('Full Day: 8h 00m or more');
    expect(text('Employee')).toContain('Lunch is limited to 45m and Tea to 15m');
    expect(text('Employee')).toContain('check in after 9:45 AM');
  });

  it('has a non-empty question and answer everywhere, with unique ids and questions', () => {
    for (const role of ['Employee', 'HR', 'Admin'] as const) {
      const sections = helpSections(role, DEFAULT_RULES);
      expect(new Set(sections.map(s => s.id)).size).toBe(sections.length);
      for (const s of sections) {
        expect(s.items.length).toBeGreaterThan(0);
        expect(new Set(s.items.map(i => i.question)).size).toBe(s.items.length);
        for (const i of s.items) { expect(i.question.trim()).not.toBe(''); expect(i.answer.trim()).not.toBe(''); }
      }
    }
  });
});

describe('tour steps', () => {
  it('starts with a welcome and ends by pointing at Help, for every role', () => {
    for (const role of ['Employee', 'HR', 'Admin'] as const) {
      const steps = tourSteps(role);
      expect(steps[0].title).toBe('Welcome to PMS');
      expect(steps.at(-1)?.title).toBe('Help is always there');
      expect(steps.length).toBeGreaterThanOrEqual(3);
      expect(steps.length).toBeLessThanOrEqual(6);
    }
  });

  it('does not send Admin to check in or apply for leave', () => {
    const admin = tourSteps('Admin').map(s => s.title + ' ' + s.body).join(' ');
    expect(admin).not.toContain('Check In');
    expect(admin).not.toContain('Apply for leave');
  });
});
