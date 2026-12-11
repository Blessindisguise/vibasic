import { useEffect, useState, type FormEvent } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { AlertBanner, Button, EmptyState, Icon, TextField } from '../../../design';
import { fmt, fmtDate } from '../../../app/format';
import { parseNumber } from '../../../app/text';
import { useToast } from '../../../app/toast';
import { Code, Fact, Facts, Loading } from '../../../app/ui';
import { FieldGrid } from '../../../app/Modal';
import { fieldErrors, formError } from '../../../app/catalog';
import { useReceipt, useSaveReceipt, type ReceiptView } from '../../../app/receiving';
import { usePurchaseOrder, type PurchaseLine, type PurchaseOrderRow } from '../../../app/purchasing';

/** One product of the purchase order on the form: what arrived, what failed the check, and why it differs from the order. */
interface LineState { productId: number; received: string; failed: string; note: string; defect: string }

/** The order's products, filled from a saved receipt when editing (received 0 for a product it did not take in). */
function linesFrom(order: PurchaseOrderRow, view?: ReceiptView): LineState[] {
  return order.lines.map(l => {
    const check = view?.orderLines.find(c => c.productId === l.productId);
    // Before approval the failed lot still has the status it was made with.
    const failedLot = view?.lots.find(x => x.productId === l.productId && x.status === 'quarantined');
    return {
      productId: l.productId, received: check ? String(check.received) : '', failed: check ? String(check.failed) : '0',
      note: check?.note ?? '', defect: failedLot?.note ?? '',
    };
  });
}

/**
 * UC_04 Lập phiếu nhập kho from a purchase order (and editing after "Từ chối", UC_05 5.1). Supplier and products come from the
 * order; staff count what arrived, set apart what fails the check, and explain any difference from what was ordered.
 * Touch-sized for tablets.
 */
