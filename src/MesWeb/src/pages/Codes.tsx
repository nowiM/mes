import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api/client';

interface CodeItem {
  codeType: 'EQUIPMENT' | 'PRODUCT';
  codeValue: number;
  name: string | null;
  partNo: string | null;
}

const TYPE_LABEL: Record<string, string> = { EQUIPMENT: '설비', PRODUCT: '제품' };
const GENERIC_ERROR = '처리에 실패했습니다.';

function errorMessage(e: unknown): string {
  if (e instanceof ApiError && (e.status === 400 || e.status === 409)) {
    const message = (e.body as { message?: unknown } | undefined)?.message;
    if (typeof message === 'string' && message) return message;
  }
  return GENERIC_ERROR;
}

export default function Codes() {
  const [items, setItems] = useState<CodeItem[]>([]);
  const [error, setError] = useState<string | null>(null);

  const [codeType, setCodeType] = useState<'EQUIPMENT' | 'PRODUCT'>('EQUIPMENT');
  const [codeValue, setCodeValue] = useState('');
  const [name, setName] = useState('');
  const [partNo, setPartNo] = useState('');

  const [editing, setEditing] = useState<CodeItem | null>(null);
  const [editName, setEditName] = useState('');
  const [editPartNo, setEditPartNo] = useState('');

  const load = useCallback(async () => {
    try {
      setItems(await api<CodeItem[]>('GET', '/api/codes'));
    } catch (e) {
      setError(errorMessage(e));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  async function create(e: FormEvent) {
    e.preventDefault();
    setError(null);
    if (!/^-?\d+$/.test(codeValue.trim())) {
      setError('코드값은 정수로 입력하세요.');
      return;
    }
    try {
      await api('POST', '/api/codes', {
        codeType,
        codeValue: Number(codeValue),
        name: name === '' ? null : name,
        partNo: codeType === 'PRODUCT' && partNo !== '' ? partNo : null,
      });
    } catch (err) {
      setError(errorMessage(err));
      return;
    }
    setCodeValue('');
    setName('');
    setPartNo('');
    await load();
  }

  function startEdit(item: CodeItem) {
    setError(null);
    setEditing(item);
    setEditName(item.name ?? '');
    setEditPartNo(item.partNo ?? '');
  }

  async function save(e: FormEvent) {
    e.preventDefault();
    if (!editing) return;
    setError(null);
    try {
      await api('PUT', `/api/codes/${editing.codeType}/${editing.codeValue}`, {
        name: editName === '' ? null : editName,
        partNo: editing.codeType === 'PRODUCT' && editPartNo !== '' ? editPartNo : null,
      });
    } catch (err) {
      setError(errorMessage(err));
      return;
    }
    setEditing(null);
    await load();
  }

  async function remove(item: CodeItem) {
    if (!window.confirm('삭제하시겠습니까?')) return;
    setError(null);
    try {
      await api('DELETE', `/api/codes/${item.codeType}/${item.codeValue}`);
    } catch (err) {
      setError(errorMessage(err));
      return;
    }
    if (editing?.codeType === item.codeType && editing.codeValue === item.codeValue) setEditing(null);
    await load();
  }

  return (
    <section className="page">
      <h2>코드 관리</h2>
      {error && <p role="alert" className="notice notice-error">{error}</p>}

      <form className="form-row" onSubmit={create}>
        <label>
          종류
          <select value={codeType} onChange={(e) => setCodeType(e.target.value as 'EQUIPMENT' | 'PRODUCT')}>
            <option value="EQUIPMENT">EQUIPMENT</option>
            <option value="PRODUCT">PRODUCT</option>
          </select>
        </label>
        <label>
          코드값
          <input type="number" value={codeValue} onChange={(e) => setCodeValue(e.target.value)} />
        </label>
        <label>
          이름
          <input value={name} onChange={(e) => setName(e.target.value)} />
        </label>
        <label>
          품번
          <input value={partNo} disabled={codeType === 'EQUIPMENT'} onChange={(e) => setPartNo(e.target.value)} />
        </label>
        <button type="submit" className="primary">등록</button>
      </form>

      {editing && (
        <form className="form-row form-edit" onSubmit={save}>
          <label>
            수정 종류
            <input value={editing.codeType} disabled readOnly />
          </label>
          <label>
            수정 코드값
            <input value={editing.codeValue} disabled readOnly />
          </label>
          <label>
            수정 이름
            <input value={editName} onChange={(e) => setEditName(e.target.value)} />
          </label>
          <label>
            수정 품번
            <input
              value={editPartNo}
              disabled={editing.codeType === 'EQUIPMENT'}
              onChange={(e) => setEditPartNo(e.target.value)}
            />
          </label>
          <button type="submit" className="primary">저장</button>
          <button type="button" onClick={() => setEditing(null)}>
            취소
          </button>
        </form>
      )}

      <div className="table-wrap">
      <table role="table" className="code-table">
        <thead role="rowgroup">
          <tr role="row">
            <th role="columnheader">종류</th>
            <th role="columnheader" className="num">코드값</th>
            <th role="columnheader">이름</th>
            <th role="columnheader">품번</th>
            <th role="columnheader">관리</th>
          </tr>
        </thead>
        <tbody role="rowgroup">
          {items.map((item) => (
            <tr role="row" key={`${item.codeType}-${item.codeValue}`}>
              <td role="cell" data-label="종류">{TYPE_LABEL[item.codeType] ?? item.codeType}</td>
              <td role="cell" data-label="코드값" className="num">{item.codeValue}</td>
              <td role="cell" data-label="이름">{item.name || `미등록(${item.codeValue})`}</td>
              <td role="cell" data-label="품번">{item.partNo ?? '-'}</td>
              <td role="cell" data-label="관리" className="actions">
                <button type="button" aria-label={`수정 ${item.codeType} ${item.codeValue}`} onClick={() => startEdit(item)}>
                  수정
                </button>
                <button type="button" className="danger" aria-label={`삭제 ${item.codeType} ${item.codeValue}`} onClick={() => void remove(item)}>
                  삭제
                </button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      </div>
    </section>
  );
}
