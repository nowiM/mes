import { useEffect, useRef, useState } from 'react';
import { api, ApiError } from '../api/client';

interface SettingsDto {
  n: number;
  m: number;
  k: number;
  targetSpm: number;
}

type Field = keyof SettingsDto;
type Form = Record<Field, string>;

const FIELDS: { key: Field; label: string; help: string; min: number; max: number }[] = [
  { key: 'n', label: 'N', help: '가동 중 1초마다 늘어나는 생산수량', min: 1, max: 1000 },
  { key: 'm', label: 'M(분)', help: '한 번에 이어서 가동하는 시간', min: 1, max: 1440 },
  { key: 'k', label: 'K(분)', help: '가동 후 멈춰 있는 시간', min: 1, max: 1440 },
  { key: 'targetSpm', label: '목표 SPM', help: '분당 스트로크 목표값', min: 1, max: 60000 },
];

const LOAD_ERROR = '설정을 불러오지 못했습니다.';
const GENERIC_ERROR = '저장에 실패했습니다.';
const PLC_ERROR = 'PLC 쓰기에 실패했습니다. 저장되지 않았습니다.';

function toForm(s: SettingsDto): Form {
  return { n: String(s.n), m: String(s.m), k: String(s.k), targetSpm: String(s.targetSpm) };
}

export default function Settings() {
  const [form, setForm] = useState<Form>({ n: '', m: '', k: '', targetSpm: '' });
  const [loaded, setLoaded] = useState(false);
  const [errors, setErrors] = useState<Partial<Record<Field, string>>>({});
  const [pageError, setPageError] = useState<string | null>(null);
  const [success, setSuccess] = useState(false);
  const [saving, setSaving] = useState(false);
  const savingRef = useRef(false);

  useEffect(() => {
    let alive = true;
    (async () => {
      try {
        const s = await api<SettingsDto>('GET', '/api/settings');
        if (!alive) return;
        setForm(toForm(s));
        setLoaded(true);
      } catch {
        if (alive) setPageError(LOAD_ERROR);
      }
    })();
    return () => {
      alive = false;
    };
  }, []);

  function change(key: Field, value: string) {
    setSuccess(false);
    setForm((prev) => ({ ...prev, [key]: value }));
  }

  async function save() {
    if (savingRef.current || !loaded) return;
    setSuccess(false);
    setPageError(null);

    const found: Partial<Record<Field, string>> = {};
    const values = {} as SettingsDto;
    for (const f of FIELDS) {
      const text = form[f.key].trim();
      const v = Number(text);
      if (text === '') found[f.key] = `${f.label} 값을 입력하세요.`;
      else if (!Number.isInteger(v)) found[f.key] = `${f.label}은(는) 정수여야 합니다.`;
      else if (v < f.min || v > f.max) found[f.key] = `${f.label}은(는) ${f.min}~${f.max} 범위여야 합니다.`;
      else values[f.key] = v;
    }
    setErrors(found);
    if (Object.keys(found).length > 0) return;

    savingRef.current = true;
    setSaving(true);
    try {
      const saved = await api<SettingsDto>('PUT', '/api/settings', values);
      setForm(toForm(saved));
      setSuccess(true);
    } catch (e) {
      if (e instanceof ApiError && e.status === 503) {
        setPageError(PLC_ERROR);
      } else if (e instanceof ApiError && e.status === 400) {
        const body = e.body as { message?: unknown; errors?: unknown } | undefined;
        const list = Array.isArray(body?.errors) ? body.errors.filter((x): x is string => typeof x === 'string') : [];
        const parts = list.length > 0 ? list : typeof body?.message === 'string' && body.message ? [body.message] : [];
        setPageError(parts.length > 0 ? parts.join(' ') : GENERIC_ERROR);
      } else {
        setPageError(GENERIC_ERROR);
      }
    } finally {
      savingRef.current = false;
      setSaving(false);
    }
  }

  return (
    <div className="page">
      <h2>설비 설정</h2>
      <div className="settings-list">
        {FIELDS.map((f) => (
          <div key={f.key} className="setting">
            <label>
              {f.label}
              <input
                type="number"
                aria-describedby={`help-${f.key}`}
                aria-invalid={errors[f.key] !== undefined}
                value={form[f.key]}
                onChange={(e) => change(f.key, e.target.value)}
              />
            </label>
            <p id={`help-${f.key}`}>
              {f.help}, {f.min.toLocaleString('en-US')}~{f.max.toLocaleString('en-US')}
            </p>
            <span className="row-error" data-testid={`error-${f.key.toLowerCase()}`}>
              {errors[f.key] ?? ''}
            </span>
          </div>
        ))}
      </div>
      <div className="page-actions">
        <button type="button" className="primary" onClick={() => void save()} disabled={saving || !loaded}>
          저장
        </button>
      </div>
      {pageError && <p role="alert" className="notice notice-error">{pageError}</p>}
      {success && <p role="status" className="notice notice-ok">저장되었습니다.</p>}
    </div>
  );
}
