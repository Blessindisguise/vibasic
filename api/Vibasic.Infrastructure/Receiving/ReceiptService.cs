using Microsoft.EntityFrameworkCore;
using Vibasic.Domain;

namespace Vibasic.Infrastructure.Receiving;

/// <param name="ProductId">A product of the purchase order.</param>
/// <param name="ReceivedQuantity">Số lượng thực nhận (đạt + không đạt); 0 = the supplier did not deliver this product (no lot).</param>
/// <param name="FailedQuantity">Số lượng không đạt kiểm định; becomes a separate "Tạm cách ly" lot.</param>
/// <param name="Note">Ghi chú chênh lệch, required when what was received differs from what was ordered (UC_04 4.1).</param>
/// <param name="DefectDescription">Mô tả lỗi; becomes the abnormal report of the quarantined lot at submission (UC_05 step 3).</param>
public record ReceiptLineInput(int? ProductId, int? ReceivedQuantity, int? FailedQuantity, string? Note, string? DefectDescription);
/// <param name="PurchaseOrderId">Đơn mua hàng the goods were delivered for: every receipt is made from one, and only one receipt per order.</param>
/// <param name="DeliveryNoteNo">Số chứng từ giao hàng của nhà cung cấp (N2).</param>
public record ReceiptInput(int? PurchaseOrderId, string? Note, List<ReceiptLineInput>? Lines, string? DeliveryNoteNo = null);

/// <summary>
/// Goods receipt workflow: UC_04 (lập phiếu, tạo lô và mã định danh), UC_05 (xác nhận, gửi duyệt) and the receipt half of UC_10.
/// <list type="bullet">
/// <item>Made from a purchase order: supplier and products come from it, staff check what arrived against what was ordered.
/// The order goes Chờ giao → Đang nhập (receipt made) → Đã nhập (receipt approved).</item>
/// <item>Đang nhập kho → (submit) Chờ duyệt → (approve) Đã duyệt | (reject) Từ chối → (edit, submit) Chờ duyệt.</item>
/// <item>Per product, passed goods form a "Bình thường" lot and failed goods a "Tạm cách ly" lot on the same receipt.</item>
/// <item>Lots hold no stock (QuantityOnHand = 0, items "Chờ nhập") until the receipt is approved.</item>
/// </list>
/// </summary>
public class ReceiptService(VibasicDbContext db, CodeGenerator codes, IClock clock, Decision.ReplenishmentService replenish)
{
    /// <summary>Upper bound per line; item serials are 4 digits per SKU per month.</summary>
    public const int MaxLineQuantity = 2_000;
    public const int MinReasonLength = 5;

    private sealed record Line(Product Product, int Passed, int Failed, int? DocumentQuantity, string? Note, string? Defect);

    // ---------------- UC_04: lập phiếu ----------------

    public async Task<GoodsReceipt> CreateAsync(ReceiptInput input, int userId)
    {
        if (input.PurchaseOrderId is null)
            throw new ValidationException(new Dictionary<string, string> { ["purchaseOrderId"] = "Chọn đơn mua hàng cần nhập kho." });
        var order = await LoadOrderAsync(input.PurchaseOrderId.Value);
        if (order.Status == PurchaseOrderStatus.Cancelled)
            throw new RuleException($"Đơn mua {order.ExternalCode} đã hủy, không nhập kho theo đơn này được.");
        if (order.Status != PurchaseOrderStatus.Open)
            throw new RuleException($"Đơn mua {order.ExternalCode} đã có phiếu nhập {order.Receipt?.Code}. Mỗi đơn mua chỉ lập một phiếu nhập.");
        var (note, deliveryNote, lines) = ValidateLines(input, order);
        var now = clock.UtcNow;
        var receipt = new GoodsReceipt
        {
            Code = await codes.NextDocumentAsync(CodeGenerator.Receipt, now), SupplierId = order.SupplierId, ReceiptDate = now,
            CreatedBy = userId, Status = ReceiptStatus.Receiving, Note = note, DeliveryNoteNo = deliveryNote, PurchaseOrder = order,
        };
        foreach (var line in lines) await AddLotsAsync(receipt, line, now);
        order.Status = PurchaseOrderStatus.Receiving;
        db.GoodsReceipts.Add(receipt);
        await db.SaveChangesAsync();
        return receipt;
    }

