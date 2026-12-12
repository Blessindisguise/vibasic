import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from './api';
import type { PurchaseOrderStatus } from './purchasing';
import type { ReceiptStatus } from './receiving';

/** Q3: whether a product's demand can be used for ROP/EOQ. */
export type DemandState = 'normal' | 'insufficientData' | 'slowMoving';

/**
 * Inputs and outputs of one product's ROP/EOQ calculation (NFR "tính giải thích được"), rules Q1–Q12.
 * net = available − ordered (orders received, not issued); daysLeft = net ÷ d.
 */
export interface Basis {
  productId: number; sku: string; productName: string; unit: string; categoryId: number; categoryName: string;
  supplierId: number; supplierName: string; available: number; ordered: number; net: number;
  avgDailyDemand?: number; sigma?: number; leadTimeDays: number; safetyStock?: number;
  orderingCost: number; holdingCost: number; rop?: number; eoq?: number; calculatedAt?: string; daysLeft?: number;
  demandState: DemandState; priority?: Priority;
  /** Ordered from the supplier, not in stock yet (purchase orders "Chờ giao" / "Đang nhập"). For reference: net stock (Q8) does not count it. */
  incoming?: number;
}
export type StockState = 'insufficient' | 'slowMoving' | 'alert' | 'watch' | 'ok';
/** Q12. Proposals are urgent or order; watch lines appear only on the report. */
export type Priority = 'urgent' | 'order' | 'watch';
export const PRIORITY_LABEL: Record<Priority, string> = { urgent: 'Khẩn cấp', order: 'Cần đặt', watch: 'Theo dõi' };
/** A proposal is only a suggestion: pending (Chờ xem xét) → reported (Đã lập báo cáo) or rejected (Không đề xuất); closed by the system. */
export type ProposalStatus = 'pending' | 'reported' | 'rejected' | 'closed';
export const PROPOSAL_STATUS_LABEL: Record<ProposalStatus, string> = {
  pending: 'Chờ xem xét', reported: 'Đã lập báo cáo', rejected: 'Không đề xuất', closed: 'Đã đóng',
};

export interface OverviewRow { basis: Basis; state: StockState; alertDate?: string }
export interface AlertRow { id: number; basis: Basis; currentQuantity: number; ropValue: number; alertDate: string; status: 'open' | 'closed'; closedAt?: string }
export interface ProposalRow {
  id: number; basis: Basis; proposedQuantity: number;
  /** System quantity: baseQuantity = ROP + EOQ − net (Q13), cut to 12 weeks of demand when above it (Q15). */
  originalQuantity: number; baseQuantity: number; eoqValue: number;
  /** The basis the proposal was made on: kept current while pending, frozen once decided. */
  availableQuantity: number; netQuantity: number; ropValue: number; avgDailyDemand?: number; daysLeft?: number;
  /** Q16: why the system cut the quantity to the cap. adjustReason is the manager's own change. */
  adjustBasis?: string; adjustReason?: string;
  proposalDate: string; status: ProposalStatus; priority: Priority;
  /** Who put it in a report or left it out, and when. */
  deciderName?: string; decidedAt?: string; rejectReason?: string;
  reportId?: number; reportCode?: string;
}
export interface DecisionSummary {
  openAlerts: number; pendingProposals: number; insufficient: number; slowMoving: number; lastCalculatedAt?: string;
}

/** Báo cáo đề xuất bổ sung hàng (Q17–Q19): the chosen proposals by supplier, plus "Theo dõi" products to order with them. */
export interface ReportRow { basis: Basis; priority: Priority; daysLeft?: number; proposal?: ProposalRow }
export interface ReportGroup {
  supplierId: number; supplierName: string; phone?: string; address?: string; rows: ReportRow[];
  urgent: number; order: number; watch: number; totalQuantity: number;
}
export interface ReportConstants {
  windowDays: number; z: number; watchDays: number; capDays: number; slowMovingDays: number;
}
export interface ReplenishmentReport {
  generatedAt: string; calculatedAt?: string; demandFrom?: string; demandTo?: string; constants: ReportConstants; groups: ReportGroup[];
}
/** A report the manager made (DX-yymm-nnnn); its content is kept as made. */
/** orderedCount / receivedCount: proposals of the report put on a purchase order placed from it, and those whose goods are in stock. */
export interface ReportListRow {
  id: number; code: string; createdAt: string; creatorName: string; proposalCount: number; supplierCount: number; totalQuantity: number;
  orderedCount: number; receivedCount: number;
}

/** What purchasing did with a report, per product: proposed → ordered (purchase orders citing the report) → received. */
export type FollowUpState = 'notOrdered' | 'ordered' | 'receiving' | 'received' | 'cancelled';
export interface FollowUpOrder {
  id: number; code: string; status: PurchaseOrderStatus; orderDate: string; quantity: number;
  receiptId?: number; receiptCode?: string; receiptStatus?: ReceiptStatus; arrivedAt?: string; received: number;
}
/**
 * proposed: null for a product purchasing added to the order on its own. daysToOrder, daysToArrive: from the report;
 * orderToArrive: from the order to the goods arriving (how long the supplier took, against leadTimeDays).
 */
export interface FollowUpLine {
  productId: number; sku: string; productName: string; unit: string; supplierId: number; supplierName: string; leadTimeDays: number;
  proposed?: number; priority?: Priority; ordered: number; received: number; state: FollowUpState;
  daysToOrder?: number; daysToArrive?: number; orders: FollowUpOrder[];
  proposalId?: number; categoryId: number; orderToArrive?: number;
}
export interface ReportFollowUp { header: ReportListRow; lines: FollowUpLine[] }
/** Hiệu quả đề xuất: each proposal put in a report of the period; extra = products added to those orders without a proposal. */
export interface OutcomeLine { reportId: number; reportCode: string; reportedAt: string; line: FollowUpLine }
export interface ProposalOutcomes { from: string; to: string; lines: OutcomeLine[]; extra: number }

