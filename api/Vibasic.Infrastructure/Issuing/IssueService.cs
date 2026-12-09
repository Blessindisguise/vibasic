using Microsoft.EntityFrameworkCore;
using Vibasic.Domain;
using Vibasic.Infrastructure.Catalog;

namespace Vibasic.Infrastructure.Issuing;

public record AllocLot(int ReceiptDetailId, string LotCode, DateTime ReceivedDate, int Take, List<string> Serials);
public record AllocLine(int ProductId, string Sku, string ProductName, string Unit, int Ordered, int Free, int Shortage, List<AllocLot> Lots);
/// <summary>UC_07 steps 2–6: what the FIFO allocation of an order would pick, and whether stock suffices.</summary>
public record Allocation(int OrderId, bool Sufficient, List<AllocLine> Lines);

public record OrderLineInput(string? Sku, int? Quantity);
/// <summary>An order pushed by the sales system (UC_07 precondition: "đơn hàng đã được ghi nhận từ hệ thống khác").</summary>
public record OrderInput(string? ExternalCode, string? CustomerName, DateTime? OrderDate, List<OrderLineInput>? Lines,
    string? CustomerPhone = null, string? ShippingAddress = null, string? Note = null);

/// <param name="ReplacedSerial">X1: the scanned item was taken in place of this one (same lot).</param>
/// <param name="LotPicked">A lot label was scanned and the issue takes the whole lot: the number of its items marked picked by this scan.</param>
public record ScanResult(string Serial, string LotCode, string Sku, bool AlreadyPicked, int Picked, int Total, string? ReplacedSerial = null, int LotPicked = 0);

/// <summary>"Chọn mã": items newly marked picked by this call, and the issue's progress after it.</summary>
public record PickResult(int Added, int Picked, int Total);

/// <summary>An item of the issue swapped out for <paramref name="New"/> (FIFO), which is now reserved for it in lot <paramref name="LotCode"/>.</summary>
public record Replacement(string Old, string New, string LotCode);

/// <summary>Outcome of a defect report during picking (UC_08 3.1 / 3.2).</summary>
/// <param name="Replaced">Items swapped out of this issue: the defective ones, or every item of a lot now quarantined.</param>
/// <param name="ReturnPicked">Items already picked that must go back to the shelf (their lot is quarantined; never the defective ones).</param>
/// <param name="Replacements">Which code now stands for which on this issue (empty when the issue was cancelled).</param>
public record DefectResult(List<string> ReportCodes, int Replaced, List<string> ReturnPicked, bool OnHold, List<Replacement> Replacements);

/// <summary>
/// Type-ahead row for the pick scan field, limited to the issue's lots. Kind "lot" or "item".
/// State: "open" (on the issue, not picked), "picked" (on the issue, picked), "swap" (another item of the same lot still on the
/// shelf: scanning it takes it in place of an unpicked one), "blocked" (cannot be taken; <paramref name="Note"/> says why).
/// For a lot, <paramref name="Remaining"/> is what the issue still has to pick there and <paramref name="WholeLot"/> whether the
/// issue holds everything of it still on the shelf (one scan of the lot label takes it all).
/// </summary>
public record PickSuggestion(string Kind, string Code, string LotCode, string Sku, string ProductName, string Unit, string State,
    string? Note = null, int Remaining = 0, bool WholeLot = false);

/// <summary>
/// Goods issue workflow: UC_07 (FIFO allocation, lập phiếu), UC_10 for issues, UC_08 (lấy hàng, quét, báo lỗi, giao hàng).
/// <list type="bullet">
/// <item>Order: Chưa xuất | Chờ xử lý → (issue created) Đang xuất → Đã xuất. Until delivered the manager may cancel it ("Đã hủy").</item>
/// <item>Issue: Chờ lấy hàng → Đã xuất, with no approval step: the order already decides what leaves and FIFO decides which items.
/// Or Đã hủy (items released) when replacements run out or the order is cancelled; whatever was already picked goes back on the shelf.</item>
/// <item>Allocated items are "Đã giữ chỗ" and still counted in their lot's QuantityOnHand until delivery.</item>
/// </list>
/// </summary>
public class IssueService(VibasicDbContext db, CodeGenerator codes, IClock clock, Decision.ReplenishmentService replenish)
{
    /// <summary>An issue is held for its picker this long from the claim; after that another staff member may take it over.</summary>
    public static readonly TimeSpan PickHold = TimeSpan.FromDays(3);

    /// <summary>Items that can be allocated: in stock, not reserved, in a "Bình thường" lot of an approved receipt.</summary>
    public static IQueryable<StockItem> Free(VibasicDbContext db) => db.StockItems
        .Where(i => i.Status == ItemStatus.InStock && i.IssueDetailId == null && i.ReceiptDetail.Status == LotStatus.Normal
            && i.ReceiptDetail.Receipt.Status == ReceiptStatus.Approved);

    /// <summary>Free items of one product in FIFO order.</summary>
    private IQueryable<StockItem> FreeItems(int productId) => Free(db)
        .Where(i => i.ReceiptDetail.ProductId == productId)
        .OrderBy(i => i.ReceiptDetail.Receipt.ReceiptDate).ThenBy(i => i.ReceiptDetailId).ThenBy(i => i.SerialCode);

    // ---------------- Tiếp nhận đơn hàng từ hệ thống bán hàng ----------------

