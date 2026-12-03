# Hướng dẫn gửi sang điện thoại

Typedown có thể gửi tài liệu Markdown bạn đang soạn sang điện thoại để đọc. Máy tính lo phần dàn trang (công thức, Mermaid và các sơ đồ khác, tô sáng mã), điện thoại chỉ hiển thị kết quả, nên những gì bạn đọc trên điện thoại giống với bản xuất từ máy tính, và đã nhận rồi thì đọc được cả khi không có mạng. Ứng dụng điện thoại chỉ để đọc, không chỉnh sửa được.

Ứng dụng điện thoại hiện chỉ có tiếng Anh và tiếng Trung, nên các nút của ứng dụng được ghi bằng tiếng Anh ở đây.

## Chuẩn bị

1. Cài ứng dụng **Typeleaf Markdown** trên điện thoại (Android 8.0 trở lên). Nơi tải (Google Play hoặc tải APK trực tiếp): https://typeleaf.uk/phone
2. Trên máy tính, mở Typedown và chọn **Tệp → Xuất → Đọc trên điện thoại…**: một cửa sổ hiện mã QR.
3. Trong ứng dụng điện thoại, chọn **Scan pairing code** (Quét mã ghép nối) rồi quét mã QR trên máy tính. Khi điện thoại báo đã thêm và cửa sổ trên máy tính cho thấy đã thêm một điện thoại là xong.

Mã QR là chìa khóa hộp thư của máy tính này: mã tự ẩn sau khoảng một phút (**Mã mới** hiện lại mã) và chỉ dùng được một lần, trong 10 phút. Đừng chụp màn hình mã hay gửi cho bất kỳ ai.

### Nếu điện thoại không quét được mã

- **Mã ghép nối**: trong cửa sổ **Đọc trên điện thoại…** trên máy tính, chọn **Không quét được? Dùng mã ghép nối**; cửa sổ hiện 8 chữ cái (ví dụ `KQPM-TXRD`). Trên điện thoại, chọn **Enter pairing code** (Nhập mã ghép nối) và gõ các chữ đó (không phân biệt hoa thường; có thể bỏ dấu gạch ngang). Mã ghép nối chỉ dùng được một lần, trong 10 phút; nhập sai một lần là mã hết hiệu lực, và bạn cần lấy mã mới trên máy tính. Giữ cửa sổ trên máy tính mở trong khi ghép nối.
- **Paste pairing text** (Dán nội dung ghép nối): văn bản của mã QR cũng có thể được chuyển sang điện thoại bằng cách khác rồi dán vào bằng **Paste pairing text**.

Một máy tính có thể thêm nhiều điện thoại, và một điện thoại có thể thêm nhiều máy tính (tối đa 8 thiết bị mỗi hộp thư, tính cả máy tính).

## Gửi

- Khi đang mở tài liệu, chọn **Tệp → Xuất → Gửi sang điện thoại**, hoặc biểu tượng điện thoại trên thanh trạng thái (biểu tượng chuyển thành vòng xoay trong khi gửi). Một thẻ ở góc trên bên phải báo đang gửi, rồi hiện kết quả.
- Gửi lại cùng một tài liệu sẽ cập nhật tài liệu đó trên điện thoại, và điện thoại giữ lại phiên bản trước (**Previous version** (Phiên bản trước) trong menu của tài liệu).
- **Hình ảnh**: hình ảnh cạnh tài liệu và ở nơi khác trên máy tính này được gửi kèm (tối đa 8 MB mỗi hình, tổng cộng khoảng 9 MB; hình vượt quá sẽ bị bỏ qua và kết quả sẽ nói rõ). Hình ảnh trên web không được đóng gói, và điện thoại không tải chúng cho đến khi bạn chọn **Load web pictures** (Tải hình ảnh từ web) trong menu của trình đọc.
- **Tài liệu mới chưa lưu** cũng gửi được; gửi lại trong lúc tài liệu vẫn mở sẽ cập nhật cùng một tài liệu.

## Nhận và đọc trên điện thoại

