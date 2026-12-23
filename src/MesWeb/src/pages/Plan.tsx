import { useEffect, useRef, useState } from 'react';
import { api, ApiError } from '../api/client';
import { MAX_ROWS, normalizedStart, validatePlan, type PlanRowInput } from '../lib/planValidation';

interface CodeItem {
  codeValue: number;
  name: string | null;
}

interface Row {
  start: string;
  end: string;
  productCode: number;
  targetQty: string;
}

const CONFIRM_TEXT = '진행 중인 생산이 처음부터 다시 시작됩니다';
const GENERIC_ERROR = '저장에 실패했습니다.';
const PLC_ERROR = 'PLC 쓰기에 실패했습니다. 저장되지 않았습니다.';

function toRows(items: PlanRowInput[]): Row[] {
  return items.map((r) => ({ start: r.start, end: r.end, productCode: r.productCode, targetQty: String(r.targetQty) }));
}

function toInputs(rows: Row[]): PlanRowInput[] {
  return rows.map((r) => ({
    start: r.start.trim(),
    end: r.end.trim(),
    productCode: r.productCode,
    targetQty: r.productCode === 0 ? 0 : r.targetQty.trim() === '' ? Number.NaN : Number(r.targetQty),
  }));
}

export default function Plan() {
  const [rows, setRows] = useState<Row[]>([]);
  const [products, setProducts] = useState<CodeItem[]>([]);
  const [rowErrors, setRowErrors] = useState<Record<number, string>>({});
  const [pageError, setPageError] = useState<string | null>(null);
  const [success, setSuccess] = useState(false);
  const [saving, setSaving] = useState(false);
  const [loaded, setLoaded] = useState(false);
  const savingRef = useRef(false);

  useEffect(() => {
    let alive = true;
    (async () => {
      try {
        const [codes, plan] = await Promise.all([
          api<CodeItem[]>('GET', '/api/codes?type=PRODUCT'),
          api<PlanRowInput[]>('GET', '/api/plan'),
        ]);
        if (!alive) return;
        setProducts(codes);
        setRows(toRows(plan));
        setLoaded(true);
      } catch {
        if (alive) setPageError('계획을 불러오지 못했습니다.');
      }
    })();
    return () => {
      alive = false;
    };
  }, []);

  function update(i: number, patch: Partial<Row>) {
    setSuccess(false);
    setRows((prev) => prev.map((r, k) => (k === i ? { ...r, ...patch } : r)));
  }

  function addRow() {
    setSuccess(false);
    setRows((prev) => (prev.length >= MAX_ROWS ? prev : [...prev, { start: '', end: '', productCode: 0, targetQty: '0' }]));
  }

  function removeRow(i: number) {
    setSuccess(false);
    setRowErrors({});
    setRows((prev) => prev.filter((_, k) => k !== i));
  }

  async function save() {
    if (!loaded || savingRef.current) return;
    setSuccess(false);
    setPageError(null);
    setRowErrors({});

    const inputs = toInputs(rows);
    const errors = validatePlan(inputs, products.map((p) => p.codeValue));
    if (errors.length > 0) {
      const map: Record<number, string> = {};
      const page: string[] = [];
      for (const e of errors) {
        if (e.rowIndex < 0) page.push(e.message);
        else map[e.rowIndex] = map[e.rowIndex] ? `${map[e.rowIndex]}; ${e.message}` : e.message;
      }
      setRowErrors(map);
      setPageError(page.length > 0 ? page.join(' ') : null);
      return;
    }
    if (!window.confirm(CONFIRM_TEXT)) return;

    savingRef.current = true;
    setSaving(true);
    try {
      const saved = await api<PlanRowInput[]>('PUT', '/api/plan', inputs);
      setRows(toRows(saved));
      setSuccess(true);
    } catch (e) {
      handleFailure(e, inputs);
    } finally {
      savingRef.current = false;
      setSaving(false);
    }
  }

  function handleFailure(e: unknown, submitted: PlanRowInput[]) {
    if (e instanceof ApiError && e.status === 503) {
      setPageError(PLC_ERROR);
      return;
    }
    if (e instanceof ApiError && e.status === 400) {
      const body = e.body as { message?: unknown; errors?: { rowNo: number; message: string }[] } | undefined;
      if (Array.isArray(body?.errors) && body.errors.length > 0) {
        // Server row numbers are 1-based in order sorted by normalized start (stable).
        const order = submitted
          .map((r, i) => ({ i, s: normalizedStart(r.start) ?? Infinity }))
          .sort((a, b) => a.s - b.s || a.i - b.i)
          .map((x) => x.i);
        const map: Record<number, string> = {};
        const page: string[] = [];
        for (const err of body.errors) {
          const idx = err.rowNo >= 1 ? order[err.rowNo - 1] : undefined;
          if (idx === undefined) page.push(err.message);
          else map[idx] = map[idx] ? `${map[idx]}; ${err.message}` : err.message;
        }
        setRowErrors(map);
        setPageError(page.length > 0 ? page.join(' ') : null);
        return;
      }
      if (typeof body?.message === 'string' && body.message) {
        setPageError(body.message);
        return;
      }
    }
    setPageError(GENERIC_ERROR);
  }

  return (
    <div className="page">
      <h2>생산 계획</h2>
      <div className="table-wrap">
      <table role="table" className="plan-table">
        <thead role="rowgroup">
          <tr role="row">
            <th role="columnheader">행</th>
            <th role="columnheader">시작</th>
            <th role="columnheader">종료</th>
            <th role="columnheader">제품</th>
            <th role="columnheader">목표수량</th>
            <th role="columnheader">삭제</th>
            <th role="columnheader">오류</th>
          </tr>
        </thead>
        <tbody role="rowgroup">
          {rows.map((r, i) => {
            const n = i + 1;
            return (
              <tr role="row" key={i}>
                <td role="cell" data-label="행">{n}</td>
                <td role="cell" data-label="시작">
                  <input aria-label={`시작 ${n}`} type="text" value={r.start} onChange={(e) => update(i, { start: e.target.value })} />
                </td>
                <td role="cell" data-label="종료">
                  <input aria-label={`종료 ${n}`} type="text" value={r.end} onChange={(e) => update(i, { end: e.target.value })} />
                </td>
                <td role="cell" data-label="제품">
                  <select
                    aria-label={`제품 ${n}`}
                    value={String(r.productCode)}
                    onChange={(e) => {
                      const code = Number(e.target.value);
                      update(i, { productCode: code, ...(code === 0 ? { targetQty: '0' } : {}) });
                    }}
                  >
                    <option value="0">비생산</option>
                    {r.productCode !== 0 && !products.some((p) => p.codeValue === r.productCode) && (
                      <option value={String(r.productCode)}>{`미등록(${r.productCode})`}</option>
                    )}
                    {products.map((p) => (
                      <option key={p.codeValue} value={String(p.codeValue)}>
                        {p.name ?? `미등록(${p.codeValue})`}
                      </option>
                    ))}
                  </select>
                </td>
                <td role="cell" data-label="목표수량">
                  <input
                    aria-label={`목표수량 ${n}`}
                    type="number"
                    value={r.targetQty}
                    disabled={r.productCode === 0}
                    onChange={(e) => update(i, { targetQty: e.target.value })}
                  />
                </td>
                <td role="cell" data-label="삭제">
                  <button type="button" className="danger" aria-label={`행 ${n} 삭제`} onClick={() => removeRow(i)}>
                    행 삭제
                  </button>
                </td>
                <td role="cell" data-label="오류" className="row-error" data-testid={`row-error-${n}`}>{rowErrors[i] ?? ''}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
      </div>
      <div className="page-actions">
      <button type="button" onClick={addRow} disabled={!loaded || rows.length >= MAX_ROWS}>
        행 추가
      </button>
      <button type="button" className="primary" onClick={() => void save()} disabled={!loaded || saving}>
        저장
      </button>
      </div>
      {pageError && <p role="alert" className="notice notice-error">{pageError}</p>}
      {success && <p role="status" className="notice notice-ok">저장되었습니다.</p>}
    </div>
  );
}
