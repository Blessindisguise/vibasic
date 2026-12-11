import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Button, DataTable, EmptyState, SearchField, type DataTableColumn } from '../../design';
import { ConfirmDialog } from '../../app/ConfirmDialog';
import { fmt, fmtDate, fmtDateTime } from '../../app/format';
import { Segmented } from '../../app/Segmented';
import { Code, ListError, Loading } from '../../app/ui';
import { matches } from '../../app/text';
import { suggestFrom } from '../../app/suggest';
import { useToast } from '../../app/toast';
import { PurchaseOrderStatusBadge, ReceiptStatusBadge } from '../../app/statusBadges';
import {
  PURCHASE_SEARCH_PLACEHOLDER, PURCHASE_STATUS_OPTIONS, purchaseOrderSearchFields, useCancelPurchaseOrder, usePurchaseOrders,
  type PurchaseOrderRow, type PurchaseOrderStatus,
} from '../../app/purchasing';

/** Where staff make the receipt of an order. */
const receiveHref = (o: PurchaseOrderRow) => `/kho/nhap-kho/moi?don=${o.id}`;

/** Ngày giao dự kiến, with "hôm nay" / "quá hạn" against the Vietnamese date. */
function Expected({ date }: { date?: string }) {
  if (!date) return <span className="vb-muted">—</span>;
  const today = new Date().toLocaleDateString('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh' });
  return (
    <span style={{ whiteSpace: 'nowrap', fontWeight: date <= today ? 600 : undefined, color: date < today ? 'var(--red-700)' : undefined }}>
      {fmtDate(date)}{date === today ? ' (hôm nay)' : date < today ? ' (quá hạn)' : ''}
    </span>
  );
}

/**
 * Staff "Nhập kho" → "Đơn mua chờ giao": purchase orders not delivered yet, soonest first. Tapping one opens its receipt form,
 * where what arrived is checked against what was ordered.
 */
