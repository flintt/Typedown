# Hướng dẫn sử dụng Typedown

Typedown là trình soạn thảo Markdown dạng WYSIWYG (thấy gì được nấy) cho Windows: trong lúc viết, bạn thấy ngay trang đã được định dạng, còn thứ được lưu lại là một tệp văn bản `.md` thuần túy mà trình soạn thảo nào cũng mở được.

Hướng dẫn này dành cho phiên bản 1.4. Tên menu và tên cài đặt được ghi đúng như trong giao diện tiếng Việt; bạn có thể đổi ngôn ngữ giao diện trong **Cài đặt → Chung**.

- [1. Bắt đầu nhanh](#1-bắt-đầu-nhanh)
- [2. Bốn chế độ](#2-bốn-chế-độ)
- [3. Định dạng và phím tắt](#3-định-dạng-và-phím-tắt)
- [4. Hình ảnh](#4-hình-ảnh)
- [5. Tải lên hình ảnh](#5-tải-lên-hình-ảnh)
- [6. Chủ đề](#6-chủ-đề)
- [7. Xuất, in và chia sẻ](#7-xuất-in-và-chia-sẻ)
- [8. Thư mục từ xa (WebDAV / S3)](#8-thư-mục-từ-xa-webdav--s3)
- [9. Câu hỏi thường gặp](#9-câu-hỏi-thường-gặp)

---

## 1. Bắt đầu nhanh

**Mở tệp**: Tệp → Mở (Ctrl+O), hoặc kéo một tệp `.md` vào cửa sổ. Mỗi tài liệu mở trong một thẻ riêng; chuyển thẻ bằng Ctrl+Tab / Ctrl+Shift+Tab và đóng thẻ bằng Ctrl+W. Lăn chuột trên thanh thẻ cũng chuyển thẻ: qua khỏi thẻ cuối thì vòng về thẻ đầu; khi tắt **Cài đặt → Chung → Con lăn chuột xoay vòng qua các thẻ**, nó dừng lại ở hai đầu.

**Mở thư mục**: Tệp → Mở thư mục. Thanh bên ở bên trái (Ctrl+Shift+L để hiện/ẩn; **Cài đặt → Giao diện → Thanh bên ở bên phải** chuyển nó sang bên phải) có hai trang:

- **Tệp**: các tài liệu trong thư mục. Bấm một lần để xem trước một tệp (thẻ đó sẽ được thay khi bạn mở tệp khác); bấm đúp để mở hẳn. Kính lúp ở đầu thanh bên tìm trong cả thư mục (Ctrl+Shift+F): tên tệp và thư mục khớp được liệt kê trước, dưới mục Tên tệp, rồi đến các tệp có chứa từ cần tìm trong nội dung, dưới mục Nội dung, theo thứ tự tìm thấy. Tệp khớp cả tên lẫn nội dung chỉ được liệt kê một lần, dưới Tên tệp, kèm ghi chú "Nội dung cũng khớp". Mục Tên tệp hiện năm kết quả cho đến khi bạn chọn Hiện tất cả; bấm vào tiêu đề của một nhóm để thu gọn nhóm đó. Bấm vào một thư mục để hiện nó trong cây Tập tin; bấm vào một tệp để mở nó, và nếu khớp theo nội dung thì từ cần tìm sẽ được tìm luôn trong tệp. Việc tìm kiếm xem trước tiên thư mục chứa tài liệu đang mở phía trước, rồi đến thư mục đang hiện trong cây Tập tin; khi tài liệu không nằm trong thư mục đó, các tệp nằm cạnh nó được liệt kê kèm tên thư mục của chúng ở phía trước Hai nút bên phải tên thư mục ở đầu thanh bên tạo **Tệp mới** hoặc **Thư mục mới** trong thư mục đó; khoảng trống chừa dưới dòng cuối của cây cũng có các mục này khi nhấp chuột phải.
- **Dàn ý**: các tiêu đề của tài liệu hiện tại; bấm vào một tiêu đề để nhảy tới đó. Trong lúc bạn viết (kể cả ở chế độ mã nguồn), tiêu đề chứa vị trí đang viết được tô sáng

**Lưu**: Ctrl+S; Lưu dưới dạng là Ctrl+Shift+S. Khi lưu một tài liệu mới lần đầu, tên tệp được đề xuất là tiêu đề cấp 1 đầu tiên của nó (`# Tiêu đề`). Các thay đổi chưa lưu được sao lưu định kỳ, và nếu ứng dụng bị đóng bất ngờ, chúng sẽ được khôi phục vào lần mở sau. Ở lần khởi động tiếp theo, các thẻ bạn mở lần trước tự động trở lại. Đóng một tài liệu có thay đổi chưa lưu sẽ hỏi bạn có lưu không; khi bật **Cài đặt → Chung → Giữ thay đổi chưa lưu khi đóng**, ứng dụng không hỏi, và tài liệu chưa lưu sẽ trở lại nguyên như cũ, vẫn được đánh dấu là chưa lưu.

**Tệp bị chương trình khác thay đổi**: tệp được tải lại (**Tự động tải lại khi có thay đổi bên ngoài**), sau khi hỏi trước (**Hỏi trước khi tải lại**). Khi tắt mục hỏi, tài liệu không có thay đổi chưa lưu nào của bạn sẽ được tải ngay từ đĩa, không hiện cửa sổ nào; nếu có thay đổi chưa lưu thì vẫn hỏi trước, để bạn không mất chữ nào. Muốn tải phiên bản trên đĩa ngay cả trong trường hợp đó mà không hỏi, hãy bật **Tải lại tệp đã thay đổi trên đĩa kể cả khi có thay đổi chưa lưu** (mặc định tắt): thay đổi của bạn được giữ thành một bản sao mà Ctrl+Z sẽ đưa trở lại. Khi câu hỏi hiện ra mà bạn có thay đổi của riêng mình, không phiên bản nào bị mất: **Giữ bản của tôi** là lựa chọn mặc định (Enter), và phiên bản trên đĩa được lưu thành bản sao; với **Tải lại**, bản của bạn được lưu thành bản sao và Ctrl+Z sẽ đưa nó trở lại. Các bản sao nằm trong thư mục Backup\Kept trong dữ liệu của ứng dụng; câu hỏi có ghi đường dẫn đầy đủ. Khi lưu mà phát hiện tệp đã bị chương trình khác thay đổi mà chưa được nhận ra (chẳng hạn lúc đó **Tự động tải lại khi có thay đổi bên ngoài** đang tắt), ứng dụng cũng hỏi trước chứ không ghi đè, và tính năng tự động lưu không ghi gì trong lúc đang hỏi. Tài liệu bạn mở lại sẽ quay về chỗ bạn đang sửa (**Ghi nhớ vị trí con trỏ**). Cả ba cài đặt này đều nằm trong **Cài đặt → Chung**.

**Bảng mã của tệp**: tệp không có BOM được đọc theo bảng mã mà nội dung của nó cho thấy: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252, hoặc UTF-16 không có dấu BOM. Tệp không thể đọc lại chính xác thì không bao giờ bị tự động lưu ghi đè, và khi lưu thủ công, ứng dụng sẽ hỏi trước có lưu thành UTF-8 không; mục bảng mã trên thanh trạng thái cho phép mở lại tệp với một bảng mã khác.

**Cài đặt**: Ctrl+, hoặc biểu tượng bánh răng ở góc trên bên phải cửa sổ.

**Ứng dụng mặc định**: trình cài đặt cho bạn chọn có dùng ứng dụng này để mở tệp `.md` theo mặc định hay không; dù chọn thế nào, ứng dụng vẫn có trong danh sách "Mở bằng" và trong Ứng dụng mặc định của Windows. Gỡ cài đặt sẽ xóa nó khỏi các danh sách đó.

Menu **Trợ giúp**: **Hướng dẫn sử dụng** (chính hướng dẫn này), **Phím tắt** (trang phím tắt trong cài đặt), phản hồi (xem mục 9) và **Giới thiệu**.

**Trang chủ**: một thẻ trống sẽ hiện trang chủ: tạo tài liệu mới, mở tệp hoặc thư mục, các mục yêu thích, và các tệp, thư mục mở gần đây. Chỉ cần bắt đầu gõ là viết vào tài liệu trống. Tệp → Trang chủ (Ctrl+Shift+H) hoặc nút ⌂ ở bên trái thanh thẻ đưa trang chủ trở lại mà không đóng gì cả. Có thể tắt trang này trong Cài đặt → Chung → Khởi động.

**Tệp gần đây và mục yêu thích**: Tệp → Mở gần đây liệt kê các tệp, và trong menu con Thư mục của nó là các thư mục. Mỗi mục hiện tên và thư mục chứa nó; rê chuột lên để xem đường dẫn đầy đủ. Tệp hoặc thư mục không còn tồn tại sẽ hiện màu xám. Bấm chuột phải vào một mục (hoặc nhấn Delete) để gỡ nó; **Xóa các tệp gần đây**, và **Xóa thư mục gần đây** trong menu con Thư mục, xóa từng danh sách một. Trong **Cài đặt → Chung**, bạn có thể tắt **Ghi nhớ tệp mở gần đây**, hoặc xóa cả hai danh sách cùng lúc bằng **Xóa tệp và thư mục gần đây**. Bấm chuột phải vào một tệp hoặc thư mục trên thanh bên, hoặc vào một thẻ, để thêm vào mục yêu thích; các mục yêu thích hiện phía trên cây tệp. Với thư mục mà cây đang hiện, bấm chuột phải vào chỗ trống của cây hoặc vào tên thư mục ở đầu thanh bên → **Thêm vào yêu thích**. Tệp hoặc thư mục bị xóa từ cây (chuột phải → **Xóa**) sẽ vào Thùng rác và biến mất khỏi cây, kể cả khi đó là tài liệu đang mở. Tên thư mục ở đầu thanh bên mở ra một menu để lên một cấp, tới một thư mục phía trên, hoặc tới một thư mục yêu thích hay mở gần đây.

**Một số cài đặt khác nên biết**:

- **Cài đặt → Giao diện → Chế độ nhỏ gọn**: thanh menu và tiêu đề nằm chung một hàng
- **Cài đặt → Giao diện → Hiệu ứng động của cửa sổ** (mặc định tắt): khi tắt, các trang, thanh bên và menu hiện ra ngay, và cài đặt mở, đóng nhanh hơn; khi bật, các trang trượt vào và menu hiện dần
- **Cài đặt → Chung → Cho phép tự động hóa cục bộ** (mặc định tắt): các chương trình bạn chạy trên máy tính này có thể đọc và sửa các tài liệu đang mở; tiêu đề cửa sổ cho biết khi có một chương trình đang kết nối. **Tô sáng thay đổi do chương trình thực hiện** tô sáng trong chốc lát phần văn bản mà chương trình đó đã thay đổi
- **Cài đặt → Chung → Giải phóng bộ nhớ khi thu nhỏ** (mặc định tắt): khi cửa sổ thu nhỏ, trình soạn thảo trả lại phần bộ nhớ có thể trả (khoảng 1 GB với tài liệu dài); cửa sổ có thể mất thêm chút thời gian để hiện lại
- **Cài đặt → Chung → Trình soạn thảo Markdown mặc định**: **Mở Ứng dụng mặc định** mở Ứng dụng mặc định trong Cài đặt Windows, nơi bạn chọn ứng dụng này cho tệp `.md` (Windows không cho ứng dụng tự đặt mình làm mặc định: bạn chọn ở đó một lần)

---

## 2. Bốn chế độ

| Chế độ | Cách bật | Dùng để làm gì |
|---|---|---|
| Soạn thảo trực quan | Mặc định | WYSIWYG: bạn viết thẳng trên trang đã định dạng |
| Chế độ mã nguồn | Xem → Chế độ mã nguồn, Ctrl+/ | Sửa trực tiếp Markdown gốc |
| Chế độ đọc | Xem → Chế độ đọc, Ctrl+Shift+R | Chỉ đọc, để không vô tình thay đổi gì; bạn vẫn chọn và sao chép được |
| Chế độ tập trung / Chế độ máy đánh chữ | F8 / F9 | Chế độ tập trung làm mờ các đoạn khác; Chế độ máy đánh chữ giữ dòng hiện tại ở giữa màn hình |

Các tệp văn bản thuần (`.txt`, `.text`, `.log`, và các tệp cấu hình, dữ liệu: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) không được phân tích Markdown: khi soạn thảo trực quan, chúng được trình bày như văn xuôi (không có số dòng), ở chế độ mã nguồn thì như mã (có số dòng), và ở cả hai chế độ đều không tô sáng `#` hay `*`; bạn chuyển qua lại giữa hai chế độ như bình thường; khi lưu, tệp giữ nguyên như cũ ngoại trừ những gì bạn thay đổi. Một phần được rào bằng ` ```md ` hoặc ` ```markdown ` được vẽ thành Markdown khi soạn thảo trực quan, và các dòng của nó hiện lại khi con trỏ đi vào đó; muốn có khối mã bên trong phần đó, hãy rào phần đó bằng hàng rào dài hơn (` ````md `) hoặc bằng dấu ngã (`~~~md`).

**Thông báo ở lần sửa trực quan đầu tiên**: một số cách viết sẽ bị viết lại khi sửa trong trình soạn thảo trực quan (HTML thô, một số dạng danh sách hoặc bảng). Lần đầu tiên bạn sửa trực quan một tài liệu như vậy, một thẻ thông báo ở góc dưới bên phải cho biết những gì có thể bị viết lại; muốn giữ nguyên, hãy sửa ở chế độ mã nguồn. **Không hiển thị lại cho tài liệu này** trên thẻ thông báo tắt nó cho tài liệu đó; tắt **Thông báo khi lần chỉnh sửa đầu tiên ở chế độ trực quan có thể viết lại nội dung** trong cài đặt sẽ tắt cho mọi tài liệu.

**Sửa nhiều chỗ cùng lúc (chế độ mã nguồn)**: Ctrl+nhấp thêm một con trỏ tại chỗ nhấp; giữ Alt và kéo lên hoặc xuống đặt một con trỏ trên mỗi dòng kéo qua; Ctrl+D chọn từ tại con trỏ, mỗi lần nhấn tiếp theo thêm lần xuất hiện kế tiếp của từ đó. Những gì bạn gõ hoặc xóa sau đó diễn ra ở tất cả các chỗ; một lần Ctrl+Z hoàn tác tất cả, Esc trở về một con trỏ. Ctrl+D cũng dùng được khi chỉnh sửa trực quan: chọn từ tại con trỏ, mỗi lần nhấn tiếp theo thêm lần xuất hiện kế tiếp (kể cả trong chữ đậm, danh sách và bảng), còn Ctrl+Shift+D bỏ chỗ vừa thêm sau cùng và lấy chỗ kế tiếp; những gì bạn gõ sau đó thay cho tất cả các chỗ mà vẫn giữ định dạng (từ in đậm vẫn in đậm), một lần Ctrl+Z hoàn tác, và Esc, một cú nhấp hoặc di chuyển con trỏ sẽ kết thúc. Khi chỉnh sửa trực quan, mọi chỗ đều nhận cùng một nội dung: đây không phải là các con trỏ có thể sửa riêng từng chỗ. Khi “Chỉ trong vùng chọn” đang bật trên thanh tìm kiếm, Ctrl+D chỉ tìm trong vùng đó. Ở chế độ mã nguồn, Ctrl+Shift+D cũng bỏ qua. Alt+↑/↓ di chuyển dòng chứa con trỏ (hoặc các dòng đã chọn) lên hoặc xuống một dòng, còn Shift+Alt+↑/↓ sao chép chúng lên trên hoặc xuống dưới. Khi soạn thảo trực quan, Alt+↑/↓ di chuyển khối chứa con trỏ (đoạn văn, tiêu đề, bảng, khối mã, v.v.; trong danh sách là mục danh sách cùng các mục con, trong phạm vi danh sách đó) qua khối phía trên hoặc phía dưới, còn Shift+Alt+↑/↓ sao chép nó lên trên hoặc xuống dưới.

F11 bật/tắt toàn màn hình.

Trong **Cài đặt → Trình soạn thảo**, một số cài đặt thay đổi những gì bạn thấy:

- **Phông chữ**: **Chọn…** bên cạnh liệt kê mọi phông chữ đã cài trên máy, mỗi phông hiện bằng chính kiểu chữ của nó, kèm một ô tìm kiếm ở trên; phông bạn chọn được đặt lên đầu, còn các phông dự phòng ghi sau nó (ví dụ một phông tiếng Trung) vẫn được giữ
- **Luôn hiện ký hiệu Markdown**: các ký hiệu Markdown (`**`, `#`, địa chỉ của liên kết) hiện ở mọi đoạn, không chỉ ở chỗ có con trỏ
- **Hiển thị các dòng trống thừa**: các dòng trống giữa các đoạn chiếm chỗ cả trong Chế độ đọc và trong bản xuất HTML, PDF, giống như khi soạn; bản thân tệp không bị thay đổi
- **Nối các dòng của đoạn văn**: cách hiển thị một lần xuống dòng đơn bên trong đoạn văn (chẳng hạn tạo bằng Shift+Enter) trong Chế độ đọc và trong mọi bản xuất (HTML, PDF, ảnh, Sao chép dưới dạng HTML). Khi tắt (mặc định), nó vẫn là một lần xuống dòng, như bạn thấy khi soạn; khi bật, nó hiện thành một dấu cách, đúng như quy định của Markdown, và không có dấu cách giữa các chữ Trung hoặc Nhật. Dù thế nào, muốn giữ lần xuống dòng, hãy kết thúc dòng bằng hai dấu cách hoặc một dấu gạch chéo ngược. Trong khi soạn, các dòng luôn hiện đúng như trong tệp, và tệp không bị thay đổi
- **Dùng \( \) và \[ \] làm dấu phân cách công thức**: ngoài `$…$` và `$$…$$`, các dấu `\(…\)` (công thức trong dòng) và `\[…\]` (khối công thức: `\[` và `\]` mỗi dấu nằm trên một dòng riêng, hoặc cả dòng `\[ … \]`) của LaTeX cũng hiện thành công thức và được xuất thành công thức; khi lưu, các dấu phân cách được giữ nguyên như đã viết. Mặc định tắt: khi đó `\(` và `\[` là dấu ngoặc được thoát, như trong Markdown. Một công thức hoàn toàn không có dấu phân cách (ví dụ sao chép từ OCR) thì không thể phân biệt với văn bản: hãy thêm `$$` hoặc `\[ \]` bao quanh nó
- **Chỉ số trên và chỉ số dưới** (mặc định tắt): khi bật, `^text^` hiển thị dạng chỉ số trên và `~text~` dạng chỉ số dưới (không có dấu cách bên trong: `x^2^`, `H~2~O`), cả khi xuất và sao chép; `~~text~~` vẫn là gạch ngang và tệp không đổi. Mặc định tắt vì `~` hoặc `^` đơn lẻ rất hay gặp trong văn bản thường (`1~6`)
- **Mới từ bảng tạm** (menu Tệp, Alt+Shift+N): một thẻ mới có sẵn văn bản trong bảng tạm, được dán giống như Ctrl+V dán (định dạng của trang web thành Markdown); nếu bảng tạm không có văn bản, ứng dụng báo như vậy và không tạo thẻ. Cài đặt > Chung > "«Mới từ bảng tạm» cả trong chương trình khác" (mặc định tắt): phím tắt khi đó hoạt động trong mọi chương trình, và cửa sổ được đưa lên trước; phím được đổi trong Phím tắt, và nếu phím đã bị chương trình khác chiếm thì ứng dụng sẽ báo. Ứng dụng phải đang chạy (khi không mở cửa sổ nào, hãy bật Tiếp tục chạy)
- **Kiểm tra bản cập nhật** (Cài đặt > Giới thiệu): có phiên bản mới hơn hay không, kèm trang tải về của nó; ứng dụng không tải về hay cài đặt gì. "Tự động kiểm tra bản cập nhật (mỗi ngày một lần)" mặc định tắt; khi bật, mỗi ngày ứng dụng kiểm tra một lần lúc khởi động, và báo phiên bản mới hơn ở góc dưới bên phải cửa sổ. Chỉ có ở các bản dựng có nguồn phát hành; bản cài từ Microsoft Store được Store cập nhật và không có những mục này
- **Số dòng trong khối mã**: số dòng bên cạnh các dòng của khối mã. Khi bật, dòng dài trong khối mã không còn xuống dòng nữa mà cuộn ngang. Số dòng không được ghi vào tệp, không được sao chép hay in ra
- **Cuộn quá cuối văn bản**: trang tiếp tục cuộn cho đến khi dòng cuối nằm ở giữa cửa sổ, để nó không còn nằm sát đáy khi bạn viết (chế độ máy đánh chữ vốn đã làm vậy)
- **Chọn tất cả theo từng bước**: Ctrl+A trước tiên chọn đoạn văn chứa con trỏ, rồi đến danh sách, trích dẫn hoặc khối khác bao quanh nó, mỗi lần một cấp, và cuối cùng là cả tài liệu (ở chế độ mã nguồn: đoạn văn, rồi cả tài liệu). Mặc định bật; khi tắt, Ctrl+A chọn tất cả ngay một lần
- **Phím Vim**: Vim trong Chế độ mã nguồn (`:w` để lưu, `:q` để đóng thẻ); j/k, gg/G, ]] và / để di chuyển trong Chế độ đọc. Không có khi soạn thảo trực quan

Trong Chế độ đọc, menu chuột phải chỉ có các lệnh sao chép và Chọn tất cả:

- **Sao chép**: giữ định dạng khi bạn dán vào Word hoặc email
- **Sao chép dưới dạng văn bản thuần túy**: bỏ các ký hiệu Markdown và sao chép văn bản đúng như nó hiện trên trang

Khi đang soạn, menu chuột phải còn có **Sao chép dưới dạng Markdown** (Ctrl+Shift+C), sao chép Markdown gốc. Từ bàn phím, phím menu hoặc Shift+F10 mở menu chuột phải tại vị trí con trỏ.

**Sao chép sơ đồ, công thức và bảng**: rê chuột lên một sơ đồ, một khối công thức hoặc một bảng, nút sao chép sẽ hiện ở góc trên bên phải. Sơ đồ được sao chép thành hình ảnh: là hình ảnh trong Word, và lại là Markdown của nó khi dán trở lại đây. Công thức dán vào Word là một phương trình bạn có thể tiếp tục chỉnh sửa; bảng dán vào Word hoặc trình soạn thảo văn bản định dạng khác là một bảng. Bấm chuột phải vào bảng cũng có **Sao chép bảng** (trừ ở Chế độ mã nguồn).

**Sao chép bảng dưới dạng văn bản**: nhấp chuột phải vào bảng và chọn **Sao chép bảng dưới dạng** > **Văn bản thuần**, **CSV** hoặc **TSV**, trong trình soạn thảo trực quan, chế độ đọc và chế độ mã nguồn. Văn bản thuần căn các cột bằng dấu cách và kẻ một đường dưới hàng tiêu đề, hợp cho thư, trò chuyện và chú thích trong mã; CSV và TSV dành cho bảng tính và chương trình (bảng tính dán TSV thành từng ô). Liên kết, mã và chữ đậm trong ô chỉ còn chữ, `\|` thành `|`, còn `<br>` là xuống dòng trong văn bản thuần và CSV, là dấu cách trong TSV. Chọn trước vài ô (kéo qua chúng, hoặc chọn từ ô này sang ô khác) thì mục menu thành **Sao chép các ô đã chọn dưới dạng** và chỉ sao chép những ô đó.

**Thanh trạng thái** (ở đáy cửa sổ; Xem → Thanh trạng thái để bật/tắt):

- **Nút chế độ**: biểu tượng của nó cho biết chế độ hiện tại (trực quan, mã nguồn, đọc); bấm vào để xem danh sách chế độ. Con mắt bên cạnh đưa bạn vào Chế độ đọc chỉ với một cú bấm, và nhãn "Chế độ đọc" đưa bạn trở lại chế độ trước đó (Chế độ mã nguồn nếu trước đó bạn ở đó)
- **Đầu đề hiện tại**: đầu đề mà con trỏ đang nằm dưới; bấm vào để mở dàn ý
- **Bảng mã và kiểu xuống dòng**: ví dụ "UTF-8 · LF". Bấm vào để đổi kiểu xuống dòng (LF / CRLF), chuyển tệp sang UTF-8, hoặc mở lại tệp không có BOM với bảng mã khác như GB18030 hay Big5 (không làm được khi có thay đổi chưa lưu). Mặc định ẩn: bấm chuột phải vào thanh trạng thái để hiện
- **Trạng thái lưu**: Đã lưu / Chưa lưu / Đã tạm dừng tự động lưu. Rê chuột lên để xem vì sao tự động lưu bị tạm dừng (ví dụ tệp không đọc được mà không mất dữ liệu); bấm vào để lưu
- **Số từ**: được đếm trên văn bản bạn thấy trên trang (không tính ký hiệu Markdown hay địa chỉ liên kết; mỗi chữ Hán hoặc kana tính là một từ); khi có vùng chọn thì hiện số của phần được chọn. Bấm vào để xem chi tiết: số ký tự có và không có dấu cách, ký tự CJK, đoạn văn, tiêu đề, hình ảnh, liên kết và thời gian đọc ước tính, và để chọn thanh trạng thái hiện số ký tự hay số từ
- **Thông báo** (cái chuông): các thông báo đã hiện ở góc dưới bên phải trong lần chạy này - đã xuất xong, không sao chép được, nội dung bị viết lại ở lần sửa đầu tiên, có bản phát hành mới - mới nhất ở trên, kèm các nút của chúng (ví dụ Mở vị trí tệp); chuông có một chấm khi còn thông báo chưa đọc. Thông báo bạn đã tắt ("Không hiển thị lại cho tài liệu này") không còn hiện ra nữa, nhưng vẫn được liệt kê ở đây. Được giữ cho đến khi đóng ứng dụng.

Bấm chuột phải vào thanh trạng thái để chọn các mục hiển thị; khi cửa sổ quá hẹp, các mục không đủ chỗ sẽ vào menu "..." ở bên phải.

---

## 3. Định dạng và phím tắt

Khi soạn thảo trực quan, cú pháp Markdown bạn gõ được chuyển ngay thành định dạng: `## ` ở đầu dòng tạo tiêu đề cấp 2, `- ` bắt đầu danh sách, `> ` một trích dẫn, ba dấu backtick một khối mã và `$$` một khối công thức.

**Kéo các mục danh sách**: khi con trỏ chuột nằm trên một mục danh sách, một tay nắm (⋮⋮) hiện ở bên trái; giữ tay nắm và kéo mục đó lên hoặc xuống trong danh sách, cùng với các mục lồng bên trong nó; trong khi kéo, di sang phải để đặt nó vào dưới mục phía trên, sang trái để đưa nó ra ngoài một cấp. Nó cũng có thể đi vào một danh sách khác trong tài liệu (vượt qua các đoạn văn và tiêu đề, hoặc vào một danh sách trong trích dẫn), và khi đó nhận ký hiệu đầu dòng hoặc cách đánh số của danh sách đó; thả ra ngoài các danh sách, giữa hai đoạn văn, nó trở thành một danh sách riêng chỉ có một mục. Thả ngay cạnh một danh sách có cùng ký hiệu, nó nhập vào danh sách đó (khi lưu, hai danh sách đằng nào cũng sẽ được đọc thành một). Ở gần mép trên hoặc mép dưới cửa sổ, trang sẽ cuộn, càng gần mép càng nhanh. Một đường kẻ cho biết mục sẽ được đặt ở đâu và ở cấp nào (ngoài danh sách thì đường kẻ bắt đầu ở mép trái của văn bản); Esc hủy thao tác kéo, và một lần Ctrl+Z hoàn tác một lần di chuyển, đưa cả hai danh sách về như cũ.

**Bảng**: kéo chuột để chọn nhiều ô, rồi Ctrl+C / Ctrl+X để sao chép hoặc cắt; dán lên các ô đã chọn (ví dụ các hàng và cột sao chép từ Excel) sẽ điền vào từng ô một. Ctrl+A trong một ô trước tiên chọn văn bản của ô đó.

**Đậm, nghiêng và các định dạng khác** (menu chuột phải, menu **Định dạng** và phím tắt đều như nhau):

- Trên một từ có nhiều định dạng (`***đậm nghiêng***`, `<u>**đậm**</u>`), mỗi định dạng đều hiện là đang bật, và định dạng nào bạn bấm thì định dạng đó được gỡ, dù ở trong hay ở ngoài, các định dạng khác giữ nguyên. Cũng vậy khi các ký hiệu ẩn cũng được chọn (chẳng hạn bằng Ctrl+A).
- Khi không chọn gì, chỉ có con trỏ, Đậm (cả Nghiêng, Gạch chân, Gạch ngang, Mã trong dòng và những định dạng tương tự) không chèn gì vào tài liệu: nút hiện là đang bật và những gì bạn gõ tiếp theo sẽ có định dạng đó, giống như trong Word; bấm lại lần nữa, hoặc di chuyển con trỏ, thì định dạng đó bị bỏ. Một lần Ctrl+Z gỡ phần vừa gõ cùng định dạng của nó.
- Enter (hoặc Shift+Enter) ở cuối một định dạng HTML như `<u>…</u>`, `<sub>` hoặc `<sup>` giữ thẻ đóng cùng với văn bản trên dòng của nó; dòng mới là văn bản thường.

| Thao tác | Phím tắt |
|---|---|
| Đầu đề 1–6 / Đoạn văn | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Tăng / giảm cấp tiêu đề | Ctrl+= / Ctrl+- |
| Đậm / nghiêng / gạch chân | Ctrl+B / Ctrl+I / Ctrl+U |
| Gạch ngang | Alt+Shift+5 |
| Mã trong dòng | Ctrl+Shift+` |
| Liên kết / hình ảnh | Ctrl+K / Ctrl+Shift+I |
| Xóa định dạng | Ctrl+\ |
| Danh sách đánh số / gạch đầu dòng / danh sách việc cần làm | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Trích dẫn / khối mã / khối công thức / bảng | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Chèn đoạn văn trước / sau | Ctrl+Shift+Enter / Ctrl+Enter |
| Bảng: thêm hàng bên dưới / xuống dòng trong ô / rời khỏi bảng | Enter / Shift+Enter hoặc Alt+Enter / Ctrl+Enter |
| Tìm / thay thế / tìm tiếp | Ctrl+F / Ctrl+H / F3 |
| Thay thế kết quả hiện tại / thay thế tất cả | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Bật/tắt dấu / dấu tiếp theo / dấu trước | Ctrl+F2 / F2 / Shift+F2 |
| Dán dưới dạng văn bản thuần túy | Ctrl+Shift+V |
| Phóng to / thu nhỏ / đặt lại thu phóng | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (Ctrl+con lăn chuột cũng thu phóng) |
| Thẻ dùng gần nhất / thẻ 1–9 | Alt+0 / Alt+1 … Alt+9 |
| In | Alt+Shift+P |

Bạn có thể đổi mọi phím tắt trong **Cài đặt → Chung → Phím tắt**. Với thao tác chuyển tới một thẻ theo vị trí, bạn chỉ chọn các phím bổ trợ; các chữ số luôn là 1–9.

Nhóm cuối cùng trên trang phím tắt là **Phím soạn thảo (không nên thay đổi)**: thụt lề / ô kế tiếp trong bảng (Tab), giảm thụt lề / ô trước trong bảng (Shift+Tab), xuống dòng trong đoạn văn (Shift+Enter), xuống dòng trong ô bảng (Alt+Enter), về đầu / cuối tài liệu (Ctrl+Home / Ctrl+End), đóng thanh tìm kiếm, hộp thoại hoặc bảng điều khiển (Esc), xem trước hình ảnh đang chọn (Space), mở liên kết (Ctrl+nhấp chuột khi đang soạn; bạn chỉ chọn các phím bổ trợ giữ khi nhấp, và ở chế độ đọc thì nhấp thường là mở), và rời khỏi bảng (Ctrl+Enter; mặc định trùng phím với **Chèn đoạn văn sau**, và đổi một phím thì phím kia vẫn giữ nguyên). Bạn cũng có thể đổi các phím này, kể cả thành một phím đơn không có phím bổ trợ; khi đó bộ chọn phím cảnh báo "Phím này thường dùng khi soạn thảo. Thay đổi có thể xung đột với thói quen của bạn hoặc với các chương trình khác." nhưng vẫn cho bạn xác nhận; **Khôi phục mặc định** trong bộ chọn đưa phím trở lại như cũ (phím tắt nào cũng có nút này). Khi hoàn tác, làm lại, chọn tất cả và các thao tác tương tự được gán phím khác, các phím cũ Ctrl+Z, Ctrl+Y và Ctrl+A không còn tác dụng.

**Tìm trong tài liệu**: thanh tìm kiếm cho biết bạn đang ở kết quả thứ mấy và có tổng cộng bao nhiêu. Nút "Hiện tất cả kết quả" của nó mở trang Tìm trong tài liệu trên thanh bên: số kết quả và phần văn bản xung quanh mỗi kết quả (tối đa 500; nhiều hơn thì ứng dụng đề nghị bạn gõ thêm). Bấm vào một kết quả, hoặc chọn bằng phím mũi tên rồi nhấn Enter, để tới đó với kết quả được chọn sẵn. Nút đóng của trang đưa thanh bên về trang trước đó (hoặc đóng lại nếu trước đó thanh bên đang đóng); đóng thanh tìm kiếm cũng đóng trang này.

**Chỉ trong vùng chọn**: khi nút “Chỉ trong vùng chọn” trên thanh tìm kiếm đang bật, số đếm, trước/sau, Thay thế và Thay thế tất cả chỉ tác dụng trong đoạn văn bản đã chọn lúc bật nút (được tô nền nhạt; có thể trải qua nhiều đoạn văn, mục danh sách và ô bảng), và vùng này dài ra hoặc ngắn lại theo văn bản được thay. Chọn nhiều dòng hoặc một đoạn dài rồi nhấn Ctrl+F hoặc Ctrl+H thì nút tự bật (từ trong ô tìm kiếm giữ nguyên); không chọn gì thì không bật được, và nút tắt khi đóng thanh tìm kiếm. Thay thế tất cả là một thay đổi ở cả hai chế độ: một lần Ctrl+Z hoàn tác.

**Dấu**: những chỗ bạn hay quay lại trong một tài liệu dài có thể được đánh dấu, và có phím để đi từ dấu này sang dấu khác. Khi con trỏ nằm trong một đoạn văn (cả tiêu đề, mục danh sách hay khối mã), nhấn **Ctrl+F2**: một dải đánh dấu nhỏ hiện ở lề cạnh khối đó; nhấn lần nữa để gỡ dấu. **F2** tới dấu tiếp theo và **Shift+F2** tới dấu trước đó, vòng từ dấu cuối về dấu đầu; con trỏ tới khối đó và trang cuộn tới đó. Các lệnh nằm trong **Chỉnh sửa → Dấu**, cùng với **Xóa các dấu trong tài liệu này**. Ở chế độ mã nguồn, các dấu hiện trên số dòng, và ở chế độ đọc F2 và Shift+F2 cũng nhảy được.

- Dấu không được ghi vào tệp: Markdown hoàn toàn không thay đổi. Chúng được lưu trong dữ liệu của ứng dụng trên máy tính này theo đường dẫn của tệp, nên vẫn còn khi bạn mở lại tài liệu. Đổi tên hoặc di chuyển tài liệu trên thanh bên, hoặc **Lưu dưới dạng**, sẽ mang các dấu theo.
- Trong khi bạn sửa, dấu đi theo khối của nó (dù đoạn văn phía trên được thêm hay bớt, hay chính văn bản của khối thay đổi). Nếu tệp bị thay đổi ở nơi khác, các dấu được tìm lại theo văn bản khi mở tệp, và dấu nào có văn bản không còn nữa thì bị bỏ.
- Tài liệu mới chưa từng lưu cũng có thể có dấu, và dấu được giữ khi bạn lưu; nhưng nếu chuyển sang thẻ khác rồi quay lại trước khi lưu thì sẽ mất dấu.

Menu **Đoạn** cũng cho phép chèn biểu đồ (Lưu đồ, Sơ đồ trình tự, Mermaid, Sơ đồ PlantUML, Biểu đồ Vega), chú thích cuối trang, đường kẻ ngang, YAML front matter và nhiều thứ khác.

**Khối thu gọn được (`<details>`)**: được viết như GitHub viết - `<details>`, một dòng `<summary>Tiêu đề</summary>`, một dòng trống, phần Markdown bên trong, một dòng trống, `</details>` - khối này hiện thành một khối mở ra, đóng lại được, còn danh sách, trích dẫn, mã, bảng và hình ảnh bên trong được hiển thị và sửa như ở bất kỳ chỗ nào khác.

- **Mở và đóng**: bấm vào tiêu đề của khối hoặc hình tam giác bên trái nó. Việc này chỉ thay đổi cách hiển thị, không thay đổi tệp; khối viết là `<details open>` được hiển thị ở trạng thái mở.
- **Đổi tên**: bấm đúp vào tiêu đề. Enter trong tiêu đề không xuống dòng: nó mở khối và đặt con trỏ vào bên trong.
- **Tạo khối**: **Đoạn > Khối thu gọn** đưa đoạn văn chứa con trỏ (hoặc các đoạn đang chọn) vào một khối mới, con trỏ nằm trong tiêu đề trống để bạn đặt tên; hoặc gõ `<details>` trên một dòng trống rồi nhấn Enter. **Đoạn > Khối thu gọn** lần nữa khi ở bên trong một khối, hoặc Backspace ở đầu tiêu đề của nó, sẽ gỡ khối ra, phần bên trong giữ nguyên tại chỗ.
- **Những điều khác**: phím mũi tên chỉ dừng ở tiêu đề của khối đang đóng; tìm kiếm, dàn ý hoặc hoàn tác dẫn tới một khối đang đóng thì sẽ mở nó ra; dàn ý cũng liệt kê các tiêu đề nằm trong khối. Khối được sao chép, hoặc khối sao chép từ trang web (của GitHub), khi dán vào lại là một khối. Khi xuất ra HTML, mỗi khối giữ trạng thái như trong tệp; ra PDF, thành ảnh hay khi in, tất cả đều mở; ra Word (Pro), tiêu đề là một đoạn in đậm, theo sau là nội dung của khối.
- Khối được lưu đúng như đã viết: mở ra rồi lưu lại, tệp không thay đổi. Chỉ dạng đó được nhận; `<details>` có thuộc tính khác (ví dụ `class`) hoặc không có dòng `</details>` riêng thì được hiển thị như một khối HTML, như trước đây. Muốn trở lại như trước, hãy tắt **Cài đặt > Trình soạn thảo > Khối `<details>` thu gọn được**.

Sơ đồ PlantUML không được vẽ trừ khi bạn bật **Cài đặt → Trình soạn thảo → Vẽ sơ đồ PlantUML**, cài đặt này gửi mã nguồn của sơ đồ tới plantuml.com để vẽ. Hãy nhập địa chỉ máy chủ của riêng bạn vào **Máy chủ PlantUML** bên dưới, khi đó mã nguồn sơ đồ không rời khỏi tay bạn.

Sơ đồ Mermaid được vẽ bằng Pele: nhanh hơn nhiều (khoảng một mili giây mỗi sơ đồ), nhiều loại sơ đồ hơn (ví dụ agentflow và usecase), và tô màu theo chủ đề. Chọn **Mermaid** trong **Cài đặt → Trình soạn thảo → Vẽ sơ đồ Mermaid bằng** để Mermaid vẽ, với bố cục đúng như Mermaid tự dàn. Các bản xuất và nút sao chép dùng công cụ đã chọn.

---

## 4. Hình ảnh

### 4.1 Các cách chèn hình ảnh

| Cách | Thao tác |
|---|---|
| Dán ảnh chụp màn hình | Có hình ảnh trong bảng tạm (từ công cụ chụp màn hình, lệnh "Sao chép hình ảnh" của trình duyệt, v.v.): nhấn Ctrl+V |
| Dán tệp hình ảnh | Sao chép tệp hình ảnh trong File Explorer, rồi nhấn Ctrl+V |
| Kéo vào | Kéo các tệp hình ảnh vào cửa sổ; kéo nhiều tệp cùng lúc thì mỗi tệp nằm trong một đoạn riêng theo thứ tự, và một lần hoàn tác sẽ gỡ tất cả |
| Menu | Định dạng → Ảnh (Ctrl+Shift+I); trong hộp thoại "Sửa ảnh", gõ đường dẫn hoặc bấm "Duyệt..." (có thể chọn nhiều tệp) |
| Gõ tay | Gõ `![说明文字](路径)` |

Các định dạng hình ảnh được hỗ trợ: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 Điều gì xảy ra với hình ảnh khi bạn chèn

Mở **Cài đặt → Ảnh → Thao tác khi chèn ảnh**. Hình ảnh được chia thành ba loại, và bạn chọn thao tác riêng cho từng loại:

- **Ảnh từ bảng tạm**: ảnh chụp màn hình và những thứ tương tự; không phải tệp hình ảnh được sao chép, cũng không phải hình ảnh trên web
- **Ảnh cục bộ**: các tệp hình ảnh trên máy tính của bạn (được dán, kéo vào hoặc chọn trong hộp thoại)
- **Ảnh web**: địa chỉ hình ảnh bắt đầu bằng `http(s)://`

| Thao tác | Ảnh từ bảng tạm | Ảnh cục bộ | Ảnh web |
|---|---|---|---|
| **Không có hành động** (mặc định) | Lưu thành PNG trong "Thư mục gốc mặc định của ảnh"; tài liệu nhận đường dẫn tuyệt đối (`file:///...`) | Tài liệu trỏ tới tệp gốc | Tài liệu trỏ tới địa chỉ web |
| **Sao chép vào đường dẫn** | Lưu thành PNG trong thư mục bạn chọn | Một bản sao được đặt vào thư mục bạn chọn | Được tải về thư mục bạn chọn |
| **Tải ảnh lên** | Tải lên dịch vụ lưu trữ ảnh của bạn; tài liệu nhận địa chỉ web | Tải lên; tài liệu nhận địa chỉ web | Tải về rồi tải lên; tài liệu nhận địa chỉ web |

Khi bạn chọn "Sao chép vào đường dẫn", một ô thư mục hiện ra bên dưới; mặc định là `./images`. Đường dẫn tương đối được tính từ **thư mục chứa tài liệu**. Bạn có thể dùng các biến sau:

| Biến | Ý nghĩa | Ví dụ (tài liệu `D:\笔记\周报.md`, ngày 2026-10-07) |
|---|---|---|
| `${filename}` | Tên tệp tài liệu, không có phần mở rộng | `周报` |
| `${filedir}` | Thư mục chứa tài liệu | `D:\笔记` |
| `${year}` `${month}` `${day}` | Năm, tháng và ngày hôm nay | `2026` `10` `07` |

**Ví dụ:**

| Cài đặt thư mục | Hình ảnh được đặt vào | Ghi trong tài liệu là |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Đường dẫn tuyệt đối |

`./${filename}.assets` theo quy ước của Typora: mỗi tài liệu một thư mục hình ảnh. Khi di chuyển tài liệu, hãy di chuyển cả thư mục đó theo.

**Các cài đặt liên quan khác** (cùng trang):

- **Thư mục gốc mặc định của ảnh**: dùng làm gốc cho đường dẫn tương đối khi tài liệu chưa được lưu; hình ảnh từ bảng tạm cũng được đặt ở đây khi thao tác của chúng là "Không có hành động". Mặc định là `Pictures\Typedown`.
- **Ưu tiên đường dẫn tương đối**: khi thao tác cho hình ảnh trên máy là "Không có hành động", đường dẫn tuyệt đối được viết lại thành đường dẫn tương đối so với tài liệu. Hữu ích khi hình ảnh và tài liệu nằm chung một thư mục mà bạn di chuyển cả khối hoặc quản lý bằng Git.
- **Thêm "./" trước đường dẫn tương đối**: thêm `./` vào trước các đường dẫn tương đối do cài đặt trên tạo ra.

> Dấu cách trong đường dẫn được ghi thành `%20`; các ký tự ngoài ASCII như chữ Trung được giữ nguyên, ví dụ `![](./images/我的%20截图.png)`.

### 4.3 Cách thiết lập nên dùng

**Ghi chú lưu trên máy hoặc trong thư mục đồng bộ (OneDrive, Nutstore, v.v.)**: hình ảnh đi cùng tài liệu.

- Ảnh từ bảng tạm: Sao chép vào đường dẫn, `./${filename}.assets`
- Ảnh cục bộ: Sao chép vào đường dẫn, `./${filename}.assets`
- Ảnh web: Không có hành động

**Viết blog hoặc đăng bài trực tuyến**: đặt mọi hình ảnh lên dịch vụ lưu trữ ảnh (xem mục 5).

- Chọn "Tải ảnh lên" cho cả ba loại
- Hoặc viết theo cách thiết lập ở trên, và trước khi đăng, dùng **Tệp → Tải lên ảnh cục bộ** để tải lên tất cả trong một lần

### 4.4 Menu chuột phải của hình ảnh

Bấm chuột phải vào hình ảnh → **Ảnh**:

| Mục menu | Tác dụng |
|---|---|
| Lưu ảnh dưới dạng... | Lưu một bản sao; tài liệu giữ nguyên |
| Sao chép và cập nhật tham chiếu... | Sao chép hình tới nơi bạn chọn, **và tài liệu chuyển sang trỏ tới vị trí mới** |
| Di chuyển và cập nhật tham chiếu... | Giống như trên, đồng thời xóa tệp gốc (chỉ với hình ảnh trên máy) |
| Tải ảnh lên | Chọn một cấu hình tải lên; tải hình này lên và thay địa chỉ của nó bằng địa chỉ web |
| Mở vị trí ảnh | Mở thư mục chứa hình trong File Explorer (chỉ với hình ảnh trên máy) |
| Xóa tệp ảnh... | Xóa tệp hình ảnh và gỡ hình khỏi tài liệu (chỉ với hình ảnh trên máy) |

Ở chế độ đọc chỉ có **Lưu ảnh dưới dạng** và **Mở vị trí ảnh**; các mục làm thay đổi tài liệu hoặc tệp thì không có.

Bấm vào hình ảnh sẽ hiện một thanh công cụ nổi: Chỉnh sửa, Nội tuyến / Căn trái / Căn giữa / Căn phải, Thu phóng (25%–200%) và Xóa. Căn chỉnh và thu phóng sẽ ghi hình ảnh thành thẻ `<img>`. Khi đã chọn hình ảnh, bạn cũng có thể kéo ô vuông nhỏ ở góc dưới bên phải để tự do đổi kích thước (giữ nguyên tỉ lệ và được ghi thành cùng kiểu thu phóng).

---

## 5. Tải lên hình ảnh

### 5.1 Thiết lập trong ba bước

1. **Cài đặt → Ảnh → Cấu hình tải ảnh lên → Thêm**: đặt tên và chọn phương thức tải lên
2. Điền các tham số trên trang cấu hình, rồi bấm **Thử tải lên → Chọn tệp** và chọn một hình để thử. Nếu thành công, địa chỉ đã tải lên sẽ hiện ra. (Khi công tắc "Bật" ở đầu trang cấu hình đang tắt, cấu hình đó không xuất hiện trong các menu tải lên)
3. Quay lại **Cài đặt → Ảnh**, chọn cấu hình này trong **Tải lên bằng**

Từ đó trở đi:

- Hình ảnh có thao tác chèn là "Tải ảnh lên" được tải lên ngay khi bạn chèn
- **Tệp → Tải lên ảnh cục bộ** tải lên cùng lúc mọi hình ảnh trên máy trong tài liệu hiện tại
- Chuột phải vào hình ảnh → Ảnh → Tải ảnh lên chỉ tải lên hình đó

Hiện có ba phương thức tải lên: **S3 / R2 / OSS / COS** (lưu trữ đối tượng tương thích S3), **WebDAV** (NAS, Nextcloud, v.v.) và **PowerShell** (tập lệnh của riêng bạn, có thể làm việc với bất kỳ dịch vụ lưu trữ ảnh nào). S3 và WebDAV có thể dùng tài khoản đã lưu trong **Cài đặt → Lưu trữ đám mây**: cùng một tài khoản dùng chung cho tải lên hình ảnh và Gửi sang điện thoại, và mật khẩu hay khóa của nó được mã hóa và lưu trên PC này, chỉ tài khoản Windows của bạn mới đọc được.

### 5.2 S3 / R2 / OSS / COS

Dành cho lưu trữ đối tượng có API S3: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO, v.v.

**Lưu trữ đám mây** ở đầu trang cấu hình chọn tài khoản mà lần tải lên này dùng:

- Một kết nối S3 đã lưu trong **Cài đặt → Lưu trữ đám mây**: Endpoint, Region, khóa truy cập và cài đặt kiểu đường dẫn lấy từ kết nối; trang chỉ hỏi **Bucket**, **Thư mục trong bucket** và **URL công khai**
- "Cài đặt riêng của lần tải lên này (bên dưới)": điền mọi trường bên dưới, như trước đây
- **Thêm lưu trữ đám mây…** mở **Cài đặt → Lưu trữ đám mây**; sau khi thêm xong, bấm **Quay lại tải ảnh lên** ở đầu trang đó và kết nối vừa thêm sẽ được chọn

Lần đầu khởi động một phiên bản có Lưu trữ đám mây, mỗi cấu hình tải lên S3 đã điền đầy đủ sẽ trở thành một kết nối đã lưu (mang tên của cấu hình, khóa bí mật được giữ trên PC này, mã hóa cho tài khoản Windows của bạn) và từ đó dùng kết nối này; các trường riêng của cấu hình vẫn được giữ, nên quay lại phiên bản cũ vẫn tải lên được. Khi cùng tài khoản đó đã được lưu sẵn, kết nối đó được dùng thay vì tạo thêm một kết nối thứ hai. Cấu hình có Endpoint là địa chỉ `http://` thường trên internet (không phải https, không phải mạng nội bộ) thì không được chuyển đổi và giữ các trường riêng của nó.

| Trường | Mô tả |
|---|---|
| Endpoint | Địa chỉ dịch vụ; nếu bạn không ghi thì `https://` sẽ được thêm vào |
| Region | Khu vực; để trống nghĩa là `us-east-1`; với R2 hãy nhập `auto` |
| Bucket | Tên bucket |
| Access Key ID / Secret Access Key | Khóa truy cập. Khóa bí mật được lưu mã hóa bằng tài khoản Windows của bạn, không bao giờ ở dạng văn bản thường |
| Địa chỉ kiểu đường dẫn | Bật cho MinIO và một số nhà cung cấp |
| Thư mục trong bucket | Ví dụ `images/${year}/${month}`; dùng các biến giống như ở mục 4.2; để trống thì tệp nằm ở gốc bucket |
| URL công khai | Tên miền mọi người dùng để xem hình ảnh, ví dụ `https://img.example.com`; để trống thì dùng địa chỉ Endpoint |

Tệp được tải lên mang tên `原文件名-8位哈希.扩展名` (tên gốc, một mã băm 8 ký tự, phần mở rộng), ví dụ `截图-3fa2c91b.png`; ảnh chụp màn hình được dán có tên `image-哈希.png` (`image-` cộng mã băm). Cùng một hình ảnh luôn có cùng một tên, nên không bao giờ bị tải lên thành nhiều bản.

**Ví dụ: Cloudflare R2**

| Trường | Giá trị |
|---|---|
| Endpoint | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | Tạo trong R2 → Manage R2 API Tokens, với quyền "Object Read & Write" |
| Thư mục trong bucket | `images/${year}/${month}` |
| URL công khai | Tên miền tùy chỉnh gắn với bucket, hoặc `https://pub-xxxx.r2.dev` sau khi bật truy cập công khai |

Sau khi bạn chèn `截图.png`, tài liệu chứa:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Ví dụ: Tencent Cloud COS**

| Trường | Giá trị |
|---|---|
| Endpoint | `https://cos.ap-guangzhou.myqcloud.com` (dùng khu vực của bucket) |
| Region | `ap-guangzhou` |
| Bucket | Tên đầy đủ của bucket, ví dụ `blog-1250000000` |
| URL công khai | Tên miền CDN đã gắn, hoặc `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Ví dụ: MinIO (tự lưu trữ)**

| Trường | Giá trị |
|---|---|
| Endpoint | `http://192.168.1.10:9000` |
| Region | Để trống |
| Địa chỉ kiểu đường dẫn | Bật |
| URL công khai | Để trống, hoặc tên miền của reverse proxy của bạn |

> Bucket phải cho phép đọc công khai, nếu không người khác sẽ không thấy hình ảnh trong tài liệu của bạn. Về định dạng chính xác của Endpoint và Region, hãy làm theo tài liệu về khả năng tương thích S3 của nhà cung cấp.

### 5.3 WebDAV

Đặt hình ảnh lên một kết nối WebDAV đã lưu trong **Cài đặt → Lưu trữ đám mây** (NAS Synology hoặc NAS khác, Nextcloud, Jianguoyun, v.v.).

| Trường | Mô tả |
|---|---|
| Lưu trữ đám mây | Một kết nối WebDAV đã lưu; nếu chưa có, bấm **Thêm lưu trữ đám mây…**, thêm một kết nối, rồi bấm **Quay lại tải ảnh lên** |
| Thư mục cho ảnh | Thư mục nằm dưới địa chỉ của kết nối, ví dụ `images/${year}/${month}`; dùng các biến giống như ở mục 4.2; thư mục chưa có sẽ được tạo |
| URL công khai | **Bắt buộc.** Một địa chỉ có thể đọc các tệp này mà không cần đăng nhập, ví dụ `https://img.example.com/` |

**Vì sao URL công khai là bắt buộc**: WebDAV yêu cầu tên người dùng và mật khẩu để đọc tệp, nhưng trình soạn thảo, các thiết bị khác của bạn và người đọc mở hình ảnh mà không có mật khẩu WebDAV của bạn, nên hình ảnh liên kết tới địa chỉ WebDAV sẽ không hiện (và Typedown không bao giờ ghi mật khẩu vào tài liệu). Hãy nhập một địa chỉ phục vụ cùng các tệp đó mà không cần đăng nhập, chẳng hạn một trang Web Station trên NAS trỏ tới cùng thư mục, hoặc một reverse proxy cho phép đọc ẩn danh (mỗi tệp phải mở được tại địa chỉ + thư mục + tên tệp; liên kết chia sẻ có token như Nextcloud tạo ra thì không dùng được). Liên kết trong tài liệu là **URL công khai + thư mục cho hình ảnh + tên tệp**; URL công khai tương ứng với chính địa chỉ của kết nối (không phải thư mục cho hình ảnh).

**Ví dụ**: địa chỉ kết nối `https://nas.example.com:5006/photo/`, thư mục cho hình ảnh `blog/${year}`, URL công khai `https://img.example.com/` (một trang web có gốc là thư mục chia sẻ photo của NAS). Sau khi bạn chèn `截图.png`, tệp nằm tại `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png` và tài liệu có `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

Tệp được đặt tên như với S3 (tên gốc, một mã băm 8 ký tự, phần mở rộng). Khi máy chủ trả về 503 hoặc 429 (quá nhiều yêu cầu, chẳng hạn giới hạn của Jianguoyun với tài khoản miễn phí), thông báo sẽ nói rõ điều đó và cần chờ bao lâu, và cho đến lúc đó không có yêu cầu nào được gửi tới máy chủ.

### 5.4 Tập lệnh PowerShell

Tập lệnh định nghĩa một hàm `Upload-Image`. Typedown gọi hàm này cho mỗi hình ảnh cần tải lên, truyền vào đường dẫn đầy đủ của hình; **dòng cuối cùng hàm xuất ra** là địa chỉ của hình ảnh.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

Những điều cần biết:

- Tập lệnh chạy trong Windows PowerShell 5.1 (`powershell.exe`), có sẵn trong Windows, không phải PowerShell 7
- Mỗi hình ảnh có tối đa 60 giây; hết thời gian được tính là thất bại
- Chỉ dòng kết quả không trống cuối cùng được lấy làm địa chỉ; mọi thứ in ra trước đó đều bị bỏ qua
- Để báo lỗi, hãy cho tập lệnh ném ngoại lệ (`throw "..."`); thông điệp sẽ hiện trong hộp thoại lỗi
- Dùng **Nhập từ tệp / Lưu vào tệp** để quản lý tập lệnh

**Ví dụ 1: PicGo dòng lệnh**

Trước tiên cài [Node.js](https://nodejs.org/), rồi chạy `npm install picgo -g` để cài PicGo bản dòng lệnh (PicGo-Core), và cấu hình dịch vụ lưu trữ ảnh bằng `picgo set uploader`. **Ứng dụng máy tính** PicGo không có lệnh `picgo`, nên ví dụ này không dùng được nguyên như vậy với ứng dụng đó.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Ví dụ 2: API HTTP của một dịch vụ lưu trữ ảnh tự dựng** (ở đây là một API trả về JSON `{"url": "..."}`)

`curl.exe` có sẵn trong Windows 10 (1803 trở về sau) và Windows 11; không cần cài gì. Lưu ý phải viết `curl.exe`: trong PowerShell, `curl` không kèm phần mở rộng là một lệnh khác. Thay `YOUR_TOKEN` bằng token mà dịch vụ lưu trữ ảnh cấp cho bạn.

```powershell
function Upload-Image($FilePath)
{
    $json = curl.exe -sS -F "file=@$FilePath" -H "Authorization: Bearer YOUR_TOKEN" https://img.example.com/api/upload
    if ($LASTEXITCODE -ne 0) { throw "curl 上传失败（退出码 $LASTEXITCODE）" }
    $result = $json | ConvertFrom-Json
    if (-not $result.url) { throw "接口没有返回网址：$json" }
    $result.url
}
```

**Ví dụ 3: sao chép vào thư mục của trang web hoặc thư mục đồng bộ**

Chỉ dùng các lệnh có sẵn của PowerShell; không cần cài gì.

```powershell
function Upload-Image($FilePath)
{
    $month = Get-Date -Format yyyy-MM
    $dir = "D:\site\static\img\$month"
    New-Item -ItemType Directory -Force $dir | Out-Null
    $name = [IO.Path]::GetFileName($FilePath)
    Copy-Item -LiteralPath $FilePath -Destination $dir -Force
    "https://example.com/img/$month/" + [Uri]::EscapeDataString($name)
}
```

**Ví dụ 4: rclone (làm việc được với hàng chục dịch vụ ổ đĩa đám mây và lưu trữ)**

Trước tiên tải rclone từ [rclone.org](https://rclone.org/downloads/), đặt nó vào PATH, và dùng `rclone config` để thiết lập một remote tên là `myremote`.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 Tệp → Tải lên ảnh cục bộ

Tải lên mọi **hình ảnh trên máy** trong tài liệu hiện tại và thay địa chỉ của chúng trong tài liệu bằng địa chỉ web:

- Áp dụng cho `![](...)`, hình ảnh kiểu tham chiếu và `<img src="...">`; địa chỉ web, hình ảnh `data:` và mọi thứ nằm trong khối mã được giữ nguyên
- Một tệp xuất hiện nhiều lần trong tài liệu chỉ được tải lên một lần
- Việc thay thế diễn ra trong một bước, nên **một lần hoàn tác (Ctrl+Z) sẽ đưa mọi đường dẫn trên máy trở lại**
- Hình ảnh tải lên thất bại được giữ nguyên, và lý do được liệt kê ở cuối

**Lịch sử tải lên**: hình ảnh đã tải lên bằng cùng một cấu hình sẽ không được tải lên lại; địa chỉ trước đó được dùng. Nếu bạn xóa tệp trên dịch vụ lưu trữ ảnh, hãy vào **Cài đặt → Ảnh → Lịch sử tải lên** và bấm "Xóa" để lần sau chúng được tải lên lại.

Khi bạn **Chia sẻ lên HedgeDoc** một tài liệu có hình ảnh trên máy, Typedown sẽ hỏi trước có tải chúng lên không: người đọc ghi chú không thể thấy các tệp trên máy tính của bạn.

---

## 6. Chủ đề

Đổi chủ đề trong **Xem → Chủ đề**: Sáng, Tối, Đen (OLED), cùng với một số bảng màu có sẵn (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Chủ đề tùy chỉnh**:

- **Xem → Chủ đề → Chủ đề tùy chỉnh…** mở trình thiết kế chủ đề; chỉnh màu và xuất ra CSS
- Đặt tệp CSS vào thư mục chủ đề (với bản cài đặt và bản di động, đó là `文档\Typedown\themes\`, tức `Documents\Typedown\themes\`; bản Store giữ nó trong dữ liệu ứng dụng, dưới `LocalState\themes\`; **Cài đặt → Giao diện → Mở thư mục chủ đề** mở thẳng thư mục này), rồi bấm **Xem → Chủ đề → Tải lại chủ đề** và chủ đề mới sẽ xuất hiện trong menu
- Màu nhấn đặt trong chủ đề cũng được dùng cho dấu chọn trong dàn ý và cây tệp, và cho các công tắc, nút và hộp kiểm trong cài đặt và hộp thoại; chủ đề không đặt màu nhấn thì dùng màu nhấn của Windows

---

## 7. Xuất, in và chia sẻ

- **Tệp → Xuất**: HTML, PDF (có dấu trang), văn bản thuần. Định dạng xuất và các tùy chọn được đặt trong **Cài đặt → Xuất**. Khi xuất xong, cửa sổ cho biết tệp được lưu ở đâu, kèm **Mở** và **Mở vị trí tệp**; **Cài đặt → Xuất → Sau khi xuất** có thể mở luôn tệp hoặc thư mục chứa nó
- **Tệp → In**: Alt+Shift+P
- **Tệp → Chia sẻ lên HedgeDoc…**: đăng tài liệu lên một máy chủ HedgeDoc và cho bạn một liên kết

### 7.1 Gửi sang điện thoại

Đọc tài liệu bạn đang soạn trên điện thoại: trên máy tính, chọn **Tệp → Xuất → Gửi sang điện thoại** (hoặc biểu tượng điện thoại trên thanh trạng thái), và ứng dụng Typeleaf Markdown trên điện thoại sẽ nhận được. Công thức và sơ đồ được dàn trang trên máy tính trước khi gửi, nên điện thoại hiển thị được cả khi không có mạng.

- **Gửi nhiều tài liệu cùng lúc**: kéo tài liệu từ File Explorer hoặc thanh bên vào vùng soạn thảo và thả lên dải **Gửi sang điện thoại** ở cuối vùng đó, hoặc chọn nhiều tài liệu trên thanh bên rồi bấm chuột phải, chọn **Gửi n tài liệu sang điện thoại…**. Một thẻ sẽ hỏi trước; sau đó tài liệu được gửi lần lượt từng cái ở chế độ nền.
- **Thêm điện thoại**: **Tệp → Xuất → Đọc trên điện thoại…** hiện một mã QR; quét mã bằng ứng dụng điện thoại. Nếu điện thoại không quét được, chọn **Không quét được? Dùng mã ghép nối** và gõ 8 chữ cái trên điện thoại. Mã QR tự ẩn sau khoảng một phút và chỉ dùng được một lần, trong 10 phút.
- **Mã hóa**: tài liệu được mã hóa trên máy tính và đi qua máy chủ chuyển tiếp của Typeleaf, nơi chỉ giữ bản mã và xóa nó ngay khi mọi điện thoại đã nhận, chậm nhất sau 15 ngày.
- **Trước lần gửi đầu tiên**: máy chủ chuyển tiếp do Typeleaf (một phiên bản của ứng dụng này phát hành trên Microsoft Store) vận hành và miễn phí trong giới hạn của nó, nhưng không bảo đảm luôn sẵn sàng hay ổn định; bạn cũng có thể gửi qua bộ lưu trữ WebDAV hoặc S3 của riêng mình (không bị giới hạn của máy chủ chuyển tiếp): trong **Đọc trên điện thoại…**, ở mục "Tài liệu được gửi tới đâu", bấm **Thay đổi…**. Lần đầu tiên, ứng dụng sẽ nói rõ điều này và chỉ kết nối khi bạn chọn **Bật**.
- **Nhiều phiên bản trên một máy tính** (Typedown và Typeleaf, hoặc bản cài đặt và bản Store): mỗi phiên bản có hộp thư và các ghép nối riêng, tách biệt với nhau; cùng một điện thoại có thể thêm từng phiên bản, và liệt kê chúng như những máy tính khác nhau.
- **Tắt tính năng**: tắt **Cài đặt → Xuất → Gửi sang điện thoại** sẽ ẩn mọi lối vào (các menu, menu của thẻ và của tệp, biểu tượng trên thanh trạng thái); khi đó không có gì được gửi tới máy chủ chuyển tiếp.
- **Gỡ một điện thoại**: chọn **Gỡ bỏ** bên cạnh điện thoại đó trong **Đọc trên điện thoại…**. Khi đó khóa sẽ thay đổi: điện thoại đã gỡ không đọc được bất cứ thứ gì gửi sau đó.

Cài ứng dụng điện thoại, cách gửi và nhận, giới hạn và khắc phục sự cố: [Hướng dẫn gửi sang điện thoại](user-guide.phone.vi.md).

---

## 8. Thư mục từ xa (WebDAV / S3)

Duyệt, mở và lưu các tệp Markdown trên NAS, Jianguoyun, Nextcloud hoặc kho lưu trữ tương thích S3 (R2, OSS, COS, MinIO và các dịch vụ khác) ngay trong thanh bên.

### 8.1 Thêm thư mục từ xa

1. Nhấp vào mũi tên bên cạnh tên thư mục ở đầu thanh bên và chọn **Thêm thư mục từ xa…**.
2. Chưa lưu kết nối nào? Khi đó hộp thoại chỉ có **Kết nối mới…**: nhập địa chỉ máy chủ, tên người dùng và mật khẩu, chọn **Kiểm tra kết nối**, rồi **Lưu**; bạn quay lại hộp thoại với kết nối đó đã được chọn.
3. Chọn kết nối (với S3 thì chọn cả bucket) và nhấp vào một thư mục để vào bên trong; **Thêm** dùng thư mục hiển thị phía trên danh sách. Kiểm tra tên mà thanh bên sẽ hiển thị, rồi chọn **Thêm**. Khi thêm, ứng dụng kiểm tra xem máy chủ có thể ngăn hai thiết bị ghi đè lên thay đổi của nhau hay không.
4. Thư mục mở ra trong thanh bên.

Khi có trở ngại, thông báo sẽ kèm nút để xử lý: **Sửa kết nối…** (sai mật khẩu, sai địa chỉ) hoặc **Thử lại** (máy chủ không phản hồi). Thư mục đọc được nhưng không ghi được vẫn có thể thêm: nút đổi thành **Thêm ở chế độ chỉ đọc**. Trong **Cài đặt → Lưu trữ đám mây**, mỗi kết nối cũng có **Thêm thư mục vào thanh bên…**.

Từ đó trở đi, thư mục nằm trong menu này cùng với các thư mục gần đây: một cú nhấp sẽ chuyển thanh bên sang thư mục đó; nhấp chuột phải vào nó để **Xóa khỏi danh sách** (các tệp trên máy chủ không bị động đến). **Cài đặt → Lưu trữ đám mây** cũng liệt kê các thư mục từ xa dưới mỗi kết nối.

### 8.2 Duyệt

- Thư mục được liệt kê khi bạn mở nó, mỗi lần một cấp; "Đang tải…" chỉ hiện khi việc đó mất hơn một giây, và đóng thư mục sẽ dừng việc liệt kê.
- Không có gì tự làm mới theo giờ: nút làm mới ở đầu thanh bên, hoặc F5, sẽ liệt kê lại các cấp đang mở; khi cửa sổ trở lại phía trước, các cấp chưa được liệt kê quá 2 phút sẽ được liệt kê lại.
- Một cấp có hơn 1.000 mục sẽ hiện 1.000 mục trước; **Hiện thêm …** ở cuối sẽ hiện phần còn lại.
- Khi không kết nối được máy chủ, danh sách cuối cùng vẫn được giữ và cho biết nó được tạo lúc nào; nhấp vào dòng đó để thử lại. Sau khi khởi động lại mà không có mạng, bạn vẫn thấy danh sách cuối cùng và có thể mở các tệp đã tải xuống.

### 8.3 Mở và lưu

- Nhấp hoặc nhấp đúp để mở, giống như với tệp cục bộ. Tệp được tải xuống thành một bản sao làm việc trên máy tính này; các hình ảnh mà tài liệu tham chiếu bằng đường dẫn tương đối cũng được tải theo.
- Khi lưu, tệp luôn được lưu vào máy tính này trước rồi được tải lên ở chế độ nền: **Ctrl+S** tải lên ngay; khi bật tự động lưu, việc tải lên diễn ra 3 giây sau khi bạn ngừng gõ, và nhiều nhất 30 giây một lần cho cùng một tài liệu. Bạn vẫn tiếp tục chỉnh sửa trong khi tải lên; không có gì phải chờ mạng.
- Một huy hiệu đám mây nhỏ trước tên tab đánh dấu tài liệu từ xa (nút thư mục của thanh bên cũng có); ↑ là đang chờ hoặc đang tải lên, ! là có việc cần bạn xử lý. Thanh trạng thái hiện "Đã lưu vào X · thời gian", "Đã lưu trên máy tính này, đang chờ tải lên (lý do)" và những thông báo tương tự; nhấp vào đó để thử lại.
- Khi không kết nối được máy chủ, văn bản vẫn ở trên máy tính này và sau đó sẽ tự được tải lên; khi thoát, ứng dụng chờ thêm tối đa 5 giây, phần còn lại sẽ được tải lên ở lần khởi động tiếp theo.
- Khi người khác (hoặc thiết bị khác) đã thay đổi tệp trên máy chủ, bạn sẽ được hỏi: **Giữ bản của tôi** hay **Tải lại**; phiên bản bạn không giữ sẽ vào thư mục Kept, và sau khi Tải lại, Ctrl+Z sẽ đưa thay đổi của bạn trở lại. Khi bạn không thay đổi gì, phiên bản mới hơn trên máy chủ sẽ tự được tải; nếu tắt **Tự động tải lại khi có thay đổi bên ngoài** trong Cài đặt, một thông báo sẽ cho biết có phiên bản mới và có nút **Tải lại**.
- **Tệp → Lưu vào thư mục từ xa…** lưu tài liệu hiện tại vào một thư mục từ xa (nếu chưa có thư mục nào, trước tiên sẽ đề nghị **Thêm thư mục từ xa…**).

### 8.4 Tệp và tìm kiếm

- Nhấp chuột phải vào thư mục từ xa để có Tệp mới, Thư mục mới, Đổi tên và Xóa (xóa trên máy chủ, không vào Thùng rác; bản sao trên máy tính này được giữ trong Kept trước). Tệp còn có **Tải xuống bản sao…** và **Sao chép địa chỉ từ xa** (không chứa mật khẩu).
- Kéo một tệp từ xa thả vào thư mục khác trong cùng vị trí sẽ di chuyển tệp đó; kéo tệp từ Explorer thả vào thư mục từ xa sẽ tải lên bản sao, và hỏi khi gặp tên đã có (Thay thế, Giữ cả hai hoặc Bỏ qua).
- Tìm kiếm trên thanh bên cũng hoạt động trong thư mục từ xa: tên tệp được tìm cả trong những thư mục chưa mở (tối đa 200 thư mục, và bạn có thể dừng); nội dung chỉ được tìm trong các tệp đã tải xuống, cho đến khi bạn chọn **Tìm kiếm nội dung toàn bộ thư mục từ xa…**, lệnh này tải phần còn lại xuống để tìm và, khi có nhiều tệp, cho bạn biết trước khoảng bao nhiêu.
- **Mở nhanh** (Ctrl+P) trong thư mục từ xa đưa ra các tệp từ những thư mục đã mở, không hỏi lại máy chủ.

---

## 9. Câu hỏi thường gặp

**Hình ảnh không hiện**

- Hình ảnh trên máy: kiểm tra đường dẫn có đúng so với thư mục của tài liệu không; khi tài liệu chưa được lưu, đường dẫn tương đối được tính theo "Thư mục gốc mặc định của ảnh"
- Hình ảnh trên web: kiểm tra địa chỉ có mở được trong trình duyệt không

**Tải ảnh lên thất bại**

- Trước tiên hãy thử **Thử tải lên** trên trang cấu hình và đọc thông báo lỗi
- Bảo đảm công tắc "Bật" của cấu hình đang bật và cấu hình được chọn trong **Cài đặt → Ảnh → Tải lên bằng**
- S3: kiểm tra Endpoint, Region, quyền của khóa và cài đặt đọc công khai của bucket; với kết nối đã lưu, dùng **Chỉnh sửa → Kiểm tra kết nối** trong **Cài đặt → Lưu trữ đám mây**
- WebDAV: khi báo không tìm thấy thư mục, hãy kiểm tra địa chỉ của kết nối có kết thúc bằng tên thư mục chia sẻ và `/` không (ví dụ `https://nas:5006/share/`); khi máy chủ tạm thời từ chối yêu cầu, hãy thử lại sau khoảng thời gian nó đưa ra
- Khi báo bộ lưu trữ đám mây mà lần tải lên này dùng không còn được lưu: kết nối đã bị xóa trong **Cài đặt → Lưu trữ đám mây**; hãy chọn kết nối khác trong cấu hình tải lên
- PowerShell: bảo đảm kết quả xuất ra cuối cùng của tập lệnh là địa chỉ; bạn có thể chạy thử `Upload-Image 'C:\某张图片.png'` bằng tay trong một cửa sổ PowerShell trước và xem kết quả

**Tài liệu dài mở chậm hoặc hiển thị sai**

- Tài liệu dài được vẽ dần: nó mở ra ở chỗ bạn rời đi, phần còn lại được vẽ ở chế độ nền. Nếu có gì hiển thị sai trong lúc mở, hãy tắt **Cài đặt → Trình soạn thảo → Vẽ tài liệu dài theo từng phần** để vẽ toàn bộ một lần
- **Dự đoán bố cục của tài liệu dài (thử nghiệm)** (cùng trang): thanh cuộn và việc nhảy từ dàn ý chính xác hơn trong tài liệu dài

**Báo cáo sự cố**

Dùng các mục phản hồi trong menu **Trợ giúp** (cũng có dưới nút **Gửi phản hồi** trong **Cài đặt → Giới thiệu**). Hãy kèm số phiên bản và các bước để tái hiện lỗi: số phiên bản nằm trên trang **Cài đặt → Giới thiệu**; bấm **Mở thư mục nhật ký** trên trang đó và đính kèm tệp `debug.log` trong thư mục. Nhật ký nằm trên máy tính của bạn và không bao giờ được tự động tải lên.