    public async Task<Order> RecordOrderAsync(OrderInput input)
    {
        var code = CatalogService.Clean(input.ExternalCode)?.ToUpperInvariant();
        var customer = CatalogService.Clean(input.CustomerName);
        var phone = CatalogService.Clean(input.CustomerPhone);
        var address = CatalogService.Clean(input.ShippingAddress);
        var note = CatalogService.Clean(input.Note);
        var lines = input.Lines ?? [];
        var skus = lines.Select(l => CatalogService.Clean(l.Sku)?.ToUpperInvariant()).OfType<string>().ToList();
        var products = await db.Products.Where(p => skus.Contains(p.SKU)).ToDictionaryAsync(p => p.SKU);

        var v = new Validator()
            .Check(code is { Length: <= 50 }, "externalCode", "Nhập mã đơn hàng (tối đa 50 ký tự).")
            .Check(customer is null || customer.Length <= 150, "customerName", "Tên khách hàng tối đa 150 ký tự.")
            .Check(phone is null || ValidPhone(phone), "customerPhone", "Số điện thoại gồm 8–15 chữ số (được dùng dấu cách, +, ., -).")
            .Check(address is null || address.Length <= 300, "shippingAddress", "Địa chỉ giao hàng tối đa 300 ký tự.")
            .Check(note is null || note.Length <= 500, "note", "Ghi chú tối đa 500 ký tự.")
            .Check(lines.Count > 0, "lines", "Đơn hàng cần ít nhất một mặt hàng.");
        if (code is not null && await db.Orders.AnyAsync(o => o.ExternalCode == code)) v.Check(false, "externalCode", $"Đơn {code} đã được ghi nhận.");
        for (var i = 0; i < lines.Count; i++)
        {
            var sku = CatalogService.Clean(lines[i].Sku)?.ToUpperInvariant();
            v.Check(sku is not null && products.ContainsKey(sku), $"lines[{i}].sku", $"Không có mặt hàng mã {sku}.")
             .Check(lines[i].Quantity is >= 1 and <= 10_000, $"lines[{i}].quantity", "Số lượng từ 1 đến 10.000.")
             .Check(skus.Count(s => s == sku) == 1, $"lines[{i}].sku", $"Mã {sku} lặp lại trong đơn.");
        }
        v.ThrowIfAny();

        var order = new Order
        {
            ExternalCode = code!, CustomerName = customer, CustomerPhone = phone, ShippingAddress = address, Note = note,
            OrderDate = input.OrderDate ?? clock.UtcNow, Status = OrderStatus.Open,
        };
        foreach (var l in lines)
            order.Details.Add(new OrderDetail { Product = products[CatalogService.Clean(l.Sku)!.ToUpperInvariant()], Quantity = l.Quantity!.Value });
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        // Q8: a new order lowers net stock, so it can raise an alert and a proposal.
        await replenish.CheckAsync(order.Details.Select(d => d.ProductId));
        return order;
    }

    // ---------------- UC_07: phân bổ FIFO, lập phiếu ----------------

    public async Task<Allocation> PreviewAsync(int orderId)
    {
        var order = await LoadOrderAsync(orderId);
        var lines = new List<AllocLine>();
        foreach (var d in order.Details.OrderBy(d => d.Product.SKU))
        {
            var free = await FreeItems(d.ProductId).CountAsync();
            var take = await FreeItems(d.ProductId).Take(d.Quantity)
                .Select(i => new { i.ReceiptDetailId, i.ReceiptDetail.LotCode, i.ReceiptDetail.Receipt.ReceiptDate, i.SerialCode })
                .ToListAsync();
            var lots = take.GroupBy(i => (i.ReceiptDetailId, i.LotCode, i.ReceiptDate))
                .Select(g => new AllocLot(g.Key.ReceiptDetailId, g.Key.LotCode, g.Key.ReceiptDate, g.Count(), g.Select(i => i.SerialCode).ToList()))
                .ToList();
            lines.Add(new AllocLine(d.ProductId, d.Product.SKU, d.Product.ProductName, d.Product.Unit, d.Quantity, free, Math.Max(0, d.Quantity - free), lots));
        }
        return new Allocation(orderId, lines.All(l => l.Shortage == 0), lines);
    }

    /// <summary>
    /// UC_07: reserve FIFO items for every line; the issue is ready to pick at once. When any product is short (3.1),
    /// the order becomes "Chờ xử lý", nothing is reserved, and a <see cref="RuleException"/> explains the shortage.
    /// </summary>
    public async Task<GoodsIssue> CreateAsync(int orderId, int userId)
    {
        var order = await LoadOrderAsync(orderId);
        if (order.Status is not (OrderStatus.Open or OrderStatus.OnHold))
            throw new RuleException($"Đơn {order.ExternalCode} đang ở trạng thái “{Labels<OrderStatus>.ToLabel(order.Status)}”, không lập phiếu xuất được.");

        var now = clock.UtcNow;
        var picks = new List<(OrderDetail line, List<StockItem> items)>();
        var shortages = new List<string>();
        foreach (var d in order.Details)
        {
            var items = await FreeItems(d.ProductId).Take(d.Quantity).ToListAsync();
            if (items.Count < d.Quantity) shortages.Add($"{d.Product.SKU} thiếu {d.Quantity - items.Count} {d.Product.Unit}");
            picks.Add((d, items));
        }
        if (shortages.Count > 0)
        {
            order.Status = OrderStatus.OnHold;
            await db.SaveChangesAsync();
            throw new RuleException($"Không đủ hàng tồn kho cho đơn {order.ExternalCode}: {string.Join("; ", shortages)}. Đơn chuyển sang “Chờ xử lý”.");
        }

        var issue = new GoodsIssue
        {
            Code = await codes.NextDocumentAsync(CodeGenerator.Issue, now), OrderId = orderId, IssueDate = now,
            CreatedBy = userId, Status = IssueStatus.Ready,
        };
        foreach (var (line, items) in picks)
        {
            var detail = new GoodsIssueDetail { ProductId = line.ProductId, Quantity = line.Quantity };
            foreach (var item in items) { item.Status = ItemStatus.Reserved; detail.Items.Add(item); }
            issue.Details.Add(detail);
        }
        order.Status = OrderStatus.InProgress;
        db.GoodsIssues.Add(issue);
        await db.SaveChangesAsync();
        return issue;
    }