    /// <summary>
    /// Edit while "Đang nhập kho" or after "Từ chối" (UC_05 5.1), against the same purchase order. A product whose passed/failed
    /// quantities are unchanged keeps its lots and printed codes; otherwise its lots are replaced and new labels must be printed.
    /// </summary>
    public async Task<GoodsReceipt> UpdateAsync(int id, ReceiptInput input)
    {
        var receipt = await LoadAsync(id);
        EnsureEditable(receipt);
        if (receipt.PurchaseOrderId is null)
            throw new RuleException($"Phiếu {receipt.Code} lập trước khi có đơn mua hàng nên không sửa được. Lập phiếu mới từ đơn mua.");
        if (input.PurchaseOrderId is not null && input.PurchaseOrderId != receipt.PurchaseOrderId)
            throw new RuleException($"Phiếu {receipt.Code} lập theo đơn mua {receipt.PurchaseOrder!.ExternalCode}, không đổi sang đơn khác được.");
        var (note, deliveryNote, lines) = ValidateLines(input, await LoadOrderAsync(receipt.PurchaseOrderId.Value));
        var now = clock.UtcNow;
        receipt.Note = note;
        receipt.DeliveryNoteNo = deliveryNote;

        var reports = await db.AbnormalReports.Include(a => a.Items).Where(a => a.ReceiptDetail.ReceiptId == id).ToListAsync();
        var old = receipt.Details.GroupBy(d => d.ProductId).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var line in lines)
        {
            if (old.Remove(line.Product.ProductId, out var lots))
            {
                var normal = lots.SingleOrDefault(d => d.Status == LotStatus.Normal);
                var quarantined = lots.SingleOrDefault(d => d.Status == LotStatus.Quarantined);
                if ((normal?.Quantity ?? 0) == line.Passed && (quarantined?.Quantity ?? 0) == line.Failed)
                {
                    ApplyNotes(normal, quarantined, line);
                    continue;
                }
                RemoveLots(receipt, lots, reports);
            }
            await AddLotsAsync(receipt, line, now);
        }
        foreach (var lots in old.Values) RemoveLots(receipt, lots, reports);
        await db.SaveChangesAsync();
        return receipt;
    }

    // ---------------- UC_05: xác nhận nhập kho, gửi duyệt ----------------

    /// <summary>Staff confirm the goods are labelled and shelved; one abnormal report per quarantined lot is filed (UC_05 step 3).</summary>
    public async Task<GoodsReceipt> SubmitAsync(int id, int userId)
    {
        var receipt = await LoadAsync(id);
        EnsureEditable(receipt);
        if (receipt.Details.Count == 0) throw new RuleException($"Phiếu {receipt.Code} chưa có mặt hàng nào.");
        var now = clock.UtcNow;

        var reports = await db.AbnormalReports.Include(a => a.Items).Where(a => a.ReceiptDetail.ReceiptId == id).ToListAsync();
        foreach (var lot in receipt.Details.Where(d => d.Status == LotStatus.Quarantined))
        {
            var report = reports.SingleOrDefault(a => a.ReceiptDetailId == lot.ReceiptDetailId);
            if (report is null)
            {
                report = new AbnormalReport
                {
                    Code = await codes.NextDocumentAsync(CodeGenerator.Abnormal, now), ReceiptDetail = lot, SourceType = AbnormalSource.Receipt,
                    CreatedBy = userId, CreatedAt = now, Status = ApprovalStatus.Pending, Scope = ReportScope.Lot,
                };
                // The failed lot holds only the items that did not pass.
                report.Items.AddRange(lot.Items.Select(i => new AbnormalReportItem { Item = i }));
                db.AbnormalReports.Add(report);
            }
            report.Description = lot.Note ?? "Không đạt kiểm định khi nhập kho.";
            report.Quantity = lot.Quantity;
        }

        receipt.Status = ReceiptStatus.Pending;
        receipt.SubmittedAt = now;
        receipt.ApprovedBy = null;
        receipt.ApprovedAt = null;
        await db.SaveChangesAsync();
        return receipt;
    }

    // ---------------- UC_10: duyệt / từ chối phiếu nhập ----------------

    /// <summary>Records the approver and puts every lot of the receipt into stock (quarantined lots stay unavailable).</summary>
    public async Task<GoodsReceipt> ApproveAsync(int id, int managerId)
    {
        var receipt = await LoadAsync(id);
        EnsurePending(receipt);
        foreach (var lot in receipt.Details)
        {
            lot.QuantityOnHand = lot.Quantity;
            foreach (var item in lot.Items.Where(i => i.Status == ItemStatus.Incoming)) item.Status = ItemStatus.InStock;
        }
        receipt.Status = ReceiptStatus.Approved;
        receipt.ApprovedBy = managerId;
        receipt.ApprovedAt = clock.UtcNow;
        if (receipt.PurchaseOrder is not null) receipt.PurchaseOrder.Status = PurchaseOrderStatus.Received;
        await db.SaveChangesAsync();
        await replenish.CheckAsync(receipt.Details.Select(d => d.ProductId));
        return receipt;
    }

    public async Task<GoodsReceipt> RejectAsync(int id, string? reason, int managerId)
    {
        var receipt = await LoadAsync(id);
        EnsurePending(receipt);
        var text = RequireReason(reason);
        receipt.Status = ReceiptStatus.Rejected;
        receipt.RejectReason = text;
        receipt.ApprovedBy = managerId;
        receipt.ApprovedAt = clock.UtcNow;
        await db.SaveChangesAsync();
        return receipt;
    }

    /// <summary>
    /// Hủy duyệt: the manager takes an approval back while the stock it recorded is untouched (no item reserved, issued, counted or
    /// adjusted). Stock is removed again, the abnormal reports of the receipt return to "Chờ duyệt" with their lots "Tạm cách ly",
    /// and the receipt goes back to "Chờ duyệt" so it can be approved again or rejected for the staff to edit.
    /// </summary>
    public async Task<GoodsReceipt> RevokeAsync(int id, string? reason, int managerId)
    {
        var receipt = await LoadAsync(id);
        if (receipt.Status != ReceiptStatus.Approved)
            throw new RuleException($"Phiếu {receipt.Code} đang ở trạng thái “{Labels<ReceiptStatus>.ToLabel(receipt.Status)}”, chưa duyệt nên không có gì để hủy.");
        RequireReason(reason);
        if (await RevokeBlockAsync(receipt) is { } block) throw new RuleException(block);
        var lotIds = receipt.Details.Select(d => d.ReceiptDetailId).ToList();
        var reports = await db.AbnormalReports.Where(a => lotIds.Contains(a.ReceiptDetailId)).ToListAsync();

        foreach (var report in reports)
        {
            report.Status = ApprovalStatus.Pending;
            report.RejectReason = null;
            report.ApprovedBy = null;
            report.ApprovedAt = null;
            report.HandlingMethod = null;
            report.HandlingStatus = null;
            report.HandledBy = null;
            report.HandlingStartedAt = null;
            report.HandledAt = null;
            receipt.Details.Single(d => d.ReceiptDetailId == report.ReceiptDetailId).Status = LotStatus.Quarantined;
        }
        foreach (var lot in receipt.Details)
        {
            lot.QuantityOnHand = 0;
            foreach (var item in lot.Items) item.Status = ItemStatus.Incoming;
        }
        receipt.Status = ReceiptStatus.Pending;
        receipt.ApprovedBy = null;
        receipt.ApprovedAt = null;
        if (receipt.PurchaseOrder is not null) receipt.PurchaseOrder.Status = PurchaseOrderStatus.Receiving;
        await db.SaveChangesAsync();
        await replenish.CheckAsync(receipt.Details.Select(d => d.ProductId));
        return receipt;
    }

    /// <summary>Why the approval of this receipt can no longer be taken back; null while it still can (or it is not approved).</summary>
    public async Task<string?> RevokeBlockAsync(int id) => await RevokeBlockAsync(await LoadAsync(id));

    /// <summary>
    /// Hủy duyệt is possible only while the stock the receipt recorded is untouched. Once any item of it was reserved, issued,
    /// written off or set aside, its lots were put in a stocktake plan, or an abnormal report was filed on them after receiving,
    /// later documents depend on that stock and the approval stays.
    /// </summary>
    private async Task<string?> RevokeBlockAsync(GoodsReceipt receipt)
    {
        if (receipt.Status != ReceiptStatus.Approved) return null;
        var lotIds = receipt.Details.Select(d => d.ReceiptDetailId).ToList();
        var used = receipt.Details.FirstOrDefault(d => d.QuantityOnHand != d.Quantity
            || d.Items.Any(i => i.Status != ItemStatus.InStock || i.IssueDetailId != null));
        if (used is not null)
            return $"Hàng của lô {used.LotCode} đã được giữ chỗ, xuất kho hoặc điều chỉnh tồn, nên không hủy duyệt phiếu {receipt.Code} được nữa.";
        var plan = await db.StocktakePlanDetails.Where(p => lotIds.Contains(p.ReceiptDetailId)).Select(p => p.Plan.Code).FirstOrDefaultAsync()
            ?? await db.StocktakeDetails.Where(s => lotIds.Contains(s.ReceiptDetailId)).Select(s => s.Stocktake.Code).FirstOrDefaultAsync();
        if (plan is not null)
            return $"Lô của phiếu {receipt.Code} đã nằm trong kiểm kê {plan}, không hủy duyệt được nữa.";
        var report = await db.AbnormalReports.Where(a => lotIds.Contains(a.ReceiptDetailId) && a.SourceType != AbnormalSource.Receipt)
            .Select(a => a.Code).FirstOrDefaultAsync();
        if (report is not null)
            return $"Lô của phiếu {receipt.Code} đã có biên bản {report} lập sau khi nhập kho, không hủy duyệt được nữa.";
        var handled = await db.AbnormalReports.Where(a => lotIds.Contains(a.ReceiptDetailId)
                && (a.HandlingStatus == HandlingStatus.InProgress || a.HandlingStatus == HandlingStatus.Done))
            .Select(a => a.Code).FirstOrDefaultAsync();
        if (handled is not null)
            return $"Biên bản {handled} của phiếu {receipt.Code} đã có nhân viên nhận xử lý, không hủy duyệt được nữa.";
        return null;
    }

    // ---------------- helpers ----------------

    private static string RequireReason(string? reason)
    {
        var text = Catalog.CatalogService.Clean(reason);
        new Validator()
            .Check(text is { Length: >= MinReasonLength }, "reason", $"Bắt buộc nhập lý do (tối thiểu {MinReasonLength} ký tự).")
            .Check(text is null || text.Length <= 255, "reason", "Lý do tối đa 255 ký tự.")
            .ThrowIfAny();
        return text!;
    }

    private async Task<GoodsReceipt> LoadAsync(int id) =>
        await db.GoodsReceipts
            .Include(r => r.Details).ThenInclude(d => d.Items)
            .Include(r => r.Details).ThenInclude(d => d.Product)
            .Include(r => r.PurchaseOrder)
            .SingleOrDefaultAsync(r => r.ReceiptId == id)
        ?? throw new NotFoundException("Không tìm thấy phiếu nhập.");

    private static void EnsureEditable(GoodsReceipt r)
    {
        if (r.Status is not (ReceiptStatus.Receiving or ReceiptStatus.Rejected))
            throw new RuleException($"Phiếu {r.Code} đang ở trạng thái “{Labels<ReceiptStatus>.ToLabel(r.Status)}”, không sửa hoặc gửi lại được.");
    }

    private static void EnsurePending(GoodsReceipt r)
    {
        if (r.Status != ReceiptStatus.Pending)
            throw new RuleException($"Phiếu {r.Code} đang ở trạng thái “{Labels<ReceiptStatus>.ToLabel(r.Status)}”, không còn chờ duyệt.");
    }

    private async Task<PurchaseOrder> LoadOrderAsync(int id) =>
        await db.PurchaseOrders
            .Include(o => o.Details).ThenInclude(d => d.Product)
            .Include(o => o.Receipt)
            .SingleOrDefaultAsync(o => o.PurchaseOrderId == id)
        ?? throw new NotFoundException("Không tìm thấy đơn mua hàng.");

    /// <summary>
    /// The receipt lines checked against the purchase order (UC_04 4.1): only its products, each once; what was received may
    /// differ from what was ordered, but the difference must be explained — per line, or in the receipt note for a product not
    /// delivered at all (left out, or received 0). Lines received 0 make no lot.
    /// </summary>
    private static (string? note, string? deliveryNote, List<Line> lines) ValidateLines(ReceiptInput input, PurchaseOrder order)
    {
        var v = new Validator();
        var note = Catalog.CatalogService.Clean(input.Note);
        var deliveryNote = Catalog.CatalogService.Clean(input.DeliveryNoteNo);
        v.Check(deliveryNote is null || deliveryNote.Length <= 50, "deliveryNoteNo", "Số chứng từ tối đa 50 ký tự.");
        v.Check(note is null || note.Length <= 255, "note", "Ghi chú tối đa 255 ký tự.");

        var raw = input.Lines ?? [];
        var ordered = order.Details.ToDictionary(d => d.ProductId);
        var lines = new List<Line>();
        var seen = new HashSet<int>();
        for (var i = 0; i < raw.Count; i++)
        {
            var l = raw[i];
            var key = $"lines[{i}].";
            var received = l.ReceivedQuantity;
            var failed = l.FailedQuantity ?? 0;
            var lineNote = Catalog.CatalogService.Clean(l.Note);
            var defect = Catalog.CatalogService.Clean(l.DefectDescription);
            ordered.TryGetValue(l.ProductId ?? 0, out var od);

            v.Check(l.ProductId is not null, key + "productId", "Chọn mặt hàng.")
             .Check(l.ProductId is null || od is not null, key + "productId", $"Mặt hàng này không có trong đơn mua {order.ExternalCode}.")
             .Check(od is null || seen.Add(od.ProductId), key + "productId", "Mặt hàng này đã có ở dòng trên. Gộp số lượng vào một dòng.")
             .Check(received is >= 0 and <= MaxLineQuantity, key + "receivedQuantity", "Số thực nhận từ 0 đến 2.000 (0 nếu nhà cung cấp chưa giao).")
             .Check(failed >= 0 && (received is null || failed <= received), key + "failedQuantity", "Số không đạt từ 0 đến số thực nhận.")
             .Check(failed == 0 || defect is { Length: >= MinReasonLength }, key + "defectDescription",
                 $"Mô tả lỗi của hàng không đạt (tối thiểu {MinReasonLength} ký tự) để lập biên bản bất thường.")
             .Check(defect is null || defect.Length <= 500, key + "defectDescription", "Mô tả lỗi tối đa 500 ký tự.")
             .Check(lineNote is null || lineNote.Length <= 255, key + "note", "Ghi chú tối đa 255 ký tự.");
            // A difference from the order must be explained. With nothing passed the defect description covers it; with nothing
            // received, the receipt note does (checked below).
            var passed = (received ?? 0) - failed;
            v.Check(od is null || received is null or 0 || received == od.Quantity || passed <= 0 || lineNote is not null,
                key + "note", $"Số thực nhận khác số đặt mua ({od?.Quantity}): ghi chú chênh lệch (thiếu hay dư, lý do).");

            if (od is not null && received is > 0)
                lines.Add(new Line(od.Product, passed, failed, received == od.Quantity ? null : od.Quantity, lineNote, defect));
        }
        v.Check(lines.Count > 0, "lines", "Nhập số thực nhận cho ít nhất một mặt hàng của đơn mua.");
        var missing = order.Details.Where(d => lines.All(x => x.Product.ProductId != d.ProductId)).Select(d => d.Product.SKU).ToList();
        v.Check(missing.Count == 0 || lines.Count == 0 || note is not null, "note",
            $"Chưa nhận {string.Join(", ", missing)} của đơn mua: ghi lý do ở Ghi chú phiếu.");
        v.ThrowIfAny();
        return (note, deliveryNote, lines);
    }

    private async Task AddLotsAsync(GoodsReceipt receipt, Line line, DateTime now)
    {
        if (line.Passed > 0)
            receipt.Details.Add(await NewLotAsync(line.Product, line.Passed, LotStatus.Normal, line.DocumentQuantity, line.Note, now));
        if (line.Failed > 0)
            receipt.Details.Add(await NewLotAsync(line.Product, line.Failed, LotStatus.Quarantined,
                line.Passed > 0 ? null : line.DocumentQuantity, line.Defect, now));
    }

    private async Task<GoodsReceiptDetail> NewLotAsync(Product product, int quantity, LotStatus status, int? documentQuantity, string? note, DateTime now)
    {
        var lot = new GoodsReceiptDetail
        {
            Product = product, ProductId = product.ProductId, LotCode = await codes.NextLotAsync(now),
            Quantity = quantity, QuantityOnHand = 0, Status = status, DocumentQuantity = documentQuantity, Note = note,
        };
        var (head, first) = await codes.ReserveSerialsAsync(product.SKU, now, quantity);
        for (var i = 0; i < quantity; i++)
            lot.Items.Add(new StockItem { SerialCode = head + (first + i).ToString("D4"), Status = ItemStatus.Incoming });
        return lot;
    }

    private static void ApplyNotes(GoodsReceiptDetail? normal, GoodsReceiptDetail? quarantined, Line line)
    {
        if (normal is not null) { normal.DocumentQuantity = line.DocumentQuantity; normal.Note = line.Note; }
        if (quarantined is not null)
        {
            quarantined.Note = line.Defect;
            quarantined.DocumentQuantity = normal is null ? line.DocumentQuantity : null;
        }
    }

    private void RemoveLots(GoodsReceipt receipt, List<GoodsReceiptDetail> lots, List<AbnormalReport> reports)
    {
        foreach (var lot in lots)
        {
            db.AbnormalReports.RemoveRange(reports.Where(a => a.ReceiptDetailId == lot.ReceiptDetailId));
            db.StockItems.RemoveRange(lot.Items);
            receipt.Details.Remove(lot);
            db.GoodsReceiptDetails.Remove(lot);
        }
    }
}
