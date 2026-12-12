# Script thuyết trình bảo vệ khóa luận Vibasic (≈ 15 phút)

Đề tài: *Xây dựng phần mềm hỗ trợ quản lý tồn kho ứng dụng mô hình EOQ và ROP cho Công ty TNHH Vibasic*.

Bài trình bày đi theo 22 slide. Phần demo nằm ở slide 20 và làm thật trên app đủ 5 quy trình: nhập kho, xử lý hàng lỗi, xuất kho theo FIFO, kiểm kê, ra quyết định bổ sung hàng.

Quy ước:
- Đoạn trích dẫn (`>`) là lời nói.
- **Chữ đậm** là nút hoặc ô trên màn hình.
- "Nói:" là lời dẫn khi demo.

Ghi chú của từng slide là bản rút gọn của file này.

## Phân bổ thời gian

| Phần | Slide | Thời lượng |
|---|---|---|
| Mở đầu | 1–2 | 0:25 |
| 1. Tổng quan về đề tài | 3–6 | 1:45 |
| 2. Cơ sở lý luận và công cụ | 7–9 | 2:00 |
| 3. Phân tích và thiết kế hệ thống | 10–19 | 2:20 |
| 4. Demo sản phẩm | 20 | 7:30 |
| 5. Tổng kết, cảm ơn | 21–22 | 0:50 |
| **Tổng** | | **≈ 14:50** |

