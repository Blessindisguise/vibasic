using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Vibasic.Api.Auth;
using Vibasic.Domain;
using Vibasic.Infrastructure;
using Vibasic.Infrastructure.Abnormal;
using Vibasic.Infrastructure.Purchasing;
using Vibasic.Infrastructure.Receiving;

namespace Vibasic.Api.Controllers;

public record ReasonInput(string? Reason);

/// <param name="HandlingPlan">Mô tả hướng xử lý: the staff proposal while pending, the manager's once approved.</param>
/// <param name="HandlingStatus">Set once approved: Chờ xử lý / Đang xử lý / Đã xử lý.</param>
public record ReportRow(int Id, string Code, int ReceiptDetailId, string LotCode, string Sku, string ProductName, string Unit,
    AbnormalSource SourceType, string Description, int Quantity, ApprovalStatus Status, int CreatedBy, string CreatorName, DateTime CreatedAt,
    string? ApproverName, DateTime? ApprovedAt, string? RejectReason, int ReceiptId, string ReceiptCode, ReceiptStatus ReceiptStatus,
    int? IssueId, ReportScope Scope, string SupplierName,
    HandlingMethod? HandlingMethod, string? HandlingPlan, HandlingStatus? HandlingStatus,
    int? HandlerId, string? HandlerName, DateTime? HandlingStartedAt, DateTime? HandledAt);

public static class ReportQueries
{
    public static IQueryable<ReportRow> Rows(this IQueryable<AbnormalReport> source) => source.Select(a => new ReportRow(
        a.ReportId, a.Code, a.ReceiptDetailId, a.ReceiptDetail.LotCode, a.ReceiptDetail.Product.SKU, a.ReceiptDetail.Product.ProductName,
        a.ReceiptDetail.Product.Unit, a.SourceType, a.Description, a.Quantity, a.Status, a.CreatedBy, a.Creator.FullName, a.CreatedAt,
        a.Approver != null ? a.Approver.FullName : null, a.ApprovedAt, a.RejectReason,
        a.ReceiptDetail.ReceiptId, a.ReceiptDetail.Receipt.Code, a.ReceiptDetail.Receipt.Status, a.IssueId, a.Scope,
        a.ReceiptDetail.Receipt.Supplier.SupplierName,
        a.HandlingMethod, a.HandlingPlan, a.HandlingStatus, a.HandledBy, a.Handler != null ? a.Handler.FullName : null,
        a.HandlingStartedAt, a.HandledAt));
}

/// <summary>UC_04–06 (staff) and UC_10 for receipts (manager).</summary>
[ApiController]
[Route("api/receipts")]
[Authorize]
public class ReceiptsController(VibasicDbContext db, ReceiptService receipts) : ControllerBase
{
    /// <param name="PurchaseOrderCode">Đơn mua hàng the receipt was made from (null only on receipts made before purchase orders).</param>
    public record ReceiptRow(int Id, string Code, DateTime ReceiptDate, DateTime? SubmittedAt, int SupplierId, string SupplierName,
        int CreatedBy, string CreatorName, string? ApproverName, DateTime? ApprovedAt, ReceiptStatus Status,
        int ProductCount, int TotalQuantity, int LotCount, int PendingReports, string? RejectReason, string? DeliveryNoteNo,
        int? PurchaseOrderId, string? PurchaseOrderCode);

    /// <param name="DocumentQuantity">Quantity ordered for the product, kept on the lot when it differs from what was received.</param>
    public record LotRow(int Id, string LotCode, int ProductId, string Sku, string ProductName, string Unit,
        int Quantity, int QuantityOnHand, LotStatus Status, int? DocumentQuantity, string? Note);

    /// <summary>One product of the purchase order against what this receipt took in (Đối chiếu đơn mua).</summary>
    /// <param name="Received">Passed + failed; 0 when the supplier did not deliver it.</param>
    /// <param name="Note">Ghi chú chênh lệch of the product (on its passed lot).</param>
    public record OrderCheck(int ProductId, string Sku, string ProductName, string Unit, int Ordered, int Received, int Passed, int Failed, string? Note);

