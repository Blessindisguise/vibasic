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
| Mở đầu | 1–2 | 0:30 |
| 1. Tổng quan về đề tài | 3–6 | 1:45 |
| 2. Cơ sở lý luận và công cụ | 7–9 | 2:10 |
| 3. Phân tích và thiết kế hệ thống | 10–19 | 2:40 |
| 4. Demo sản phẩm | 20 | 7:45 |
| 5. Tổng kết, cảm ơn | 21–22 | 0:50 |
| **Tổng** | | **≈ 15:40** |

Thời lượng ước theo tốc độ nói khoảng 3,5 tiếng mỗi giây; slide 8 (ROP, EOQ) là trọng tâm, nói chậm hơn. Lời nói của mỗi slide đi đúng thứ tự các ý trên màn hình. Nếu hội đồng giới hạn đúng 15 phút, bỏ sẵn hai mục "Mở đơn thiếu hàng" và "In mã vạch" của phần demo; ngắn hơn nữa thì cắt tiếp theo mục [Nếu chậm giờ](#nếu-chậm-giờ).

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

### Slide 1 · Bìa · 0:20

> Em xin kính chào các thầy cô trong hội đồng. Em là Bùi Đức Duy, sinh viên lớp Hệ thống thông tin quản lý 65A. Hôm nay em xin trình bày khóa luận “Xây dựng phần mềm hỗ trợ quản lý tồn kho ứng dụng mô hình EOQ và ROP cho Công ty TNHH Vibasic”, dưới sự hướng dẫn của ThS. Trần Dũng Khánh.

### Slide 2 · Nội dung trình bày · 0:10

> Bài trình bày của em gồm năm phần như trên màn hình: tổng quan về đề tài, cơ sở lý luận và công cụ, phân tích và thiết kế hệ thống, demo sản phẩm, và tổng kết.

## 1. Tổng quan về đề tài

### Slide 3 · Đơn vị triển khai · 0:20

> Đề tài được triển khai tại Công ty TNHH Vibasic, thành lập năm 2022 ở Hà Nội, chuyên thớt và đồ dùng nhà bếp bằng gỗ ghép, đạt chuẩn BSCI, gỗ đạt FSC-COC, xuất khẩu sang Mỹ, EU, Nhật Bản, Hàn Quốc. Phòng Kho là nơi dùng phần mềm, còn Phòng Thu mua dùng báo cáo đề xuất của kho để đặt hàng.

### Slide 4 · Hiện trạng · 0:20

> Hiện kho đã có máy tính, mạng LAN và tệp Excel ghi nhập, xuất, tồn, nhưng chưa có phần mềm riêng, và chưa có công cụ cho biết khi nào cần đặt hàng, đặt bao nhiêu. Hệ quả như bảng bên dưới: khó theo dõi từng lô, số tồn dễ lệch thực tế, báo cáo và kiểm kê làm thủ công, còn bổ sung hàng dựa vào kinh nghiệm.

### Slide 5 · Điểm nghẽn · 0:40

> Từ hiện trạng đó, em xác định năm điểm nghẽn. Mỗi cột là một nghiệp vụ: phía trên là điểm nghẽn, phần nền xanh là cách phần mềm giải quyết.
> Nhập kho chưa định danh theo lô, nên phiếu nhập được lập theo đơn mua, mỗi dòng là một lô, mỗi sản phẩm có mã riêng. Xuất kho khó đúng FIFO, trong khi hàng gỗ để lâu dễ ẩm mốc, nên hệ thống tự chọn lô nhập sớm nhất. Kiểm kê phát hiện sai lệch chậm, nên chênh lệch được ghi trên phiếu, Quản lý duyệt rồi mới điều chỉnh tồn. Hàng lỗi dễ bị xuất nhầm, nên lô bị cách ly hoặc khóa.
> Quan trọng nhất là bổ sung hàng: thay vì đặt theo cảm tính, lúc thiếu lúc thừa, hệ thống cảnh báo khi tồn ròng chạm ROP và đề xuất số lượng theo EOQ.

### Slide 6 · Mục tiêu · 0:25

> Đề tài có hai mục tiêu: xây dựng phần mềm quản lý tập trung nhập – xuất – tồn kho theo lô và theo từng sản phẩm; và ứng dụng ROP, tồn kho an toàn, EOQ để cảnh báo tồn thấp và đề xuất bổ sung hàng. Phạm vi là kho của Vibasic, từ tháng 8 đến tháng 11 năm 2026; đơn hàng và đơn mua hàng nhận qua API, không làm thay mua hàng, bán hàng, kế toán. Em tiếp cận hệ thống từ trên xuống và mô hình hóa bằng UML.

## 2. Cơ sở lý luận và công cụ

### Slide 7 · Khái niệm và công cụ · 0:25

> Phần hai là cơ sở lý luận. Đề tài dựa trên ba nhóm khái niệm: nghiệp vụ kho gồm quản lý tồn kho, quản lý theo lô và FIFO; mô hình định lượng gồm ROP, tồn kho an toàn và EOQ; phát triển hệ thống gồm ứng dụng web, vòng đời phần mềm, tiếp cận hệ thống và UML. Phần mềm được xây dựng bằng React, TypeScript, ASP.NET Core và SQL Server; sơ đồ vẽ bằng Draw.io, mã nguồn quản lý trên GitHub.

### Slide 8 · Mô hình ROP và EOQ · 1:05 (trọng tâm, nói chậm)

> Đây là phần trọng tâm của đề tài. Hình bên phải là mô hình điểm đặt hàng lại: tồn kho giảm dần, chạm ROP thì đặt hàng, sau thời gian giao hàng L thì hàng về.
> ROP trả lời câu hỏi khi nào cần đặt hàng: ROP bằng nhu cầu bình quân ngày d nhân L, cộng tồn kho an toàn SS. SS bằng z nhân sigma nhân căn L, bù cho dao động nhu cầu trong lúc chờ hàng; em chọn z bằng 1,65, ứng với mức phục vụ 95%. d và sigma tính từ 28 ngày gần nhất.
> EOQ trả lời câu hỏi mỗi lần đặt bao nhiêu để tổng chi phí đặt hàng và lưu kho nhỏ nhất: EOQ bằng căn của 2DS chia H.
> Hai chỉ số được so với tồn ròng, tức tồn khả dụng trừ hàng của các đơn chưa xuất. Số lượng đề xuất Q bằng ROP cộng EOQ trừ tồn ròng: bù phần đã hụt so với ROP rồi cộng một EOQ; nếu tồn ròng đúng bằng ROP thì Q bằng EOQ như mô hình gốc.
> Ví dụ ở góc dưới: d bằng 3, sigma bằng 2, L bằng 7 ngày thì ROP khoảng 29,73, EOQ bằng 148; tồn ròng còn 25 nên hệ thống đề xuất khoảng 153 sản phẩm.

### Slide 9 · Đề xuất bổ sung hàng · 0:40

> Trong phần mềm, hai mô hình chạy theo sáu bước trên slide: thu thập nhu cầu, tính chỉ số, kiểm tra tồn ròng, cảnh báo và đề xuất, Quản lý xem xét, rồi xuất báo cáo gửi Phòng Thu mua.
> Đề xuất có hai mức ưu tiên: Khẩn cấp khi tồn ròng đã hết hoặc không đủ dùng hết thời gian giao hàng; Cần đặt khi chạm ROP. Mặt hàng sẽ chạm ROP trong 7 ngày chỉ được theo dõi, chưa tạo đề xuất. Hệ thống bỏ qua hàng chưa đủ 4 tuần dữ liệu hoặc 8 tuần không có đơn, giới hạn số lượng trong 12 tuần nhu cầu, và không đề xuất trùng khi hàng có thể đang về.
> ROP, EOQ được tính lại mỗi tuần; còn tồn ròng được so với ROP ngay sau mỗi thay đổi tồn kho hoặc đơn hàng.

## 3. Phân tích và thiết kế hệ thống

### Slide 10 · Sơ đồ chức năng · 0:10

> Phần ba là phân tích và thiết kế. Sơ đồ chức năng phân rã hệ thống thành năm nhóm: quản lý danh mục, nhập kho, xuất kho, kiểm kê kho – gồm cả xử lý hàng bất thường – và báo cáo thống kê.

### Slide 11 · Ca sử dụng tổng quát · 0:15

> Hệ thống có hai tác nhân, đều dùng phần mềm qua trình duyệt trên máy tính. Nhân viên kho thực hiện nhập kho, xuất kho và quản lý tồn kho; Quản lý phụ trách danh mục, kiểm soát nghiệp vụ qua các bước duyệt, hỗ trợ ra quyết định và báo cáo.

### Slide 12 · Ca sử dụng: Quản lý · 0:15

> Quản lý có 11 ca sử dụng ở bốn nhóm: quản lý danh mục; kiểm soát nghiệp vụ kho, tức lập kế hoạch kiểm kê và duyệt phiếu nhập, phiếu kiểm kê, biên bản bất thường; hỗ trợ ra quyết định với cảnh báo và đề xuất; và báo cáo thống kê.

### Slide 13 · Ca sử dụng: Nhân viên kho · 0:10

> Nhân viên kho có 9 ca sử dụng ở ba nhóm nhập kho, xuất kho và quản lý tồn kho. Cả 20 ca sử dụng của hai tác nhân được đặc tả chi tiết trong báo cáo.

### Slide 14 · Hoạt động: nhập kho · 0:20

> Ba sơ đồ hoạt động tiếp theo là các luồng em sẽ làm lại trong phần demo. Với nhập kho, nhân viên lập phiếu theo đơn mua của Phòng Thu mua; hàng đạt vào lô Bình thường, hàng không đạt vào lô Tạm cách ly và được tự lập biên bản; mỗi sản phẩm có một mã. Tồn kho chỉ ghi nhận khi Quản lý duyệt phiếu; bị từ chối thì nhân viên sửa rồi gửi lại.

### Slide 15 · Hoạt động: xuất kho · 0:20

> Xuất kho không qua bước duyệt nên sơ đồ chỉ có hai làn. Hệ thống phân bổ lô theo FIFO, thiếu hàng thì đơn chuyển Chờ xử lý. Mỗi phiếu chỉ một nhân viên giữ, tối đa 3 ngày. Gặp hàng lỗi thì lập biên bản và hệ thống thay hàng theo FIFO ngay. Khi giao, nhân viên ghi người nhận, số điện thoại, biển số xe; hệ thống trừ tồn từng lô và kiểm tra lại ROP.

### Slide 16 · Hoạt động: kiểm kê · 0:15

> Kiểm kê bắt đầu từ kế hoạch của Quản lý, cho toàn bộ kho hoặc một số lô. Nhân viên đếm từng lô bằng cách nhập số hoặc quét tem; lô chênh lệch phải ghi lý do, hàng lỗi được báo ngay. Quản lý duyệt thì tồn được điều chỉnh theo số đếm; từ chối thì kiểm lại.

### Slide 17 · Tuần tự: ROP và cảnh báo · 0:20

> Hai sơ đồ tuần tự mô tả phần hỗ trợ ra quyết định. Sơ đồ thứ nhất: hằng tuần, với từng mặt hàng, hệ thống lấy nhu cầu 4 tuần gần nhất và thời gian giao hàng, tính d, sigma, SS, ROP rồi lưu lại. Mỗi khi tồn kho hoặc đơn hàng thay đổi, tồn ròng không lớn hơn ROP thì mở hoặc cập nhật cảnh báo, vượt ROP thì đóng cảnh báo.

### Slide 18 · Tuần tự: EOQ và đề xuất · 0:15

> Sơ đồ thứ hai: hằng tuần hệ thống tính EOQ từ nhu cầu năm, chi phí đặt hàng S và chi phí lưu kho H. Khi tồn ròng không lớn hơn ROP, hệ thống tạo hoặc cập nhật đề xuất với Q bằng ROP cộng EOQ trừ tồn ròng; tồn ròng vượt ROP thì đề xuất được đóng.

### Slide 19 · Sơ đồ lớp · 0:20

> Cơ sở dữ liệu gồm 24 bảng, chia sáu nhóm: danh mục, nhập kho có thêm đơn mua hàng, xuất kho, kiểm kê, biên bản và hỗ trợ quyết định. Điểm đáng chú ý là không có bảng lô riêng: mỗi dòng chi tiết phiếu nhập là một lô, mỗi sản phẩm là một bản ghi có mã riêng, nên truy được từng sản phẩm thuộc lô nào, đang ở trạng thái nào.

## 4. Demo sản phẩm (slide 20)

### Slide 20 · Demo · 0:15, rồi chuyển sang trình duyệt

> Phần bốn là demo, với hai tài khoản trên slide và dữ liệu mô phỏng 12 tuần của kho. Em sẽ làm lần lượt năm bước: nhập kho, xử lý hàng lỗi, xuất kho, kiểm kê và bổ sung hàng.

Chuyển sang trình duyệt:

> Bên trái là tài khoản Quản lý, bên phải là tài khoản Nhân viên kho.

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
   - Nói: "Đề xuất được nhóm theo nhà cung cấp, dòng Khẩn cấp xếp trước rồi đến Cần đặt. Dòng Theo dõi là mặt hàng sắp chạm ROP, hiện kèm để cân nhắc đặt chung, nhưng chưa có đề xuất nên không chọn được. Số lượng đề xuất bằng ROP cộng EOQ trừ tồn ròng."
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

> Phần cuối là tổng kết. Về kết quả, đề tài đã phân tích bốn nghiệp vụ kho, đặc tả 20 ca sử dụng, thiết kế cơ sở dữ liệu 24 bảng, và 101 ca kiểm thử tự động đều đạt. Phần mềm quản lý hàng theo lô và từng sản phẩm, xuất kho theo FIFO có kiểm soát bằng mã, tự động cảnh báo và đề xuất bổ sung theo ROP, EOQ.
> Hạn chế là phần mềm mới chạy thử trên dữ liệu mô phỏng 12 tuần; đã có API nhận đơn hàng và đơn mua nhưng chưa nối với hệ thống bán hàng và Phòng Thu mua; mô hình giả định nhu cầu ổn định và thời gian giao cố định, chưa xét mùa vụ, chiết khấu số lượng; và mới áp dụng cho một kho.
> Hướng phát triển là chạy thử tại kho để hiệu chỉnh L, S, H theo số liệu thực tế; kết nối hệ thống bán hàng và Phòng Thu mua; phân loại ABC, dự báo nhu cầu theo mùa; và mở rộng cho nhiều kho.

### Slide 22 · Cảm ơn · 0:10

> Em xin chân thành cảm ơn các thầy cô đã lắng nghe. Em rất mong nhận được câu hỏi và góp ý của hội đồng.

## Chuẩn bị trả lời câu hỏi

Mỗi câu trả lời nên gọn trong 20–40 giây: nói ý chính trước, rồi dẫn tới mục trong báo cáo hoặc mở app nếu cần. Câu nào chưa làm thì nói thẳng là hạn chế và hướng phát triển.

### Về cơ sở lý luận và mô hình

- **Mô hình EOQ dựa trên những giả định nào, có hợp với Vibasic không?** EOQ giả định nhu cầu đều và biết trước, thời gian giao hàng cố định, chi phí S và H không đổi, không có chiết khấu số lượng, hàng về một lần đủ. Nhu cầu thực tế dao động nên đề tài thêm tồn kho an toàn, tính lại ROP, EOQ hằng tuần trên 28 ngày gần nhất và đặt mức trần 12 tuần nhu cầu. Mùa vụ và chiết khấu chưa xét; đây là hạn chế đã nêu.
- **Công thức EOQ ở đâu ra?** Tổng chi phí một năm bằng chi phí đặt hàng (D/Q) × S cộng chi phí lưu kho (Q/2) × H. Lấy đạo hàm theo Q bằng 0 được Q = √(2DS/H); tại đó hai loại chi phí bằng nhau. Mô hình do Harris công bố năm 1913.
- **Mức phục vụ 95% nghĩa là gì, vì sao z = 1,65?** Là xác suất không hết hàng trong thời gian chờ hàng; z = 1,65 tra từ phân phối chuẩn. Đây là mức thường dùng, cân bằng chi phí lưu kho và rủi ro thiếu hàng. Hướng phát triển: phân loại ABC để đặt mức phục vụ khác nhau cho từng nhóm hàng.
- **d và σ tính thế nào, vì sao lấy 28 ngày?** Lấy số lượng đặt hàng theo từng ngày của 28 ngày gần nhất, không tính hôm nay; ngày không có đơn tính là 0, đơn đã hủy không tính. d là trung bình, σ là độ lệch chuẩn của 28 giá trị đó. 28 ngày là 4 tuần trọn, mỗi ngày trong tuần xuất hiện đủ 4 lần, đủ ổn định mà vẫn theo kịp xu hướng gần. Mặt hàng chưa đủ 4 tuần dữ liệu thì không tính.
- **Nhà cung cấp giao trễ, L không cố định thì sao?** Công thức trong đề tài chỉ tính dao động của nhu cầu, coi L cố định. Khi L cũng dao động, tồn kho an toàn mở rộng thành SS = z × √(L × σd² + d² × σL²). Đây là hướng phát triển. Phần mềm đã đo tỷ lệ nhà cung cấp giao đúng hạn ở màn Hiệu quả đề xuất, để Quản lý điều chỉnh L của mặt hàng.
- **Vì sao dùng điểm đặt hàng lại, không kiểm tra tồn theo chu kỳ cố định?** Phần mềm cập nhật tồn sau mỗi nghiệp vụ nên so được tồn ròng với ROP ngay lập tức; đặt hàng theo chu kỳ cố định chỉ hợp khi tồn được đếm định kỳ. ROP, EOQ thì tính lại hằng tuần vì nhu cầu thay đổi chậm.
- **Vì sao dùng tồn ròng thay vì tồn thực tế?** Hàng đã có đơn chờ xuất không còn đáp ứng được nhu cầu mới; so ROP với tồn trên kệ sẽ đặt hàng muộn. Tồn ròng = tồn khả dụng (chỉ tính lô Bình thường) − hàng của các đơn chưa xuất.
- **Lý thuyết cộng cả hàng đang về vào vị thế tồn kho, sao tồn ròng không cộng?** Đơn mua có thể giao trễ, giao thiếu hoặc bị hủy, nên em chọn cách thận trọng: hàng đang về chỉ hiện ở cột Đang về để Quản lý tham khảo. Để không đề xuất trùng, mặt hàng đã lập báo cáo không được đề xuất lại trong L + 3 ngày.
- **Vì sao Q = ROP + EOQ − tồn ròng mà không chỉ EOQ?** Khi phát hiện, tồn ròng có thể đã xuống dưới ROP; chỉ đặt EOQ thì khi hàng về vẫn thiếu. Công thức bù phần thiếu rồi cộng EOQ; khi tồn ròng đúng bằng ROP thì Q = EOQ.
- **S, H lấy ở đâu?** Quản lý khai báo L, S, H trong chính sách tồn kho của từng mặt hàng; d, σ, SS, ROP, EOQ do hệ thống tính.
- **Mặt hàng theo mùa thì sao?** d, σ tính trên 28 ngày gần nhất và cập nhật hằng tuần nên theo được xu hướng gần, nhưng chưa dự báo trước mùa vụ. Đây là hạn chế đã nêu; hướng phát triển là dự báo nhu cầu theo mùa.
- **FIFO trong đề tài khác FIFO trong Chuẩn mực kế toán số 02 thế nào? Sao không dùng FEFO?** Chuẩn mực 02 dùng FIFO để tính giá trị hàng tồn kho; đề tài áp dụng FIFO cho dòng hàng thực tế: lô nhập trước được lấy trước. FEFO dành cho hàng có hạn sử dụng; hàng gỗ không có hạn nhưng để lâu dễ ẩm mốc, nên FIFO phù hợp.
- **Vì sao chọn mô hình lặp và tăng dần?** Yêu cầu được làm rõ dần trong lúc làm, ví dụ việc lập phiếu nhập theo đơn mua được bổ sung về sau. Phần mềm chia theo nghiệp vụ: danh mục, nhập kho, xuất kho, kiểm kê và biên bản, ROP–EOQ, báo cáo; mỗi phần phân tích, thiết kế, lập trình, kiểm thử xong mới sang phần sau.

### Về báo cáo và đề tài

- **Điểm mới so với quản lý bằng Excel hoặc phần mềm kho thông thường?** Ba điểm. Mỗi sản phẩm có mã riêng gắn với lô, nên truy được từng sản phẩm. FIFO do hệ thống chọn lô và kiểm soát bằng mã khi lấy hàng. ROP, EOQ được tính tự động từ dữ liệu đơn hàng, kèm các quy tắc thực tế (tồn ròng, mức ưu tiên, trần 12 tuần, không đề xuất trùng) và hiện rõ căn cứ tính, thay cho mức tồn tối thiểu cố định do người dùng tự đặt.
- **Vì sao chạy thử bằng dữ liệu mô phỏng?** Hiện kho ghi Excel, chưa theo dõi theo lô và từng sản phẩm, nên chưa có lịch sử đúng cấu trúc phần mềm cần. Bộ dữ liệu 12 tuần được sinh theo quy tắc để có đủ các tình huống. Chạy thử tại kho với số liệu thật là hướng phát triển đầu tiên.
- **Làm sao biết đề xuất của hệ thống tốt hơn đặt hàng theo kinh nghiệm?** Trong phạm vi đề tài, em kiểm tra tính đúng của công thức và quy tắc bằng kiểm thử tự động và ví dụ ở mục 2.1.6; hiệu quả thực tế phải đo khi chạy thử tại kho. Phần mềm đã có màn Hiệu quả đề xuất để đo: tỷ lệ đề xuất được đặt mua, số đặt so với đề xuất, nhà cung cấp giao đúng hạn.
- **Vì sao phạm vi không gồm mua hàng, bán hàng?** Đề tài tập trung vào vận hành kho và quyết định bổ sung hàng. Bán hàng thuộc Phòng Kinh doanh, đặt hàng với nhà cung cấp thuộc Phòng Thu mua. Phần mềm nhận đơn hàng và đơn mua qua API, và gửi báo cáo đề xuất cho Phòng Thu mua.
- **Đề tài dùng những phương pháp nghiên cứu nào?** Năm phương pháp: khảo sát thực tế tại kho, nghiên cứu tài liệu, phân tích thiết kế hướng đối tượng bằng UML, mô hình hóa định lượng ROP–SS–EOQ, và thực nghiệm (xây dựng, kiểm thử, chạy thử trên dữ liệu 12 tuần).
- **101 ca kiểm thử là gì, kiểm thử ở mức nào?** Viết bằng xUnit, chạy trên cơ sở dữ liệu trong bộ nhớ, gọi trực tiếp các service nghiệp vụ: tách lô không đạt, FIFO, giữ chỗ, kiểm kê, biên bản, ROP, EOQ, đề xuất. Bộ test chạy lại sau mỗi lần sửa mã. Bảng 3.45 tóm tắt 11 ca chính. Chưa có kiểm thử giao diện và kiểm thử chấp nhận với người dùng thật.

### Về sơ đồ

- **BFD khác sơ đồ ca sử dụng thế nào? Sao BFD có năm nhóm mà sơ đồ ca sử dụng có nhóm Hỗ trợ ra quyết định?** BFD phân rã chức năng từ trên xuống, không có tác nhân; sơ đồ ca sử dụng cho biết tác nhân nào dùng chức năng nào. Trong BFD, phần bổ sung hàng là chức năng "Báo cáo hỗ trợ bổ sung hàng" thuộc nhóm Báo cáo thống kê; khi chia theo tác nhân, em tách thành nhóm riêng của Quản lý cho rõ.
- **«include» và «extend» trên sơ đồ của Nhân viên kho nghĩa là gì?** Lập phiếu nhập kho «include» In mã vạch lô và Kiểm định chất lượng; Lập phiếu xuất kho «include» Kiểm định chất lượng: ca sử dụng con luôn được thực hiện. Lập, xử lý biên bản bất thường «extend» Kiểm định chất lượng: chỉ xảy ra khi kiểm định phát hiện hàng lỗi.
- **Vì sao In mã vạch lô và Kiểm định chất lượng không có đặc tả riêng, không tính vào 20 ca?** Đó là ca sử dụng con được include; các bước của chúng nằm trong đặc tả UC_04 Lập phiếu nhập kho và UC_07 Lập phiếu xuất kho.
- **Quản lý gỡ người lấy hàng, hủy đơn hàng thuộc ca sử dụng nào?** Thuộc UC_09 Quản lý phiếu xuất kho (luồng 5.2 và 5.3), tác nhân gồm Nhân viên kho và Quản lý. Sơ đồ phân rã của Quản lý chưa vẽ đường nối tới UC_09; em xin ghi nhận để bổ sung.
- **Sơ đồ hoạt động khác sơ đồ tuần tự thế nào? Sao chỉ vẽ tuần tự cho ROP, EOQ?** Sơ đồ hoạt động mô tả luồng công việc giữa người và hệ thống theo làn; sơ đồ tuần tự mô tả thứ tự thông điệp giữa các thành phần theo thời gian. Phần ROP, EOQ chạy tự động, qua nhiều thành phần và là trọng tâm của đề tài, nên em dùng sơ đồ tuần tự; ba nghiệp vụ kho đã có sơ đồ hoạt động.
- **Sơ đồ tuần tự có NotificationService gửi thông báo cho Quản lý kho; trong phần mềm thông báo ở đâu?** Sơ đồ ở mức khái niệm. Trong phần mềm, "thông báo" là cảnh báo mới hiện ở màn Cảnh báo tồn kho và trên màn Tổng quan của Quản lý; phần mềm không gửi email hay tin nhắn. Tên các thành phần trên sơ đồ cũng là tên khái niệm, không trùng tên lớp trong mã nguồn.
- **Vì sao sơ đồ xuất kho chỉ có hai làn?** Phiếu xuất không qua bước duyệt của Quản lý (xem câu "Vì sao phiếu xuất không cần duyệt?").
- **Sao không có bảng lô, không có bảng khách hàng?** Lô chính là một dòng chi tiết phiếu nhập: một mặt hàng nhập trong một phiếu; tách thêm bảng lô sẽ lặp dữ liệu. Khách hàng thuộc hệ thống bán hàng; kho chỉ cần tên và số điện thoại để giao nên lưu ngay trên đơn hàng.
- **Mỗi sản phẩm một bản ghi có làm cơ sở dữ liệu quá lớn không?** Dữ liệu 12 tuần có gần 8.000 sản phẩm; SQL Server xử lý tốt hàng triệu dòng, và mã sản phẩm có chỉ mục duy nhất. Đổi lại, truy được từng sản phẩm, kiểm soát được lấy hàng và kiểm kê theo mã.
- **Đơn mua và phiếu nhập quan hệ thế nào?** Một đơn mua chỉ có một phiếu nhập (ràng buộc UNIQUE trên GoodsReceipt.PurchaseOrderId). Trạng thái đơn đi theo phiếu: Chờ giao → Đang nhập → Đã nhập.
- **Vì sao dùng sơ đồ lớp mà không dùng sơ đồ thực thể liên kết (ERD)?** Đề tài phân tích thiết kế hướng đối tượng nên dùng sơ đồ lớp. Mỗi lớp tương ứng một bảng, quan hệ giữa các lớp thành khóa ngoại, và Entity Framework Core tạo bảng từ chính các lớp này.

### Về phần mềm

- **Kiến trúc phần mềm?** Ba tầng: giao diện React, TypeScript chạy trên trình duyệt; máy chủ ASP.NET Core, trong đó Controller kiểm tra quyền và Service chứa quy tắc nghiệp vụ; cơ sở dữ liệu SQL Server truy cập qua Entity Framework Core. Giao diện gọi máy chủ qua API.
- **Bảo mật và phân quyền thế nào?** Đăng nhập được cấp token JWT; mật khẩu băm bằng BCrypt trước khi lưu; mỗi API kiểm tra vai trò Quản lý hay Nhân viên kho; tài khoản bị khóa không đăng nhập được; mọi chứng từ lưu người lập, người duyệt và thời điểm.
- **Hai nhân viên cùng lấy một phiếu xuất, hoặc hai người cùng sửa một chứng từ?** Mỗi lúc chỉ một nhân viên giữ phiếu; người khác chỉ nhận lại được sau 3 ngày kể từ lúc nhận phiếu, hoặc khi Quản lý gỡ người lấy hàng. Khi hai thao tác cùng lúc trên một chứng từ, chỉ thao tác lưu trước được ghi nhận; người sau nhận thông báo "Dữ liệu vừa được người khác thay đổi. Tải lại trang rồi thử lại."
- **Vì sao phiếu xuất không cần duyệt?** Phiếu xuất lập theo đơn hàng, hệ thống tự chọn lô theo FIFO và chỉ nhận mã thuộc các lô của phiếu, nên sai sót đã được chặn ngay lúc lấy hàng; thêm bước duyệt chỉ làm chậm giao hàng.
- **ROP, EOQ được tính lúc nào?** Một tác vụ nền chạy lúc 2 giờ sáng thứ Hai hằng tuần; Quản lý có thể bấm Tính lại ngay. Sau mỗi lần duyệt phiếu nhập, giao hàng, duyệt kiểm kê, xử lý hàng lỗi hoặc có đơn mới, hệ thống kiểm tra lại cảnh báo và đề xuất. Mỗi ngày lúc 2 giờ, hệ thống còn xét lại các mặt hàng vừa hết thời hạn L + 3 ngày.
- **Phần mềm kết nối với hệ thống khác thế nào?** Qua API: nhận đơn hàng, nhận đơn mua và tin hủy đơn mua từ Phòng Thu mua. Báo cáo đề xuất được in hoặc gửi cho Phòng Thu mua. Hiện các API này tạm dùng quyền Quản lý thay cho khóa tích hợp.
- **Triển khai thế nào?** Cài trên một máy chủ của công ty; Quản lý và Nhân viên kho mở bằng trình duyệt trên máy tính. Cơ sở dữ liệu được sao lưu định kỳ (mục 3.6).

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
