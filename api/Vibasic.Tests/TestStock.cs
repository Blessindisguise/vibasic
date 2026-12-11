using Vibasic.Domain;
using Vibasic.Infrastructure;
using Vibasic.Infrastructure.Decision;
using Vibasic.Infrastructure.Purchasing;
using Vibasic.Infrastructure.Receiving;

namespace Vibasic.Tests;

internal static class TestStock
{
    /// <summary>A valid hướng xử lý for approving abnormal reports.</summary>
    public static readonly Infrastructure.Abnormal.HandlingInput Scrap = new(HandlingMethod.Scrap, "Tiêu hủy theo quy định.");
    public static readonly Infrastructure.Abnormal.HandlingInput Repair = new(HandlingMethod.Repair, "Sửa lại rồi đưa về kệ.");

    /// <summary>The SKUs whose FIFO tests need stock in more than one lot.</summary>
    public static readonly string[] MultiLot = ["MUO-01", "MUO-03", "THT-01"];

    /// <summary>
    /// Receives and approves a newer lot (30 units) of each SKU through ReceiptService, so tests that need stock spread over
    /// several lots do not depend on where the seeded history leaves each product.
    /// </summary>
    public static async Task AddLotsAsync(VibasicDbContext db, IClock clock, params string[] skus)
    {
        var receipts = new ReceiptService(db, new CodeGenerator(db), clock, new ReplenishmentService(db, clock));
        var staff = db.Users.First(u => u.Username == "nhanvien1").UserId;
        var manager = db.Users.First(u => u.Username == "quanly").UserId;
        foreach (var group in db.Products.Where(p => skus.Contains(p.SKU)).ToList().GroupBy(p => p.SupplierId))
        {
            var order = await PurchaseAsync(db, clock, group.Select(p => (p, 30)).ToArray());
            var lines = group.Select(p => new ReceiptLineInput(p.ProductId, 30, 0, null, null)).ToList();
            var r = await receipts.CreateAsync(new ReceiptInput(order, null, lines), staff);
            await receipts.SubmitAsync(r.ReceiptId, staff);
            await receipts.ApproveAsync(r.ReceiptId, manager);
        }
    }

    /// <summary>A purchase order from the purchasing system for these products (all of one supplier); returns its id.</summary>
    public static async Task<int> PurchaseAsync(VibasicDbContext db, IClock clock, params (Product Product, int Quantity)[] lines)
    {
        var order = await new PurchaseOrderService(db, clock).RecordAsync(new PurchaseOrderInput(
            $"MH-T-{Guid.NewGuid().ToString()[..8]}", lines[0].Product.SupplierId, null,
            lines.Select(l => new PurchaseLineInput(l.Product.SKU, l.Quantity)).ToList()));
        return order.PurchaseOrderId;
    }
}