    /// <param name="RevokeBlock">Approved receipt whose stock is already in use: why "Hủy duyệt" is no longer possible.</param>
    /// <param name="OrderLines">Each product of the purchase order with what was received; empty for receipts without an order.</param>
    public record ReceiptView(ReceiptRow Header, string? Note, List<LotRow> Lots, List<ReportRow> Reports, string? RevokeBlock,
        List<OrderCheck> OrderLines);

    public record LabelLot(string LotCode, string Sku, string ProductName, string Unit, LotStatus Status, int Quantity, List<string> Serials);
    public record LabelSheet(string Code, string SupplierName, DateTime ReceiptDate, List<LabelLot> Lots);

    /// <param name="from">Local date (yyyy-mm-dd), inclusive.</param>
    /// <param name="to">Local date (yyyy-mm-dd), inclusive.</param>
    [HttpGet]
    public async Task<List<ReceiptRow>> List(ReceiptStatus? status, int? supplierId, DateOnly? from, DateOnly? to)
    {
        var q = db.GoodsReceipts.AsQueryable();
        if (status is not null) q = q.Where(r => r.Status == status);
        if (supplierId is not null) q = q.Where(r => r.SupplierId == supplierId);
        if (from is not null) { var f = VnTime.ToUtc(from.Value.ToDateTime(TimeOnly.MinValue)); q = q.Where(r => r.ReceiptDate >= f); }
        if (to is not null) { var t = VnTime.ToUtc(to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue)); q = q.Where(r => r.ReceiptDate < t); }
        return await Rows(q.OrderByDescending(r => r.ReceiptDate).Take(500)).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ReceiptView>> Get(int id)
    {
        var header = await Rows(db.GoodsReceipts.Where(r => r.ReceiptId == id)).SingleOrDefaultAsync();
        if (header is null) return Problem(statusCode: 404, title: "Không tìm thấy phiếu nhập.");
        var note = await db.GoodsReceipts.Where(r => r.ReceiptId == id).Select(r => r.Note).SingleAsync();
        var lots = await db.GoodsReceiptDetails.Where(d => d.ReceiptId == id)
            .OrderBy(d => d.Product.SKU).ThenBy(d => d.ReceiptDetailId)
            .Select(d => new LotRow(d.ReceiptDetailId, d.LotCode, d.ProductId, d.Product.SKU, d.Product.ProductName, d.Product.Unit,
                d.Quantity, d.QuantityOnHand, d.Status, d.DocumentQuantity, d.Note))
            .ToListAsync();
        var reports = await db.AbnormalReports.Where(a => a.ReceiptDetail.ReceiptId == id).OrderBy(a => a.Code).Rows().ToListAsync();
        var block = header.Status == ReceiptStatus.Approved ? await receipts.RevokeBlockAsync(id) : null;
        var ordered = header.PurchaseOrderId is null ? [] : await db.PurchaseOrderDetails
            .Where(d => d.PurchaseOrderId == header.PurchaseOrderId).OrderBy(d => d.Product.SKU)
            .Select(d => new { d.ProductId, d.Product.SKU, d.Product.ProductName, d.Product.Unit, d.Quantity })
            .ToListAsync();
        // The failed lot of a product is the one its receiving report was filed for; before approval lots keep the status they
        // were made with ("Tạm cách ly"), afterwards decisions may lock or release them, so the report is what tells.
        var failedLots = reports.Where(r => r.SourceType == AbnormalSource.Receipt).Select(r => r.ReceiptDetailId).ToHashSet();
        bool Failed(LotRow l) => failedLots.Contains(l.Id) || header.Status != ReceiptStatus.Approved && l.Status == LotStatus.Quarantined;
        var orderLines = ordered.Select(o =>
        {
            var mine = lots.Where(l => l.ProductId == o.ProductId).ToList();
            var passedLot = mine.FirstOrDefault(l => !Failed(l));
            var received = mine.Sum(l => l.Quantity);
            var passed = passedLot?.Quantity ?? 0;
            return new OrderCheck(o.ProductId, o.SKU, o.ProductName, o.Unit, o.Quantity, received, passed, received - passed, passedLot?.Note);
        }).ToList();
        return new ReceiptView(header, note, lots, reports, block, orderLines);
    }

