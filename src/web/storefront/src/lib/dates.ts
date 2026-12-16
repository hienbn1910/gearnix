// Times come from the API in UTC (CLAUDE.md invariant 9) and are shown in Vietnam time, whatever the browser's zone.
const dateTime = new Intl.DateTimeFormat('vi-VN', {
  dateStyle: 'short',
  timeStyle: 'medium',
  timeZone: 'Asia/Ho_Chi_Minh',
})

/** e.g. "14:05:09 3/12/2026". */
export function formatDateTime(iso: string): string {
  return dateTime.format(new Date(iso))
}