export function ReceiptForm({ id, basePath }: { id?: number; basePath: string }) {
  const editing = id != null;
  const [params] = useSearchParams();
  const existing = useReceipt(id ?? 0);
  const orderId = editing ? existing.data?.header.purchaseOrderId ?? 0 : Number(params.get('don')) || 0;
  const order = usePurchaseOrder(orderId);
  const save = useSaveReceipt();
  const toast = useToast();
  const nav = useNavigate();
  const [note, setNote] = useState('');
  const [deliveryNo, setDeliveryNo] = useState('');
  const [lines, setLines] = useState<LineState[]>([]);
  const [loaded, setLoaded] = useState(false);

  useEffect(() => {
    if (loaded || !order.data || (editing && !existing.data)) return;
    setLines(linesFrom(order.data, existing.data));
    setNote(existing.data?.note ?? '');
    setDeliveryNo(existing.data?.header.deliveryNoteNo ?? '');
    setLoaded(true);
  }, [loaded, editing, order.data, existing.data]);

  const back = editing ? `${basePath}/${id}` : `${basePath}?tab=don`;
  const backButton = (
    <div className="vb-row">
      <Button type="button" variant="ghost" size="lg" icon="chevron-left" onClick={() => nav(back)}>
        {editing ? `Phiếu ${existing.data?.header.code ?? ''}` : 'Đơn mua chờ giao'}
      </Button>
    </div>
  );

  if (!editing && !orderId) {
    return (
      <div className="vb-stack">
        {backButton}
        <div className="vb-panel">
          <EmptyState size="lg" icon="truck" title="Chọn đơn mua hàng" description="Phiếu nhập kho được lập từ đơn mua của bộ phận mua hàng."
            action={<Button size="lg" onClick={() => nav(`${basePath}?tab=don`)}>Xem đơn mua chờ giao</Button>} />
        </div>
      </div>
    );
  }
  if (editing && existing.data && !existing.data.header.purchaseOrderId) {
    return <AlertBanner tone="warning" title={`Phiếu ${existing.data.header.code} lập trước khi có đơn mua hàng nên không sửa được`} />;
  }
  if (order.isError) return <div className="vb-stack">{backButton}<AlertBanner tone="danger" title="Không tìm thấy đơn mua hàng" /></div>;
  if (!loaded || !order.data) return <Loading />;
  const o = order.data;
  if (editing && existing.data && !['receiving', 'rejected'].includes(existing.data.header.status)) {
    return <AlertBanner tone="warning" title={`Phiếu ${existing.data.header.code} không sửa được`} />;
  }
  if (!editing && o.status !== 'open') {
    return (
      <div className="vb-stack">
        {backButton}
        <AlertBanner tone="warning" title={o.status === 'cancelled' ? `Đơn mua ${o.code} đã hủy` : `Đơn mua ${o.code} đã có phiếu nhập ${o.receiptCode ?? ''}`}>
          {o.status === 'cancelled' ? o.cancelReason : 'Mỗi đơn mua chỉ lập một phiếu nhập.'}
          {o.receiptId && <div><Button variant="ghost" onClick={() => nav(`${basePath}/${o.receiptId}`)}>Mở phiếu {o.receiptCode}</Button></div>}
        </AlertBanner>
      </div>
    );
  }

  const errors = fieldErrors(save.error);
  const update = (productId: number, patch: Partial<LineState>) => setLines(ls => ls.map(l => (l.productId === productId ? { ...l, ...patch } : l)));
  const lineOf = (l: LineState) => o.lines.find(x => x.productId === l.productId)!;
  const fillAsOrdered = () => setLines(ls => ls.map(l => (l.received.trim() ? l : { ...l, received: String(lineOf(l).quantity) })));
  const notDelivered = lines.filter(l => parseNumber(l.received) === 0).map(l => lineOf(l).sku);
  const totals = lines.reduce((t, l) => {
    const r = parseNumber(l.received) ?? 0, f = Math.min(parseNumber(l.failed) ?? 0, r);
    return { received: t.received + r, passed: t.passed + r - f, failed: t.failed + f };
  }, { received: 0, passed: 0, failed: 0 });

  const submit = (e: FormEvent) => {
    e.preventDefault();
    save.mutate({
      id: id ?? null,
      input: {
        purchaseOrderId: editing ? null : o.id, note, deliveryNoteNo: deliveryNo,
        lines: lines.map(l => ({
          productId: l.productId, receivedQuantity: parseNumber(l.received), failedQuantity: parseNumber(l.failed) ?? 0,
          note: l.note, defectDescription: l.defect,
        })),
      },
    }, {
      onSuccess: view => {
        toast({ tone: 'success', title: editing ? `Đã lưu phiếu ${view.header.code}` : `Đã lập phiếu ${view.header.code}`, message: `Đã tạo ${view.lots.length} lô.` });
        nav(`${basePath}/${view.header.id}`);
      },
    });
  };

  return (
    <form onSubmit={submit} noValidate className="vb-stack" style={{ maxWidth: 1040 }}>
      {backButton}
      {formError(save.error) && <AlertBanner tone="danger">{formError(save.error)}</AlertBanner>}
      {errors.lines && <AlertBanner tone="danger">{errors.lines}</AlertBanner>}

      <section className="vb-panel">
        <div className="vb-panel__head">
          <h2 className="vb-panel__title">{editing ? `Sửa phiếu ${existing.data?.header.code}` : 'Phiếu nhập kho theo đơn mua'} <Code>{o.code}</Code></h2>
        </div>
        <div className="vb-panel__body" style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          <Facts>
            <Fact label="Nhà cung cấp" value={<b>{o.supplierName}</b>} />
            <Fact label="Ngày đặt" value={fmtDate(o.orderDate)} />
            <Fact label="Ngày giao dự kiến" value={o.expectedDate ? fmtDate(o.expectedDate) : '—'} />
            <Fact label="Đặt mua" value={`${o.lines.length} mặt hàng · ${fmt(o.totalQuantity)} sản phẩm`} />
          </Facts>
          {o.note && <div className="vb-muted">Ghi chú đơn mua: {o.note}</div>}
          <FieldGrid>
            <TextField size="xl" label="Số chứng từ giao hàng" placeholder="Số phiếu giao hàng của nhà cung cấp" value={deliveryNo}
              onChange={e => setDeliveryNo(e.target.value)} error={errors.deliveryNoteNo} />
            <TextField size="xl" label="Ghi chú phiếu" required={notDelivered.length > 0} value={note} onChange={e => setNote(e.target.value)} error={errors.note}
              placeholder={notDelivered.length > 0 ? `Lý do chưa giao ${notDelivered.join(', ')}` : 'Ví dụ: giao bằng xe của NCC, kiện bị móp'} />
          </FieldGrid>
        </div>
      </section>

      <div className="vb-row" style={{ justifyContent: 'space-between' }}>
        <span className="vb-muted">Đếm hàng thực nhận, tách riêng hàng không đạt. Số khác đơn mua thì ghi chú lý do.</span>
        <Button type="button" variant="secondary" size="lg" icon="list-checks" onClick={fillAsOrdered}>Nhận đủ theo đơn</Button>
      </div>

      {lines.map((l, i) => (
        <LineEditor key={l.productId} index={i} line={l} ordered={lineOf(l)} errors={errors} onChange={patch => update(l.productId, patch)} />
      ))}

      <div className="vb-row" style={{ justifyContent: 'flex-end', font: 'var(--type-touch-body)', fontVariantNumeric: 'tabular-nums', gap: 16 }}>
        <span>Đặt <b>{fmt(o.totalQuantity)}</b></span>
        <span>Nhận <b>{fmt(totals.received)}</b></span>
        <span>Đạt <b>{fmt(totals.passed)}</b></span>
        <span>Không đạt <b>{fmt(totals.failed)}</b></span>
      </div>

      <div className="vb-row" style={{ justifyContent: 'flex-end', paddingTop: 8, borderTop: '1px solid var(--border-default)' }}>
        <Button type="button" variant="secondary" size="xl" onClick={() => nav(back)}>Huỷ</Button>
        <Button type="submit" size="xl" icon="barcode" loading={save.isPending}>{editing ? 'Lưu thay đổi' : 'Lưu và tạo mã lô'}</Button>
      </div>
    </form>
  );
}