    /// <summary>UC_04 step 8: lot and item barcodes for printing.</summary>
    [HttpGet("{id:int}/labels")]
    public async Task<ActionResult<LabelSheet>> Labels(int id)
    {
        var r = await db.GoodsReceipts.Where(x => x.ReceiptId == id)
            .Select(x => new { x.Code, x.Supplier.SupplierName, x.ReceiptDate }).SingleOrDefaultAsync();
        if (r is null) return Problem(statusCode: 404, title: "Không tìm thấy phiếu nhập.");
        var lots = await db.GoodsReceiptDetails.Where(d => d.ReceiptId == id)
            .OrderBy(d => d.Product.SKU).ThenBy(d => d.ReceiptDetailId)
            .Select(d => new LabelLot(d.LotCode, d.Product.SKU, d.Product.ProductName, d.Product.Unit, d.Status, d.Quantity,
                d.Items.OrderBy(i => i.SerialCode).Select(i => i.SerialCode).ToList()))
            .ToListAsync();
        return new LabelSheet(r.Code, r.SupplierName, r.ReceiptDate, lots);
    }

    [HttpPost, Authorize(Policy = Policies.Staff)]
    public async Task<ReceiptView> Create(ReceiptInput input) => await View((await receipts.CreateAsync(input, User.UserId())).ReceiptId);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
    public async Task<ReceiptView> Update(int id, ReceiptInput input) => await View((await receipts.UpdateAsync(id, input)).ReceiptId);

    [HttpPost("{id:int}/submit"), Authorize(Policy = Policies.Staff)]
    public async Task<ReceiptView> Submit(int id) => await View((await receipts.SubmitAsync(id, User.UserId())).ReceiptId);

    [HttpPost("{id:int}/approve"), Authorize(Policy = Policies.Manager)]
    public async Task<ReceiptView> Approve(int id) => await View((await receipts.ApproveAsync(id, User.UserId())).ReceiptId);

    [HttpPost("{id:int}/reject"), Authorize(Policy = Policies.Manager)]
    public async Task<ReceiptView> Reject(int id, ReasonInput input) => await View((await receipts.RejectAsync(id, input.Reason, User.UserId())).ReceiptId);

    [HttpPost("{id:int}/revoke"), Authorize(Policy = Policies.Manager)]
    public async Task<ReceiptView> Revoke(int id, ReasonInput input) => await View((await receipts.RevokeAsync(id, input.Reason, User.UserId())).ReceiptId);

    private async Task<ReceiptView> View(int id) => (await Get(id)).Value!;

    private IQueryable<ReceiptRow> Rows(IQueryable<GoodsReceipt> source) => source.Select(r => new ReceiptRow(
        r.ReceiptId, r.Code, r.ReceiptDate, r.SubmittedAt, r.SupplierId, r.Supplier.SupplierName, r.CreatedBy, r.Creator.FullName,
        r.Approver != null ? r.Approver.FullName : null, r.ApprovedAt, r.Status,
        r.Details.Select(d => d.ProductId).Distinct().Count(), r.Details.Sum(d => d.Quantity), r.Details.Count(),
        db.AbnormalReports.Count(a => a.ReceiptDetail.ReceiptId == r.ReceiptId && a.Status == ApprovalStatus.Pending),
        r.RejectReason, r.DeliveryNoteNo, r.PurchaseOrderId, r.PurchaseOrder != null ? r.PurchaseOrder.ExternalCode : null));
}