- **Nhận**: điện thoại kiểm tra tài liệu mới khi bạn mở ứng dụng hoặc quay lại ứng dụng, và khi bạn kéo danh sách xuống.
- **Danh sách**: mới nhất ở trước, mục yêu thích ở trên cùng; tìm theo tiêu đề, máy tính, tên tệp và nội dung; vuốt sang trái để xóa (có **Undo** (Hoàn tác)); menu của mỗi tài liệu có **Favourite** (Yêu thích), **Previous version** (Phiên bản trước), **Share Markdown** (Chia sẻ Markdown) và **Delete** (Xóa).
- **Đọc**: thanh trên cùng ẩn đi khi bạn đọc xuống và hiện lại khi bạn cuộn lên hoặc chạm vào văn bản; thanh có mục lục và menu. Cài đặt đọc cho phép chỉnh cỡ chữ, giãn dòng và giao diện (theo hệ thống, sáng, tối, sepia). Chạm vào hình để xem toàn màn hình và chụm hai ngón để thu phóng; liên kết web mở trong trình duyệt của điện thoại. Tài liệu mở lại ở chỗ bạn đọc dở.

## Quyền riêng tư và bảo mật

- Tài liệu được mã hóa trên máy tính bằng một khóa tạo ngẫu nhiên (AES-256-GCM) và đi qua máy chủ chuyển tiếp của Typeleaf, nơi chỉ giữ bản mã và không đọc được nội dung; bạn không cần tạo tài khoản.
- Máy chủ chuyển tiếp xóa bản mã ngay khi mọi điện thoại đã nhận; những gì không được nhận sẽ bị xóa sau 3 đến 15 ngày, tùy hạn mức.
- Khóa, mã thông báo và tài liệu chỉ nằm trên máy tính và điện thoại; dữ liệu trên điện thoại không được đưa vào bản sao lưu của hệ thống. **App lock** (Khóa ứng dụng) trong ứng dụng điện thoại yêu cầu khóa màn hình của điện thoại khi mở và ẩn nội dung khỏi danh sách ứng dụng gần đây và ảnh chụp màn hình.

## Gỡ bỏ và thêm lại

- **Gỡ một điện thoại trên máy tính**: chọn **Gỡ bỏ** bên cạnh điện thoại đó trong **Đọc trên điện thoại…**. Máy tính đổi khóa và gửi khóa mới cho các điện thoại còn lại; điện thoại bị gỡ không đọc được bất cứ thứ gì gửi sau đó. Danh sách trên điện thoại đó sẽ báo máy tính đã gỡ nó; quét mã mới để thêm lại.
- **Gỡ một máy tính trên điện thoại**: **Settings → PCs → Remove** (Cài đặt → Máy tính → Gỡ bỏ): điện thoại ngừng nhận từ máy tính đó.

## Hạn mức

- **Miễn phí**: mỗi hộp thư chứa tối đa 5 MB chưa được nhận, giữ tối đa 3 ngày; một tài liệu (kể cả hình ảnh) tối đa 2 MB sau khi mã hóa; tối đa 20 tài liệu mỗi ngày. Người dùng Typedown cũng có thể dùng mức này.
- **Pro**: 25 MB, giữ 7 ngày; một tài liệu tối đa 10 MB; tối đa 100 mỗi ngày.
- **Store Plus** (sắp ra mắt): 50 MB, giữ 15 ngày; một tài liệu tối đa 25 MB; tối đa 200 mỗi ngày.
- **Trong thời gian thử nghiệm** (đến hết năm 2026) mọi người đều có ít nhất hạn mức Pro.
- Gửi và nhận cần có mạng; đọc những gì đã nhận thì không.

## Khắc phục sự cố

- **Mã đã được dùng hoặc đã hết hạn**: hiện mã QR mới hoặc lấy mã ghép nối mới trên máy tính.
- **Điện thoại báo một máy tính đã gỡ nó**: hiện lại mã QR trên máy tính đó và quét.
- **Không nhận được gì**: kéo danh sách xuống để kiểm tra lại; nếu vẫn không có, hãy kiểm tra máy tính đã báo gửi xong chưa và điện thoại này có còn trong danh sách **Đọc trên điện thoại…** trên máy tính không.
- **Điện thoại báo một số tài liệu cần cập nhật ứng dụng**: máy tính đã dùng định dạng mới hơn; hãy cập nhật ứng dụng điện thoại.
- **Máy tính báo đang hoàn tất việc đổi khóa sau khi gỡ một điện thoại**: chưa gửi được khóa mới; việc gửi sẽ chờ đến khi gửi được, và tự thử lại khi có mạng.
- **Máy tính báo mất thông tin ghép nối và đề nghị bắt đầu lại**: không đọc được khóa hộp thư lưu trên máy tính này; sau khi chọn **Bắt đầu lại**, hãy thêm lại các điện thoại của bạn.
