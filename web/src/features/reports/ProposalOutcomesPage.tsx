import { useState } from 'react';
import { DataTable, EmptyState, KpiTile, PriorityChip, SelectField, StatusBadge, TextField, type DataTableColumn } from '../../design';
import { fmt, fmtDate, vnDaysAgo, vnToday } from '../../app/format';
import { Segmented } from '../../app/Segmented';
import { Code, ListError, Loading } from '../../app/ui';
import { downloadCsv } from '../../app/csv';
import { useCategories, useProducts, useSuppliers } from '../../app/catalog';
import { isLate, orderedLate, OUTCOME, outcomeOf, PRIORITY_LABEL, useProposalOutcomes, type OutcomeLine } from '../../app/decision';
import { ReportHead } from './ReportsPage';

/**
 * Hiệu quả đề xuất (its own menu entry): the proposals put in replenishment reports of a period against what purchasing
 * ordered and what the supplier delivered. Period = when the reports were made (default: the 12 weeks of demand history).
 */
export function ProposalOutcomesPage() {
  const suppliers = useSuppliers();
  const categories = useCategories();
  const products = useProducts();
  const [from, setFrom] = useState(vnDaysAgo(84));
  const [to, setTo] = useState(vnToday());
  const [supplierId, setSupplierId] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [productId, setProductId] = useState('');
  const productOptions = (products.data ?? [])
    .filter(p => (!categoryId || p.categoryId === Number(categoryId)) && (!supplierId || p.supplierId === Number(supplierId)))
    .map(p => ({ value: String(p.id), label: `${p.sku} · ${p.name}` }));
  const conditions = [
    supplierId && `Nhà cung cấp: ${suppliers.data?.find(x => x.id === Number(supplierId))?.name}`,
    categoryId && `Nhóm hàng: ${categories.data?.find(c => c.id === Number(categoryId))?.name}`,
    productId && `Mặt hàng: ${products.data?.find(p => p.id === Number(productId))?.sku}`,
  ].filter(Boolean) as string[];

  return (
    <div className="vb-stack">
      <div className="vb-row" style={{ alignItems: 'flex-end', gap: 12, flexWrap: 'wrap' }}>
        <TextField label="Báo cáo lập từ ngày" type="date" value={from} max={to} onChange={e => setFrom(e.target.value)} style={{ width: 165 }} />
        <TextField label="Đến ngày" type="date" value={to} min={from} max={vnToday()} onChange={e => setTo(e.target.value)} style={{ width: 165 }} />
        <SelectField label="Nhà cung cấp" placeholder="Tất cả nhà cung cấp" value={supplierId} style={{ width: 200 }}
          onChange={e => { setSupplierId(e.target.value); setProductId(''); }}
          options={(suppliers.data ?? []).map(x => ({ value: String(x.id), label: x.name }))} />
        <SelectField label="Nhóm hàng" placeholder="Tất cả nhóm hàng" value={categoryId} style={{ width: 180 }}
          onChange={e => { setCategoryId(e.target.value); setProductId(''); }}
          options={(categories.data ?? []).map(c => ({ value: String(c.id), label: c.name }))} />
        <SelectField label="Mặt hàng" placeholder="Tất cả mặt hàng" value={productId} style={{ width: 240 }}
          onChange={e => setProductId(e.target.value)} options={productOptions} />
      </div>
      <OutcomeReport from={from} to={to} supplierId={supplierId} categoryId={categoryId} productId={productId} conditions={conditions} />
    </div>
  );
}

type OutcomeFilter = 'all' | 'notOrdered' | 'more' | 'less' | 'orderedLate' | 'late' | 'short';
type OutcomeRow = OutcomeLine & { id: number };
const pct = (part: number, whole: number) => (whole ? `${fmt((part / whole) * 100)}%` : '—');
const isOrdered = (x: OutcomeLine) => x.line.state !== 'notOrdered' && x.line.state !== 'cancelled';
const OUTCOME_FILTERS: Record<OutcomeFilter, { label: string; test: (x: OutcomeLine) => boolean }> = {
  all: { label: 'Tất cả', test: () => true },
  notOrdered: { label: 'Chưa đặt mua', test: x => !isOrdered(x) },
  more: { label: 'Đặt nhiều hơn', test: x => isOrdered(x) && x.line.ordered > x.line.proposed! },
  less: { label: 'Đặt ít hơn', test: x => isOrdered(x) && x.line.ordered < x.line.proposed! },
  orderedLate: { label: 'Đặt muộn', test: x => isOrdered(x) && orderedLate(x.line) },
  late: { label: 'Giao trễ', test: x => x.line.state === 'received' && isLate(x.line) },
  short: { label: 'Giao thiếu', test: x => x.line.state === 'received' && x.line.received < x.line.ordered },
};