/// <summary>
/// Đơn mua hàng: the input of receiving, pushed by the purchasing system (like sales orders for issuing). Staff list the
/// orders waiting for delivery to make their receipt; the manager follows them. Orders and their cancellation both come
/// from the purchasing system: nobody in the warehouse cancels one.
/// </summary>
[ApiController]
[Route("api/purchase-orders")]
[Authorize]
public class PurchaseOrdersController(VibasicDbContext db, PurchaseOrderService orders) : ControllerBase
{
    public record LineRow(int ProductId, string Sku, string ProductName, string Unit, int Quantity);
    /// <param name="ReceiptId">The receipt made from the order, once there is one.</param>
    /// <param name="ReportCode">The replenishment report (DX-…) the order was placed from, if any.</param>
    public record OrderRow(int Id, string Code, int SupplierId, string SupplierName, DateTime OrderDate, DateOnly? ExpectedDate,
        PurchaseOrderStatus Status, string? Note, int TotalQuantity, List<LineRow> Lines,
        int? ReceiptId, string? ReceiptCode, ReceiptStatus? ReceiptStatus, string? CancelReason, DateTime? CancelledAt,
        int? ReportId, string? ReportCode);

    [HttpGet]
    public async Task<List<OrderRow>> List(PurchaseOrderStatus? status, int? supplierId)
    {
        var q = db.PurchaseOrders.AsQueryable();
        if (status is not null) q = q.Where(o => o.Status == status);
        if (supplierId is not null) q = q.Where(o => o.SupplierId == supplierId);
        return await Rows(q.OrderByDescending(o => o.OrderDate).Take(500)).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderRow>> Get(int id) =>
        await Rows(db.PurchaseOrders.Where(o => o.PurchaseOrderId == id)).SingleOrDefaultAsync() is { } row
            ? row : Problem(statusCode: 404, title: "Không tìm thấy đơn mua hàng.");

    /// <summary>Intake point for the purchasing system. Until an integration key exists, the manager stands in for it.</summary>
    [HttpPost, Authorize(Policy = Policies.Manager)]
    public async Task<OrderRow> Create(PurchaseOrderInput input) => (await Get((await orders.RecordAsync(input)).PurchaseOrderId)).Value!;

    /// <summary>The purchasing system cancelled the order with the supplier. Same stand-in as <see cref="Create"/>; no screen calls it.</summary>
    [HttpPost("{id:int}/cancel"), Authorize(Policy = Policies.Manager)]
    public async Task<OrderRow> Cancel(int id, ReasonInput input) =>
        (await Get((await orders.CancelAsync(id, input.Reason)).PurchaseOrderId)).Value!;

    private static IQueryable<OrderRow> Rows(IQueryable<PurchaseOrder> source) => source.Select(o => new OrderRow(
        o.PurchaseOrderId, o.ExternalCode, o.SupplierId, o.Supplier.SupplierName, o.OrderDate, o.ExpectedDate, o.Status, o.Note,
        o.Details.Sum(d => d.Quantity),
        o.Details.OrderBy(d => d.Product.SKU).Select(d => new LineRow(d.ProductId, d.Product.SKU, d.Product.ProductName, d.Product.Unit, d.Quantity)).ToList(),
        o.Receipt != null ? o.Receipt.ReceiptId : null, o.Receipt != null ? o.Receipt.Code : null,
        o.Receipt != null ? o.Receipt.Status : null, o.CancelReason, o.CancelledAt,
        o.ReportId, o.Report != null ? o.Report.Code : null));
}

/// <summary>UC_12 for reports raised at receiving. Listing and filing from issue/stocktake come with phases 4–5.</summary>
[ApiController]
[Route("api/abnormal-reports")]
[Authorize]
public class AbnormalReportsController(VibasicDbContext db, AbnormalReportService reports) : ControllerBase
{
    [HttpGet]
    public async Task<List<ReportRow>> List(ApprovalStatus? status, AbnormalSource? source)
    {
        var q = db.AbnormalReports.AsQueryable();
        if (status is not null) q = q.Where(a => a.Status == status);
        if (source is not null) q = q.Where(a => a.SourceType == source);
        return await q.OrderByDescending(a => a.CreatedAt).Take(500).Rows().ToListAsync();
    }

