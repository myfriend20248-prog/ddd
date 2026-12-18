# FocusKeeper: giữ một tab luôn ở trạng thái Visible và Focused

FocusKeeper là một tiện ích (extension) cho Chrome, Edge, Cốc Cốc, Brave và các trình duyệt nhân Chromium khác.
Khi bạn bật nó cho một trang web, trang đó **luôn thấy tab của nó đang hiển thị và đang được focus**:

| Trang web kiểm tra | Bình thường, khi bạn chuyển tab / đổi cửa sổ | Khi bật FocusKeeper |
|---|---|---|
| Tab Visibility (`document.visibilityState`) | `hidden` | **`visible`** |
| Tab Focus (`document.hasFocus()`) | `false` | **`true`** |
| Sự kiện `visibilitychange`, `blur`, `focus` của cửa sổ | được gửi cho trang | **bị chặn**, trang không biết bạn đã rời đi |

Điều này giữ đúng cả khi bạn chuyển sang tab khác, Alt+Tab sang ứng dụng khác, hay thu nhỏ cửa sổ trình duyệt.

<p align="center"><img src="docs/popup.png" alt="Cửa sổ FocusKeeper" width="320"></p>

---

## 1. Cài đặt (làm 1 lần)

1. Tải file **`FocusKeeper-extension.zip`** rồi giải nén vào một chỗ cố định, ví dụ `Documents\FocusKeeper`
   (trình duyệt đọc tiện ích từ thư mục này mỗi lần mở, nên đừng xoá nó). Thư mục đúng là thư mục **chứa trực tiếp file
   `manifest.json`**.
2. Mở trang quản lý tiện ích:
   - Chrome: gõ `chrome://extensions` vào thanh địa chỉ
   - Edge: `edge://extensions`
   - Cốc Cốc: `coccoc://extensions`
3. Bật **Chế độ dành cho nhà phát triển** (*Developer mode*), công tắc ở góc trên bên phải (Edge: ở cột bên trái).
4. Bấm **Tải tiện ích đã giải nén** (*Load unpacked*) và chọn thư mục chứa `manifest.json` ở bước 1.
5. Bấm biểu tượng mảnh ghép 🧩 trên thanh công cụ rồi bấm ghim 📌 cạnh FocusKeeper để biểu tượng luôn hiện ra.

> Chrome có thể hiện thông báo "tắt tiện ích ở chế độ nhà phát triển" khi khởi động. Cứ bấm đóng (đừng bấm *Tắt*).
> Đây là thông báo chung cho mọi tiện ích không cài từ cửa hàng.

## 2. Cách dùng

1. Mở trang web bạn muốn giữ focus.
2. Bấm biểu tượng **FocusKeeper** và bật công tắc **Trang hiện tại**.
   - Có hiệu lực ngay, không cần tải lại. Biểu tượng hiện chữ **ON** màu xanh trên những tab đang được giữ.
   - Nếu trang đã mở từ trước, FocusKeeper sẽ gợi ý **Tải lại trang** một lần để chặn được cả những sự kiện mà trang đã
     đăng ký từ trước khi bật.
3. Từ giờ, mỗi lần bạn mở trang đó (kể cả sau khi tắt máy mở lại), nó luôn được giữ Visible + Focused.

Các tuỳ chọn khác trong cửa sổ FocusKeeper:

- **Trang đang thấy**: hiện trực tiếp điều mà trang web đang thấy (Tab Visibility và Tab Focus). Màu xanh là đang được giữ.
- **Bật cho mọi trang web**: giữ focus cho tất cả các trang. Khi bật chế độ này, công tắc **Trang hiện tại** dùng để tắt riêng
  từng trang.
- **Danh sách trang**: các trang đang được giữ (hoặc đang bị tắt riêng). Bấm **×** để bỏ một trang.
- **Phím tắt `Alt+Shift+F`**: bật/tắt nhanh cho trang hiện tại. Đổi phím tại `chrome://extensions/shortcuts`.

