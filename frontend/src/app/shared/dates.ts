/** Everything is stored in UTC and shown in IST (Asia/Kolkata). India has no daylight saving, so +05:30 is exact. */
export const IST = 'Asia/Kolkata';

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];

const pad = (n: number) => String(n).padStart(2, '0');

/** "YYYY-MM-DD" from a calendar date the user picked (local parts, never toISOString, which would shift the day). */
export function toIsoDate(date: Date): string {
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** A "YYYY-MM-DD" string as a local date at midnight. */
export function fromIsoDate(iso: string): Date {
  const [y, m, d] = iso.split('-').map(Number);
  return new Date(y, m - 1, d);
}

/** Today's date in IST as "YYYY-MM-DD", whatever time zone the browser is in. */
export function todayIst(now: Date = new Date()): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: IST, year: 'numeric', month: '2-digit', day: '2-digit' }).format(now);
}

/** "03 Nov 2026" from "2026-11-03". */
export function formatDate(iso: string | null | undefined): string {
  if (!iso) return '';
  const [y, m, d] = iso.split('-').map(Number);
  return `${pad(d)} ${MONTHS[m - 1]} ${y}`;
}

/** "3 Nov" from "2026-11-03". */
export function formatDayMonth(iso: string | null | undefined): string {
  if (!iso) return '';
  const [, m, d] = iso.split('-').map(Number);
  return `${d} ${MONTHS[m - 1]}`;
}

/** "Mon, 3 Nov" from "2026-11-03". */
export function formatWeekdayDate(iso: string | null | undefined): string {
  if (!iso) return '';
  const date = fromIsoDate(iso);
  return `${WEEKDAYS[date.getDay()]}, ${date.getDate()} ${MONTHS[date.getMonth()]}`;
}

/** "10–11 Nov", "10 Nov" or "30 Nov – 2 Dec". */
export function formatRange(from: string, to: string): string {
  if (from === to) return formatDayMonth(from);
  const [, fm, fd] = from.split('-').map(Number);
  const [, tm, td] = to.split('-').map(Number);
  return fm === tm ? `${fd}–${td} ${MONTHS[tm - 1]}` : `${formatDayMonth(from)} – ${formatDayMonth(to)}`;
}

/** "9:30 AM" in IST from a UTC instant. */
export function formatTime(utc: string | null | undefined): string {
  if (!utc) return '';
  return new Intl.DateTimeFormat('en-US', { timeZone: IST, hour: 'numeric', minute: '2-digit', hour12: true }).format(new Date(utc));
}

/** The IST calendar date of a UTC instant, as "YYYY-MM-DD". */
export function istDateOf(utc: string): string {
  return todayIst(new Date(utc));
}

/** Minutes as "8h 03m", "45m" or "0m". */
export function formatDuration(minutes: number | null | undefined): string {
  if (minutes === null || minutes === undefined) return '—';
  const m = Math.max(0, Math.round(minutes));
  return m >= 60 ? `${Math.floor(m / 60)}h ${pad(m % 60)}m` : `${m}m`;
}

/** Seconds as "04:32:18". */
export function formatClock(totalSeconds: number): string {
  const s = Math.max(0, Math.floor(totalSeconds));
  return `${pad(Math.floor(s / 3600))}:${pad(Math.floor((s % 3600) / 60))}:${pad(s % 60)}`;
}

/** Time ago for the notification list: "10 minutes ago", "2 hours ago", or a date. */
export function timeAgo(utc: string, now: Date = new Date()): string {
  const minutes = Math.floor((now.getTime() - new Date(utc).getTime()) / 60000);
  if (minutes < 1) return 'just now';
  if (minutes < 60) return `${minutes} minute${minutes === 1 ? '' : 's'} ago`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours} hour${hours === 1 ? '' : 's'} ago`;
  return formatDayMonth(istDateOf(utc));
}

/** The UTC instant for a wall-clock time on an IST date, as an ISO string with the +05:30 offset. */
export function istInstant(isoDate: string, time: string): string {
  return `${isoDate}T${time.length === 5 ? time + ':00' : time}+05:30`;
}

/** "HH:mm" in IST from a UTC instant, for time inputs. */
export function istTimeInput(utc: string): string {
  return new Intl.DateTimeFormat('en-GB', { timeZone: IST, hour: '2-digit', minute: '2-digit', hour12: false }).format(new Date(utc));
}

/** "YYYY-MM" of an IST date. */
export const monthOf = (iso: string) => iso.slice(0, 7);

export function monthLabel(month: string): string {
  const [y, m] = month.split('-').map(Number);
  const names = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
  return `${names[m - 1]} ${y}`;
}

export function shiftMonth(month: string, by: number): string {
  const [y, m] = month.split('-').map(Number);
  const date = new Date(y, m - 1 + by, 1);
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}`;
}

/**
 * Reads a duration a person typed into minutes: "8h 30m", "8h", "8:30", "45 min", "45", "1.5h". Returns null if it
 * cannot be understood, so the form can say so.
 */
export function parseDuration(text: string | null | undefined): number | null {
  const value = (text ?? '').trim().toLowerCase();
  if (!value) return null;

  let match = /^(\d{1,2}):(\d{2})$/.exec(value);                       // 8:30
  if (match) return Number(match[1]) * 60 + Number(match[2]);

  match = /^(\d+(?:\.\d+)?)\s*h(?:ours?|rs?)?(?:\s*(\d+)\s*m(?:in(?:utes?)?)?)?$/.exec(value);   // 8h, 8h 30m, 1.5h
  if (match) return Math.round(Number(match[1]) * 60 + Number(match[2] ?? 0));

  match = /^(\d+)\s*(?:m|min|mins|minutes?)?$/.exec(value);              // 45, 45m, 45 min
  return match ? Number(match[1]) : null;
}