export function OpenPurchaseOrders() {
  const orders = usePurchaseOrders('open');
  const nav = useNavigate();
  const [search, setSearch] = useState('');
  const list = useMemo(() => (orders.data ?? [])
    .filter(o => matches(search, ...purchaseOrderSearchFields(o)))
    .sort((a, b) => (a.expectedDate ?? '9999').localeCompare(b.expectedDate ?? '9999') || a.orderDate.localeCompare(b.orderDate)), [orders.data, search]);
  const suggestions = suggestFrom(orders.data, search, purchaseOrderSearchFields, o => ({
    key: receiveHref(o), label: o.code, hint: `${o.supplierName} · ${o.lines.length} mặt hàng`,
  }));

  return (
    <div className="vb-stack">
      <SearchField
        size="lg" placeholder={PURCHASE_SEARCH_PLACEHOLDER} value={search} onChange={setSearch} style={{ width: 360 }}
        aria-label="Tìm đơn mua chờ giao" suggestions={suggestions} onPickSuggestion={s => nav(s.key)}
      />
      {orders.isPending ? <Loading /> : orders.isError ? <ListError onRetry={() => orders.refetch()} /> : list.length === 0 ? (
        <div className="vb-panel">
          {search
            ? <EmptyState size="lg" icon="search" title="Không tìm thấy" description="Thử mã đơn, nhà cung cấp hoặc mã hàng khác." />
            : <EmptyState size="lg" icon="truck" title="Không có đơn mua chờ giao" description="Đơn mua từ bộ phận mua hàng sẽ hiện ở đây." />}
        </div>
      ) : (
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(320px, 1fr))', gap: 12 }}>
          {list.map(o => (
            <button key={o.id} type="button" className="vb-panel vb-card-button" onClick={() => nav(receiveHref(o))}>
              <div className="vb-row" style={{ justifyContent: 'space-between' }}>
                <Code>{o.code}</Code>
                <PurchaseOrderStatusBadge status={o.status} />
              </div>
              <div style={{ font: 'var(--type-touch-body)', fontWeight: 600 }}>{o.supplierName}</div>
              <div className="vb-muted" style={{ fontSize: 14 }}>
                Giao dự kiến <Expected date={o.expectedDate} /> · đặt {fmtDate(o.orderDate)} · {fmt(o.totalQuantity)} sản phẩm
              </div>
              <ul style={{ margin: 0, padding: 0, listStyle: 'none', display: 'flex', flexDirection: 'column', gap: 4 }}>
                {o.lines.map(l => (
                  <li key={l.productId} className="vb-row" style={{ justifyContent: 'space-between', flexWrap: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>
                    <span style={{ minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}><Code>{l.sku}</Code> {l.productName}</span>
                    <span style={{ flex: 'none' }}>{fmt(l.quantity)} {l.unit}</span>
                  </li>
                ))}
              </ul>
              {o.note && <div className="vb-muted" style={{ fontSize: 14 }}>{o.note}</div>}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

/** Manager "Phiếu nhập kho" → "Đơn mua hàng": every order from the purchasing system, its receipt, and cancelling one. */
export function PurchaseOrderListPage({ basePath }: { basePath: string }) {
  const nav = useNavigate();
  const toast = useToast();
  const all = usePurchaseOrders();
  const cancel = useCancelPurchaseOrder();
  const [status, setStatus] = useState<PurchaseOrderStatus | ''>('');
  const [search, setSearch] = useState('');
  const [cancelling, setCancelling] = useState<PurchaseOrderRow | null>(null);
  const rows = useMemo(() => (all.data ?? []).filter(o => (!status || o.status === status) && matches(search, ...purchaseOrderSearchFields(o))), [all.data, status, search]);
  const count = (s: PurchaseOrderStatus) => (all.data ?? []).filter(o => o.status === s).length;
  const suggestions = suggestFrom(all.data, search, purchaseOrderSearchFields, o => ({
    key: String(o.id), label: o.code, hint: `${o.supplierName} · ${fmtDate(o.orderDate)}`, meta: <PurchaseOrderStatusBadge status={o.status} />,
  }));

  const columns: DataTableColumn<PurchaseOrderRow>[] = [
    { key: 'code', header: 'Mã đơn mua', width: 140, render: o => <Code>{o.code}</Code> },
    { key: 'supplierName', header: 'Nhà cung cấp', width: 190 },
    {
      key: 'lines', header: 'Mặt hàng',
      render: o => (
        <span style={{ whiteSpace: 'normal' }}>
          {o.lines.map((l, i) => <span key={l.productId}>{i > 0 && ', '}<Code>{l.sku}</Code> ×{fmt(l.quantity)}</span>)}
        </span>
      ),
    },
    { key: 'orderDate', header: 'Ngày đặt', width: 110, render: o => <span style={{ whiteSpace: 'nowrap' }}>{fmtDate(o.orderDate)}</span> },
    { key: 'expectedDate', header: 'Giao dự kiến', width: 150, render: o => (o.status === 'open' ? <Expected date={o.expectedDate} /> : o.expectedDate ? fmtDate(o.expectedDate) : '—') },
    {
      key: 'receipt', header: 'Phiếu nhập', width: 200,
      render: o => (o.receiptId
        ? (
          <button type="button" className="vb-btn vb-btn--ghost vb-btn--sm" onClick={e => { e.stopPropagation(); nav(`${basePath}/${o.receiptId}`); }}>
            <Code>{o.receiptCode}</Code> {o.receiptStatus && <ReceiptStatusBadge status={o.receiptStatus} />}
          </button>
        )
        : o.status === 'cancelled'
          ? <span className="vb-muted" title={o.cancelReason}>Hủy {o.cancelledAt ? fmtDateTime(o.cancelledAt) : ''}</span>
          : <span className="vb-muted">Chưa giao</span>),
    },
    { key: 'status', header: 'Trạng thái', width: 130, render: o => <PurchaseOrderStatusBadge status={o.status} /> },
    {
      key: 'actions', header: '', width: 100, align: 'right',
      render: o => o.status === 'open' && (
        <Button size="sm" variant="danger-outline" onClick={e => { e.stopPropagation(); setCancelling(o); }}>Hủy đơn</Button>
      ),
    },
  ];

  return (
    <div className="vb-stack">
      <div className="vb-row">
        <Button variant="ghost" icon="chevron-left" onClick={() => nav(basePath)}>Phiếu nhập kho</Button>
      </div>
      <div className="vb-row" style={{ justifyContent: 'space-between', gap: 12 }}>
        <Segmented
          label="Lọc theo trạng thái" value={status} onChange={setStatus}
          options={[{ value: '', label: 'Tất cả', count: all.data?.length }, ...PURCHASE_STATUS_OPTIONS.map(o => ({ ...o, count: count(o.value) }))]}
        />
        <SearchField
          placeholder={PURCHASE_SEARCH_PLACEHOLDER} value={search} onChange={setSearch} style={{ width: 340 }} aria-label="Tìm đơn mua"
          suggestions={suggestions} onPickSuggestion={s => setSearch((s.value as PurchaseOrderRow | undefined)?.code ?? search)}
        />
      </div>
      <div className="vb-muted">
        Đơn mua do bộ phận mua hàng gửi sang. Nhân viên kho lập phiếu nhập từ đơn khi hàng về; mỗi đơn mua chỉ có một phiếu nhập.
      </div>
      {all.isPending ? <Loading /> : all.isError ? <ListError onRetry={() => all.refetch()} /> : (
        <DataTable
          columns={columns} rows={rows} density="compact" caption="Đơn mua hàng" maxHeight="calc(100dvh - 300px)"
          onRowClick={o => o.receiptId && nav(`${basePath}/${o.receiptId}`)}
          empty={search || status
            ? <EmptyState icon="search" title="Không tìm thấy đơn mua phù hợp" />
            : <EmptyState icon="truck" title="Chưa có đơn mua hàng" />}
        />
      )}
      {cancelling && (
        <ConfirmDialog busy={cancel.isPending}
          open tone="danger" requireReason title={`Hủy đơn mua ${cancelling.code}?`}
          description={`${cancelling.supplierName} · ${fmt(cancelling.totalQuantity)} sản phẩm. Ghi nhận việc bộ phận mua hàng đã hủy đơn với nhà cung cấp.`}
          reasonLabel="Lý do hủy" confirmLabel="Hủy đơn mua"
          onConfirm={reason => cancel.mutate({ id: cancelling.id, reason }, {
            onSuccess: () => { toast({ tone: 'info', title: `Đã hủy đơn mua ${cancelling.code}` }); setCancelling(null); },
            onError: e => { toast({ tone: 'danger', title: 'Không hủy được đơn mua', message: e.message }); setCancelling(null); },
          })}
          onCancel={() => setCancelling(null)}
        />
      )}
    </div>
  );
}
