import { describe, expect, it } from 'vitest';
import { FRAME, MAX_ZOOM, MIN_ZOOM, baseScale, initialFraming, normalise, sourceRect, zoomTo } from './photo-framing';

describe('photo framing', () => {
  it('fills the window with the shorter side and centres a wide picture', () => {
    // 2000 x 1000: the height fills the window (scale 0.28), the width spills over and is centred.
    const f = initialFraming(2000, 1000);
    expect(baseScale(2000, 1000)).toBeCloseTo(0.28);
    expect(f.zoom).toBe(1);
    expect(f.y).toBeCloseTo(0);
    expect(f.x).toBeCloseTo((FRAME - 2000 * 0.28) / 2);
  });

  it('centres a tall picture the other way', () => {
    const f = initialFraming(1000, 3000);
    expect(f.x).toBeCloseTo(0);
    expect(f.y).toBeCloseTo((FRAME - 3000 * 0.28) / 2);
  });

  it('never lets the picture leave empty space in the window', () => {
    const w = 1000, h = 1000;
    const tooFarRight = normalise(w, h, { zoom: 2, x: 500, y: 500 });
    expect(tooFarRight.x).toBe(0);
    expect(tooFarRight.y).toBe(0);

    const tooFarLeft = normalise(w, h, { zoom: 2, x: -9999, y: -9999 });
    expect(tooFarLeft.x).toBeCloseTo(FRAME - w * 0.28 * 2); // the far edge sits on the window's edge
    expect(tooFarLeft.y).toBeCloseTo(FRAME - h * 0.28 * 2);
  });

  it('keeps the zoom between its limits', () => {
    expect(normalise(500, 500, { zoom: 0.2, x: 0, y: 0 }).zoom).toBe(MIN_ZOOM);
    expect(normalise(500, 500, { zoom: 99, x: 0, y: 0 }).zoom).toBe(MAX_ZOOM);
  });

  it('cannot be moved at all when not zoomed in on a square picture', () => {
    const f = normalise(800, 800, { zoom: 1, x: 40, y: -40 });
    expect(f.x).toBeCloseTo(0);
    expect(f.y).toBeCloseTo(0);
  });

  it('keeps the middle of the window on the same spot when zooming', () => {
    const w = 1600, h = 1200;
    const start = initialFraming(w, h);
    const before = sourceRect(w, h, start);
    const centreBefore = { x: before.sx + before.size / 2, y: before.sy + before.size / 2 };

    const zoomed = zoomTo(w, h, start, 2.5);
    const after = sourceRect(w, h, zoomed);
    expect(after.sx + after.size / 2).toBeCloseTo(centreBefore.x);
    expect(after.sy + after.size / 2).toBeCloseTo(centreBefore.y);
    expect(after.size).toBeLessThan(before.size); // zooming in shows a smaller part of the picture
  });

  it('crops the exact visible square from the original picture', () => {
    // At zoom 1 a 1200 x 800 picture shows its middle 800 x 800.
    const r = sourceRect(1200, 800, initialFraming(1200, 800));
    expect(r.size).toBeCloseTo(800);
    expect(r.sx).toBeCloseTo(200);
    expect(r.sy).toBeCloseTo(0);
  });

  it('stays inside the original picture at every zoom and position', () => {
    const w = 3000, h = 2000;
    for (const zoom of [1, 1.7, 3, 4]) {
      for (const [x, y] of [[0, 0], [-5000, -5000], [5000, 5000], [-100, 300]]) {
        const r = sourceRect(w, h, normalise(w, h, { zoom, x, y }));
        expect(r.sx).toBeGreaterThanOrEqual(-1e-6);
        expect(r.sy).toBeGreaterThanOrEqual(-1e-6);
        expect(r.sx + r.size).toBeLessThanOrEqual(w + 1e-6);
        expect(r.sy + r.size).toBeLessThanOrEqual(h + 1e-6);
      }
    }
  });
});