    // ---------------- UC_08: lấy hàng, quét mã, báo lỗi, giao hàng ----------------

    /// <summary>
    /// "Bắt đầu lấy hàng": one staff member holds an approved issue at a time. Anyone may take it when it is free; another staff
    /// member may take it over ("Nhận lại phiếu") only once <see cref="PickHold"/> has passed since the holder claimed it.
    /// </summary>
    public async Task<GoodsIssue> ClaimAsync(int id, int userId)
    {
        var issue = await LoadAsync(id);
        EnsureStatus(issue, IssueStatus.Ready, "không lấy hàng được");
        var now = clock.UtcNow;
        if (issue.PickerId is { } holder && holder != userId)
        {
            if (!HoldExpired(issue, now)) throw Held(issue);
            issue.PickStartedAt = null;
        }
        issue.PickerId = userId;
        issue.PickStartedAt ??= now;
        issue.PickActiveAt = now;
        await db.SaveChangesAsync();
        return issue;
    }

    /// <summary>
    /// "Nhường phiếu" by the picker, or "Gỡ người lấy hàng" by a manager at any time. Scanned items stay scanned:
    /// the next picker continues from there.
    /// </summary>
    public async Task<GoodsIssue> ReleaseAsync(int id, int userId, bool isManager)
    {
        var issue = await LoadAsync(id);
        if (issue.PickerId is not { } holder) return issue;
        if (!isManager && holder != userId) throw Held(issue);
        ClearPicker(issue);
        await db.SaveChangesAsync();
        return issue;
    }

    /// <summary>Counted from the claim: scanning does not extend the hold.</summary>
    private static bool HoldExpired(GoodsIssue issue, DateTime now) => issue.PickStartedAt is null || now - issue.PickStartedAt.Value >= PickHold;

    private static RuleException Held(GoodsIssue issue)
    {
        var name = issue.Picker?.FullName ?? "nhân viên khác";
        var last = issue.PickStartedAt is { } t ? $" (nhận phiếu lúc {VnTime.ToLocal(t):dd/MM/yyyy HH:mm})" : "";
        var after = issue.PickStartedAt is { } a ? $" Phiếu được giữ cho {name} tới {VnTime.ToLocal(a + PickHold):dd/MM/yyyy HH:mm}." : "";
        return new RuleException($"Phiếu {issue.Code} đang do {name} lấy hàng{last}.{after}");
    }

    /// <summary>Scan, defect and delivery are the picker's: a free issue is claimed on the spot, one held by someone else is refused.</summary>
    private void EnsurePicker(GoodsIssue issue, int userId)
    {
        if (issue.PickerId is { } holder && holder != userId) throw Held(issue);
        var now = clock.UtcNow;
        issue.PickerId = userId;
        issue.PickStartedAt ??= now;
        issue.PickActiveAt = now;
    }

    private static void ClearPicker(GoodsIssue issue)
    {
        issue.PickerId = null;
        issue.Picker = null;
        issue.PickStartedAt = null;
        issue.PickActiveAt = null;
    }