    /// <param name="IssueCode">Goods issue during which the defect was found (source "Xuất kho").</param>
    /// <param name="StocktakeId">Stocktake the report is attached to (source "Kiểm kê"), once the count was submitted.</param>
    /// <param name="Others">Other reports of the same lot, newest first.</param>
    /// <param name="Defective">The items listed on the report and how they stand now. Empty for reports filed before items were recorded.</param>
    /// <param name="CompleteLeave">Items that would leave the warehouse when the handling is completed now.</param>
    /// <param name="CompleteReturn">Items that would come back into stock when the handling is completed now (repair).</param>
    public record ReportView(ReportRow Report, LotsController.LotRow Lot, string? IssueCode, int? StocktakeId, string? StocktakeCode,
        List<ItemCount> Items, List<ReportRow> Others, List<DefectItem> Defective, int CompleteLeave, int CompleteReturn);
    public record ItemCount(ItemStatus Status, int Count);
    public record DefectItem(int Id, string Serial, ItemStatus Status, string? IssueCode);
    /// <param name="WholeLot">Lock the whole lot (true) or only take the listed items out of stock (false). Null keeps the filed scope.</param>
    /// <param name="Method">Hướng xử lý (required).</param>
    /// <param name="Plan">Mô tả hướng xử lý (required, 5–500 characters).</param>
    public record ApproveInput(bool? WholeLot, HandlingMethod? Method, string? Plan);
    public record ProposalInput(string? Plan);

    /// <summary>One report with its lot, where it was found and the lot's other reports.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ReportView>> Get(int id)
    {
        var report = await db.AbnormalReports.Where(a => a.ReportId == id).Rows().SingleOrDefaultAsync();
        if (report is null) return Problem(statusCode: 404, title: "Không tìm thấy biên bản bất thường.");
        var lot = await LotsController.Rows(db.GoodsReceiptDetails.Where(d => d.ReceiptDetailId == report.ReceiptDetailId)).SingleAsync();
        var issueCode = report.IssueId is null ? null
            : await db.GoodsIssues.Where(i => i.IssueId == report.IssueId).Select(i => i.Code).SingleOrDefaultAsync();
        // Same rule as the stocktake view: a report filed while counting belongs to the first stocktake of that lot submitted after it.
        var stocktake = report.SourceType != AbnormalSource.Stocktake ? null
            : await db.Stocktakes.Where(s => s.StocktakeDate >= report.CreatedAt && s.Details.Any(d => d.ReceiptDetailId == report.ReceiptDetailId))
                .OrderBy(s => s.StocktakeDate).Select(s => new { s.StocktakeId, s.Code }).FirstOrDefaultAsync();
        var items = await db.StockItems.Where(i => i.ReceiptDetailId == report.ReceiptDetailId)
            .GroupBy(i => i.Status).Select(g => new ItemCount(g.Key, g.Count())).ToListAsync();
        var others = await db.AbnormalReports.Where(a => a.ReceiptDetailId == report.ReceiptDetailId && a.ReportId != id)
            .OrderByDescending(a => a.CreatedAt).Rows().ToListAsync();
        var defective = await db.AbnormalReportItems.Where(x => x.ReportId == id).OrderBy(x => x.Item.SerialCode)
            .Select(x => new DefectItem(x.ItemId, x.Item.SerialCode, x.Item.Status, x.Item.IssueDetail != null ? x.Item.IssueDetail.Issue.Code : null))
            .ToListAsync();
        var (leave, back) = await reports.CompletionEffectAsync(id);
        return new ReportView(report, lot, issueCode, stocktake?.StocktakeId, stocktake?.Code, items, others, defective, leave, back);
    }