/** A delivery more than half a day over the lead time counts as late. */
export const isLate = (l: FollowUpLine) => l.orderToArrive != null && l.orderToArrive > l.leadTimeDays + 0.5;
/** Ordered at least a day after the report. */
export const orderedLate = (l: FollowUpLine) => l.daysToOrder != null && l.daysToOrder >= 1;
/** What came of a proposal: not ordered, order cancelled, waiting for the goods, or received (short, late, or in full on time). */
export type Outcome = 'notOrdered' | 'cancelled' | 'waiting' | 'short' | 'late' | 'done';
export const OUTCOME: Record<Outcome, { status: 'draft' | 'pending' | 'hold' | 'approved' | 'rejected'; label: string; icon: string }> = {
  notOrdered: { status: 'draft', label: 'Chưa đặt mua', icon: 'clock' },
  cancelled: { status: 'rejected', label: 'Đơn đã hủy', icon: 'ban' },
  waiting: { status: 'pending', label: 'Chờ hàng về', icon: 'truck' },
  short: { status: 'hold', label: 'Giao thiếu', icon: 'triangle-alert' },
  late: { status: 'hold', label: 'Giao trễ', icon: 'clock' },
  done: { status: 'approved', label: 'Nhận đủ, đúng hạn', icon: 'package-check' },
};
export function outcomeOf(l: FollowUpLine): Outcome {
  if (l.state === 'notOrdered' || l.state === 'cancelled') return l.state;
  if (l.state !== 'received') return 'waiting';
  if (l.received < l.ordered) return 'short';
  return isLate(l) ? 'late' : 'done';
}
export interface SavedReport { header: ReportListRow; content: ReplenishmentReport }

export const useOverview = (enabled = true) =>
  useQuery({ queryKey: ['decision', 'overview'], enabled, queryFn: () => api<OverviewRow[]>('/replenishment/overview') });
export const useDecisionSummary = (enabled = true) =>
  useQuery({ queryKey: ['decision', 'summary'], enabled, refetchInterval: 60_000, queryFn: () => api<DecisionSummary>('/replenishment/summary') });
export const useAlerts = (status?: 'open' | 'closed') =>
  useQuery({ queryKey: ['decision', 'alerts', status ?? 'all'], queryFn: () => api<AlertRow[]>(`/alerts${status ? `?status=${status}` : ''}`) });
/** Every pending proposal as it would go into a report, with the "Theo dõi" lines (the Đề xuất screen). */
export const useReplenishmentReport = () =>
  useQuery({ queryKey: ['decision', 'report'], queryFn: () => api<ReplenishmentReport>('/replenishment/report') });
export const useReports = () =>
  useQuery({ queryKey: ['decision', 'reports'], queryFn: () => api<ReportListRow[]>('/replenishment-reports') });
export const useReportFollowUp = (id: number) =>
  useQuery({ queryKey: ['decision', 'reports', id, 'follow-up'], enabled: id > 0, queryFn: () => api<ReportFollowUp>(`/replenishment-reports/${id}/follow-up`) });
export const useProposalOutcomes = (f: { from?: string; to?: string }) =>
  useQuery({
    queryKey: ['decision', 'outcomes', f],
    queryFn: () => api<ProposalOutcomes>(`/reports/proposal-outcomes?${new URLSearchParams(Object.entries(f).filter(([, v]) => v) as [string, string][])}`),
  });
export const useSavedReport = (id: number) =>
  useQuery({ queryKey: ['decision', 'reports', id], queryFn: () => api<SavedReport>(`/replenishment-reports/${id}`) });
export const useProposals = (status?: ProposalStatus) =>
  useQuery({ queryKey: ['decision', 'proposals', status ?? 'all'], queryFn: () => api<ProposalRow[]>(`/proposals${status ? `?status=${status}` : ''}`) });

function useRefresh() {
  const qc = useQueryClient();
  return () => ['decision', 'products', 'dashboard', 'reports'].forEach(k => qc.invalidateQueries({ queryKey: [k] }));
}

export function useRecalculate() {
  const refresh = useRefresh();
  return useMutation({ mutationFn: () => api<DecisionSummary>('/replenishment/recalculate', { method: 'POST' }), onSuccess: refresh });
}
/** Lập báo cáo from the ticked pending proposals; they become "Đã lập báo cáo". */
export function useCreateReport() {
  const refresh = useRefresh();
  return useMutation({ mutationFn: (ids: number[]) => api<ReportListRow>('/proposals/report', { method: 'POST', json: { ids } }), onSuccess: refresh });
}
export function useRejectProposal() {
  const refresh = useRefresh();
  return useMutation({
    mutationFn: ({ id, reason }: { id: number; reason: string }) => api<ProposalRow>(`/proposals/${id}/reject`, { method: 'POST', json: { reason } }),
    onSuccess: refresh,
  });
}
export function useAdjustProposal() {
  const refresh = useRefresh();
  return useMutation({
    mutationFn: ({ id, quantity, reason }: { id: number; quantity: number | null; reason: string }) =>
      api<ProposalRow>(`/proposals/${id}`, { method: 'PUT', json: { quantity, reason } }),
    onSuccess: refresh,
  });
}
