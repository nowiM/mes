export interface PlanRowInput {
  start: string;
  end: string;
  productCode: number;
  targetQty: number;
}

export interface PlanValidationError {
  /** Index in the input array; -1 means the whole plan. */
  rowIndex: number;
  message: string;
}

export const MAX_ROWS = 12;
export const MAX_TARGET = 30000;

function parseMinutes(s: string): number | null {
  const m = /^(\d{2}):(\d{2})$/.exec(s);
  if (!m) return null;
  const h = Number(m[1]);
  const min = Number(m[2]);
  if (h > 24 || min > 59 || (h === 24 && min !== 0)) return null;
  return h * 60 + min;
}

/** Start: 00:00~23:59, or 24:00 which is normalized to 0 [RF-1]. */
export function normalizedStart(s: string): number | null {
  const m = parseMinutes(s);
  if (m === null) return null;
  return m === 1440 ? 0 : m;
}

function parseEnd(s: string): number | null {
  const m = parseMinutes(s);
  return m !== null && m >= 1 && m <= 1440 ? m : null;
}

/** Mirrors the server PlanValidator. */
export function validatePlan(rows: PlanRowInput[], knownProductCodes: number[]): PlanValidationError[] {
  const errors: PlanValidationError[] = [];
  if (rows.length > MAX_ROWS) {
    errors.push({ rowIndex: -1, message: `계획은 최대 ${MAX_ROWS}행까지 입력할 수 있습니다` });
  }

  const sorted = rows
    .map((r, i) => ({ r, i, start: normalizedStart(r.start), end: parseEnd(r.end) }))
    .sort((a, b) => (a.start ?? Infinity) - (b.start ?? Infinity) || a.i - b.i);

  let maxEnd = -1;
  for (const { r, i, start, end } of sorted) {
    if (start === null) errors.push({ rowIndex: i, message: '시작 시각은 HH:mm 형식(00:00~24:00)이어야 합니다' });
    if (end === null) errors.push({ rowIndex: i, message: '종료 시각은 HH:mm 형식(00:01~24:00)이어야 합니다' });
    if (start !== null && end !== null) {
      if (start >= end) {
        errors.push({ rowIndex: i, message: '시작 시각은 종료 시각보다 빨라야 합니다' });
      } else {
        if (start < maxEnd) errors.push({ rowIndex: i, message: '다른 행과 시간이 겹칩니다' });
        maxEnd = Math.max(maxEnd, end);
      }
    }

    if (r.productCode !== 0) {
      if (!knownProductCodes.includes(r.productCode)) {
        errors.push({ rowIndex: i, message: '등록되지 않은 제품 코드입니다' });
      }
      if (!Number.isInteger(r.targetQty) || r.targetQty < 1 || r.targetQty > MAX_TARGET) {
        errors.push({ rowIndex: i, message: `목표수량은 1~${MAX_TARGET} 범위여야 합니다` });
      }
    }
  }
  return errors;
}
