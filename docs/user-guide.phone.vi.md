# Hướng dẫn gửi sang điện thoại

Typedown có thể gửi tài liệu Markdown bạn đang soạn sang điện thoại để đọc. Máy tính lo phần dàn trang (công thức, Mermaid và các sơ đồ khác, tô sáng mã), điện thoại chỉ hiển thị kết quả, nên những gì bạn đọc trên điện thoại giống với bản xuất từ máy tính, và đã nhận rồi thì đọc được cả khi không có mạng. Ứng dụng điện thoại chỉ để đọc, không chỉnh sửa được.

Ứng dụng điện thoại hiện chỉ có tiếng Anh và tiếng Trung, nên các nút của ứng dụng được ghi bằng tiếng Anh ở đây.

## Chuẩn bị

1. Cài ứng dụng **Typeleaf Markdown** trên điện thoại (Android 8.0 trở lên). Nơi tải (Google Play hoặc tải APK trực tiếp): https://typeleaf.uk/phone
2. Trên máy tính, mở Typedown và chọn **Tệp → Xuất → Đọc trên điện thoại…**. Khi chưa thêm điện thoại nào, cửa sổ vào thẳng **Thêm điện thoại** và hiện một mã QR (mã nhỏ bên dưới chỉ để mở trang tải ứng dụng, không dùng để ghép nối). Khi đã có điện thoại, cửa sổ hiện danh sách điện thoại trước; **Thêm điện thoại** sẽ hiện mã QR.
3. Trong ứng dụng điện thoại, chọn **Scan pairing code** (Quét mã ghép nối) rồi quét mã QR trên máy tính. Khi điện thoại báo đã thêm và cửa sổ trên máy tính cho thấy đã thêm một điện thoại là xong.

Mã QR là chìa khóa hộp thư của máy tính này: mã tự ẩn sau khoảng một phút (**Hiện mã QR mới** hiện một mã khác) và chỉ dùng được một lần, trong 10 phút. Đừng chụp màn hình mã hay gửi cho bất kỳ ai. Mã QR và mã ghép nối mỗi lần chỉ hiện một loại, bấm liên kết bên dưới để chuyển; **Hủy** quay lại danh sách điện thoại.

### Nếu điện thoại không quét được mã

- **Mã ghép nối**: trong cửa sổ **Đọc trên điện thoại…** trên máy tính, chọn **Không quét được? Dùng mã ghép nối**; mã QR được thay bằng 8 chữ cái (ví dụ `KQPM-TXRD`), bấm **Dùng mã QR** để quay lại. Trên điện thoại, chọn **Enter pairing code** (Nhập mã ghép nối) và gõ các chữ đó (không phân biệt hoa thường; có thể bỏ dấu gạch ngang). Mã ghép nối chỉ dùng được một lần, trong 10 phút; nhập sai một lần là mã hết hiệu lực, và bạn cần lấy mã mới trên máy tính. Giữ cửa sổ trên máy tính mở trong khi ghép nối.
- **Paste pairing text** (Dán nội dung ghép nối): văn bản của mã QR cũng có thể được chuyển sang điện thoại bằng cách khác rồi dán vào bằng **Paste pairing text**.

Một máy tính có thể thêm nhiều điện thoại, và một điện thoại có thể thêm nhiều máy tính (tối đa 8 thiết bị mỗi hộp thư, tính cả máy tính). Nút bút chì cạnh một điện thoại trong danh sách dùng để đặt tên cho điện thoại đó (tên chỉ lưu trên máy tính này).

### Gửi qua lưu trữ đám mây của riêng bạn

Thay vì máy chủ chuyển tiếp mặc định, bạn có thể dùng lưu trữ WebDAV của riêng mình (Nextcloud, NAS, Jianguoyun…) hoặc lưu trữ tương thích S3 (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS…):

1. Trong **Cài đặt → Lưu trữ đám mây**, chọn **Thêm lưu trữ đám mây…**, điền tên, địa chỉ, tên người dùng và mật khẩu (với S3: điểm cuối, khu vực và khóa truy cập), chọn **Kiểm tra kết nối**, rồi **Lưu**. Mật khẩu và khóa được giữ trên PC này, được mã hóa cho tài khoản Windows của bạn; xóa một kết nối ở trang này không xóa gì trên bộ lưu trữ.
2. Trong **Đọc trên điện thoại…**, chọn **Thay đổi…** ở trên cùng, chọn bộ lưu trữ đó trong **Tài liệu được gửi tới đâu**, nhập thư mục làm hộp thư cho điện thoại (với S3 thì cả bucket) – nên cho điện thoại dùng thông tin đăng nhập khác – rồi chọn **Lưu và dùng**. Khi chưa thêm bộ lưu trữ nào, **Thêm lưu trữ đám mây…** sẽ mở trang cài đặt, thêm xong thì bấm **Quay lại Đọc trên điện thoại** để tiếp tục.
3. Khi thêm điện thoại, trước hết bạn đặt một cụm mật khẩu cho mã QR (ít nhất 6 ký tự), rồi chọn **Hiện mã QR**; sau khi quét, nhập cùng cụm mật khẩu đó trên điện thoại. Mã này khá dày: nếu điện thoại không đọc được, **Hiện lớn hơn** (hoặc bấm vào mã) sẽ phóng mã ra cả cửa sổ; bấm vào bất kỳ đâu hoặc nhấn Esc để đóng.