    [HttpPost("{id:int}/approve"), Authorize(Policy = Policies.Manager)]
    public async Task<ReportRow> Approve(int id, ApproveInput? input)
    {
        await reports.ApproveAsync(id, User.UserId(), input?.WholeLot, new HandlingInput(input?.Method, input?.Plan));
        return await Row(id);
    }

    /// <summary>Hướng xử lý đề xuất by staff while the report waits for approval.</summary>
    [HttpPut("{id:int}/proposal"), Authorize(Policy = Policies.Staff)]
    public async Task<ReportRow> Propose(int id, ProposalInput input)
    {
        await reports.ProposeAsync(id, input.Plan);
        return await Row(id);
    }

    /// <summary>The manager changes the hướng xử lý of an approved report not handled yet.</summary>
    [HttpPut("{id:int}/handling"), Authorize(Policy = Policies.Manager)]
    public async Task<ReportRow> UpdateHandling(int id, HandlingInput input)
    {
        await reports.UpdateHandlingAsync(id, input, User.UserId());
        return await Row(id);
    }

    [HttpPost("{id:int}/claim"), Authorize(Policy = Policies.Staff)]
    public async Task<ReportRow> Claim(int id)
    {
        await reports.ClaimAsync(id, User.UserId());
        return await Row(id);
    }

    /// <summary>"Trả lại việc" (the handler) or "Gỡ người xử lý" (a manager).</summary>
    [HttpPost("{id:int}/release")]
    public async Task<ReportRow> Release(int id)
    {
        await reports.ReleaseAsync(id, User.UserId(), User.IsInRole(nameof(UserRole.Manager)));
        return await Row(id);
    }

    [HttpPost("{id:int}/complete"), Authorize(Policy = Policies.Staff)]
    public async Task<ReportRow> Complete(int id)
    {
        await reports.CompleteAsync(id, User.UserId());
        return await Row(id);
    }

    private Task<ReportRow> Row(int id) => db.AbnormalReports.Where(a => a.ReportId == id).Rows().SingleAsync();

    [HttpPost("{id:int}/reject"), Authorize(Policy = Policies.Manager)]
    public async Task<ReportRow> Reject(int id, ReasonInput input)
    {
        await reports.RejectAsync(id, input.Reason, User.UserId());
        return await db.AbnormalReports.Where(a => a.ReportId == id).Rows().SingleAsync();
    }

    [HttpPost("{id:int}/revoke"), Authorize(Policy = Policies.Manager)]
    public async Task<ReportRow> Revoke(int id, ReasonInput input)
    {
        await reports.RevokeAsync(id, input.Reason, User.UserId());
        return await db.AbnormalReports.Where(a => a.ReportId == id).Rows().SingleAsync();
    }
}

/// <summary>Counts for the manager's "Chờ duyệt" badge and tabs. Goods issues need no approval.</summary>
[ApiController]
[Route("api/approvals")]
[Authorize(Policy = Policies.Manager)]
public class ApprovalsController(VibasicDbContext db) : ControllerBase
{
    public record Summary(int Receipts, int Stocktakes, int AbnormalReports, int Total);

    [HttpGet("summary")]
    public async Task<Summary> Get()
    {
        var receipts = await db.GoodsReceipts.CountAsync(r => r.Status == ReceiptStatus.Pending);
        var stocktakes = await db.Stocktakes.CountAsync(s => s.Status == ApprovalStatus.Pending);
        var reports = await db.AbnormalReports.CountAsync(a => a.Status == ApprovalStatus.Pending);
        return new Summary(receipts, stocktakes, reports, receipts + stocktakes + reports);
    }
}

