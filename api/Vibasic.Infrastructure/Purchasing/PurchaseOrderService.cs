using Microsoft.EntityFrameworkCore;
using Vibasic.Domain;
using Vibasic.Infrastructure.Catalog;
using Vibasic.Infrastructure.Receiving;

namespace Vibasic.Infrastructure.Purchasing;

public record PurchaseLineInput(string? Sku, int? Quantity);
/// <summary>A purchase order pushed by the purchasing system (đơn mua hàng): what was ordered from one supplier.</summary>
/// <param name="ReportCode">The replenishment report (DX-…) the order was placed from, if any.</param>
public record PurchaseOrderInput(string? ExternalCode, int? SupplierId, DateTime? OrderDate, List<PurchaseLineInput>? Lines,
    DateOnly? ExpectedDate = null, string? Note = null, string? ReportCode = null);

/// <summary>
/// Đơn mua hàng, the input of goods receiving (like sales orders for issuing). Chờ giao → (receipt made) Đang nhập → (receipt
/// approved) Đã nhập; or Đã hủy before any receipt. Each order gets exactly one receipt (<see cref="ReceiptService"/>).
/// </summary>
public class PurchaseOrderService(VibasicDbContext db, IClock clock)
{
    public async Task<PurchaseOrder> RecordAsync(PurchaseOrderInput input)
    {
        var code = CatalogService.Clean(input.ExternalCode)?.ToUpperInvariant();
        var note = CatalogService.Clean(input.Note);
        var lines = input.Lines ?? [];
        var skus = lines.Select(l => CatalogService.Clean(l.Sku)?.ToUpperInvariant()).OfType<string>().ToList();
        var products = await db.Products.Where(p => skus.Contains(p.SKU)).ToDictionaryAsync(p => p.SKU);
        var supplier = input.SupplierId is null ? null : await db.Suppliers.FindAsync(input.SupplierId.Value);
        var orderDate = input.OrderDate ?? clock.UtcNow;

        var v = new Validator()
            .Check(code is { Length: <= 50 }, "externalCode", "Nhập mã đơn mua hàng (tối đa 50 ký tự).")
            .Check(supplier is not null, "supplierId", input.SupplierId is null ? "Chọn nhà cung cấp." : "Nhà cung cấp không có trong danh mục.")
            .Check(input.ExpectedDate is null || input.ExpectedDate >= VnTime.Today(orderDate), "expectedDate", "Ngày giao dự kiến không được trước ngày đặt.")
            .Check(note is null || note.Length <= 500, "note", "Ghi chú tối đa 500 ký tự.")
            .Check(lines.Count > 0, "lines", "Đơn mua cần ít nhất một mặt hàng.");
        if (code is not null && await db.PurchaseOrders.AnyAsync(o => o.ExternalCode == code)) v.Check(false, "externalCode", $"Đơn mua {code} đã được ghi nhận.");

        // From a replenishment report: it must exist, come before the order and propose something of this supplier.
        var reportCode = CatalogService.Clean(input.ReportCode)?.ToUpperInvariant();
        var report = reportCode is null ? null : await db.ReplenishmentReports.SingleOrDefaultAsync(r => r.Code == reportCode);
        v.Check(reportCode is null || report is not null, "reportCode", $"Không có báo cáo đề xuất {reportCode}.");
        if (report is not null)
        {
            v.Check(orderDate >= report.CreatedAt, "reportCode", $"Đơn mua đặt trước khi lập báo cáo {report.Code}.");
            if (supplier is not null && !await db.ReplenishmentProposals.AnyAsync(p => p.ReportId == report.ReportId && p.Product.SupplierId == supplier.SupplierId))
                v.Check(false, "reportCode", $"Báo cáo {report.Code} không có đề xuất nào của {supplier.SupplierName}.");
        }
        for (var i = 0; i < lines.Count; i++)
        {
            var sku = CatalogService.Clean(lines[i].Sku)?.ToUpperInvariant();
            products.TryGetValue(sku ?? "", out var product);
            v.Check(product is not null, $"lines[{i}].sku", $"Không có mặt hàng mã {sku}.")
             .Check(product is null || supplier is null || product.SupplierId == supplier.SupplierId, $"lines[{i}].sku",
                 $"Mặt hàng {sku} không do {supplier?.SupplierName} cung cấp.")
             .Check(lines[i].Quantity is >= 1 and <= ReceiptService.MaxLineQuantity, $"lines[{i}].quantity", "Số lượng từ 1 đến 2.000.")
             .Check(skus.Count(s => s == sku) == 1, $"lines[{i}].sku", $"Mã {sku} lặp lại trong đơn.");
        }
        v.ThrowIfAny();

        var order = new PurchaseOrder
        {
            ExternalCode = code!, SupplierId = supplier!.SupplierId, OrderDate = orderDate, ExpectedDate = input.ExpectedDate,
            Status = PurchaseOrderStatus.Open, Note = note, ReportId = report?.ReportId,
        };
        foreach (var l in lines)
            order.Details.Add(new PurchaseOrderDetail { Product = products[CatalogService.Clean(l.Sku)!.ToUpperInvariant()], Quantity = l.Quantity!.Value });
        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }

    /// <summary>
    /// The purchasing system cancelled the order with the supplier and says so, as it sent the order: only before a receipt
    /// was made from it. The warehouse cannot cancel an order itself.
    /// </summary>
    public async Task<PurchaseOrder> CancelAsync(int id, string? reason)
    {
        var order = await db.PurchaseOrders.SingleOrDefaultAsync(o => o.PurchaseOrderId == id)
            ?? throw new NotFoundException("Không tìm thấy đơn mua hàng.");
        if (order.Status != PurchaseOrderStatus.Open)
            throw new RuleException($"Đơn mua {order.ExternalCode} đang “{Labels<PurchaseOrderStatus>.ToLabel(order.Status)}”, chỉ hủy được đơn còn chờ giao.");
        var text = CatalogService.Clean(reason);
        new Validator()
            .Check(text is { Length: >= ReceiptService.MinReasonLength }, "reason", "Bắt buộc nhập lý do (tối thiểu 5 ký tự).")
            .Check(text is null || text.Length <= 255, "reason", "Lý do tối đa 255 ký tự.")
            .ThrowIfAny();
        order.Status = PurchaseOrderStatus.Cancelled;
        order.CancelReason = text;
        order.CancelledAt = clock.UtcNow;
        await db.SaveChangesAsync();
        return order;
    }
}
