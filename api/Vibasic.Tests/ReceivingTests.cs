using Microsoft.EntityFrameworkCore;
using Vibasic.Domain;
using Vibasic.Infrastructure;
using Vibasic.Infrastructure.Decision;
using Vibasic.Infrastructure.Abnormal;
using Vibasic.Infrastructure.Issuing;
using Vibasic.Infrastructure.Purchasing;
using Vibasic.Infrastructure.Receiving;
using Vibasic.Infrastructure.Seed;

namespace Vibasic.Tests;

public class ReceivingTests
{
    private sealed class FixedClock(DateTime utc) : IClock { public DateTime UtcNow => utc; }

    private static readonly DateTime Now = new(2026, 11, 4, 3, 0, 0, DateTimeKind.Utc);

    private sealed class Ctx : IAsyncDisposable
    {
        public required VibasicDbContext Db { get; init; }
        public required ReceiptService Receipts { get; init; }
        public required PurchaseOrderService Purchases { get; init; }
        public required AbnormalReportService Reports { get; init; }
        public required int Staff { get; init; }
        public required int Manager { get; init; }
        public required Product Board { get; init; }   // THT-01, Xưởng gỗ Minh Long
        public required Product Ladle { get; init; }   // MUO-02, Xưởng gỗ Minh Long
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private static async Task<Ctx> Setup()
    {
        var db = new VibasicDbContext(new DbContextOptionsBuilder<VibasicDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await DbSeeder.SeedAsync(db, Now.AddDays(-1));
        var clock = new FixedClock(Now);
        return new Ctx
        {
            Db = db,
            Receipts = new ReceiptService(db, new CodeGenerator(db), clock, new ReplenishmentService(db, clock)),
            Purchases = new PurchaseOrderService(db, clock),
            Reports = new AbnormalReportService(db, clock, new ReplenishmentService(db, clock),
                new IssueService(db, new CodeGenerator(db), clock, new ReplenishmentService(db, clock))),
            Staff = db.Users.First(u => u.Username == "nhanvien1").UserId,
            Manager = db.Users.First(u => u.Username == "quanly").UserId,
            Board = db.Products.First(p => p.SKU == "THT-01"),
            Ladle = db.Products.First(p => p.SKU == "MUO-02"),
        };
    }

    private static ReceiptLineInput Line(Product p, int received, int failed = 0, string? defect = null, string? note = null) =>
        new(p.ProductId, received, failed, note, defect);

    /// <summary>A purchase order (Xưởng gỗ Minh Long) for these products and quantities.</summary>
    private static Task<int> Order(Ctx c, params (Product Product, int Quantity)[] lines) => TestStock.PurchaseAsync(c.Db, new SystemClock(), lines);

    /// <summary>A purchase order for exactly what the lines receive (no difference to explain), and the receipt input for it.</summary>
    private static async Task<ReceiptInput> Input(Ctx c, params ReceiptLineInput[] lines)
    {
        var products = c.Db.Products.ToDictionary(p => p.ProductId);
        var order = await Order(c, lines.DistinctBy(l => l.ProductId).Select(l => (products[l.ProductId!.Value], l.ReceivedQuantity!.Value)).ToArray());
        return new ReceiptInput(order, null, [.. lines]);
    }

    /// <summary>Edited lines of an existing receipt (its purchase order stays).</summary>
    private static ReceiptInput Edit(params ReceiptLineInput[] lines) => new(null, null, [.. lines]);

    private static PurchaseOrderStatus PoStatus(Ctx c, GoodsReceipt r) => c.Db.PurchaseOrders.Single(o => o.PurchaseOrderId == r.PurchaseOrderId).Status;

    private static int Available(Ctx c, Product p) =>
        c.Db.GoodsReceiptDetails.Where(d => d.ProductId == p.ProductId && d.Status == LotStatus.Normal).Sum(d => d.QuantityOnHand);

    [Fact]
    public async Task Create_splits_failed_goods_into_a_quarantined_lot_without_recording_stock()
    {
        await using var c = await Setup();
        var before = Available(c, c.Board);
        var r = await c.Receipts.CreateAsync(await Input(c, Line(c.Board, 50, 3, "Nứt cạnh thớt khi vận chuyển"), Line(c.Ladle, 20)), c.Staff);

        Assert.Equal(ReceiptStatus.Receiving, r.Status);
        Assert.Equal(c.Board.SupplierId, r.SupplierId); // from the purchase order
        Assert.Equal(PurchaseOrderStatus.Receiving, PoStatus(c, r));
        Assert.StartsWith("PN-2611-", r.Code);
        var lots = r.Details.OrderBy(d => d.ReceiptDetailId).ToList();
        Assert.Equal(3, lots.Count);
        var normal = lots.Single(d => d.ProductId == c.Board.ProductId && d.Status == LotStatus.Normal);
        var quarantined = lots.Single(d => d.ProductId == c.Board.ProductId && d.Status == LotStatus.Quarantined);
        Assert.Equal(47, normal.Quantity);
        Assert.Equal(3, quarantined.Quantity);
        Assert.Equal("Nứt cạnh thớt khi vận chuyển", quarantined.Note);
        Assert.All(lots, l => Assert.Equal(0, l.QuantityOnHand));
        Assert.All(lots, l => Assert.Equal(l.Quantity, l.Items.Count));
        Assert.All(lots.SelectMany(l => l.Items), i => Assert.Equal(ItemStatus.Incoming, i.Status));
        Assert.Equal(lots.Count, lots.Select(l => l.LotCode).Distinct().Count());
        Assert.All(normal.Items, i => Assert.StartsWith("SP-THT01-2611-", i.SerialCode));
        Assert.Equal(before, Available(c, c.Board)); // NFR: stock only after approval
    }

    [Fact]
    public async Task Invalid_lines_are_reported_per_field()
    {
        await using var c = await Setup();
        var order = await Order(c, (c.Board, 10), (c.Ladle, 12));
        var e = await Assert.ThrowsAsync<ValidationException>(() => c.Receipts.CreateAsync(new ReceiptInput(order, null,
        [
            Line(c.Board, 10, 12),                       // failed > received, no defect description
            Line(c.Ladle, 10),                           // 12 ordered: the difference is not explained
            Line(c.Ladle, 5),                            // duplicate product
        ]), c.Staff));
        Assert.True(e.Errors.ContainsKey("lines[0].failedQuantity"));
        Assert.True(e.Errors.ContainsKey("lines[0].defectDescription"));
        Assert.True(e.Errors.ContainsKey("lines[1].note"));
        Assert.True(e.Errors.ContainsKey("lines[2].productId"));
        Assert.Equal(PurchaseOrderStatus.Open, c.Db.PurchaseOrders.Single(o => o.PurchaseOrderId == order).Status); // nothing saved

        e = await Assert.ThrowsAsync<ValidationException>(() => c.Receipts.CreateAsync(new ReceiptInput(null, null, []), c.Staff));
        Assert.True(e.Errors.ContainsKey("purchaseOrderId"));

        // Only products of the purchase order are received.
        var other = c.Db.Products.First(p => p.SupplierId != c.Board.SupplierId);
        var boards = await Order(c, (c.Board, 5));
        e = await Assert.ThrowsAsync<ValidationException>(() => c.Receipts.CreateAsync(new ReceiptInput(boards, null, [Line(c.Board, 5), Line(other, 5)]), c.Staff));
        Assert.Equal(["lines[1].productId"], e.Errors.Keys);
    }

    [Fact]
    public async Task A_product_of_the_order_not_delivered_needs_a_reason_and_makes_no_lot()
    {
        await using var c = await Setup();
        var order = await Order(c, (c.Board, 20), (c.Ladle, 10));

        var e = await Assert.ThrowsAsync<ValidationException>(() =>
            c.Receipts.CreateAsync(new ReceiptInput(order, null, [Line(c.Board, 20), Line(c.Ladle, 0)]), c.Staff));
        Assert.Equal(["note"], e.Errors.Keys);
        Assert.Contains("MUO-02", e.Errors["note"]);
        e = await Assert.ThrowsAsync<ValidationException>(() =>
            c.Receipts.CreateAsync(new ReceiptInput(order, "NCC chưa giao", [Line(c.Board, 0), Line(c.Ladle, 0)]), c.Staff));
        Assert.True(e.Errors.ContainsKey("lines")); // something must arrive

        var r = await c.Receipts.CreateAsync(new ReceiptInput(order, "Xưởng báo vá giao đợt sau", [Line(c.Board, 20)]), c.Staff);
        Assert.Equal([c.Board.ProductId], r.Details.Select(d => d.ProductId));
        Assert.Null(r.Details[0].DocumentQuantity); // received as ordered
    }

    [Fact]
    public async Task One_purchase_order_makes_one_receipt_and_follows_it()
    {
        await using var c = await Setup();
        var order = await Order(c, (c.Board, 30));
        var r = await c.Receipts.CreateAsync(new ReceiptInput(order, null, [Line(c.Board, 28, note: "Thiếu 2 cái, xưởng giao bù sau")]), c.Staff);
        Assert.Equal(30, r.Details.Single().DocumentQuantity); // what was ordered, kept since it differs

        var e = await Assert.ThrowsAsync<RuleException>(() => c.Receipts.CreateAsync(new ReceiptInput(order, null, [Line(c.Board, 30)]), c.Staff));
        Assert.Contains(r.Code, e.Message);
        await Assert.ThrowsAsync<RuleException>(() => c.Purchases.CancelAsync(order, "Xưởng báo hết gỗ")); // it has a receipt

        await c.Receipts.SubmitAsync(r.ReceiptId, c.Staff);
        Assert.Equal(PurchaseOrderStatus.Receiving, PoStatus(c, r));
        await c.Receipts.ApproveAsync(r.ReceiptId, c.Manager);
        Assert.Equal(PurchaseOrderStatus.Received, PoStatus(c, r));
        await c.Receipts.RevokeAsync(r.ReceiptId, "Nhầm số lượng", c.Manager);
        Assert.Equal(PurchaseOrderStatus.Receiving, PoStatus(c, r));
    }

    [Fact]
    public async Task Purchase_orders_from_the_purchasing_system_are_validated_and_cancelled_before_delivery()
    {
        await using var c = await Setup();
        var other = c.Db.Products.First(p => p.SupplierId != c.Board.SupplierId);
        var e = await Assert.ThrowsAsync<ValidationException>(() => c.Purchases.RecordAsync(new PurchaseOrderInput("", c.Board.SupplierId, Now,
            [new(c.Board.SKU, 0), new(other.SKU, 5), new(c.Board.SKU, 3)], VnTime.Today(Now).AddDays(-1))));
        Assert.True(e.Errors.ContainsKey("externalCode"));
        Assert.True(e.Errors.ContainsKey("expectedDate"));
        Assert.True(e.Errors.ContainsKey("lines[0].quantity"));
        Assert.True(e.Errors.ContainsKey("lines[1].sku"));      // not supplied by this supplier
        Assert.True(e.Errors.ContainsKey("lines[2].sku"));      // repeated

        var order = await c.Purchases.RecordAsync(new PurchaseOrderInput("mh-t-01", c.Board.SupplierId, Now, [new(c.Board.SKU, 10)]));
        Assert.Equal(("MH-T-01", PurchaseOrderStatus.Open), (order.ExternalCode, order.Status));
        e = await Assert.ThrowsAsync<ValidationException>(() => c.Purchases.RecordAsync(new PurchaseOrderInput("MH-T-01", c.Board.SupplierId, Now, [new(c.Board.SKU, 1)])));
        Assert.True(e.Errors.ContainsKey("externalCode"));

        await Assert.ThrowsAsync<ValidationException>(() => c.Purchases.CancelAsync(order.PurchaseOrderId, ""));
        await c.Purchases.CancelAsync(order.PurchaseOrderId, "Bộ phận mua hàng hủy đơn");
        Assert.Equal(PurchaseOrderStatus.Cancelled, order.Status);
        Assert.Equal(Now, order.CancelledAt);
        await Assert.ThrowsAsync<RuleException>(() =>
            c.Receipts.CreateAsync(new ReceiptInput(order.PurchaseOrderId, null, [Line(c.Board, 10)]), c.Staff));
    }

    [Fact]
    public async Task Full_flow_submit_approve_then_handle_abnormal_report()
    {
        await using var c = await Setup();
        var r = await c.Receipts.CreateAsync(await Input(c, Line(c.Board, 40, 4, "Cong vênh mặt thớt")), c.Staff);
        var before = Available(c, c.Board);

        await c.Receipts.SubmitAsync(r.ReceiptId, c.Staff);
        Assert.Equal(ReceiptStatus.Pending, r.Status);
        var report = await c.Db.AbnormalReports.SingleAsync(a => a.ReceiptDetail.ReceiptId == r.ReceiptId);
        Assert.Equal(AbnormalSource.Receipt, report.SourceType);
        Assert.Equal(4, report.Quantity);
        Assert.Equal(ApprovalStatus.Pending, report.Status);
        Assert.Equal(ReportScope.Lot, report.Scope);
        Assert.Equal(4, await c.Db.AbnormalReportItems.CountAsync(x => x.ReportId == report.ReportId)); // every item of the failed lot

        // UC_05 step 7 comes after step 6.
        await Assert.ThrowsAsync<RuleException>(() => c.Reports.ApproveAsync(report.ReportId, c.Manager, handling: TestStock.Scrap));
        await Assert.ThrowsAsync<RuleException>(() => c.Receipts.UpdateAsync(r.ReceiptId, Edit(Line(c.Board, 40)))); // pending: read-only

        await c.Receipts.ApproveAsync(r.ReceiptId, c.Manager);
        Assert.Equal(ReceiptStatus.Approved, r.Status);
        Assert.Equal(PurchaseOrderStatus.Received, PoStatus(c, r));
        Assert.Equal(c.Manager, r.ApprovedBy);
        Assert.All(r.Details, d => Assert.Equal(d.Quantity, d.QuantityOnHand));
        Assert.All(r.Details.SelectMany(d => d.Items), i => Assert.Equal(ItemStatus.InStock, i.Status));
        Assert.Equal(before + 36, Available(c, c.Board)); // the quarantined 4 are not available

        await c.Reports.ApproveAsync(report.ReportId, c.Manager, handling: TestStock.Scrap);
        Assert.Equal(LotStatus.Locked, report.ReceiptDetail.Status);
        Assert.Equal(HandlingStatus.Waiting, report.HandlingStatus);
        Assert.Equal(before + 36, Available(c, c.Board));
    }

    [Fact]
    public async Task Rejected_abnormal_report_returns_the_lot_to_available_stock()
    {
        await using var c = await Setup();
        var r = await c.Receipts.CreateAsync(await Input(c, Line(c.Ladle, 10, 2, "Trầy bề mặt vá")), c.Staff);
        await c.Receipts.SubmitAsync(r.ReceiptId, c.Staff);
        await c.Receipts.ApproveAsync(r.ReceiptId, c.Manager);
        var before = Available(c, c.Ladle);
        var report = await c.Db.AbnormalReports.SingleAsync(a => a.ReceiptDetail.ReceiptId == r.ReceiptId);

        await Assert.ThrowsAsync<ValidationException>(() => c.Reports.RejectAsync(report.ReportId, "ok", c.Manager));
        await c.Reports.RejectAsync(report.ReportId, "Vết trầy nhẹ, vẫn bán được", c.Manager);
        Assert.Equal(LotStatus.Normal, report.ReceiptDetail.Status);
        Assert.Equal(before + 2, Available(c, c.Ladle));
    }

    [Fact]
    public async Task Revoking_an_approval_removes_the_stock_and_reopens_the_abnormal_report()
    {
        await using var c = await Setup();
        var r = await c.Receipts.CreateAsync(await Input(c, Line(c.Board, 30, 2, "Nứt cạnh thớt")), c.Staff);
        var before = Available(c, c.Board);
        await c.Receipts.SubmitAsync(r.ReceiptId, c.Staff);
        await Assert.ThrowsAsync<RuleException>(() => c.Receipts.RevokeAsync(r.ReceiptId, "Nhầm số lượng", c.Manager)); // not approved yet
        await c.Receipts.ApproveAsync(r.ReceiptId, c.Manager);
        var report = await c.Db.AbnormalReports.SingleAsync(a => a.ReceiptDetail.ReceiptId == r.ReceiptId);
        await c.Reports.RejectAsync(report.ReportId, "Vết nứt nhỏ, vẫn bán được", c.Manager);
        Assert.Equal(before + 30, Available(c, c.Board));

        await Assert.ThrowsAsync<ValidationException>(() => c.Receipts.RevokeAsync(r.ReceiptId, "", c.Manager));
        await c.Receipts.RevokeAsync(r.ReceiptId, "Nhầm số lượng thực nhận", c.Manager);
        Assert.Equal(ReceiptStatus.Pending, r.Status);
        Assert.Null(r.ApprovedBy);
        Assert.All(r.Details, d => Assert.Equal(0, d.QuantityOnHand));
        Assert.All(r.Details.SelectMany(d => d.Items), i => Assert.Equal(ItemStatus.Incoming, i.Status));
        Assert.Equal(ApprovalStatus.Pending, report.Status);
        Assert.Equal(LotStatus.Quarantined, report.ReceiptDetail.Status);
        Assert.Equal(before, Available(c, c.Board));

        // Back to "Chờ duyệt": the manager can reject it for the staff to edit.
        await c.Receipts.RejectAsync(r.ReceiptId, "Đếm lại số thực nhận", c.Manager);
        await c.Receipts.UpdateAsync(r.ReceiptId, Edit(Line(c.Board, 28, 2, "Nứt cạnh thớt", note: "Đếm lại: thiếu 2 cái so với đơn mua")));
    }

    [Fact]
    public async Task Approval_cannot_be_revoked_once_its_items_are_used()
    {
        await using var c = await Setup();
        var r = await c.Receipts.CreateAsync(await Input(c, Line(c.Ladle, 5)), c.Staff);
        await c.Receipts.SubmitAsync(r.ReceiptId, c.Staff);
        await c.Receipts.ApproveAsync(r.ReceiptId, c.Manager);
        Assert.Null(await c.Receipts.RevokeBlockAsync(r.ReceiptId));
        r.Details[0].Items[0].Status = ItemStatus.Reserved;
        await c.Db.SaveChangesAsync();
        Assert.Contains("giữ chỗ", await c.Receipts.RevokeBlockAsync(r.ReceiptId)); // shown on the receipt instead of the button
        var e = await Assert.ThrowsAsync<RuleException>(() => c.Receipts.RevokeAsync(r.ReceiptId, "Nhầm nhà cung cấp", c.Manager));
        Assert.Contains("giữ chỗ", e.Message);
        Assert.Equal(ReceiptStatus.Approved, r.Status);
    }

    [Fact]
    public async Task Abnormal_report_decision_can_be_revoked_and_taken_again()
    {
        await using var c = await Setup();
        var r = await c.Receipts.CreateAsync(await Input(c, Line(c.Ladle, 10, 3, "Mốc cán vá")), c.Staff);
        await c.Receipts.SubmitAsync(r.ReceiptId, c.Staff);
        await c.Receipts.ApproveAsync(r.ReceiptId, c.Manager);
        var report = await c.Db.AbnormalReports.SingleAsync(a => a.ReceiptDetail.ReceiptId == r.ReceiptId);
        await Assert.ThrowsAsync<RuleException>(() => c.Reports.RevokeAsync(report.ReportId, "Xem lại lô", c.Manager)); // still pending

        await c.Reports.ApproveAsync(report.ReportId, c.Manager, handling: TestStock.Scrap);
        Assert.Equal(LotStatus.Locked, report.ReceiptDetail.Status);
        await c.Reports.RevokeAsync(report.ReportId, "Kiểm tra lại, lỗi nhẹ", c.Manager);
        Assert.Equal(ApprovalStatus.Pending, report.Status);
        Assert.Equal(LotStatus.Quarantined, report.ReceiptDetail.Status);
        Assert.Null(report.HandlingStatus);
        Assert.Null(report.HandlingMethod);

        var before = Available(c, c.Ladle);
        await c.Reports.RejectAsync(report.ReportId, "Lỗi nhẹ, vẫn bán được", c.Manager);
        Assert.Equal(before + 3, Available(c, c.Ladle));
    }

    [Fact]
    public async Task Rejected_receipt_is_edited_and_resubmitted_keeping_unchanged_lots()
    {
        await using var c = await Setup();
        var r = await c.Receipts.CreateAsync(await Input(c, Line(c.Board, 30, 2, "Nứt nhẹ ở góc"), Line(c.Ladle, 15)), c.Staff);
        await c.Receipts.SubmitAsync(r.ReceiptId, c.Staff);

        await Assert.ThrowsAsync<ValidationException>(() => c.Receipts.RejectAsync(r.ReceiptId, " ", c.Manager));
        await c.Receipts.RejectAsync(r.ReceiptId, "Số lượng muỗng chưa khớp chứng từ", c.Manager);
        Assert.Equal(ReceiptStatus.Rejected, r.Status);
        var boardLots = r.Details.Where(d => d.ProductId == c.Board.ProductId).Select(d => d.LotCode).ToHashSet();
        var ladleLot = r.Details.Single(d => d.ProductId == c.Ladle.ProductId).LotCode;

        await c.Receipts.UpdateAsync(r.ReceiptId, Edit(
            Line(c.Board, 30, 2, "Nứt nhẹ ở góc, 2 cái"),
            Line(c.Ladle, 14, note: "Thiếu 1 cái so với đơn mua")));
        Assert.Equal(boardLots, r.Details.Where(d => d.ProductId == c.Board.ProductId).Select(d => d.LotCode).ToHashSet());
        var newLadle = r.Details.Single(d => d.ProductId == c.Ladle.ProductId);
        Assert.NotEqual(ladleLot, newLadle.LotCode);
        Assert.Equal(14, newLadle.Items.Count);
        Assert.Equal(15, newLadle.DocumentQuantity);

        await c.Receipts.SubmitAsync(r.ReceiptId, c.Staff);
        var report = await c.Db.AbnormalReports.SingleAsync(a => a.ReceiptDetail.ReceiptId == r.ReceiptId);
        Assert.Equal("Nứt nhẹ ở góc, 2 cái", report.Description);
        Assert.Equal(ReceiptStatus.Pending, r.Status);
        Assert.Null(r.ApprovedBy);
    }

    [Fact]
    public async Task Dropping_a_product_on_edit_removes_its_lots_items_and_report()
    {
        await using var c = await Setup();
        var r = await c.Receipts.CreateAsync(await Input(c, Line(c.Board, 10, 1, "Mẻ góc thớt"), Line(c.Ladle, 5)), c.Staff);
        await c.Receipts.SubmitAsync(r.ReceiptId, c.Staff);
        await c.Receipts.RejectAsync(r.ReceiptId, "Không nhận thớt đợt này", c.Manager);

        await c.Receipts.UpdateAsync(r.ReceiptId, Edit(Line(c.Ladle, 5)) with { Note = "Không nhận thớt đợt này" });
        Assert.Single(r.Details);
        Assert.False(await c.Db.AbnormalReports.AnyAsync(a => a.ReceiptDetail.ReceiptId == r.ReceiptId));
        Assert.Equal(5, await c.Db.StockItems.CountAsync(i => i.ReceiptDetail.ReceiptId == r.ReceiptId));
    }

    // ---------------- N2 ----------------

    [Fact]
    public async Task Receipt_keeps_the_delivery_note()
    {
        await using var c = await Setup();
        var input = await Input(c, Line(c.Board, 120));
        var tooLong = await Assert.ThrowsAsync<ValidationException>(() =>
            c.Receipts.CreateAsync(input with { DeliveryNoteNo = new string('9', 51) }, c.Staff));
        Assert.True(tooLong.Errors.ContainsKey("deliveryNoteNo"));
        var r = await c.Receipts.CreateAsync(input with { DeliveryNoteNo = " PGH-00871 " }, c.Staff);
        Assert.Equal("PGH-00871", r.DeliveryNoteNo);
    }
}
