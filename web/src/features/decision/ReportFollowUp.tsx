import { Button, DataTable, PriorityChip, StatusBadge, type DataTableColumn } from '../../design';
import { fmt, fmtDate, fmtDateTime } from '../../app/format';
import { Modal } from '../../app/Modal';
import { Code, Fact, Facts, ListError, Loading } from '../../app/ui';
import { PurchaseOrderStatusBadge } from '../../app/statusBadges';
import { useReportFollowUp, type FollowUpLine, type FollowUpState, type ReportListRow } from '../../app/decision';

const STATE: Record<FollowUpState, { status: 'draft' | 'pending' | 'info' | 'approved' | 'rejected'; label: string; icon: string }> = {
  notOrdered: { status: 'draft', label: 'Chưa đặt', icon: 'clock' },
  ordered: { status: 'pending', label: 'Đã đặt, chờ giao', icon: 'truck' },
  receiving: { status: 'info', label: 'Đang nhập', icon: 'package-plus' },
  received: { status: 'approved', label: 'Đã nhận', icon: 'package-check' },
  cancelled: { status: 'rejected', label: 'Đơn đã hủy', icon: 'ban' },
};

const days = (d?: number) => (d == null ? '—' : `${fmt(d, 1)} ngày`);
const avg = (xs: number[]) => (xs.length ? xs.reduce((a, b) => a + b, 0) / xs.length : undefined);

/**
 * Báo cáo đề xuất → mua hàng: for each proposal of the report, what purchasing ordered (purchase orders citing the report),
 * what arrived and when, against the lead time used for ROP. Products purchasing added to those orders show at the end
 * of their supplier, marked "Đặt gộp".
 */