/**
 * Hiệu quả đề xuất bổ sung: what came of the proposals put in reports of the period. A report is only a suggestion, so this
 * shows how far purchasing followed it (ordered or not, at what quantity, how soon) and how the supplier delivered
 * (on time against L, in full), from the purchase orders that cite the report and their receipts.
 */
function OutcomeReport({ from, to, supplierId, categoryId, productId, conditions }: {
  from: string; to: string; supplierId: string; categoryId: string; productId: string; conditions: string[];
}) {
  const report = useProposalOutcomes({ from, to });
  const [filter, setFilter] = useState<OutcomeFilter>('all');
  if (report.isPending) return <Loading />;
  if (report.isError) return <ListError onRetry={() => report.refetch()} />;
  const all = report.data.lines.filter(x => (!supplierId || x.line.supplierId === Number(supplierId))
    && (!categoryId || x.line.categoryId === Number(categoryId)) && (!productId || x.line.productId === Number(productId)));
  const rows: OutcomeRow[] = all.filter(OUTCOME_FILTERS[filter].test).map(x => ({ ...x, id: x.line.proposalId! }));
  const count = (f: OutcomeFilter) => all.filter(OUTCOME_FILTERS[f].test).length;
  const sub = `Đề xuất trong các báo cáo lập từ ${fmtDate(report.data.from)} đến ${fmtDate(report.data.to)}${conditions.length ? ' · ' + conditions.join(' · ') : ''}`;

  const ordered = all.filter(isOrdered);
  const sum = (xs: OutcomeLine[], k: 'proposed' | 'ordered') => xs.reduce((s, x) => s + (x.line[k] ?? 0), 0);
  const toOrder = ordered.map(x => x.line.daysToOrder).filter((d): d is number => d != null);
  const arrived = all.filter(x => x.line.state === 'received' && x.line.orderToArrive != null);
  const onTime = arrived.filter(x => !isLate(x.line)).length;
  const shortCount = count('short');

  const diff = (x: OutcomeLine) => x.line.ordered - x.line.proposed!;
  const exportCsv = () => downloadCsv(`hieu-qua-de-xuat-${report.data.from}-${report.data.to}.csv`,
    ['Mã báo cáo', 'Ngày lập', 'Mã SKU', 'Tên hàng', 'Nhà cung cấp', 'Ưu tiên', 'SL đề xuất', 'SL đặt mua', 'Chênh lệch', 'SL đã nhận',
      'Đặt sau báo cáo (ngày)', 'NCC giao sau khi đặt (ngày)', 'Thời gian giao L (ngày)', 'Kết quả', 'Đơn mua'],
    rows.map(x => [x.reportCode, fmtDate(x.reportedAt), x.line.sku, x.line.productName, x.line.supplierName, x.line.priority ? PRIORITY_LABEL[x.line.priority] : '',
      x.line.proposed, isOrdered(x) ? x.line.ordered : 0, isOrdered(x) ? diff(x) : null, x.line.received, x.line.daysToOrder ?? null, x.line.orderToArrive ?? null,
      x.line.leadTimeDays, OUTCOME[outcomeOf(x.line)].label, x.line.orders.map(o => o.code).join(', ')]),
    ['BÁO CÁO HIỆU QUẢ ĐỀ XUẤT BỔ SUNG', sub]);

  const muted = (s: string) => <span className="vb-muted">{s}</span>;
  const small = (node: React.ReactNode, color?: string) => <span style={{ display: 'block', fontSize: 12, color }}>{node}</span>;
  const columns: DataTableColumn<OutcomeRow>[] = [
    { key: 'report', header: 'Báo cáo', width: 120, render: x => <span><Code>{x.reportCode}</Code>{small(fmtDate(x.reportedAt), 'var(--text-secondary)')}</span> },
    {
      key: 'product', header: 'Mặt hàng',
      render: x => <span style={{ whiteSpace: 'normal' }}><Code>{x.line.sku}</Code> {x.line.productName}{small(x.line.supplierName, 'var(--text-secondary)')}</span>,
    },
    { key: 'priority', header: 'Ưu tiên', width: 104, render: x => (x.line.priority ? <PriorityChip priority={x.line.priority} /> : null) },
    { key: 'proposed', header: 'Đề xuất', numeric: true, width: 76, render: x => fmt(x.line.proposed) },
    {
      key: 'ordered', header: 'Đặt mua', numeric: true, width: 96,
      render: x => {
        if (!isOrdered(x)) return muted('0');
        const d = diff(x);
        return <span><b>{fmt(x.line.ordered)}</b>{d !== 0 && small(`${d > 0 ? '+' : '−'}${fmt(Math.abs(d))} (${d > 0 ? '+' : '−'}${pct(Math.abs(d), x.line.proposed!)})`, d < 0 ? 'var(--red-700)' : 'var(--blue-700)')}</span>;
      },
    },
    {
      key: 'received', header: 'Đã nhận', numeric: true, width: 90,
      render: x => (x.line.state !== 'received' ? muted('—') : (
        <span><b>{fmt(x.line.received)}</b>{x.line.received < x.line.ordered && small(`thiếu ${fmt(x.line.ordered - x.line.received)}`, 'var(--red-700)')}</span>
      )),
    },
    {
      key: 'toOrder', header: 'Đặt sau báo cáo', numeric: true, width: 104,
      render: x => (x.line.daysToOrder == null ? muted('—') : orderedLate(x.line)
        ? <span style={{ color: 'var(--red-700)' }}>{fmt(x.line.daysToOrder, 1)} ngày</span> : muted('Trong ngày')),
    },
    {
      key: 'delivery', header: 'NCC giao sau đặt', numeric: true, width: 120,
      render: x => (x.line.orderToArrive == null ? muted('—') : (
        <span style={{ color: isLate(x.line) ? 'var(--red-700)' : undefined }}>
          {fmt(x.line.orderToArrive, 1)} ngày{small(`L = ${x.line.leadTimeDays} ngày`, 'var(--text-secondary)')}
        </span>
      )),
    },
    { key: 'outcome', header: 'Kết quả', width: 160, render: x => { const o = OUTCOME[outcomeOf(x.line)]; return <StatusBadge status={o.status} label={o.label} icon={o.icon} />; } },
  ];

  return (
    <section className="vb-panel vb-report">
      <ReportHead title="Báo cáo hiệu quả đề xuất bổ sung" sub={sub} onExport={exportCsv} disabled={rows.length === 0} />
      {all.length === 0 ? (
        <EmptyState icon="file-text" title="Không có đề xuất nào được lập báo cáo trong kỳ" description="Đổi khoảng ngày hoặc điều kiện lọc." />
      ) : (
        <div className="vb-stack" style={{ padding: 16 }}>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(210px, 1fr))', gap: 12 }}>
            <KpiTile label="Đề xuất được đặt mua" value={pct(ordered.length, all.length)} icon="shopping-cart"
              footnote={`${fmt(ordered.length)}/${fmt(all.length)} đề xuất · ${fmt(all.length - ordered.length)} chưa đặt`} onClick={() => setFilter('notOrdered')} />
            <KpiTile label="Số lượng đặt so với đề xuất" value={pct(sum(ordered, 'ordered'), sum(ordered, 'proposed'))} icon="boxes"
              footnote={`${fmt(count('more'))} đặt nhiều hơn · ${fmt(count('less'))} đặt ít hơn`} />
            <KpiTile label="Đặt mua sau báo cáo" value={toOrder.length ? `${fmt(toOrder.reduce((a, b) => a + b, 0) / toOrder.length, 1)} ngày` : '—'} icon="clock"
              footnote={`trung bình · ${fmt(count('orderedLate'))} đề xuất đặt muộn từ 1 ngày`} onClick={() => setFilter('orderedLate')} />
            <KpiTile label="NCC giao đúng hạn" value={pct(onTime, arrived.length)} icon="truck"
              footnote={`${fmt(onTime)}/${fmt(arrived.length)} lần giao · ${fmt(shortCount)} giao thiếu`} onClick={() => setFilter('late')} />
          </div>
          <Segmented<OutcomeFilter> label="Lọc theo kết quả" value={filter} onChange={setFilter}
            options={(Object.keys(OUTCOME_FILTERS) as OutcomeFilter[]).map(f => ({ value: f, label: OUTCOME_FILTERS[f].label, count: count(f) }))} />
          <DataTable columns={columns} rows={rows} caption="Hiệu quả đề xuất bổ sung" maxHeight="calc(100dvh - 470px)"
            empty={<EmptyState icon="file-text" title="Không có đề xuất phù hợp" description="Chọn bộ lọc kết quả khác." />} />
          <div className="vb-muted" style={{ fontSize: 13 }}>
            Đề xuất chỉ là gợi ý: đơn mua được nối với đề xuất khi bộ phận mua hàng ghi mã báo cáo DX-… lúc gửi đơn.
            "Đặt sau báo cáo" tính từ lúc lập báo cáo đến lúc đặt; "NCC giao sau đặt" tính từ lúc đặt đến lúc lập phiếu nhập, trễ khi quá L nửa ngày.
            {report.data.extra > 0 && ` Ngoài đề xuất, bộ phận mua hàng đặt gộp thêm ${fmt(report.data.extra)} mặt hàng vào các đơn này.`}
          </div>
        </div>
      )}
    </section>
  );
}
