/** An instant from the host, in the browser's locale and time zone. */
export function formatInstant(instant: string): string {
  return new Date(instant).toLocaleString();
}

/** A window between two instants, in the browser's locale and time zone. */
export function formatWindow(start: string, end: string): string {
  return `${formatInstant(start)} – ${formatInstant(end)}`;
}
