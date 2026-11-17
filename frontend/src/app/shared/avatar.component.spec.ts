import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { PhotoService } from '../core/photo.service';
import { AvatarComponent } from './avatar.component';

describe('AvatarComponent', () => {
  const url = vi.fn();

  beforeEach(() => {
    url.mockReset();
    TestBed.configureTestingModule({ providers: [{ provide: PhotoService, useValue: { url } }] });
  });

  function render(inputs: Record<string, unknown>) {
    const fixture = TestBed.createComponent(AvatarComponent);
    for (const [key, value] of Object.entries(inputs)) fixture.componentRef.setInput(key, value);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows initials when the person has no picture', () => {
    const el = render({ name: 'Rahul Patil', employeeId: 4, photoVersion: null });
    expect(el.textContent?.trim()).toBe('RP');
    expect(el.querySelector('img')).toBeNull();
    expect(url).not.toHaveBeenCalled();
  });

  it('shows initials when only the name is given', () => {
    expect(render({ name: 'Priya Shah' }).textContent?.trim()).toBe('PS');
    expect(url).not.toHaveBeenCalled();
  });

  it('shows the picture when there is one', () => {
    url.mockReturnValue(of('blob:rahul'));
    const el = render({ name: 'Rahul Patil', employeeId: 4, photoVersion: 99 });
    expect(url).toHaveBeenCalledWith(4, 99);
    expect(el.querySelector('img')?.getAttribute('src')).toBe('blob:rahul');
  });

  it('falls back to initials when the picture cannot be loaded', () => {
    url.mockReturnValue(of(null));
    const el = render({ name: 'Rahul Patil', employeeId: 4, photoVersion: 99 });
    expect(el.querySelector('img')).toBeNull();
    expect(el.textContent?.trim()).toBe('RP');
  });
});
