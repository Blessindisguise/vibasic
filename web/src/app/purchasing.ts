import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from './api';
import type { ReceiptStatus } from './receiving';

/**
 * Đơn mua hàng from the purchasing system, the input of receiving (like sales orders for issuing).
 * open = Chờ giao · receiving = Đang nhập (its receipt exists, not approved) · received = Đã nhập · cancelled = Đã hủy.
 * Each order gets exactly one receipt.
 */
export type PurchaseOrderStatus = 'open' | 'receiving' | 'received' | 'cancelled';
export const PURCHASE_STATUS_OPTIONS: { value: PurchaseOrderStatus; label: string }[] = [
  { value: 'open', label: 'Chờ giao' },
  { value: 'receiving', label: 'Đang nhập' },
  { value: 'received', label: 'Đã nhập' },
  { value: 'cancelled', label: 'Đã hủy' },
];
export interface PurchaseLine { productId: number; sku: string; productName: string; unit: string; quantity: number }
export interface PurchaseOrderRow {
  id: number; code: string; supplierId: number; supplierName: string; orderDate: string;
  /** Ngày giao dự kiến (yyyy-mm-dd). */
  expectedDate?: string;
  status: PurchaseOrderStatus; note?: string; totalQuantity: number; lines: PurchaseLine[];
  /** The receipt made from the order, once there is one. */
  receiptId?: number; receiptCode?: string; receiptStatus?: ReceiptStatus;
  cancelReason?: string; cancelledAt?: string;
  /** The replenishment report (DX-…) purchasing placed the order from, if any. */
  reportId?: number; reportCode?: string;
}

/** Search an order by its code, supplier, products and its receipt — not by its free-text note. */
export const purchaseOrderSearchFields = (o: PurchaseOrderRow) =>
  [o.code, o.supplierName, o.receiptCode, ...o.lines.flatMap(l => [l.sku, l.productName])];
export const PURCHASE_SEARCH_PLACEHOLDER = 'Mã đơn mua, nhà cung cấp, SKU, tên hàng, mã phiếu nhập';

export const usePurchaseOrders = (status?: PurchaseOrderStatus) => useQuery({
  queryKey: ['purchase-orders', status ?? 'all'],
  queryFn: () => api<PurchaseOrderRow[]>(`/purchase-orders${status ? `?status=${status}` : ''}`),
});
export const usePurchaseOrder = (id: number) => useQuery({
  queryKey: ['purchase-orders', 'detail', id], enabled: id > 0, queryFn: () => api<PurchaseOrderRow>(`/purchase-orders/${id}`),
});

/** The purchasing system cancelled the order (the manager records it): only before a receipt was made from it. */
export function useCancelPurchaseOrder() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, reason }: { id: number; reason: string }) =>
      api<PurchaseOrderRow>(`/purchase-orders/${id}/cancel`, { method: 'POST', json: { reason } }),
    onSuccess: () => ['purchase-orders', 'products', 'decision'].forEach(k => qc.invalidateQueries({ queryKey: [k] })),
  });
}
