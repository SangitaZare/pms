import { HttpErrorResponse } from '@angular/common/http';
import { AbstractControl, FormGroup } from '@angular/forms';

/** The API's RFC 7807 problem response, reduced to what the screens need. */
export interface ApiError {
  status: number;
  title: string;
  detail: string;
  code?: string;
  /** Field-level messages keyed by camelCase field name. */
  errors: Record<string, string[]>;
  /** Extra values the API sent (e.g. workedMinutes behind a confirmation). */
  extras: Record<string, unknown>;
}

const KNOWN = new Set(['type', 'title', 'status', 'detail', 'instance', 'traceId', 'errors', 'code']);

export function toApiError(error: unknown): ApiError {
  if (error instanceof HttpErrorResponse) {
    const body = (error.error && typeof error.error === 'object' ? error.error : {}) as Record<string, unknown>;
    const extras: Record<string, unknown> = {};
    for (const [key, value] of Object.entries(body)) {
      if (!KNOWN.has(key)) extras[key] = value;
    }

    if (error.status === 0) {
      return { status: 0, title: 'Cannot reach the server', detail: 'Check your connection and try again.', errors: {}, extras };
    }
    return {
      status: error.status,
      title: (body['title'] as string) ?? 'Something went wrong',
      detail: (body['detail'] as string) ?? fallbackMessage(error.status),
      code: body['code'] as string | undefined,
      errors: (body['errors'] as Record<string, string[]>) ?? {},
      extras
    };
  }
  return { status: -1, title: 'Something went wrong', detail: 'An unexpected error occurred. Please try again.', errors: {}, extras: {} };
}

function fallbackMessage(status: number): string {
  switch (status) {
    case 401: return 'Your session has expired. Please sign in again.';
    case 403: return 'You do not have permission to do that.';
    case 404: return 'That could not be found.';
    case 429: return 'Too many attempts. Please wait a minute and try again.';
    default: return 'An unexpected error occurred. Please try again.';
  }
}

/**
 * Puts the API's field messages under the matching form fields. Returns the messages that have no field
 * (so the screen can show them in a banner instead of losing them).
 */
export function applyFieldErrors(form: FormGroup, error: ApiError): string[] {
  const unmatched: string[] = [];
  for (const [field, messages] of Object.entries(error.errors)) {
    const control: AbstractControl | null = form.get(field);
    if (control) {
      control.setErrors({ ...(control.errors ?? {}), server: messages[0] });
      control.markAsTouched();
    } else {
      unmatched.push(...messages);
    }
  }
  return unmatched;
}