Một số dịch vụ giới hạn số yêu cầu (tài khoản miễn phí của Jianguoyun khoảng 600 lần trong 30 phút) và vượt quá thì trả về 503 trong một lúc. Máy tính chỉ kiểm tra điện thoại mới mỗi 5 giây trong lúc đang hiện mã QR hoặc mã ghép nối; khi nhận 503, máy tính dừng lại, nêu lý do ở đầu cửa sổ, và vài phút sau lại dùng được.

## Gửi

- Khi đang mở tài liệu, chọn **Tệp → Xuất → Gửi sang điện thoại**, hoặc biểu tượng điện thoại trên thanh trạng thái (biểu tượng chuyển thành vòng xoay trong khi gửi). Một thẻ ở góc trên bên phải báo đang gửi, rồi hiện kết quả.
- Gửi lại cùng một tài liệu sẽ cập nhật tài liệu đó trên điện thoại, và điện thoại giữ lại phiên bản trước (**Previous version** (Phiên bản trước) trong menu của tài liệu).
- **Hình ảnh**: hình ảnh cạnh tài liệu và ở nơi khác trên máy tính này được gửi kèm (tối đa 8 MB mỗi hình, tổng cộng khoảng 9 MB; hình vượt quá sẽ bị bỏ qua và kết quả sẽ nói rõ). Hình ảnh trên web không được đóng gói, và điện thoại không tải chúng cho đến khi bạn chọn **Load web pictures** (Tải hình ảnh từ web) trong menu của trình đọc.
- **Tài liệu mới chưa lưu** cũng gửi được; gửi lại trong lúc tài liệu vẫn mở sẽ cập nhật cùng một tài liệu.

### Gửi nhiều tài liệu cùng lúc

- **Kéo vào vùng soạn thảo**: kéo một hoặc nhiều tệp Markdown hoặc tệp văn bản (hoặc một thư mục: các tệp nằm trực tiếp trong đó) từ File Explorer hoặc thanh bên vào vùng soạn thảo. Trên đó hiện hai vùng, **Mở** và dải **Gửi sang điện thoại** dọc cạnh dưới; vùng nằm dưới con trỏ sẽ sáng lên. Thả vào **Gửi sang điện thoại** thì các tệp được đưa vào một thẻ trước, không bao giờ gửi thẳng sang điện thoại; thả vào **Mở** thì chúng được mở như trước.
- **Chọn nhiều trên thanh bên**: Ctrl+nhấp chuột để chọn từng tệp, Shift+nhấp chuột để chọn một dãy liền nhau; bấm chuột phải vào một trong số đó và chọn **Gửi n tài liệu sang điện thoại…**.
- **Thẻ**: mỗi tài liệu kèm tên và kích thước. Từng tài liệu được kiểm tra trước (dàn trang, đóng gói hình ảnh), và có thể gửi khi tất cả đã sẵn sàng; tài liệu nào không gửi được sẽ bị làm mờ kèm lý do (quá lớn, không đọc được, vượt giới hạn kích thước mỗi tài liệu hoặc số lượng trong ngày). Khi gửi qua máy chủ chuyển tiếp, thẻ còn cho biết gửi được bao nhiêu tài liệu trong số đó. Tài liệu có thay đổi chưa lưu sẽ được gửi đúng như đang hiện trong trình soạn thảo. Nếu có từ hai điện thoại trở lên, đánh dấu những điện thoại cần gửi tới. Chọn **Gửi n**.
- **Trong khi gửi**: các tài liệu được dàn trang và gửi ở chế độ nền, lần lượt từng cái, không chuyển tab, và bạn vẫn tiếp tục soạn thảo. Thanh trạng thái hiện "Đang gửi 2/5" cạnh biểu tượng điện thoại, kèm một nút để dừng. Khi xong, một thông báo liệt kê kết quả của từng tài liệu; **Gửi lại n tài liệu chưa gửi** sẽ gửi phần còn lại. Đóng cửa sổ cuối cùng trong khi đang gửi sẽ hỏi trước: tiếp tục gửi, hay dừng và đóng.
- Tối đa 20 tài liệu mỗi lần: thả hơn 20 tài liệu thì không tài liệu nào được gửi, nên hãy thả theo từng nhóm nhỏ hơn. Các tệp không phải Markdown hoặc văn bản sẽ bị bỏ qua.

