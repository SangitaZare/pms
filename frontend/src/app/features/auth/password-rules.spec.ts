import { FormControl } from '@angular/forms';
import { describe, expect, it } from 'vitest';
import { passwordChecks, strongPassword } from './change-password.component';

describe('password rules (same as the API)', () => {
  it.each([
    ['', false, false, false],
    ['abc', false, false, false],
    ['abcdefgh', true, false, false],
    ['Abcdefgh', true, true, false],
    ['Abcdefg1', true, true, false],
    ['Abcdef1!', true, true, true],
    ['Abc1!', false, true, true]
  ])('%s -> length %s, letters %s, number+special %s', (value, length, letters, numberAndSpecial) => {
    expect(passwordChecks(value)).toEqual({ length, letters, numberAndSpecial });
  });

  it('only accepts a password that meets every rule', () => {
    expect(strongPassword(new FormControl('Admin@Final2026'))).toBeNull();
    expect(strongPassword(new FormControl('weakpass'))).not.toBeNull();
    expect(strongPassword(new FormControl('NoSpecial123'))).not.toBeNull();
    expect(strongPassword(new FormControl('no upper 1!'))).not.toBeNull();
  });
});
