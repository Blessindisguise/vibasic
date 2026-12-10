# Kịch bản demo Vibasic (7–8 phút)

Demo đi qua đủ 5 quy trình, mỗi quy trình làm thật một lần trên app:

1. Nhập kho
2. Xử lý hàng lỗi
3. Xuất kho theo FIFO
4. Kiểm kê
5. Ra quyết định bổ sung hàng và báo cáo

Các trạng thái khác (phiếu bị từ chối, biên bản đang xử lý, đơn bị hủy…) đã có sẵn trong dữ liệu mẫu, chỉ mở ra khi được hỏi (xem [Nếu bị hỏi](#nếu-bị-hỏi-mở-ở-đâu)).

Tên hàng, lô và số lượng dưới đây lấy từ dữ liệu demo nạp mới. Nạp lại vào ngày khác thì số lượng có thể lệch đôi chút, nhưng các bước vẫn làm được như nhau.

## Chuẩn bị (15 phút trước khi demo)

1. **Nạp lại dữ liệu demo vào đúng ngày demo.** Bước này cho dữ liệu sạch sau các lần tập, và các việc "hôm nay" mang đúng ngày. Chạy trong PowerShell:

   ```powershell
   & "$env:LOCALAPPDATA\Vibasic\stop-vibasic.ps1"
   cd C:\Users\Admin\Documents\vibasic\api
   dotnet ef database drop -f -p Vibasic.Infrastructure -s Vibasic.Api
   & "$env:LOCALAPPDATA\Vibasic\start-vibasic.ps1"
   ```

   Chờ khoảng 1 phút. Log trong `%LOCALAPPDATA%\Vibasic\logs` phải có dòng `[demo seed] Tình huống demo: … 0 bước bỏ qua`. Mỗi lần tập xong thì nạp lại.

2. **Mở hai cửa sổ trình duyệt.** Phiên đăng nhập lưu chung trong một trình duyệt, nên hai vai trò phải ở hai cửa sổ tách biệt. Mật khẩu chung `Vibasic@123`.
   - **Trái, Chrome thường:** đăng nhập `quanly`, để ở màn **Tổng quan**.
   - **Phải, Chrome ẩn danh** (Ctrl+Shift+N): đăng nhập `nhanvien1`, để ở màn **Xuất kho**. Thu hẹp cửa sổ cỡ tablet cho đúng tinh thần "nhân viên dùng tablet".

3. Zoom 90% ở cả hai cửa sổ để thấy đủ bảng. Các trang in mở ở tab mới: xem xong đóng ngay để khỏi lạc tab.

4. Khi demo không có máy quét. Kịch bản dùng nút **Chọn mã** để thay cho việc quét tem.

5. Ở cửa sổ Quản lý, vào **Tra cứu lô**, gõ `KHA-04` để xem số tồn của lô. Lúc demo kiểm kê sẽ nhập ít hơn số này 1 đơn vị (dữ liệu mẫu là 37, nên nhập 36). Bước này cần làm trước, vì màn đếm không hiện số của hệ thống cho tới khi đếm xong.

## Dòng thời gian

| Thời gian | Quy trình | Cửa sổ | Kết quả thấy được |
|---|---|---|---|
| 0:00–0:30 | Mở đầu | Quản lý | Tổng quan kho, việc chờ duyệt, cảnh báo |
| 0:30–1:40 | 1. Nhập kho | Nhân viên | Phiếu có lô đạt và lô cách ly, mỗi sản phẩm một mã |
| 1:40–2:20 | 1. Duyệt phiếu nhập | Quản lý | Tồn được ghi nhận sau khi duyệt |
| 2:20–3:10 | 2. Xử lý hàng lỗi | Quản lý → Nhân viên | Biên bản Chờ duyệt → Chờ xử lý → Đang xử lý → Đã xử lý |
| 3:10–5:10 | 3. Xuất kho | Nhân viên | Phân bổ FIFO, lấy hàng, thay hàng lỗi, giao hàng |
| 5:10–6:20 | 4. Kiểm kê | Quản lý → Nhân viên → Quản lý | Chênh lệch, duyệt, tồn được điều chỉnh |
| 6:20–7:30 | 5. Bổ sung hàng | Quản lý | ROP, EOQ, đề xuất theo ưu tiên, báo cáo in |
| 7:30–8:00 | Báo cáo, kết | Quản lý | Báo cáo tồn kho và biến động nhập xuất |

## Kịch bản chi tiết

Quy ước: **chữ đậm** là nút hoặc ô trên màn hình; "Nói:" là lời dẫn gợi ý.

### 0:00–0:30 · Mở đầu (Quản lý)

- Chỉ vào màn **Tổng quan**: số việc chờ duyệt, cảnh báo tồn kho, phiếu xuất trong ngày.
- Nói: "Vibasic quản lý kho đồ gỗ gia dụng ở Long Biên. Quản lý làm việc trên máy tính, nhân viên kho dùng tablet. Mỗi sản phẩm có mã định danh riêng, mỗi lô gắn với một phiếu nhập, hàng xuất theo nguyên tắc nhập trước xuất trước (FIFO). Dữ liệu mẫu là 12 tuần hoạt động của kho."

### 0:30–1:40 · Nhập kho (Nhân viên)

1. **Nhập kho** → **Lập phiếu nhập**.
2. **Nhà cung cấp**: Gỗ keo Phú Thịnh. **Số chứng từ giao hàng**: `PT-HD-09001`.
3. Mặt hàng: **MUO-01 Muỗng gỗ ăn súp 18cm**. **Số thực nhận** `20`, **Số không đạt** `2`, **Mô tả lỗi**: `Cán muỗng bị nứt sau khi sấy.`
   - Nói: "Danh sách mặt hàng chỉ gồm hàng của nhà cung cấp đã chọn. Hàng không đạt được ghi ngay trên phiếu."
4. **Lưu và tạo mã lô**.
   - Nói: "Hệ thống tách thành hai lô: 18 cái đạt ở trạng thái Bình thường, 2 cái không đạt ở trạng thái Tạm cách ly. Mỗi sản phẩm được cấp một mã riêng."
5. **In mã vạch**: tab mới hiện tem lô và tem từng sản phẩm. Xem 3 giây rồi đóng tab.
6. **Xác nhận nhập kho và gửi duyệt** → **Gửi duyệt**.
   - Nói: "Hệ thống tự lập biên bản bất thường cho lô không đạt. Tồn kho chưa thay đổi, vì tồn chỉ được ghi nhận khi Quản lý duyệt."

### 1:40–2:20 · Duyệt phiếu nhập (Quản lý)

1. **Chờ duyệt** (số trên menu vừa tăng) → tab **Phiếu nhập kho** → bấm phiếu vừa gửi (Gỗ keo Phú Thịnh, `PT-HD-09001`).
2. **Duyệt phiếu** → **Duyệt phiếu**.
   - Nói: "Sau khi duyệt, 20 sản phẩm vào tồn kho. Lô cách ly vẫn chưa xuất được. Hệ thống kiểm tra lại điểm đặt hàng (ROP) của mặt hàng này ngay."

### 2:20–3:10 · Xử lý hàng lỗi (Quản lý → Nhân viên)

1. **Quản lý**: ngay trên phiếu vừa duyệt, phần **Biên bản bất thường** → **Duyệt, khóa lô**.
   - **Hướng xử lý**: Trả nhà cung cấp.
   - **Mô tả hướng xử lý**: `Đóng thùng 2 muỗng lỗi, gửi trả Phú Thịnh, đề nghị giao bù.`
   - Bấm **Duyệt, khóa lô**.
   - Nói: "Duyệt biên bản bắt buộc phải chọn hướng xử lý. Lô lỗi bị khóa, biên bản chuyển sang Chờ xử lý."
2. **Nhân viên**: **Báo lỗi** → ở dòng biên bản vừa duyệt, bấm **Nhận xử lý**.
   - Nói: "Mỗi lúc chỉ một nhân viên xử lý một biên bản."
3. Bấm **Hoàn thành xử lý** → **Hoàn thành**.
   - Nói: "Hàng trả nhà cung cấp chuyển sang Đã loại bỏ, lô về tồn 0. Nếu hướng xử lý là sửa chữa thì hàng quay lại kho và lô được mở khóa."

### 3:10–5:10 · Xuất kho (Nhân viên)

1. **Xuất kho** → tab **Đơn chờ xuất**.
   - Nói: "Đơn hàng được nhận tự động từ hệ thống bán hàng. Đơn đủ hàng có dấu Đủ hàng."
   - *(Có thể bỏ)* Mở đơn của **Khách sạn Lá Phong**: hiện **Thiếu hàng**, vì lô khay KHA-01 đang tạm cách ly. Quay lại.
2. Mở đơn của **Siêu thị Minh Châu Long Biên** (Đũa tre ×20, Đũa gỗ dừa ×10, Ống cắm đũa ×4).
   - Nói: "Hệ thống phân bổ sẵn lô và mã cần lấy theo FIFO, lô nhập trước lấy trước."
3. **Lập phiếu xuất** → **Lập phiếu**.
   - Nói: "Phiếu xuất không cần Quản lý duyệt: các sản phẩm được giữ chỗ ngay và phiếu sẵn sàng để lấy hàng."
4. **Bắt đầu lấy hàng**.
   - Nói: "Mỗi lúc chỉ một nhân viên giữ phiếu. Người khác mở phiếu chỉ xem được."
5. Ở từng lô bấm **Chọn mã** → **Chọn tất cả** → **Lấy … sản phẩm**. Phiếu có 3 lô, thanh tiến độ tăng dần.
   - Nói: "Thực tế nhân viên quét tem từng sản phẩm hoặc tem lô. Mã ngoài phiếu, sai lô FIFO hay thuộc lô bị khóa đều bị từ chối. Tem khó quét thì gõ vài số cuối vào ô quét rồi chọn mã trong gợi ý, hoặc dùng nút Chọn mã. Phiếu giữ cả lô thì có thêm nút Lấy cả lô."
   - *(Có thể bỏ)* Gõ 4 số cuối của một mã còn "Chưa lấy" vào ô quét, bấm vào gợi ý để lấy. Ngay dưới ô quét hiện nút **Bỏ lấy mã này** và **Báo lỗi mã này**.
6. **Báo hàng lỗi**:
   - **Tìm sản phẩm lỗi**: bấm chọn 1 mã Đũa tre.
   - **Mô tả lỗi**: `Hộp bị móp, đũa cong.`
   - Bấm **Lập biên bản**.
   - Nói: "Sản phẩm lỗi được tách ra, và hệ thống lấy ngay sản phẩm kế tiếp theo FIFO thay vào, không phải chờ Quản lý duyệt biên bản."
7. Dưới ô quét hiện "Lấy SP-… thay SP-… (lô …)". Ở lô Đũa tre bấm **Chọn mã** → lấy mã thay thế đó.
   - Nói: "Mã lỗi chuyển trạng thái Lỗi, để ở khu hàng lỗi cùng biên bản, không trả lên kệ."
8. **Xác nhận giao hàng**:
   - **Người nhận hàng tại kho**: `Tài xế Nguyễn Văn Bình`
   - **Số điện thoại người nhận**: `0912 345 678`
   - **Biển số xe**: `29C-123.45`
   - Bấm **Xác nhận đã giao**.
   - Nói: "Sản phẩm chuyển Đã xuất, tồn từng lô giảm, thông tin người nhận và xe được lưu lại để đối chiếu."

### 5:10–6:20 · Kiểm kê (Quản lý → Nhân viên → Quản lý)

1. **Quản lý**: **Kiểm kê** → **Lập kế hoạch kiểm kê**.
   - **Loại kế hoạch**: Chỉ định. **Phạm vi**: Một số lô.
   - **Ngày dự kiến thực hiện**: hôm nay.
   - Gõ `KHA-04` vào ô lọc lô, tick lô của **Khay gỗ trang trí khắc laser**.
   - Bấm **Lưu kế hoạch**.
2. **Nhân viên**: **Kiểm kê** → mở kế hoạch vừa lập. Ở lô KHA-04 chọn **Nhập số**, **Số thực tế** `36` (số đã xem ở bước chuẩn bị trừ 1).
   - Hệ thống hiện "Trên kệ theo hệ thống 37 · Thiếu 1 cái".
   - Nói: "Nhân viên đếm mù: số của hệ thống chỉ hiện sau khi đếm xong, để số đếm khách quan. Đếm bằng cách quét tem cũng được, khi đó hệ thống biết chính xác mã nào bị thiếu."
3. **Lý do chênh lệch**: `Vỡ 1 khay khi sắp xếp kệ.` → **Gửi phiếu kiểm kê** → **Gửi phiếu**.
4. **Quản lý**: **Chờ duyệt** → tab **Phiếu kiểm kê** → mở phiếu có lô KHA-04 → **Duyệt và điều chỉnh tồn** → **Duyệt và điều chỉnh**.
   - Nói: "Một sản phẩm chuyển Thất thoát, tồn lô giảm còn 36, kế hoạch hoàn thành. Từ chối thì tồn giữ nguyên và nhân viên đếm lại."

### 6:20–7:30 · Ra quyết định bổ sung hàng (Quản lý)

1. **Cảnh báo tồn kho** → tab **Đang mở** → bấm dòng **KHA-01 Khay gỗ chữ nhật**.
   - Nói: "Hệ thống tính nhu cầu trung bình ngày (d) từ đơn hàng 4 tuần gần nhất. Từ đó: tồn kho an toàn SS = z × σ × √L, điểm đặt hàng ROP = d × L + SS, lượng đặt hàng kinh tế EOQ = √(2DS/H). Khi tồn ròng (tồn khả dụng trừ đơn chưa xuất) không lớn hơn ROP thì mở cảnh báo."
2. **Xem đề xuất bổ sung**.
   - Nói: "Đề xuất được nhóm theo nhà cung cấp, sắp theo mức ưu tiên Khẩn cấp, Cần đặt, Theo dõi. Số lượng đề xuất bằng ROP + EOQ − tồn ròng."
3. Tick các đề xuất của nhóm **Xưởng gỗ Minh Long** (nhóm có dòng Khẩn cấp) → **Lập báo cáo … đề xuất** → **Lập báo cáo**.
4. Tab mới mở báo cáo đề xuất khổ A4 để gửi bộ phận mua hàng. Xem rồi đóng.
   - Nói: "Hệ thống chỉ gợi ý. Mua gì, khi nào do bộ phận mua hàng quyết định."

### 7:30–8:00 · Báo cáo và kết (Quản lý)

1. **Báo cáo** → **Báo cáo tồn kho**: tồn tách thành khả dụng, giữ chỗ, tạm cách ly, đã khóa và hàng lỗi.
2. Chuyển sang **Báo cáo biến động nhập xuất**: nhập, xuất, điều chỉnh trong kỳ, tồn đầu kỳ và cuối kỳ. Chỉ vào **In báo cáo** và **Xuất Excel (CSV)**, không cần bấm.
3. Nói: "Mọi thao tác vừa rồi, từ nhập, xuất, kiểm kê đến xử lý hàng lỗi, đều ghi lại người làm và thời điểm, và đã tự cập nhật cảnh báo, đề xuất bổ sung hàng."

## Nếu chậm giờ

Bỏ các phần sau theo thứ tự này, mỗi phần tiết kiệm khoảng 20–30 giây:

1. Mở đơn thiếu hàng (bước 1 phần xuất kho).
2. In mã vạch.
3. Báo hàng lỗi khi xuất (bước 6–7 phần xuất kho): chỉ cần nói rằng có nút **Báo hàng lỗi**.
4. Báo cáo biến động nhập xuất.

## Nếu bị hỏi: mở ở đâu

Các tình huống này đã có sẵn trong dữ liệu mẫu:

| Câu hỏi | Mở ở đâu (Quản lý) |
|---|---|
| Phiếu nhập bị từ chối thì sao? | **Phiếu nhập kho**, lọc trạng thái Từ chối: phiếu thớt teak THT-03, có lý do từ chối |
| Lô cách ly khi nhập trông thế nào? | **Chờ duyệt** → **Phiếu nhập kho**: phiếu Gỗ keo Phú Thịnh (MUO-01 lỗi 6 cái, MUO-03 lệch chứng từ 5 cái) |
| Biên bản đang được xử lý? | **Biên bản bất thường**: biên bản vá gỗ MUO-02, hướng Sửa chữa, đang xử lý |
| Nghi lỗi cả lô? | **Biên bản bất thường**: biên bản khay KHA-01 "nghi cả lô bị mọt", lô đang tạm cách ly |
| Lấy cả lô một lần? | **Phiếu xuất kho**: phiếu Ống cắm đũa KHA-02 của Đại lý Thanh Tâm Gia Lâm. Mở bằng tài khoản nhân viên để thấy nút **Lấy cả lô** |
| Khách hủy đơn? | **Phiếu xuất kho**, lọc Đã hủy: phiếu có lý do "Đơn bị hủy: khách gọi hủy…". Nút **Hủy đơn** nằm trên phiếu chưa giao |
| Không đủ hàng? | **Phiếu xuất kho** → **Đơn hàng chưa giao**: đơn THT-04 ×300 ở trạng thái Chờ xử lý |
| Kiểm kê bị từ chối, kiểm bằng quét tem? | **Kiểm kê** → tab **Phiếu kiểm kê**: phiếu thớt THT-01 bị từ chối. Phiếu đã duyệt gồm lô DUA-01 (nhập số, thiếu 2) và lô MUO-01 (quét tem, 1 mã thất thoát) |
| Mặt hàng chậm luân chuyển, chưa đủ dữ liệu? | **Cảnh báo tồn kho** → tab **Tất cả mặt hàng**: KHA-04 chậm luân chuyển, THT-04 chưa đủ dữ liệu |
| Truy một sản phẩm, một lô? | **Tra cứu lô**: gõ mã lô hoặc mã sản phẩm, xem trạng thái từng sản phẩm |
