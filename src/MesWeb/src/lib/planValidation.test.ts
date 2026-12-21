import { describe, expect, it } from 'vitest';
import { validatePlan, type PlanRowInput } from './planValidation';

const known = [1, 2, 3, 4];
const row = (start: string, end: string, productCode = 1, targetQty = 100): PlanRowInput => ({ start, end, productCode, targetQty });
const idx = (rows: PlanRowInput[]) => validatePlan(rows, known).map((e) => e.rowIndex);

describe('validatePlan', () => {
  it('Valid_plan_has_no_errors', () => {
    expect(validatePlan([row('09:00', '12:00'), row('12:00', '13:00', 0, 0)], known)).toEqual([]);
  });
  it('Empty_plan_is_valid', () => expect(validatePlan([], known)).toEqual([]));
  it('Overlap_flags_the_later_row', () => expect(idx([row('09:00', '12:00'), row('11:00', '13:00')])).toEqual([1]));
  it('Overlap_uses_sorted_order_and_reports_input_index', () => expect(idx([row('11:00', '13:00'), row('09:00', '12:00')])).toEqual([0]));
  it('Touching_is_allowed', () => expect(idx([row('09:00', '12:00'), row('12:00', '13:00')])).toEqual([]));
  it('Start_not_before_end_is_error', () => {
    expect(idx([row('10:00', '10:00')])).toEqual([0]);
    expect(idx([row('11:00', '10:00')])).toEqual([0]);
  });
  it('Product_code_zero_allowed_and_target_ignored', () => expect(idx([row('09:00', '10:00', 0, 0), row('10:00', '11:00', 0, 99999)])).toEqual([]));
  it('Unknown_product_code_is_error', () => expect(idx([row('09:00', '10:00', 9)])).toEqual([0]));
  it('Target_bounds', () => {
    expect(idx([row('09:00', '10:00', 1, 30000)])).toEqual([]);
    expect(idx([row('09:00', '10:00', 1, 1)])).toEqual([]);
    expect(idx([row('09:00', '10:00', 1, 30001)])).toEqual([0]);
    expect(idx([row('09:00', '10:00', 1, 0)])).toEqual([0]);
    expect(idx([row('09:00', '10:00', 1, Number.NaN)])).toEqual([0]);
  });
  it('Thirteen_rows_is_whole_plan_error', () => {
    const rows = Array.from({ length: 13 }, (_, i) => row(`${String(i).padStart(2, '0')}:00`, `${String(i).padStart(2, '0')}:30`));
    expect(idx(rows)).toEqual([-1]);
  });
  it('Twelve_rows_ok', () => {
    const rows = Array.from({ length: 12 }, (_, i) => row(`${String(i).padStart(2, '0')}:00`, `${String(i).padStart(2, '0')}:30`));
    expect(idx(rows)).toEqual([]);
  });
  it('Start_2400_is_treated_as_0000 [RF-1]', () => {
    expect(idx([row('24:00', '09:00', 4, 20000), row('09:00', '24:00')])).toEqual([]);
    expect(idx([row('00:00', '01:00'), row('24:00', '24:00')])).toEqual([1]);
    expect(idx([row('00:30', '01:00'), row('24:00', '09:00')])).toEqual([0]);
  });
  it('End_2400_ok_but_end_0000_rejected', () => {
    expect(idx([row('23:00', '24:00')])).toEqual([]);
    expect(idx([row('00:00', '00:00')])).toEqual([0]);
  });
  it('Bad_time_format_is_error', () => {
    for (const bad of ['9:00', '25:00', '24:30', '12:60', 'ab:cd', '', '1200']) {
      expect(idx([row(bad, '23:00')])).toEqual([0]);
      expect(idx([row('00:00', bad)])).toEqual([0]);
    }
  });
});