function LineEditor({ index, line, ordered, errors, onChange }: {
  index: number; line: LineState; ordered: PurchaseLine; errors: Record<string, string>; onChange: (patch: Partial<LineState>) => void;
}) {
  const k = `lines[${index}].`;
  const unit = ordered.unit;
  const received = parseNumber(line.received);
  const failed = parseNumber(line.failed) ?? 0;
  const passed = received == null ? null : received - failed;
  const diff = received == null ? 0 : received - ordered.quantity;

  return (
    <section className="vb-panel">
      <div className="vb-panel__head">
        <span style={{ font: 'var(--type-touch-heading)', fontSize: 17 }}><Code>{ordered.sku}</Code> {ordered.productName}</span>
        <span className="vb-row" style={{ marginLeft: 'auto', gap: 12, font: 'var(--type-body)', fontVariantNumeric: 'tabular-nums' }}>
          <span>Đặt mua <b>{fmt(ordered.quantity)}</b> {unit}</span>
          {passed != null && passed > 0 && <span><Icon name="circle-check" size={16} style={{ color: 'var(--green-600)', verticalAlign: -3 }} /> Lô đạt: {fmt(passed)}</span>}
          {failed > 0 && <span><Icon name="shield-alert" size={16} style={{ color: 'var(--grey-700)', verticalAlign: -3 }} /> Lô cách ly: {fmt(failed)}</span>}
        </span>
      </div>
      <div className="vb-panel__body" style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
        <FieldGrid>
          <TextField size="xl" label="Số thực nhận" required inputMode="numeric" suffix={unit} value={line.received} placeholder={String(ordered.quantity)}
            onChange={e => onChange({ received: e.target.value })} error={errors[k + 'receivedQuantity']}
            helper={received == null ? undefined
              : received === 0 ? 'Nhà cung cấp chưa giao mặt hàng này: ghi lý do ở Ghi chú phiếu.'
              : diff !== 0 ? `${diff > 0 ? 'Dư' : 'Thiếu'} ${fmt(Math.abs(diff))} ${unit} so với đơn mua.` : 'Khớp đơn mua.'} />
          <TextField size="xl" label="Số không đạt" inputMode="numeric" suffix={unit} value={line.failed}
            onChange={e => onChange({ failed: e.target.value })} error={errors[k + 'failedQuantity']} />
        </FieldGrid>
        {diff !== 0 && received != null && received > 0 && (passed ?? 0) > 0 && (
          <TextField size="xl" label="Ghi chú chênh lệch" required value={line.note} placeholder="Ví dụ: NCC giao thiếu 2 cái, hẹn bù đợt sau"
            onChange={e => onChange({ note: e.target.value })} error={errors[k + 'note']} />
        )}
        {failed > 0 && (
          <TextField size="xl" multiline label="Mô tả lỗi" required value={line.defect} placeholder="Ví dụ: nứt mặt thớt, cong vênh, mối mọt"
            onChange={e => onChange({ defect: e.target.value })} error={errors[k + 'defectDescription']} />
        )}
        {errors[k + 'productId'] && <div className="vb-field__help vb-field__help--error">{errors[k + 'productId']}</div>}
      </div>
    </section>
  );
}
