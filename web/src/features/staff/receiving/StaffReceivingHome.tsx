import { useSearchParams } from 'react-router-dom';
import { Segmented } from '../../../app/Segmented';
import { usePurchaseOrders } from '../../../app/purchasing';
import { OpenPurchaseOrders } from '../../receiving/PurchaseOrderList';
import { ReceiptListPage } from '../../receiving/ReceiptListPage';

type Tab = 'don' | 'phieu';

/** Staff "Nhập kho": purchase orders waiting for delivery (a receipt is made from one), and all receipts. */
export function StaffReceivingHome() {
  const [params, setParams] = useSearchParams();
  const tab = (params.get('tab') as Tab) || 'don';
  const open = usePurchaseOrders('open');
  return (
    <div className="vb-stack">
      <Segmented<Tab>
        label="Nhập kho" size="lg" value={tab} onChange={t => setParams({ tab: t }, { replace: true })}
        options={[
          { value: 'don', label: 'Đơn mua chờ giao', count: open.data?.length },
          { value: 'phieu', label: 'Phiếu nhập' },
        ]}
      />
      {tab === 'don' ? <OpenPurchaseOrders /> : <ReceiptListPage role="staff" basePath="/kho/nhap-kho" />}
    </div>
  );
}