export function ReportFollowUpDialog({ report, onClose, onPrint }: { report: ReportListRow; onClose: () => void; onPrint: () => void }) {
  const follow = useReportFollowUp(report.id);
  const lines = follow.data?.lines ?? [];
  const proposals = lines.filter(l => l.proposed != null);
  const ordered = proposals.filter(l => l.state !== 'notOrdered' && l.state !== 'cancelled');
  const received = proposals.filter(l => l.state === 'received');
  const proposedQty = proposals.reduce((s, l) => s + (l.proposed ?? 0), 0);
  const orderedQty = ordered.reduce((s, l) => s + l.ordered, 0);
  const differs = ordered.filter(l => l.ordered !== l.proposed).length;
  const extra = lines.filter(l => l.proposed == null).length;
  const toOrder = avg(ordered.map(l => l.daysToOrder).filter((d): d is number => d != null));
  const arrivedLines = proposals.filter(l => l.daysToArrive != null);
  const late = arrivedLines.filter(l => l.daysToArrive! > l.leadTimeDays + 0.5).length;

  const columns: DataTableColumn<FollowUpLine & { id: number }>[] = [
    {
      key: 'product', header: 'Mặt hàng',
      render: l => (
        <span style={{ whiteSpace: 'normal' }}>
          <Code>{l.sku}</Code> {l.productName}
          <span className="vb-muted" style={{ display: 'block', fontSize: 12 }}>{l.supplierName}{l.proposed == null && ' · đặt gộp, không có trong đề xuất'}</span>
        </span>
      ),
    },
    { key: 'priority', header: 'Ưu tiên', width: 104, render: l => (l.priority ? <PriorityChip priority={l.priority} /> : <span className="vb-muted">—</span>) },
    { key: 'proposed', header: 'Đề xuất', numeric: true, width: 80, render: l => (l.proposed == null ? <span className="vb-muted">—</span> : fmt(l.proposed)) },
    {
      key: 'ordered', header: 'Đã đặt', numeric: true, width: 110,
      render: l => {
        if (l.state === 'notOrdered' || l.state === 'cancelled') return <span className="vb-muted">0</span>;
        const d = l.proposed == null ? 0 : l.ordered - l.proposed;
        return <span><b>{fmt(l.ordered)}</b>{d !== 0 && <span style={{ display: 'block', fontSize: 12, color: d < 0 ? 'var(--red-700)' : 'var(--blue-700)' }}>{d > 0 ? '+' : '−'}{fmt(Math.abs(d))} so với đề xuất</span>}</span>;
      },
    },
    {
      key: 'orders', header: 'Đơn mua → phiếu nhập', width: 230,
      render: l => (l.orders.length === 0 ? <span className="vb-muted">Chưa có đơn mua</span> : (
        <span style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
          {l.orders.map(o => (
            <span key={o.id} className="vb-row" style={{ gap: 6, flexWrap: 'wrap' }}>
              <Code>{o.code}</Code> <PurchaseOrderStatusBadge status={o.status} />
              <span className="vb-muted" style={{ fontSize: 12 }}>đặt {fmtDate(o.orderDate)}{o.receiptCode && <> · <Code>{o.receiptCode}</Code></>}</span>
            </span>
          ))}
        </span>
      )),
    },
    { key: 'received', header: 'Đã nhận', numeric: true, width: 80, render: l => (l.received > 0 ? <b>{fmt(l.received)}</b> : <span className="vb-muted">0</span>) },
    {
      key: 'arrive', header: 'Hàng về sau', width: 120,
      render: l => (l.daysToArrive == null ? <span className="vb-muted">—</span> : (
        <span style={{ color: l.daysToArrive > l.leadTimeDays + 0.5 ? 'var(--red-700)' : undefined }}>
          {days(l.daysToArrive)}<span className="vb-muted" style={{ display: 'block', fontSize: 12 }}>L = {l.leadTimeDays} ngày</span>
        </span>
      )),
    },
    { key: 'state', header: 'Trạng thái', width: 150, render: l => { const s = STATE[l.state]; return <StatusBadge status={s.status} label={s.label} icon={s.icon} />; } },
  ];

  return (
    <Modal
      title={`Thực hiện báo cáo ${report.code}`} width={1120} onClose={onClose}
      description={`Lập ${fmtDateTime(report.createdAt)} bởi ${report.creatorName} · ${report.proposalCount} đề xuất, ${report.supplierCount} nhà cung cấp. Theo dõi theo đơn mua hàng ghi mã báo cáo này.`}
      footer={<>
        <Button variant="secondary" icon="printer" onClick={onPrint}>In báo cáo</Button>
        <Button onClick={onClose}>Đóng</Button>
      </>}
    >
      {follow.isPending ? <Loading /> : follow.isError ? <ListError onRetry={() => follow.refetch()} /> : (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          <Facts min={170}>
            <Fact label="Đề xuất đã đặt mua" value={<b>{fmt(ordered.length)}/{fmt(proposals.length)}</b>} />
            <Fact label="Đề xuất đã nhận hàng" value={<b>{fmt(received.length)}/{fmt(proposals.length)}</b>} />
            <Fact label="Số lượng đề xuất → đặt" value={<>{fmt(proposedQty)} → <b>{fmt(orderedQty)}</b>{differs > 0 && <span className="vb-muted"> ({differs} mặt hàng đặt khác đề xuất)</span>}</>} />
            <Fact label="Từ báo cáo đến khi đặt" value={toOrder == null ? '—' : `trung bình ${fmt(toOrder, 1)} ngày`} />
            <Fact label="Hàng về trễ hơn L" value={arrivedLines.length ? `${fmt(late)}/${fmt(arrivedLines.length)} mặt hàng đã về` : '—'} />
            <Fact label="Đặt gộp thêm" value={extra ? `${fmt(extra)} mặt hàng ngoài đề xuất` : 'Không'} />
          </Facts>
          <DataTable columns={columns} rows={lines.map(l => ({ ...l, id: l.productId }))} density="compact" maxHeight="min(56dvh, 520px)" caption={`Thực hiện báo cáo ${report.code}`} />
          <div className="vb-muted" style={{ fontSize: 13 }}>
            Đơn mua được nối với báo cáo khi bộ phận mua hàng ghi mã {report.code} lúc gửi đơn. Đề xuất chưa có đơn mua nào là "Chưa đặt".
            "Hàng về sau" tính từ lúc lập báo cáo đến lúc lập phiếu nhập, so với thời gian giao hàng L dùng để tính ROP.
          </div>
        </div>
      )}
    </Modal>
  );
}