    /// <summary>UC_08 step 2 / 2.1: the scanned item must be one reserved for this issue.</summary>
    public async Task<ScanResult> ScanAsync(int id, string? code, int userId)
    {
        var issue = await LoadAsync(id);
        EnsureStatus(issue, IssueStatus.Ready, "không lấy hàng được");
        EnsurePicker(issue, userId);
        var serial = CatalogService.Clean(code)?.ToUpperInvariant();
        if (serial is null) throw new RuleException("Quét hoặc nhập mã sản phẩm.");

        var ofLot = issue.Details.SelectMany(d => d.Items).Where(i => i.ReceiptDetail.LotCode == serial).ToList();
        if (ofLot.Count > 0) return await ScanLotAsync(issue, ofLot);

        var mine =issue.Details.SelectMany(d => d.Items).SingleOrDefault(i => i.SerialCode == serial);
        if (mine is null)
        {
            var other = await db.StockItems.Include(i => i.ReceiptDetail).ThenInclude(d => d.Product)
                .SingleOrDefaultAsync(i => i.SerialCode == serial);
            if (other is null)
            {
                var lot = await db.GoodsReceiptDetails.AnyAsync(d => d.LotCode == serial);
                throw new RuleException(lot ? $"{serial} là mã lô. Quét mã trên tem từng sản phẩm." : $"Không tìm thấy sản phẩm có mã {serial}.");
            }
            if (other.Status == ItemStatus.Defective)
                throw new RuleException($"{serial} đã có biên bản lỗi. Để riêng ở khu hàng lỗi, lấy sản phẩm khác.");
            if (other.ReceiptDetail.Status != LotStatus.Normal)
                throw new RuleException($"{serial} thuộc lô {other.ReceiptDetail.LotCode} đang “{Labels<LotStatus>.ToLabel(other.ReceiptDetail.Status)}”. Để lại sản phẩm, lấy đúng mã trên phiếu.");
            var line = issue.Details.FirstOrDefault(d => d.ProductId == other.ReceiptDetail.ProductId);
            if (line is null)
                throw new RuleException($"{serial} ({other.ReceiptDetail.Product.SKU}) không có trong phiếu {issue.Code}.");

            // X1: items of one lot are interchangeable for FIFO. Take the scanned one in place of an unscanned item of the same lot.
            var swapFor = line.Items.Where(i => i.PickedAt == null && i.ReceiptDetailId == other.ReceiptDetailId)
                .OrderBy(i => i.SerialCode).FirstOrDefault();
            if (swapFor is not null && other.PickedAt is null && other.Status is ItemStatus.InStock or ItemStatus.Reserved)
            {
                if (other.Status == ItemStatus.InStock)
                {
                    Unreserve(swapFor);
                    line.Items.Remove(swapFor);
                }
                else
                {
                    // Reserved for another issue and not scanned there yet: the two issues trade items.
                    var otherLine = await db.GoodsIssueDetails.Include(d => d.Items).SingleAsync(d => d.IssueDetailId == other.IssueDetailId);
                    otherLine.Items.Remove(other);
                    line.Items.Remove(swapFor);
                    otherLine.Items.Add(swapFor);
                }
                other.Status = ItemStatus.Reserved;
                other.PickedAt = clock.UtcNow;
                line.Items.Add(other);
                await db.SaveChangesAsync();
                var items = issue.Details.SelectMany(d => d.Items).ToList();
                return new ScanResult(serial, other.ReceiptDetail.LotCode, other.ReceiptDetail.Product.SKU, false,
                    items.Count(i => i.PickedAt != null), items.Count, swapFor.SerialCode);
            }

            var next = line.Items.Where(i => i.PickedAt == null).OrderBy(i => i.ReceiptDetailId).ThenBy(i => i.SerialCode).FirstOrDefault();
            throw new RuleException(
                swapFor is not null ? $"{serial} đã được lấy cho phiếu xuất khác. Lấy sản phẩm khác của lô {other.ReceiptDetail.LotCode}."
                : next is null ? $"Đã lấy đủ {line.Quantity} {other.ReceiptDetail.Product.Unit} {other.ReceiptDetail.Product.SKU}. Để lại {serial}."
                : $"Sai thứ tự FIFO: {serial} thuộc lô {other.ReceiptDetail.LotCode}, không có trong danh sách lấy hàng. Lấy từ lô {next.ReceiptDetail.LotCode}, ví dụ {next.SerialCode}.");
        }

        var already = mine.PickedAt is not null;
        mine.PickedAt ??= clock.UtcNow;
        await db.SaveChangesAsync();
        var all = issue.Details.SelectMany(d => d.Items).ToList();
        return new ScanResult(serial, mine.ReceiptDetail.LotCode, mine.ReceiptDetail.Product.SKU, already, all.Count(i => i.PickedAt != null), all.Count);
    }

    /// <summary>
    /// A lot label scanned while picking. When this issue holds every item of the lot still on the shelf (none free, none reserved
    /// by another issue), the whole lot leaves in one scan and every item is marked picked. Otherwise items must be scanned one by one,
    /// so the system always knows which codes left the warehouse.
    /// </summary>
    private async Task<ScanResult> ScanLotAsync(GoodsIssue issue, List<StockItem> mine)
    {
        var lot = mine[0].ReceiptDetail;
        if (lot.Status != LotStatus.Normal)
            throw new RuleException($"Lô {lot.LotCode} đang “{Labels<LotStatus>.ToLabel(lot.Status)}”, không lấy hàng của lô này.");
        var onShelf = await db.StockItems.CountAsync(i => i.ReceiptDetailId == lot.ReceiptDetailId
            && (i.Status == ItemStatus.InStock || i.Status == ItemStatus.Reserved));
        if (onShelf > mine.Count)
            throw new RuleException($"Phiếu chỉ lấy {mine.Count}/{onShelf} {lot.Product.Unit} của lô {lot.LotCode}. Quét từng tem sản phẩm, hoặc bấm “Chọn mã” ở lô này.");

        var now = clock.UtcNow;
        var added = 0;
        foreach (var item in mine.Where(i => i.PickedAt is null)) { item.PickedAt = now; added++; }
        await db.SaveChangesAsync();
        var all = issue.Details.SelectMany(d => d.Items).ToList();
        return new ScanResult(lot.LotCode, lot.LotCode, lot.Product.SKU, added == 0, all.Count(i => i.PickedAt != null), all.Count, LotPicked: added);
    }

    /// <summary>
    /// "Chọn mã": the picker marks items of the pick list as taken without scanning their labels (labels hard to scan, demos).
    /// Only codes already on this issue are accepted — no same-lot swap as with a scan (X1) — so FIFO stays as allocated.
    /// Codes already picked are skipped.
    /// </summary>
    public async Task<PickResult> PickAsync(int id, List<string>? serials, int userId)
    {
        var issue = await LoadAsync(id);
        EnsureStatus(issue, IssueStatus.Ready, "không lấy hàng được");
        EnsurePicker(issue, userId);
        var (items, chosen) = Chosen(issue, serials, "Chọn sản phẩm cần lấy.");
        var blocked = chosen.FirstOrDefault(i => i.ReceiptDetail.Status != LotStatus.Normal);
        if (blocked is not null)
            throw new RuleException($"Lô {blocked.ReceiptDetail.LotCode} đang “{Labels<LotStatus>.ToLabel(blocked.ReceiptDetail.Status)}”, không lấy hàng của lô này.");

        var now = clock.UtcNow;
        var added = 0;
        foreach (var item in chosen.Where(i => i.PickedAt is null)) { item.PickedAt = now; added++; }
        await db.SaveChangesAsync();
        return new PickResult(added, items.Count(i => i.PickedAt != null), items.Count);
    }

