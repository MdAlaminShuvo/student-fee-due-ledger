const DHAKA_TIMEZONE = 'Asia/Dhaka';

/**
 * Formats an ISO timestamp strictly in Bangladesh Standard Time (Asia/Dhaka, UTC+6),
 * regardless of the cashier's local computer timezone.
 */
export function formatDhakaDateTime(isoString: string | null | undefined): string {
  if (!isoString) return '—';
  const date = new Date(isoString);
  if (Number.isNaN(date.getTime())) return 'Invalid Date';

  return new Intl.DateTimeFormat('en-GB', {
    timeZone: DHAKA_TIMEZONE,
    year: 'numeric',
    month: 'short',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hour12: true,
  }).format(date);
}

/**
 * Returns today's YYYY-MM-DD calendar date in Asia/Dhaka.
 */
export function getTodayDhakaDate(): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: DHAKA_TIMEZONE,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).formatToParts(new Date());

  const year = parts.find((p) => p.type === 'year')?.value ?? '2026';
  const month = parts.find((p) => p.type === 'month')?.value ?? '01';
  const day = parts.find((p) => p.type === 'day')?.value ?? '01';
  return `${year}-${month}-${day}`;
}

/**
 * Returns current YYYY-MM-DDTHH:mm string in Asia/Dhaka for datetime-local max bound.
 */
export function getNowDhakaLocalInput(): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: DHAKA_TIMEZONE,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  }).formatToParts(new Date());

  const get = (t: string) => parts.find((p) => p.type === t)?.value ?? '00';
  const hour = get('hour') === '24' ? '00' : get('hour');
  return `${get('year')}-${get('month')}-${get('day')}T${hour}:${get('minute')}`;
}

/**
 * Converts a datetime-local value (e.g. "2026-12-07T14:30") typed by the cashier
 * as Bangladesh Time into an explicit +06:00 ISO-8601 timestamp.
 */
export function dhakaInputToIsoWithOffset(localDateTime: string): string | undefined {
  if (!localDateTime.trim()) return undefined;
  return `${localDateTime}:00+06:00`;
}

export function formatBdt(amount: number): string {
  return `৳ ${amount.toLocaleString('en-US')}`;
}
