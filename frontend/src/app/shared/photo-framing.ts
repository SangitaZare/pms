/** The framing window is a square this many pixels wide; the picture is moved and zoomed behind it. */
export const FRAME = 280;
export const MIN_ZOOM = 1;
export const MAX_ZOOM = 4;
/** The saved picture is this many pixels wide and tall. */
export const OUTPUT = 512;

export interface Framing {
  zoom: number;
  /** Where the picture's top-left corner sits inside the window, in window pixels (zero or negative). */
  x: number;
  y: number;
}

/** Scale at zoom 1: the shorter side exactly fills the window, so there is never empty space. */
export const baseScale = (width: number, height: number): number => FRAME / Math.min(width, height);

const clamp = (value: number, min: number, max: number): number => Math.min(max, Math.max(min, value));

/** Keeps the picture covering the whole window and the zoom inside its limits. */
export function normalise(width: number, height: number, framing: Framing): Framing {
  const zoom = clamp(framing.zoom, MIN_ZOOM, MAX_ZOOM);
  const scale = baseScale(width, height) * zoom;
  return {
    zoom,
    x: clamp(framing.x, FRAME - width * scale, 0),
    y: clamp(framing.y, FRAME - height * scale, 0)
  };
}

/** Starts with the middle of the picture in the window. */
export const initialFraming = (width: number, height: number): Framing => {
  const scale = baseScale(width, height);
  return normalise(width, height, { zoom: 1, x: (FRAME - width * scale) / 2, y: (FRAME - height * scale) / 2 });
};

/** Changes the zoom but keeps whatever is in the middle of the window in the middle. */
export function zoomTo(width: number, height: number, current: Framing, zoom: number): Framing {
  const oldScale = baseScale(width, height) * current.zoom;
  const newZoom = clamp(zoom, MIN_ZOOM, MAX_ZOOM);
  const newScale = baseScale(width, height) * newZoom;
  const centreX = (FRAME / 2 - current.x) / oldScale;
  const centreY = (FRAME / 2 - current.y) / oldScale;
  return normalise(width, height, { zoom: newZoom, x: FRAME / 2 - centreX * newScale, y: FRAME / 2 - centreY * newScale });
}

/** The part of the original picture that is inside the window, in the picture's own pixels. */
export function sourceRect(width: number, height: number, framing: Framing): { sx: number; sy: number; size: number } {
  const scale = baseScale(width, height) * framing.zoom;
  return { sx: -framing.x / scale, sy: -framing.y / scale, size: FRAME / scale };
}