    /// <summary>
    /// "Bỏ lấy": the picker put items back on the shelf (taken by mistake, or "Chọn tất cả" tapped too soon). They stay reserved for
    /// this issue, only no longer counted as taken, so delivery waits until they are picked again. Codes not picked are skipped;
    /// <see cref="PickResult.Added"/> is the number of items put back.
    /// </summary>
    public async Task<PickResult> UnpickAsync(int id, List<string>? serials, int userId)
    {
        var issue = await LoadAsync(id);
        EnsureStatus(issue, IssueStatus.Ready, "không bỏ lấy được");
        EnsurePicker(issue, userId);
        var (items, chosen) = Chosen(issue, serials, "Chọn sản phẩm cần bỏ lấy.");

        var removed = 0;
        foreach (var item in chosen.Where(i => i.PickedAt is not null)) { item.PickedAt = null; removed++; }
        await db.SaveChangesAsync();
        return new PickResult(removed, items.Count(i => i.PickedAt != null), items.Count);
    }

    /// <summary>
    /// Codes typed by hand in the pick scan field (label unreadable): lots of the issue whose code contains the text, then items of
    /// those lots whose serial does — this issue's own, and the others still on the shelf, since any item of the lot may be scanned
    /// in place of an unpicked one (X1). Separators are ignored, so the last digits are enough. Same thresholds as the lot lookup:
    /// lots from 2 characters, items from 4.
    /// </summary>
    public async Task<List<PickSuggestion>> SuggestAsync(int id, string? q, int take = 8)
    {
        var text = CatalogService.Clean(q)?.ToUpperInvariant();
        if (text is null || text.Length < 2) return [];
        take = Math.Clamp(take, 1, 20);
        var bare = text.Replace("-", "").Replace(" ", "");
        bool Hit(string code) => code.Contains(text) || code.Replace("-", "").Contains(bare);

        var issue = await db.GoodsIssues.AsNoTracking()
            .Include(i => i.Details).ThenInclude(d => d.Items).ThenInclude(it => it.ReceiptDetail).ThenInclude(r => r.Receipt)
            .Include(i => i.Details).ThenInclude(d => d.Items).ThenInclude(it => it.ReceiptDetail).ThenInclude(r => r.Product)
            .SingleOrDefaultAsync(i => i.IssueId == id)
            ?? throw new NotFoundException("Không tìm thấy phiếu xuất.");
        var mine = issue.Details.SelectMany(d => d.Items).ToList();
        var lots = mine.GroupBy(i => i.ReceiptDetailId)
            .Select(g => (Lot: g.First().ReceiptDetail, Items: g.ToList()))
            .ToDictionary(x => x.Lot.ReceiptDetailId);
        var lotIds = lots.Keys.ToList();
        var onShelf = await db.StockItems
            .Where(i => lotIds.Contains(i.ReceiptDetailId) && (i.Status == ItemStatus.InStock || i.Status == ItemStatus.Reserved))
            .GroupBy(i => i.ReceiptDetailId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);

        var result = new List<PickSuggestion>();
        foreach (var (lot, items) in lots.Values.Where(x => Hit(x.Lot.LotCode)).OrderBy(x => x.Lot.Receipt.ReceiptDate).ThenBy(x => x.Lot.ReceiptDetailId))
        {
            var remaining = items.Count(i => i.PickedAt is null);
            var state = lot.Status != LotStatus.Normal ? "blocked" : remaining == 0 ? "picked" : "open";
            result.Add(new PickSuggestion("lot", lot.LotCode, lot.LotCode, lot.Product.SKU, lot.Product.ProductName, lot.Product.Unit, state,
                lot.Status != LotStatus.Normal ? $"Lô đang “{Labels<LotStatus>.ToLabel(lot.Status)}”" : null,
                remaining, items.Count == onShelf.GetValueOrDefault(lot.ReceiptDetailId)));
        }
        if (bare.Length < 4 || result.Count >= take) return result.Take(take).ToList();

        // Items that left the warehouse (issued, lost, disposed) are not in anyone's hands at the shelf, so they are not offered.
        var found = await db.StockItems
            .Where(i => lotIds.Contains(i.ReceiptDetailId)
                && (i.Status == ItemStatus.InStock || i.Status == ItemStatus.Reserved || i.Status == ItemStatus.Defective)
                && (i.SerialCode.Contains(text) || i.SerialCode.Replace("-", "").Contains(bare)))
            .OrderBy(i => i.SerialCode).Take(500)
            .Select(i => new { i.ItemId, i.SerialCode, i.Status, i.PickedAt, i.ReceiptDetailId })
            .ToListAsync();
        var mineById = mine.ToDictionary(i => i.ItemId);
        var rows = found.Select(i =>
        {
            var lot = lots[i.ReceiptDetailId].Lot;
            string state;
            string? note = null;
            if (mineById.TryGetValue(i.ItemId, out var own))
            {
                state = own.PickedAt is not null ? "picked" : lot.Status != LotStatus.Normal ? "blocked" : "open";
                if (state == "blocked") note = $"Lô đang “{Labels<LotStatus>.ToLabel(lot.Status)}”";
            }
            else if (i.Status == ItemStatus.Defective) (state, note) = ("blocked", "Đã có biên bản lỗi");
            else if (lot.Status != LotStatus.Normal) (state, note) = ("blocked", $"Lô đang “{Labels<LotStatus>.ToLabel(lot.Status)}”");
            else if (i.PickedAt is not null) (state, note) = ("blocked", "Đã lấy cho phiếu xuất khác");
            // Same rule as ScanAsync: a swap needs an unpicked item of this lot on the issue.
            else if (lots[i.ReceiptDetailId].Items.Any(x => x.PickedAt is null)) state = "swap";
            else (state, note) = ("blocked", "Phiếu đã lấy đủ ở lô này");
            return new PickSuggestion("item", i.SerialCode, lot.LotCode, lot.Product.SKU, lot.Product.ProductName, lot.Product.Unit, state, note);
        });
        int Rank(string s) => s switch { "open" => 0, "swap" => 1, "picked" => 2, _ => 3 };
        result.AddRange(rows.OrderBy(r => Rank(r.State)).ThenBy(r => !r.Code.StartsWith(text)).ThenBy(r => r.Code).Take(take - result.Count));
        return result;
    }