## Nhận và đọc trên điện thoại

- **Nhận**: điện thoại kiểm tra tài liệu mới khi bạn mở ứng dụng hoặc quay lại ứng dụng, và khi bạn kéo danh sách xuống.
- **Danh sách**: mới nhất ở trước, mục yêu thích ở trên cùng; tìm theo tiêu đề, máy tính, tên tệp và nội dung; vuốt sang trái để xóa (có **Undo** (Hoàn tác)); menu của mỗi tài liệu có **Favourite** (Yêu thích), **Previous version** (Phiên bản trước), **Share Markdown** (Chia sẻ Markdown) và **Delete** (Xóa).
- **Đọc**: thanh trên cùng ẩn đi khi bạn đọc xuống và hiện lại khi bạn cuộn lên hoặc chạm vào văn bản; thanh có mục lục và menu. Cài đặt đọc cho phép chỉnh cỡ chữ, giãn dòng và giao diện (theo hệ thống, sáng, tối, sepia). Chạm vào hình để xem toàn màn hình và chụm hai ngón để thu phóng; liên kết web mở trong trình duyệt của điện thoại. Tài liệu mở lại ở chỗ bạn đọc dở.

## Quyền riêng tư và bảo mật

- Tài liệu được mã hóa trên máy tính bằng một khóa tạo ngẫu nhiên (AES-256-GCM) và đi qua máy chủ chuyển tiếp của Typeleaf, nơi chỉ giữ bản mã và không đọc được nội dung; bạn không cần tạo tài khoản.
- Máy chủ chuyển tiếp xóa bản mã khi tất cả điện thoại đã ghép đôi xác nhận đã nhận. Với hạn mức miễn phí, tài liệu chưa được nhận được lưu tối đa 3 ngày.
- Khóa, mã thông báo và tài liệu chỉ nằm trên máy tính và điện thoại; dữ liệu trên điện thoại không được đưa vào bản sao lưu của hệ thống. **App lock** (Khóa ứng dụng) trong ứng dụng điện thoại yêu cầu khóa màn hình của điện thoại khi mở và ẩn nội dung khỏi danh sách ứng dụng gần đây và ảnh chụp màn hình.

## Gỡ bỏ và thêm lại

- **Gỡ một điện thoại trên máy tính**: chọn **Gỡ bỏ** bên cạnh điện thoại đó trong **Đọc trên điện thoại…**. Máy tính đổi khóa và gửi khóa mới cho các điện thoại còn lại; điện thoại bị gỡ không đọc được bất cứ thứ gì gửi sau đó. Danh sách trên điện thoại đó sẽ báo máy tính đã gỡ nó; quét mã mới để thêm lại.
- **Gỡ một máy tính trên điện thoại**: **Settings → PCs → Remove** (Cài đặt → Máy tính → Gỡ bỏ): điện thoại ngừng nhận từ máy tính đó.

## Hạn mức

- **Miễn phí**: mỗi hộp thư chứa tối đa 5 MB chưa được nhận, giữ tối đa 3 ngày; một tài liệu (kể cả hình ảnh) tối đa 2 MB sau khi mã hóa; tối đa 20 tài liệu mỗi ngày.
- Đây là hạn mức miễn phí; phiên bản có hạn mức lớn hơn sẽ mô tả trong hướng dẫn riêng của mình.
- Gửi và nhận cần có mạng; đọc những gì đã nhận thì không.

## Khắc phục sự cố

- **Mã đã được dùng hoặc đã hết hạn**: trên máy tính, chọn **Hiện mã QR mới** hoặc **Lấy mã mới**.
- **Bộ lưu trữ tạm thời từ chối yêu cầu (503)**: nhiều khả năng do số yêu cầu vượt giới hạn của dịch vụ; hãy thử lại sau vài phút.
- **Điện thoại báo một máy tính đã gỡ nó**: hiện lại mã QR trên máy tính đó và quét.
- **Không nhận được gì**: kéo danh sách xuống để kiểm tra lại; nếu vẫn không có, hãy kiểm tra máy tính đã báo gửi xong chưa và điện thoại này có còn trong danh sách **Đọc trên điện thoại…** trên máy tính không.
- **Điện thoại báo một số tài liệu cần cập nhật ứng dụng**: máy tính đã dùng định dạng mới hơn; hãy cập nhật ứng dụng điện thoại.
- **Máy tính báo đang hoàn tất việc đổi khóa sau khi gỡ một điện thoại**: chưa gửi được khóa mới; việc gửi sẽ chờ đến khi gửi được, và tự thử lại khi có mạng.
- **Máy tính báo mất thông tin ghép nối và đề nghị bắt đầu lại**: không đọc được khóa hộp thư lưu trên máy tính này; sau khi chọn **Bắt đầu lại**, hãy thêm lại các điện thoại của bạn.