Phần lý thuyết nói nhanh vừa phải. Riêng slide 8 (ROP, EOQ) là trọng tâm, nói chậm. Nếu hội đồng giới hạn thời gian ngắn hơn, cắt demo theo mục [Nếu chậm giờ](#nếu-chậm-giờ).

## Chuẩn bị (15 phút trước giờ bảo vệ)

1. **Nạp lại dữ liệu demo vào đúng ngày bảo vệ.** Bước này cho dữ liệu sạch sau các lần tập, và các việc "hôm nay" mang đúng ngày. Mỗi lần tập xong cũng nạp lại.
   - Máy đã cài script khởi động (`%LOCALAPPDATA%\Vibasic`):

     ```powershell
     & "$env:LOCALAPPDATA\Vibasic\stop-vibasic.ps1"
     cd <thư mục vibasic>\api
     dotnet ef database drop -f -p Vibasic.Infrastructure -s Vibasic.Api
     & "$env:LOCALAPPDATA\Vibasic\start-vibasic.ps1"
     ```

   - Máy chạy bằng lệnh: dừng API (Ctrl+C), rồi chạy:

     ```powershell
     cd <thư mục vibasic>\api
     dotnet tool restore
     dotnet ef database drop -f -p Vibasic.Infrastructure -s Vibasic.Api
     dotnet run --project Vibasic.Api --launch-profile http
     ```

     Ở cửa sổ khác chạy `cd <thư mục vibasic>\web; npm run dev -- --host`.

   Chờ khoảng 1 phút. Log của API phải có dòng `[demo seed] Tình huống demo: … 0 bước bỏ qua`.

2. **Mở hai cửa sổ trình duyệt, đặt cạnh nhau.** Phiên đăng nhập lưu chung trong một trình duyệt, nên hai vai trò phải ở hai cửa sổ tách biệt. Mật khẩu chung `Vibasic@123`.
   - **Trái, Chrome thường:** đăng nhập `quanly`, để ở màn **Tổng quan**.
   - **Phải, Chrome ẩn danh** (Ctrl+Shift+N): đăng nhập `nhanvien1`, để ở màn **Xuất kho**.

3. Zoom 90% ở cả hai cửa sổ để thấy đủ bảng. Các trang in mở ở tab mới: xem xong đóng ngay để khỏi lạc tab.

4. Kịch bản dùng nút **Chọn mã** để lấy hàng, không cần đọc tem.

5. Ở cửa sổ Quản lý, vào **Tra cứu lô**, gõ `KHA-04` để xem số tồn của lô. Lúc demo kiểm kê sẽ nhập ít hơn số này 1 đơn vị (dữ liệu mẫu là 37, nên nhập 36). Bước này cần làm trước, vì màn đếm không hiện số của hệ thống cho tới khi đếm xong.

6. Mở bộ slide ở chế độ trình chiếu, để sẵn slide 1. Khi tới slide 20 thì chuyển sang trình duyệt; demo xong quay lại slide 21.

## Mở đầu

### Slide 1 · Bìa · 0:15

> Em xin kính chào các thầy cô trong hội đồng. Em là Bùi Đức Duy, sinh viên lớp Hệ thống thông tin quản lý 65A. Hôm nay em xin trình bày khóa luận với đề tài “Xây dựng phần mềm hỗ trợ quản lý tồn kho ứng dụng mô hình EOQ và ROP cho Công ty TNHH Vibasic”, dưới sự hướng dẫn của ThS. Trần Dũng Khánh.

### Slide 2 · Nội dung trình bày · 0:10

> Bài trình bày của em gồm năm phần: tổng quan về đề tài, cơ sở lý luận và công cụ, phân tích và thiết kế hệ thống, demo phần mềm, và tổng kết.

## 1. Tổng quan về đề tài

### Slide 3 · Đơn vị triển khai · 0:20

> Đề tài được triển khai cho Công ty TNHH Vibasic, thành lập năm 2022 tại Hà Nội. Công ty sản xuất thớt và đồ dùng nhà bếp bằng gỗ ghép, đạt chuẩn BSCI, gỗ đạt FSC-COC, và xuất khẩu sang Mỹ, EU, Nhật Bản, Hàn Quốc. Người dùng phần mềm là Quản lý kho và Nhân viên kho.

### Slide 4 · Hiện trạng · 0:25

> Hiện nay kho đã có máy tính và ghi chép nhập, xuất, tồn bằng Excel, nhưng chưa có phần mềm riêng, và chưa có công cụ nào cho biết khi nào cần đặt hàng, đặt bao nhiêu. Nhập, xuất ghi tay nên khó theo dõi từng lô; số tồn dễ lệch thực tế; báo cáo và kiểm kê làm thủ công; còn bổ sung hàng dựa vào kinh nghiệm.

### Slide 5 · Điểm nghẽn · 0:40

> Từ hiện trạng đó, em xác định điểm nghẽn ở bốn nghiệp vụ vận hành kho và ở khâu bổ sung hàng; phần nền xanh dưới mỗi cột là cách phần mềm giải quyết.
> Nhập kho chưa định danh theo lô, nên phiếu nhập được lập theo đơn mua hàng của Phòng Thu mua, mỗi dòng phiếu là một lô và mỗi sản phẩm có mã riêng. Xuất kho khó đúng FIFO, nên hệ thống tự chọn lô nhập sớm nhất và chỉ nhận mã thuộc các lô của phiếu. Kiểm kê phát hiện sai lệch chậm, nên chênh lệch được ghi trên phiếu và Quản lý duyệt rồi mới điều chỉnh tồn. Hàng lỗi thì lô bị cách ly hoặc khóa, không xuất được.
> Và quan trọng nhất là bổ sung hàng: thay vì đặt theo cảm tính, hệ thống cảnh báo khi tồn ròng chạm ROP và đề xuất số lượng theo EOQ.

### Slide 6 · Mục tiêu · 0:20

> Đề tài có hai mục tiêu: xây dựng phần mềm quản lý tập trung nhập – xuất – tồn kho theo lô và từng sản phẩm; và ứng dụng ROP, tồn kho an toàn, EOQ để cảnh báo tồn thấp và đề xuất bổ sung hàng. Phạm vi là kho của Vibasic, từ tháng 8 đến tháng 11 năm 2026; phần mềm nhận đơn hàng và đơn mua hàng qua API, không làm thay nghiệp vụ mua hàng, bán hàng và kế toán. Em tiếp cận hệ thống từ trên xuống và mô hình hóa bằng UML.

## 2. Cơ sở lý luận và công cụ

### Slide 7 · Khái niệm và công cụ · 0:20

> Đề tài dựa trên ba nhóm khái niệm: nghiệp vụ kho gồm quản lý tồn kho, quản lý theo lô và FIFO; mô hình định lượng gồm ROP, tồn kho an toàn và EOQ; và phát triển hệ thống gồm ứng dụng web, vòng đời phần mềm, tiếp cận hệ thống, UML. Phần mềm được xây dựng bằng React, TypeScript, ASP.NET Core và SQL Server.

### Slide 8 · Mô hình ROP và EOQ · 1:00 (trọng tâm, nói chậm)

> Đây là phần trọng tâm của đề tài.
> ROP trả lời câu hỏi khi nào cần đặt hàng: điểm đặt hàng lại bằng nhu cầu bình quân ngày d nhân thời gian giao hàng L, cộng tồn kho an toàn SS. SS bằng z nhân sigma nhân căn L, bù cho dao động nhu cầu trong lúc chờ hàng; em chọn z bằng 1,65, tương ứng mức phục vụ 95%. d và sigma tính từ 28 ngày gần nhất.
> EOQ trả lời câu hỏi mỗi lần đặt bao nhiêu, để tổng chi phí đặt hàng và lưu kho nhỏ nhất: EOQ bằng căn của 2DS chia H.
> Hai chỉ số được so với tồn ròng, tức tồn khả dụng trừ hàng của các đơn chưa xuất. Số lượng đề xuất Q bằng ROP cộng EOQ trừ tồn ròng: bù phần đã thiếu so với ROP rồi cộng một EOQ; nếu tồn ròng đúng bằng ROP thì Q bằng EOQ như mô hình gốc.
> Ví dụ: d bằng 3, sigma bằng 2, L bằng 7 ngày thì ROP khoảng 29,73, EOQ bằng 148; tồn ròng còn 25 nên hệ thống đề xuất khoảng 153 sản phẩm.

### Slide 9 · Đề xuất bổ sung hàng · 0:40

> Trong phần mềm, ROP và EOQ được tính lại tự động lúc 2 giờ sáng thứ Hai hằng tuần, còn tồn ròng được so với ROP ngay sau mỗi thay đổi tồn kho hoặc đơn hàng.
> Mỗi đề xuất có mức ưu tiên: Khẩn cấp khi tồn ròng đã hết hoặc không đủ dùng trong thời gian chờ hàng; Cần đặt khi chạm ROP; Theo dõi khi sắp chạm ROP trong 7 ngày. Hệ thống bỏ qua mặt hàng chưa đủ 4 tuần dữ liệu hoặc 8 tuần không có đơn, giới hạn số lượng trong 12 tuần nhu cầu, và không đề xuất trùng khi hàng có thể đang về. Quản lý xem xét rồi lập báo cáo đề xuất gửi Phòng Thu mua để đặt hàng.

## 3. Phân tích và thiết kế hệ thống

### Slide 10 · Sơ đồ chức năng · 0:15

> Sơ đồ chức năng phân rã hệ thống thành năm nhóm: quản lý danh mục, nhập kho, xuất kho, kiểm kê kho – gồm cả xử lý bất thường – và báo cáo thống kê, trong đó có báo cáo hỗ trợ bổ sung hàng.

### Slide 11 · Ca sử dụng tổng quát · 0:15

> Hệ thống có hai tác nhân: Nhân viên kho thực hiện nhập, xuất và quản lý tồn kho; Quản lý phụ trách danh mục, duyệt các nghiệp vụ, dùng chức năng hỗ trợ ra quyết định và báo cáo.

### Slide 12 · Ca sử dụng: Quản lý · 0:10

> Phân rã theo từng tác nhân. Quản lý có 11 ca sử dụng, chia bốn nhóm: quản lý danh mục; kiểm soát nghiệp vụ kho, tức lập kế hoạch kiểm kê và duyệt phiếu nhập, phiếu kiểm kê, biên bản bất thường; hỗ trợ ra quyết định với cảnh báo tồn kho thấp và đề xuất bổ sung hàng; và báo cáo thống kê.

### Slide 13 · Ca sử dụng: Nhân viên kho · 0:10

> Nhân viên kho có 9 ca sử dụng ở ba nhóm nhập kho, xuất kho và tồn kho. Lập phiếu nhập bao gồm in mã vạch lô và kiểm định chất lượng; lập phiếu xuất cũng bao gồm kiểm định chất lượng. Cả 20 ca sử dụng được đặc tả chi tiết trong báo cáo.

### Slide 14 · Hoạt động: nhập kho · 0:15

> Ba sơ đồ hoạt động tiếp theo là các luồng em sẽ làm lại trong phần demo. Với nhập kho, nhân viên lập phiếu theo đơn mua hàng của Phòng Thu mua; hệ thống tạo lô Bình thường cho hàng đạt, lô Tạm cách ly cho hàng không đạt, cấp mã từng sản phẩm và tự lập biên bản cho lô không đạt. Tồn kho chỉ được ghi nhận khi Quản lý duyệt phiếu; phiếu bị từ chối thì nhân viên sửa theo lý do rồi gửi lại.

### Slide 15 · Hoạt động: xuất kho · 0:15

> Xuất kho không cần Quản lý duyệt, nên chỉ có hai làn. Hệ thống phân bổ lô theo FIFO; thiếu hàng thì đơn chờ xử lý. Mỗi phiếu chỉ một nhân viên giữ. Gặp hàng lỗi, hệ thống lập biên bản và thay ngay hàng khác theo FIFO. Khi giao, nhân viên ghi người nhận, số điện thoại, biển số xe; hệ thống trừ tồn từng lô và kiểm tra lại ROP.

### Slide 16 · Hoạt động: kiểm kê · 0:10

> Kiểm kê bắt đầu từ kế hoạch của Quản lý. Nhân viên đếm từng lô, lô chênh lệch phải ghi lý do, hàng lỗi được báo ngay. Tồn kho chỉ được điều chỉnh theo số đếm khi Quản lý duyệt phiếu; từ chối thì kế hoạch quay lại để kiểm lại.

### Slide 17 · Tuần tự: ROP và cảnh báo · 0:15

> Hai sơ đồ tuần tự mô tả phần hỗ trợ ra quyết định. Sơ đồ thứ nhất: mỗi tuần, với từng mặt hàng, hệ thống lấy nhu cầu 4 tuần và thời gian giao hàng, tính d, sigma, SS và ROP. Mỗi khi tồn kho hoặc đơn hàng thay đổi, tồn ròng không lớn hơn ROP thì mở cảnh báo, vượt ROP thì đóng cảnh báo.

### Slide 18 · Tuần tự: EOQ và đề xuất · 0:15

> Sơ đồ thứ hai: mỗi tuần hệ thống tính EOQ từ nhu cầu năm, chi phí đặt hàng và chi phí lưu kho. Khi tồn ròng không lớn hơn ROP, hệ thống tạo hoặc cập nhật đề xuất với Q bằng ROP cộng EOQ trừ tồn ròng; tồn ròng vượt ROP thì đề xuất được đóng.

### Slide 19 · Sơ đồ lớp · 0:20

> Cơ sở dữ liệu gồm 24 bảng, chia sáu nhóm: danh mục, nhập kho có thêm đơn mua hàng, xuất kho, kiểm kê, biên bản bất thường và hỗ trợ quyết định. Điểm đáng chú ý là không có bảng lô riêng: mỗi dòng chi tiết phiếu nhập là một lô, và mỗi sản phẩm là một bản ghi có mã riêng, nên truy được từng sản phẩm thuộc lô nào, đang ở trạng thái nào.

## 4. Demo sản phẩm (slide 20)

Câu chuyển từ slide 17 sang trình duyệt:

> Sau đây em xin demo phần mềm. Bên trái là tài khoản Quản lý, bên phải là tài khoản Nhân viên kho. Dữ liệu mẫu là 12 tuần hoạt động của kho. Em sẽ làm thật năm quy trình: nhập kho, xử lý hàng lỗi, xuất kho, kiểm kê và bổ sung hàng.

Tên hàng, lô và số lượng dưới đây lấy từ dữ liệu demo nạp mới. Nạp lại vào ngày khác thì số lượng có thể lệch đôi chút, nhưng các bước vẫn làm được như nhau. Các trạng thái khác (phiếu bị từ chối, biên bản đang xử lý, đơn bị hủy…) đã có sẵn trong dữ liệu mẫu, chỉ mở ra khi được hỏi (xem [Câu hỏi cần mở app](#câu-hỏi-cần-mở-app)).

### Dòng thời gian

| Thời gian | Quy trình | Cửa sổ | Kết quả thấy được |
|---|---|---|---|
| 0:00–0:30 | Mở đầu | Quản lý | Tổng quan kho, việc chờ duyệt, cảnh báo |
| 0:30–1:40 | 1. Nhập kho | Nhân viên | Phiếu có lô đạt và lô cách ly, mỗi sản phẩm một mã |
| 1:40–2:20 | 1. Duyệt phiếu nhập | Quản lý | Tồn được ghi nhận sau khi duyệt |
| 2:20–3:10 | 2. Xử lý hàng lỗi | Quản lý → Nhân viên | Biên bản Chờ duyệt → Chờ xử lý → Đang xử lý → Đã xử lý |
| 3:10–5:10 | 3. Xuất kho | Nhân viên | Phân bổ FIFO, lấy hàng, thay hàng lỗi, giao hàng |
| 5:10–6:20 | 4. Kiểm kê | Quản lý → Nhân viên → Quản lý | Chênh lệch, duyệt, tồn được điều chỉnh |
| 6:20–7:30 | 5. Bổ sung hàng | Quản lý | Cảnh báo, đề xuất theo ưu tiên, báo cáo in |
| 7:30–8:00 | Báo cáo (bỏ nếu chậm) | Quản lý | Báo cáo tồn kho và biến động nhập xuất |

### 0:00–0:30 · Mở đầu (Quản lý)

- Chỉ vào màn **Tổng quan**: số việc chờ duyệt, cảnh báo tồn kho, phiếu xuất trong ngày.
- Nói: "Đây là màn hình Quản lý mở ra hằng ngày. Mỗi sản phẩm có mã định danh riêng, mỗi lô gắn với một phiếu nhập, hàng xuất theo nguyên tắc nhập trước xuất trước."

### 0:30–1:40 · Nhập kho (Nhân viên)

1. **Nhập kho** → tab **Đơn mua chờ giao** → bấm đơn của **Gỗ keo Phú Thịnh** (MUO-01 ×20, giao hôm nay).
   - Nói: "Phòng Thu mua đặt hàng và gửi đơn mua sang hệ thống. Hàng về, nhân viên chọn đúng đơn mua đó; mỗi đơn chỉ lập một phiếu nhập."
2. **Số chứng từ giao hàng**: `PT-HD-09001`. Nhà cung cấp và mặt hàng đã lấy sẵn theo đơn.
3. Dòng **MUO-01 Muỗng gỗ ăn súp 18cm** (Đặt mua 20): **Số thực nhận** `20`, **Số không đạt** `2`, **Mô tả lỗi**: `Cán muỗng bị nứt sau khi sấy.`
   - Nói: "Nhân viên đối chiếu số thực nhận với số đặt mua; nếu lệch phải ghi chú lý do. Hàng không đạt được ghi ngay trên phiếu."
4. **Lưu và tạo mã lô**.
   - Nói: "Hệ thống tách thành hai lô: 18 cái đạt ở trạng thái Bình thường, 2 cái không đạt ở trạng thái Tạm cách ly. Mỗi sản phẩm được cấp một mã riêng."
5. **In mã vạch**: tab mới hiện tem lô và tem từng sản phẩm. Xem 3 giây rồi đóng tab.
6. **Xác nhận nhập kho và gửi duyệt** → **Gửi duyệt**.
   - Nói: "Hệ thống tự lập biên bản bất thường cho lô không đạt. Tồn kho chưa thay đổi, vì tồn chỉ được ghi nhận khi Quản lý duyệt."

### 1:40–2:20 · Duyệt phiếu nhập (Quản lý)

1. **Chờ duyệt** (số trên menu vừa tăng) → tab **Phiếu nhập kho** → bấm phiếu vừa gửi (Gỗ keo Phú Thịnh, `PT-HD-09001`).
2. **Duyệt phiếu** → **Duyệt phiếu**.
   - Nói: "Phiếu có bảng đối chiếu với đơn mua. Sau khi duyệt, 20 sản phẩm vào tồn kho và đơn mua chuyển Đã nhập. Lô cách ly vẫn chưa xuất được. Hệ thống kiểm tra lại điểm đặt hàng của mặt hàng này ngay."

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
   - Nói: "Đơn hàng đi vào hệ thống qua giao diện nhận đơn; trong demo là đơn mô phỏng. Đơn đủ hàng có dấu Đủ hàng."
   - *(Có thể bỏ)* Mở đơn của **Khách sạn Lá Phong**: hiện **Thiếu hàng**, vì lô khay KHA-01 đang tạm cách ly. Quay lại.
2. Mở đơn của **Siêu thị Minh Châu Long Biên** (Đũa tre ×20, Đũa gỗ dừa ×10, Ống cắm đũa ×4).
   - Nói: "Hệ thống phân bổ sẵn lô và mã cần lấy theo FIFO, lô nhập trước lấy trước."
3. **Lập phiếu xuất** → **Lập phiếu**.
   - Nói: "Phiếu xuất không cần Quản lý duyệt: các sản phẩm được giữ chỗ ngay và phiếu sẵn sàng để lấy hàng."
4. **Bắt đầu lấy hàng**.
   - Nói: "Mỗi lúc chỉ một nhân viên giữ phiếu. Người khác mở phiếu chỉ xem được."
5. Ở từng lô bấm **Chọn mã** → **Chọn tất cả** → **Lấy … sản phẩm**. Phiếu có 3 lô, thanh tiến độ tăng dần.
   - Nói: "Nhân viên cũng có thể nhập mã trên tem sản phẩm hoặc tem lô vào ô quét. Mã không thuộc các lô của phiếu, hoặc thuộc lô bị khóa, đều bị từ chối. Tem khó đọc thì gõ vài số cuối rồi chọn trong gợi ý. Phiếu giữ cả lô thì có thêm nút Lấy cả lô."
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
   - Nói: "Nhân viên đếm mù: số của hệ thống chỉ hiện sau khi đếm xong, để số đếm khách quan. Nếu đếm theo từng mã trên tem thì hệ thống biết chính xác mã nào bị thiếu."
3. **Lý do chênh lệch**: `Vỡ 1 khay khi sắp xếp kệ.` → **Gửi phiếu kiểm kê** → **Gửi phiếu**.
4. **Quản lý**: **Chờ duyệt** → tab **Phiếu kiểm kê** → mở phiếu có lô KHA-04 → **Duyệt và điều chỉnh tồn** → **Duyệt và điều chỉnh**.
   - Nói: "Một sản phẩm chuyển Thất thoát, tồn lô giảm còn 36, kế hoạch hoàn thành. Từ chối thì tồn giữ nguyên và nhân viên đếm lại."

### 6:20–7:30 · Ra quyết định bổ sung hàng (Quản lý)

1. **Cảnh báo tồn kho** → tab **Đang mở** → bấm dòng **KHA-01 Khay gỗ chữ nhật**.
   - Nói: "Đây là phần áp dụng mô hình. Hệ thống tính d và sigma từ đơn hàng 28 ngày gần nhất, rồi tính SS, ROP và EOQ như các công thức em vừa trình bày. Tồn ròng không lớn hơn ROP thì mở cảnh báo."
2. **Xem đề xuất bổ sung**.
   - Nói: "Đề xuất được nhóm theo nhà cung cấp, sắp theo mức ưu tiên Khẩn cấp, Cần đặt, Theo dõi. Số lượng đề xuất bằng ROP cộng EOQ trừ tồn ròng."
3. Tick các đề xuất của nhóm **Xưởng gỗ Minh Long** (nhóm có dòng Khẩn cấp) → **Lập báo cáo … đề xuất** → **Lập báo cáo**.
4. Tab mới mở báo cáo đề xuất khổ A4 để gửi Phòng Thu mua. Xem rồi đóng.
   - Nói: "Hệ thống chỉ gợi ý. Mua gì, khi nào do Phòng Thu mua quyết định."

### 7:30–8:00 · Báo cáo (Quản lý, bỏ nếu chậm)

1. **Báo cáo** → **Báo cáo tồn kho**: tồn tách thành khả dụng, giữ chỗ, tạm cách ly, đã khóa và hàng lỗi.
2. Chuyển sang **Báo cáo biến động nhập xuất**: nhập, xuất, điều chỉnh trong kỳ, tồn đầu kỳ và cuối kỳ. Chỉ vào **In báo cáo** và **Xuất Excel (CSV)**, không cần bấm.

Câu kết demo, rồi quay lại slide 21:

> Mọi thao tác vừa rồi, từ nhập, xuất, kiểm kê đến xử lý hàng lỗi, đều ghi lại người làm và thời điểm, và tự cập nhật cảnh báo, đề xuất bổ sung hàng. Đó là phần demo của em, em xin chuyển sang phần tổng kết.

### Nếu chậm giờ

Bỏ các phần sau theo thứ tự này, mỗi phần tiết kiệm khoảng 20–30 giây:

1. Báo cáo tồn kho và biến động nhập xuất (đoạn 7:30–8:00).
2. Mở đơn thiếu hàng (bước 1 phần xuất kho).
3. In mã vạch.
4. Báo hàng lỗi khi xuất (bước 6–7 phần xuất kho): chỉ cần nói rằng có nút **Báo hàng lỗi**.

### Nếu app không chạy

Mở báo cáo, mục 3.4 (Hình 3.11–3.26), và trình bày lần lượt bốn luồng nhập kho, xuất kho, kiểm kê, xử lý bất thường theo ảnh màn hình, rồi nói phần bổ sung hàng trên slide 8–9.

## 5. Tổng kết

### Slide 21 · Kết quả, hạn chế, hướng phát triển · 0:40

> Về kết quả, đề tài đã phân tích bốn nghiệp vụ kho, đặc tả 20 ca sử dụng, thiết kế cơ sở dữ liệu 24 bảng, và các quy tắc nghiệp vụ được kiểm tra bằng 101 ca kiểm thử tự động, tất cả đều đạt. Phần mềm quản lý hàng theo lô và từng sản phẩm, xuất kho theo FIFO, và tự động cảnh báo, đề xuất bổ sung theo ROP, EOQ.
> Hạn chế là phần mềm mới chạy thử trên dữ liệu mô phỏng; đã có giao diện nhận đơn hàng và đơn mua hàng nhưng chưa nối với hệ thống bán hàng và Phòng Thu mua; mô hình giả định nhu cầu ổn định, chưa xét mùa vụ và chiết khấu; và mới hỗ trợ một kho.
> Hướng phát triển là chạy thử tại kho để hiệu chỉnh L, S, H theo số liệu thực tế, kết nối hệ thống bán hàng và Phòng Thu mua, phân loại ABC và dự báo theo mùa, và mở rộng cho nhiều kho.

### Slide 22 · Cảm ơn · 0:10

> Em xin chân thành cảm ơn các thầy cô đã lắng nghe. Em rất mong nhận được câu hỏi và góp ý của hội đồng.

## Chuẩn bị trả lời câu hỏi

### Câu hỏi về mô hình và thiết kế

- **Vì sao dùng tồn ròng thay vì tồn thực tế?** Hàng đã có đơn chờ xuất không còn đáp ứng được nhu cầu mới; so ROP với tồn trên kệ sẽ đặt hàng muộn. Tồn ròng = tồn khả dụng (chỉ tính lô Bình thường) − hàng của các đơn chưa xuất.
- **Vì sao z = 1,65?** Tương ứng mức phục vụ 95%, tức 95% khả năng không hết hàng trong thời gian chờ hàng. Đây là mức thường dùng, cân bằng chi phí lưu kho và rủi ro thiếu hàng. Hướng phát triển: phân loại ABC để đặt mức phục vụ khác nhau cho từng nhóm.
- **Vì sao Q = ROP + EOQ − tồn ròng mà không chỉ EOQ?** Khi phát hiện, tồn ròng có thể đã xuống dưới ROP; chỉ đặt EOQ thì khi hàng về vẫn thiếu. Công thức bù phần thiếu rồi cộng EOQ; khi tồn ròng đúng bằng ROP thì Q = EOQ.
- **S, H lấy ở đâu?** Quản lý khai báo L, S, H trong chính sách tồn kho của từng mặt hàng; d, σ, SS, ROP, EOQ do hệ thống tính.
- **Mặt hàng theo mùa thì sao?** d, σ tính trên 28 ngày gần nhất và cập nhật hằng tuần nên theo được xu hướng gần, nhưng chưa dự báo trước mùa vụ. Đây là hạn chế đã nêu, hướng phát triển là dự báo nhu cầu theo mùa.
- **Hai nhân viên cùng lấy một phiếu xuất?** Mỗi lúc chỉ một nhân viên giữ phiếu. Người khác chỉ nhận lại được sau 3 ngày kể từ lúc nhận phiếu, hoặc khi Quản lý gỡ người lấy hàng.
- **Vì sao phiếu xuất không cần duyệt?** Phiếu xuất lập theo đơn hàng, hệ thống tự chọn lô theo FIFO và chỉ nhận mã thuộc các lô của phiếu, nên sai sót đã được chặn ngay lúc lấy hàng; thêm bước duyệt chỉ làm chậm giao hàng.

### Câu hỏi cần mở app

Các tình huống này đã có sẵn trong dữ liệu mẫu:

| Câu hỏi | Mở ở đâu (Quản lý) |
|---|---|
| Phiếu nhập bị từ chối thì sao? | **Phiếu nhập kho**, lọc trạng thái Từ chối: phiếu thớt teak THT-03, có lý do từ chối |
| Lô cách ly khi nhập trông thế nào? | **Chờ duyệt** → **Phiếu nhập kho**: phiếu Gỗ keo Phú Thịnh (MUO-01 lỗi 6 cái, MUO-03 giao thiếu 5 cái so với đơn mua; xem bảng Đối chiếu đơn mua) |
| Đơn mua hàng ở đâu, hủy thế nào? | **Phiếu nhập kho** → **Đơn mua hàng**: đủ trạng thái Chờ giao, Đang nhập, Đã nhập, Đã hủy (đơn KHA-04 bị hủy, có lý do). Màn này chỉ để xem: tạo và hủy đơn mua là việc của Phòng Thu mua, gửi sang qua API; kho không tự hủy đơn mua |
| Hàng đã đặt mua mà chưa về có tính vào tồn không? | **Đề xuất bổ sung**: cột **Đang về** (MUO-01, KHA-02 và dòng Theo dõi MUO-03). Chỉ để tham khảo, tồn ròng theo Q8 không cộng phần này |
| Đề xuất có được làm theo không, hiệu quả thế nào? | Menu **Hiệu quả đề xuất** (nhóm Phân tích): bốn chỉ số (tỷ lệ đề xuất được đặt mua, số lượng đặt so với đề xuất, số ngày từ báo cáo tới lúc đặt, tỷ lệ nhà cung cấp giao đúng hạn L) và bảng từng đề xuất. Bấm các bộ lọc **Chưa đặt mua**, **Đặt ít hơn**, **Giao thiếu**, **Giao trễ** để chỉ ví dụ. Nói: "Đề xuất chỉ là gợi ý; báo cáo này cho thấy Phòng Thu mua làm theo tới đâu và nhà cung cấp giao có đúng L không. Giao trễ thường xuyên thì nên tăng L để ROP sát thực tế." |
| Từng báo cáo đề xuất đã được mua tới đâu? | **Đề xuất bổ sung** → tab **Đã lập báo cáo**: cột **Mua hàng** của từng đề xuất. Hoặc **Báo cáo đề xuất** → bấm một báo cáo để mở **Thực hiện báo cáo** (đơn mua, phiếu nhập, hàng đặt gộp). Đơn mua được nối với báo cáo nhờ Phòng Thu mua ghi mã DX-… khi gửi đơn |
| Biên bản đang được xử lý? | **Biên bản bất thường**: biên bản vá gỗ MUO-02, hướng Sửa chữa, đang xử lý |
| Nghi lỗi cả lô? | **Biên bản bất thường**: biên bản khay KHA-01 "nghi cả lô bị mọt", lô đang tạm cách ly |
| Lấy cả lô một lần? | **Phiếu xuất kho**: phiếu Ống cắm đũa KHA-02 của Đại lý Thanh Tâm Gia Lâm. Mở bằng tài khoản nhân viên để thấy nút **Lấy cả lô** |
| Khách hủy đơn? | **Phiếu xuất kho**, lọc Đã hủy: phiếu có lý do "Đơn bị hủy: khách gọi hủy…". Nút **Hủy đơn** nằm trên phiếu chưa giao |
| Không đủ hàng? | **Phiếu xuất kho** → **Đơn hàng chưa giao**: đơn THT-04 ×300 ở trạng thái Chờ xử lý |
| Kiểm kê bị từ chối, kiểm theo từng mã? | **Kiểm kê** → tab **Phiếu kiểm kê**: phiếu thớt THT-01 bị từ chối. Phiếu đã duyệt gồm lô DUA-01 (nhập số, thiếu 2) và lô MUO-01 (theo từng mã, 1 mã thất thoát) |
| Mặt hàng chậm luân chuyển, chưa đủ dữ liệu? | **Cảnh báo tồn kho** → tab **Tất cả mặt hàng**: KHA-04 chậm luân chuyển, THT-04 chưa đủ dữ liệu |
| Truy một sản phẩm, một lô? | **Tra cứu lô**: gõ mã lô hoặc mã sản phẩm, xem trạng thái từng sản phẩm |