    /// <summary>The issue's items, and those named by <paramref name="serials"/> (all must be on the issue: all or nothing).</summary>
    private static (List<StockItem> Items, List<StockItem> Chosen) Chosen(GoodsIssue issue, List<string>? serials, string emptyMessage)
    {
        var wanted = (serials ?? []).Select(s => CatalogService.Clean(s)?.ToUpperInvariant()).OfType<string>().Distinct().ToList();
        new Validator().Check(wanted.Count > 0, "serials", emptyMessage).ThrowIfAny();
        var items = issue.Details.SelectMany(d => d.Items).ToList();
        var bySerial = items.ToDictionary(i => i.SerialCode);
        var unknown = wanted.Where(s => !bySerial.ContainsKey(s)).ToList();
        if (unknown.Count > 0)
            throw new RuleException($"Không có trong phiếu {issue.Code}: {string.Join(", ", unknown.Take(5))}{(unknown.Count > 5 ? "…" : "")}.");
        return (items, wanted.Select(s => bySerial[s]).ToList());
    }

    /// <summary>
    /// UC_08 3.1 / UC_11 (nguồn: xuất kho): file one abnormal report per affected lot listing the defective items. They are set aside
    /// ("Lỗi") and replaced on this issue by FIFO. With <paramref name="wholeLot"/> (defect suspected in the whole lot) the lot is also
    /// quarantined and every item of it reserved on open issues is replaced. If a replacement runs out (3.2), that issue is cancelled
    /// and its order goes "Chờ xử lý".
    /// </summary>
    /// <param name="handlingProposal">Hướng xử lý đề xuất (optional); the manager settles it when approving.</param>
    public async Task<DefectResult> ReportDefectAsync(int id, List<string>? serials, string? description, int userId, bool wholeLot = false,
        string? handlingProposal = null)
    {
        var issue = await LoadAsync(id);
        EnsureStatus(issue, IssueStatus.Ready, "không còn chờ lấy hàng");
        EnsurePicker(issue, userId);
        var text = CatalogService.Clean(description);
        var codesIn = (serials ?? []).Select(s => CatalogService.Clean(s)?.ToUpperInvariant()).OfType<string>().Distinct().ToList();
        var v = new Validator()
            .Check(codesIn.Count > 0, "serials", "Chọn sản phẩm bị lỗi.")
            .Check(text is { Length: >= 5 }, "description", "Mô tả lỗi (tối thiểu 5 ký tự).")
            .Check(text is null || text.Length <= 500, "description", "Mô tả lỗi tối đa 500 ký tự.");
        var proposal = Abnormal.AbnormalReportService.CleanProposal(handlingProposal, v, "handlingProposal");
        v.ThrowIfAny();
        var items = issue.Details.SelectMany(d => d.Items).ToList();
        var defective = items.Where(i => codesIn.Contains(i.SerialCode)).ToList();
        var unknown = codesIn.Except(defective.Select(i => i.SerialCode)).ToList();
        if (unknown.Count > 0) throw new RuleException($"Không có trong phiếu {issue.Code}: {string.Join(", ", unknown)}.");

        var now = clock.UtcNow;
        var reports = new List<string>();
        foreach (var group in defective.GroupBy(i => i.ReceiptDetail))
        {
            var report = new AbnormalReport
            {
                Code = await codes.NextDocumentAsync(CodeGenerator.Abnormal, now), ReceiptDetail = group.Key, SourceType = AbnormalSource.Issue,
                Description = text!, Quantity = group.Count(), CreatedBy = userId, CreatedAt = now, Status = ApprovalStatus.Pending, IssueId = id,
                Scope = wholeLot ? ReportScope.Lot : ReportScope.Items, HandlingPlan = proposal,
            };
            report.Items.AddRange(group.Select(i => new AbnormalReportItem { Item = i }));
            db.AbnormalReports.Add(report);
            if (wholeLot) group.Key.Status = LotStatus.Quarantined;
            reports.Add(report.Code);
        }

        var lotIds = defective.Select(i => i.ReceiptDetailId).Distinct().ToList();
        var mineBefore = items.Where(i => lotIds.Contains(i.ReceiptDetailId)).ToList();
        List<int> replace;
        List<string> returnPicked;
        if (wholeLot)
        {
            replace = await db.StockItems.Where(i => lotIds.Contains(i.ReceiptDetailId) && i.Status == ItemStatus.Reserved).Select(i => i.ItemId).ToListAsync();
            returnPicked = mineBefore.Where(i => i.PickedAt != null && !defective.Contains(i)).Select(i => i.SerialCode).ToList();
        }
        else
        {
            replace = defective.Select(i => i.ItemId).ToList();
            returnPicked = [];
        }
        var swapped = new List<(int IssueId, Replacement Swap)>();
        var held = await ReplaceReservedAsync(replace, wholeLot ? lotIds : [],
            wholeLot ? "Không đủ hàng thay thế cho sản phẩm thuộc lô bị cách ly." : "Không đủ hàng thay thế cho sản phẩm lỗi.", swapped);
        foreach (var item in defective) Abnormal.Defects.Mark(item, now);
        await db.SaveChangesAsync();
        await replenish.CheckLotsAsync(lotIds);
        return new DefectResult(reports, wholeLot ? mineBefore.Count : defective.Count, returnPicked, held.Contains(issue.IssueId),
            swapped.Where(s => s.IssueId == issue.IssueId).Select(s => s.Swap).OrderBy(s => s.Old).ToList());
    }