Khi **tắt** cho một trang đang mở, trang đó vẫn được giữ cho tới khi bạn tải lại (FocusKeeper không tự tải lại để bạn
không mất nội dung đang gõ). Cửa sổ FocusKeeper sẽ nhắc và có nút **Tải lại trang**.

## 3. Kiểm tra nhanh

Mở trang kiểm tra Tab Visibility / Tab Focus của bạn, bật FocusKeeper cho trang đó, rồi chuyển sang tab khác hoặc
Alt+Tab sang ứng dụng khác. Khi quay lại, trang vẫn báo **Visible** và **Focused**, và không ghi nhận lần rời tab nào.

## 4. FocusKeeper làm gì, và không làm được gì

Khi trang tải, trước khi bất kỳ đoạn mã nào của trang chạy, FocusKeeper:

- cho `document.visibilityState` (và `webkitVisibilityState`) luôn trả về `"visible"`, `document.hidden` luôn là `false`;
- cho `document.hasFocus()` luôn trả về `true`;
- chặn các sự kiện thật của trình duyệt: `visibilitychange`, `blur`/`focus` của cửa sổ, `blur`/`focusout` của ô nhập liệu khi
  cả cửa sổ mất focus, và `freeze`/`resume`. Các thao tác focus bên trong trang (bấm từ ô này sang ô kia) vẫn chạy bình thường;
- làm việc này trong cả các khung (iframe) cùng trang, và giữ cho các hàm đã thay thế trông như hàm gốc của trình duyệt.

Giới hạn:

- FocusKeeper chỉ đổi **điều trang web nhìn thấy**, không đổi cách trình duyệt chạy tab nền. Trình duyệt vẫn có thể làm chậm
  bộ đếm giờ và tạm dừng hiệu ứng (`requestAnimationFrame`) ở tab không hiển thị.
- Chỉ chạy trên trang `http://` và `https://`. Trình duyệt không cho tiện ích chạy trên trang cài đặt (`chrome://…`) hay cửa hàng tiện ích.
- Ở chế độ chọn từng trang, khung (iframe) đến từ **tên miền khác** nằm trong trang không được giữ. Nếu trang bạn cần nhúng
  phần kiểm tra từ tên miền khác, hãy bật **Bật cho mọi trang web**.
- Nó không ảnh hưởng tới những gì phần mềm bên ngoài trình duyệt nhìn thấy.

> ⚠️ Hãy tôn trọng quy định của trang bạn dùng. Một số trang (ví dụ bài thi trực tuyến) cấm rời tab; dùng FocusKeeper để
> lách quy định đó là việc của bạn và bạn tự chịu trách nhiệm.

## 5. Cấu trúc mã nguồn

```
focuskeeper/
  extension/        tiện ích (đây là thư mục được nạp vào trình duyệt)
    manifest.json   khai báo Manifest V3
    inject.js       mã chạy trong trang: giả lập Visible + Focused và chặn sự kiện
    background.js   đăng ký inject.js cho đúng các trang đã chọn, badge ON, phím tắt
    lib.js          cài đặt dùng chung (trang đã chọn, chế độ mọi trang)
    popup.*         cửa sổ khi bấm biểu tượng
  tests/
    run-tests.mjs   kiểm thử đầu-cuối trong Chromium thật
```

Chạy kiểm thử (cần Node 22 trở lên và Chromium hoặc *Chrome for Testing*; Google Chrome bản thường không cho nạp tiện ích
bằng dòng lệnh):

```bash
CHROME_PATH=/đường/dẫn/tới/chrome node focuskeeper/tests/run-tests.mjs
```

Bài kiểm thử mở các tab thật, chuyển qua lại giữa chúng và kiểm tra: trang đã bật vẫn thấy Visible + Focused và không nhận
sự kiện nào; trang không bật thì thấy đúng trạng thái thật; iframe, phím focus trong trang, chế độ mọi trang, cửa sổ
FocusKeeper và việc giữ cài đặt sau khi khởi động lại trình duyệt.

GitHub Actions (workflow **FocusKeeper**) chạy bộ kiểm thử này và đóng gói thư mục `extension/` thành artifact
**FocusKeeper-extension** mỗi khi thư mục `focuskeeper/` thay đổi.
