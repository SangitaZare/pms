import { HttpErrorResponse } from '@angular/common/http';
import { FormControl, FormGroup } from '@angular/forms';
import { describe, expect, it } from 'vitest';
import { applyFieldErrors, toApiError } from './api-error';

const problem = (status: number, body: unknown) => new HttpErrorResponse({ status, error: body });

describe('toApiError', () => {
  it('reads an RFC 7807 problem, field errors and extra values', () => {
    const error = toApiError(problem(409, {
      title: 'Confirmation required', status: 409, detail: 'You have worked 6h 40m. Check out anyway?',
      code: 'confirmation_required', workedMinutes: 400, projectedStatus: 'ShortDay', traceId: 'x'
    }));

    expect(error.status).toBe(409);
    expect(error.code).toBe('confirmation_required');
    expect(error.detail).toBe('You have worked 6h 40m. Check out anyway?');
    expect(error.extras).toEqual({ workedMinutes: 400, projectedStatus: 'ShortDay' });
  });

  it('keeps validation messages by camelCase field', () => {
    const error = toApiError(problem(400, { title: 'Validation failed', errors: { email: ['Enter a valid email address.'] } }));
    expect(error.errors).toEqual({ email: ['Enter a valid email address.'] });
  });

  it('explains a dead connection plainly', () => {
    expect(toApiError(new HttpErrorResponse({ status: 0 })).title).toBe('Cannot reach the server');
  });

  it('never shows technical detail when the server sends none', () => {
    expect(toApiError(problem(500, null)).detail).toBe('An unexpected error occurred. Please try again.');
    expect(toApiError(problem(404, null)).detail).toBe('That could not be found.');
    expect(toApiError(problem(429, null)).detail).toContain('Too many attempts');
  });

  it('copes with a thrown non-HTTP error', () => {
    expect(toApiError(new Error('boom')).status).toBe(-1);
  });
});

describe('applyFieldErrors', () => {
  it('puts each message under its own field and returns the ones with no field', () => {
    const form = new FormGroup({ email: new FormControl(''), mobile: new FormControl('') });
    const left = applyFieldErrors(form, {
      status: 400, title: '', detail: '', errors: { email: ['Taken'], role: ['Only an Admin can do that'] }, extras: {}
    });

    expect(form.controls.email.errors).toEqual({ server: 'Taken' });
    expect(form.controls.email.touched).toBe(true);
    expect(form.controls.mobile.errors).toBeNull();
    expect(left).toEqual(['Only an Admin can do that']);
  });

  it('clears the server message as soon as the user edits the field', () => {
    const form = new FormGroup({ email: new FormControl('a@b.co') });
    applyFieldErrors(form, { status: 400, title: '', detail: '', errors: { email: ['Taken'] }, extras: {} });
    form.controls.email.setValue('c@d.co');
    expect(form.controls.email.errors).toBeNull();
  });
});