    /// <summary>
    /// UC_08 steps 4–8: every reserved item must be scanned; items leave stock lot by lot. The handover record keeps who took the
    /// goods at the warehouse (driver or customer), their phone and the vehicle plate; phone and plate are optional.
    /// </summary>
    public async Task<GoodsIssue> DeliverAsync(int id, string? receiverName, int userId, string? receiverPhone = null, string? vehiclePlate = null)
    {
        var issue = await LoadAsync(id);
        EnsureStatus(issue, IssueStatus.Ready, "không còn chờ lấy hàng");
        EnsurePicker(issue, userId);
        var receiver = CatalogService.Clean(receiverName);
        var phone = CatalogService.Clean(receiverPhone);
        var plate = CatalogService.Clean(vehiclePlate)?.ToUpperInvariant();
        new Validator()
            .Check(receiver is not null, "receiverName", "Nhập tên người nhận hàng.")
            .Check(receiver is null || receiver.Length <= 100, "receiverName", "Tên người nhận tối đa 100 ký tự.")
            .Check(phone is null || ValidPhone(phone), "receiverPhone", "Số điện thoại gồm 8–15 chữ số (được dùng dấu cách, +, ., -).")
            .Check(plate is null || (plate.Length <= 20 && plate.Any(char.IsDigit) && plate.All(ch => char.IsLetterOrDigit(ch) || " .-".Contains(ch))),
                "vehiclePlate", "Biển số xe gồm chữ, số, dấu chấm hoặc gạch ngang, tối đa 20 ký tự (ví dụ 29C-123.45).")
            .ThrowIfAny();
        var items = issue.Details.SelectMany(d => d.Items).ToList();
        var missing = items.Count(i => i.PickedAt is null);
        if (missing > 0) throw new RuleException($"Còn {missing} sản phẩm chưa quét. Quét đủ trước khi xác nhận giao hàng.");

        foreach (var item in items)
        {
            item.Status = ItemStatus.Issued;
            item.ReceiptDetail.QuantityOnHand -= 1;
        }
        var now = clock.UtcNow;
        issue.Status = IssueStatus.Issued;
        issue.ReceiverName = receiver;
        issue.ReceiverPhone = phone;
        issue.VehiclePlate = plate;
        issue.DeliveredAt = now;
        issue.DeliveredBy = userId;
        issue.Order.Status = OrderStatus.Issued;
        await db.SaveChangesAsync();
        await replenish.CheckAsync(issue.Details.Select(d => d.ProductId));
        return issue;
    }

    // ---------------- Hủy đơn hàng ----------------

    public record CancelResult(Order Order, string? IssueCode);

    /// <summary>
    /// The customer cancelled: the manager (standing in for the sales system) cancels an order not yet delivered, with a reason.
    /// An open issue of it is cancelled too and its items released. The order no longer counts
    /// as ordered (Q8), so net stock rises.
    /// </summary>
    public async Task<CancelResult> CancelOrderAsync(int orderId, string? reason, int managerId)
    {
        var order = await LoadOrderAsync(orderId);
        if (order.Status is OrderStatus.Issued or OrderStatus.Cancelled)
            throw new RuleException($"Đơn {order.ExternalCode} đang “{Labels<OrderStatus>.ToLabel(order.Status)}”, không hủy được.");
        var text = RequireReason(reason);
        var now = clock.UtcNow;
        var open = await db.GoodsIssues.Where(i => i.OrderId == orderId && i.Status == IssueStatus.Ready)
            .Select(i => i.IssueId).ToListAsync();
        GoodsIssue? issue = open.Count > 0 ? await LoadAsync(open[0]) : null;
        if (issue is not null) Cancel(issue, $"Đơn bị hủy: {text}");
        order.Status = OrderStatus.Cancelled;
        order.CancelReason = text;
        order.CancelledAt = now;
        order.CancelledBy = managerId;
        await db.SaveChangesAsync();
        await replenish.CheckAsync(order.Details.Select(d => d.ProductId));
        return new CancelResult(order, issue?.Code);
    }

    // ---------------- helpers ----------------

    /// <summary>8–15 digits, with spaces, +, . or - allowed; at most 20 characters (customer and receiver phones).</summary>
    private static bool ValidPhone(string phone) =>
        phone.Length <= 20 && phone.All(ch => char.IsDigit(ch) || " +.-".Contains(ch)) && phone.Count(char.IsDigit) is >= 8 and <= 15;

    /// <summary>
    /// Lots in <paramref name="lotIds"/> are no longer issuable (quarantined). Swap their reserved items on every open issue for the
    /// next free items by FIFO. Returns the issues that could not be refilled and were cancelled, their orders "Chờ xử lý" (UC_08 3.2).
    /// Does not save; the caller commits with its own change.
    /// </summary>
    public async Task<HashSet<int>> ReplaceFromLotsAsync(List<int> lotIds)
    {
        var affected = await db.StockItems
            .Where(i => lotIds.Contains(i.ReceiptDetailId) && i.Status == ItemStatus.Reserved)
            .Select(i => i.ItemId).ToListAsync();
        return await ReplaceReservedAsync(affected, lotIds, "Không đủ hàng thay thế cho sản phẩm thuộc lô bị cách ly.");
    }

