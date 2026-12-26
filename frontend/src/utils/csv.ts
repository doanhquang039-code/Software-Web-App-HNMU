export type CsvValue = string | number | boolean | null | undefined;

export function escapeCsvCell(value: CsvValue): string {
  if (value === null || value === undefined) return '""';
  const raw = String(value);
  if (raw.length === 0) return '""';
  const safe = ['=', '+', '-', '@', '\t', '\r'].includes(raw[0])
    ? `'${raw}`
    : raw;
  return `"${safe.replace(/"/g, '""')}"`;
}

export function downloadCsv(filename: string, headers: string[], rows: CsvValue[][]): void {
  const headerLine = headers.map(escapeCsvCell).join(',');
  const bodyLines = rows.map(row => row.map(escapeCsvCell).join(','));
  const content = `\uFEFF${headerLine}\n${bodyLines.join('\n')}`;
  const blob = new Blob([content], { type: 'text/csv;charset=utf-8;' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  link.click();
  URL.revokeObjectURL(url);
}