    /// <summary>
    /// Take the given reserved items off their issues and refill each line by FIFO from lots other than <paramref name="excludeLots"/>.
    /// Used when a lot is quarantined and when a stocktake finds reserved items missing. Does not save.
    /// </summary>
    /// <param name="swapped">When given, receives every swap made: the issue, the code taken off and the code reserved in its place.</param>
    public async Task<HashSet<int>> ReplaceReservedAsync(List<int> itemIds, List<int> excludeLots, string cancelReason,
        List<(int IssueId, Replacement Swap)>? swapped = null)
    {
        var affected = await db.StockItems
            .Include(i => i.IssueDetail!).ThenInclude(d => d.Issue).ThenInclude(i => i.Order)
            .Include(i => i.IssueDetail!).ThenInclude(d => d.Product)
            .Include(i => i.ReceiptDetail)
            .Where(i => itemIds.Contains(i.ItemId) && i.Status == ItemStatus.Reserved)
            .ToListAsync();
        var lotIds = excludeLots;
        var taken = new HashSet<int>();
        var held = new HashSet<int>();

        foreach (var byIssue in affected.GroupBy(i => i.IssueDetail!.Issue))
        {
            var issue = byIssue.Key;
            var swaps = new List<(GoodsIssueDetail line, StockItem old, StockItem replacement)>();
            var short_ = false;
            foreach (var byLine in byIssue.GroupBy(i => i.IssueDetail!))
            {
                var need = byLine.Count();
                // Items released in this pass are still free in the database but must not come back; neither may items already taken.
                var candidates = await FreeItems(byLine.Key.ProductId)
                    .Include(i => i.ReceiptDetail)
                    .Where(i => !lotIds.Contains(i.ReceiptDetailId) && !itemIds.Contains(i.ItemId))
                    .Take(need + taken.Count).ToListAsync();
                var fresh = candidates.Where(c => !taken.Contains(c.ItemId) && c.Status == ItemStatus.InStock && c.IssueDetail == null).Take(need).ToList();
                if (fresh.Count < need) { short_ = true; break; }
                swaps.AddRange(byLine.Zip(fresh, (o, n) => (byLine.Key, o, n)));
            }

            if (short_)
            {
                // Only the affected lines may be loaded; release needs every line of the issue.
                await db.Entry(issue).Collection(i => i.Details).Query().Include(d => d.Items).LoadAsync();
                Cancel(issue, cancelReason);
                issue.Order.Status = OrderStatus.OnHold;
                held.Add(issue.IssueId);
                continue;
            }
            foreach (var (line, old, replacement) in swaps)
            {
                swapped?.Add((issue.IssueId, new Replacement(old.SerialCode, replacement.SerialCode, replacement.ReceiptDetail.LotCode)));
                Unreserve(old);
                replacement.Status = ItemStatus.Reserved;
                replacement.IssueDetail = line;
                line.Items.Add(replacement);
                taken.Add(replacement.ItemId);
            }
        }
        return held;
    }

    /// <summary>
    /// Ends an issue without delivery: its items are released (anything already picked goes back on the shelf).
    /// </summary>
    private static void Cancel(GoodsIssue issue, string reason)
    {
        Release(issue);
        ClearPicker(issue);
        issue.Status = IssueStatus.Cancelled;
        issue.CancelReason = reason;
    }

    private static void Unreserve(StockItem item)
    {
        item.Status = ItemStatus.InStock;
        item.IssueDetailId = null;
        item.IssueDetail = null;
        item.PickedAt = null;
    }

    private static void Release(GoodsIssue issue)
    {
        foreach (var d in issue.Details)
        {
            foreach (var item in d.Items.Where(i => i.Status == ItemStatus.Reserved).ToList()) Unreserve(item);
            d.Items.RemoveAll(i => i.IssueDetailId == null);
        }
    }

    private static string RequireReason(string? reason)
    {
        var text = CatalogService.Clean(reason);
        new Validator()
            .Check(text is { Length: >= 5 }, "reason", "Bắt buộc nhập lý do (tối thiểu 5 ký tự).")
            .Check(text is null || text.Length <= 255, "reason", "Lý do tối đa 255 ký tự.")
            .ThrowIfAny();
        return text!;
    }

    private static void EnsureStatus(GoodsIssue issue, IssueStatus expected, string what)
    {
        if (issue.Status != expected)
            throw new RuleException($"Phiếu {issue.Code} đang “{Labels<IssueStatus>.ToLabel(issue.Status)}”, {what}.");
    }

    private async Task<Order> LoadOrderAsync(int id) =>
        await db.Orders.Include(o => o.Details).ThenInclude(d => d.Product).SingleOrDefaultAsync(o => o.OrderId == id)
        ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

    private async Task<GoodsIssue> LoadAsync(int id) =>
        await db.GoodsIssues
            .Include(i => i.Order)
            .Include(i => i.Picker)
            .Include(i => i.Details).ThenInclude(d => d.Items).ThenInclude(it => it.ReceiptDetail).ThenInclude(r => r.Product)
            .Include(i => i.Details).ThenInclude(d => d.Product)
            .SingleOrDefaultAsync(i => i.IssueId == id)
        ?? throw new NotFoundException("Không tìm thấy phiếu xuất.");
}
