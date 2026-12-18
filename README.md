# PadBridge: chơi game bằng bàn phím và chuột, game tưởng bạn đang cầm tay cầm Xbox

> Repo này còn có **FocusKeeper**, tiện ích trình duyệt giữ một tab luôn Visible và Focused: xem
> [focuskeeper/README.md](focuskeeper/README.md).

PadBridge là một phần mềm nhỏ cho Windows. Nó tạo ra một **tay cầm Xbox 360 ảo** rồi chuyển phím bấm và chuột của bạn
thành tín hiệu tay cầm. Game (Roblox, các game hỗ trợ tay cầm…) sẽ thấy một tay cầm Xbox thật sự được cắm vào máy.

- W/A/S/D điều khiển **cần trái** (di chuyển).
- Di chuột điều khiển **cần phải** (xoay camera).
- Các phím khác thành nút A/B/X/Y, LB/RB, LT/RT, D-pad…
- Nhấn **F8** để bật/tắt nhanh, **F7** để giữ/nhả chuột, **giữ Alt trái** để tạm dùng chuột/bàn phím bình thường.
- Có cửa sổ xem trực tiếp tay cầm ảo đang nhận nút nào, và biểu tượng ở khay hệ thống.

> ⚠️ **Lưu ý về chống gian lận (anti-cheat):** nhiều game online có hệ thống chống gian lận. Hệ thống đó có thể chặn
> hoặc đánh dấu tay cầm ảo hay phần mềm bắt phím/chuột như PadBridge. Hãy tự cân nhắc khi dùng. Bạn tự chịu rủi ro.
> Đừng dùng PadBridge để vi phạm luật của game (ví dụ ăn gian trong chế độ xếp hạng).

---

## 1. Cần những gì

| Thứ cần có | Ghi chú |
|---|---|
| Windows 10 hoặc Windows 11, 64-bit | |
| Driver **ViGEmBus** | Driver miễn phí để tạo tay cầm ảo. Đây cũng là driver mà các phần mềm quen thuộc như DS4Windows dùng. |

Về ViGEmBus: tác giả (Nefarius) đã **ngừng phát triển** dự án từ cuối năm 2023, nên driver sẽ không có bản cập nhật mới.
Nhưng driver đã cài vẫn chạy bình thường, và file cài đặt vẫn còn trên GitHub. Bản mới nhất là **1.22.0**, file cài tên là
`ViGEmBus_1.22.0_x64_x86_arm64.exe`. Từ bản 1.17 trở đi, driver chỉ hỗ trợ Windows 10/11.

## 2. Cài đặt (làm 1 lần)

1. **Cài driver ViGEmBus**
   - Mở trang <https://github.com/nefarius/ViGEmBus/releases/latest>.
   - Ở mục **Assets**, tải file `ViGEmBus_1.22.0_x64_x86_arm64.exe`.
   - Chạy file đó và bấm *Next* tới khi xong. Nếu Windows hỏi quyền quản trị (UAC), chọn *Yes*.
2. **Tải PadBridge**
   - Vào tab **Releases** của repo này rồi tải `PadBridge-win-x64.zip`. Nếu chưa có Release, vào tab **Actions**,
     chọn lần build mới nhất có dấu ✔ và tải artifact **PadBridge-win-x64**.
   - Giải nén vào một thư mục bạn có quyền ghi, ví dụ `Desktop\PadBridge`. Đừng để trong `Program Files`.
3. **Chạy `PadBridge.exe`**
   - Lần đầu Windows có thể hiện màn hình xanh **"Windows protected your PC"** (SmartScreen), vì file chưa được ký số.
     Bấm **More info → Run anyway**.
   - Nếu cửa sổ PadBridge ghi **"✔ Tay cầm Xbox 360 ảo đã kết nối"** là xong.
     Nếu nó ghi **"Chưa cài driver ViGEmBus"**, hãy làm lại bước 1 rồi bấm **"Thử kết nối lại"**.

## 3. Cách dùng

1. Mở PadBridge, rồi mở game.
2. **Bấm vào cửa sổ game** để game được chọn.
3. Nhấn **F8** để bật giả lập. Khi bật bạn sẽ nghe một tiếng "ting", khi tắt sẽ nghe một âm khác.
   PadBridge sẽ **gắn vào cửa sổ đang được chọn** (cửa sổ game). Các cửa sổ khác (trình duyệt, Discord, màn hình
   Windows…) vẫn dùng chuột và bàn phím bình thường. Nếu bạn bật bằng nút trong cửa sổ PadBridge, nó sẽ gắn vào
   cửa sổ game đầu tiên mà bạn bấm vào sau đó.
4. Chơi game. Game sẽ thấy tay cầm Xbox.
5. Nhấn **F8** lần nữa để tắt và dùng bàn phím, chuột bình thường.

Bạn có thể đóng cửa sổ PadBridge. Nó vẫn chạy ở **khay hệ thống** (góc dưới bên phải, cạnh đồng hồ).
Chuột phải vào biểu tượng tay cầm để **Bật/Tắt**, **Hiện cửa sổ**, hoặc **Thoát**.
Biểu tượng màu xanh lá nghĩa là đang bật, màu xám nghĩa là đang tắt.

### Phím tắt

| Phím | Tác dụng |
|---|---|
| **F8** | Bật/tắt giả lập. Phím này dùng được ở mọi cửa sổ, và game không thấy phím này. |
| **F7** | Giữ chuột (chuột thành cần phải) hoặc nhả chuột (dùng chuột như bình thường). Giả lập vẫn bật. |
| **Alt trái** (giữ) | Trong lúc giữ, PadBridge tạm nhường: chuột di chuyển bình thường, các phím đi thẳng vào Windows (Alt+Tab, bấm menu…). Thả ra là chuột lại thành cần phải. Phím Windows cũng có tác dụng này. |

Bạn có thể đổi các phím này trong `config.json` (mục `toggleKey`, `mouseToggleKey` và `holdToPauseKey`).

### Chuột hoạt động thế nào

- Khi giả lập **đang hoạt động** và **giữ chuột đang bật** (F7), con trỏ chuột bị **giữ đứng yên**. Khi bạn di chuột,
  PadBridge biến chuyển động đó thành cần phải. Di càng nhanh thì cần gạt càng xa.
- **Chỉ trong lúc giữ chuột**, các nút chuột (trái/phải/giữa, con lăn) mới thành nút tay cầm (mặc định chuột trái = RT,
  chuột phải = LT). Lúc đó game không nhận được cú click hay chuyển động chuột.
- Muốn bấm nhanh một nút trên màn hình: **giữ Alt trái**, di chuột, bấm, rồi thả Alt.
- Nhấn **F7** để nhả chuột lâu hơn (bấm menu, chat). Bàn phím vẫn là tay cầm, còn chuột thì dùng bình thường.
- Chuột chỉ bị giữ **trong cửa sổ game**. Chuyển sang cửa sổ khác (Alt+Tab) hoặc bấm vào cửa sổ PadBridge là giả lập
  **tự tạm dừng** và trả lại chuột. Quay lại game là chạy tiếp.
- Muốn đổi sang game khác: vào game mới rồi nhấn **F8** hai lần (tắt rồi bật lại).

### Phím mặc định

| Bàn phím / chuột | Tay cầm Xbox |
|---|---|
| W / A / S / D | Cần trái: lên / trái / xuống / phải |
| Ctrl trái (giữ) | Đi chậm: cần trái chỉ gạt một nửa (`walkScale`) |
| Di chuột | Cần phải (xoay camera) |
| Space | A |
| C | B |
| E | X |
| R | Y |
| Q | LB |
| F | RB |
| Chuột phải | LT |
| Chuột trái | RT |
| Shift trái | LS (bấm cần trái, thường là chạy nhanh) |
| V hoặc chuột giữa | RS (bấm cần phải) |
| Tab | Back (View) |
| Enter | Start (Menu) |
| Mũi tên ↑ ↓ ← → | D-pad |
| 1 / 2 / 3 / 4 | D-pad trái / lên / phải / xuống |
| Lăn chuột lên / xuống | RB / LB (bấm nhanh một lần mỗi nấc) |

Các phím **không có trong bảng** vẫn đi thẳng vào game như bình thường, ví dụ Esc và `/` để chat. Alt+Tab luôn dùng được.

## 4. Tùy chỉnh: file `config.json`

`config.json` nằm cạnh `PadBridge.exe`. Nếu thư mục đó không ghi được thì file nằm ở `%APPDATA%\PadBridge\config.json`.
File được tạo tự động lần đầu chạy. Trong cửa sổ PadBridge, bấm **"Mở file cấu hình"** để sửa bằng Notepad.
Sửa xong thì lưu lại và bấm **"Tải lại cấu hình"**. Bạn không cần tắt PadBridge.

Độ nhạy chuột và bù vùng chết chỉnh được ngay bằng thanh trượt trong cửa sổ, và được lưu vào file này.

Ví dụ (chỉ hiện một phần mục `bindings`):

```jsonc
{
  "bindings": {
    "W": "LeftStickUp",
    "S": "LeftStickDown",
    "A": "LeftStickLeft",
    "D": "LeftStickRight",
    "Space": "A",
    "MouseLeft": "RT",
    "MouseRight": "LT",
    "LShift": "LS"
  },
  "toggleKey": "F8",
  "mouseToggleKey": "F7",
  "holdToPauseKey": "LAlt",
  "walkScale": 0.5,
  "blockMappedInput": true,
  "targetProcesses": [ "RobloxPlayerBeta.exe" ],
  "startEnabled": false,
  "tickRateHz": 250,
  "mouse": {
    "enabled": true,
    "sensitivity": 1.0,
    "fullSpeedCountsPerSecond": 2500,
    "antiDeadzone": 0.2,
    "curve": 1.0,
    "smoothingMs": 30,
    "invertY": false,
    "invertX": false
  }
}
```

| Mục | Ý nghĩa |
|---|---|
| `bindings` | Phím → nút tay cầm. Nhiều phím có thể cùng gán vào một nút. Xem danh sách tên ở dưới. |
| `toggleKey` | Phím bật/tắt giả lập (mặc định `F8`). |
| `mouseToggleKey` | Phím giữ/nhả chuột (mặc định `F7`). |
| `holdToPauseKey` | Phím giữ để tạm nhường bàn phím/chuột cho Windows (mặc định `LAlt`). Để `""` thì chỉ phím Windows có tác dụng này. |
| `walkScale` | Mức gạt cần trái khi giữ phím "Walk", từ 0.1 đến 1. Ví dụ 0.5 là gạt một nửa. |
| `blockMappedInput` | `true` (nên để): giấu các phím đã gán, nút chuột và chuyển động chuột khỏi game, để game **chỉ** thấy tay cầm. `false`: game nhận cả hai. |
| `targetProcesses` | Chỉ hoạt động khi đang chọn cửa sổ của các chương trình này. Ví dụ `[ "RobloxPlayerBeta.exe" ]` chỉ hoạt động trong Roblox. Để trống `[]` (mặc định) thì PadBridge tự gắn vào cửa sổ đang được chọn lúc bạn bật giả lập. |
| `startEnabled` | `true` thì tự bật giả lập ngay khi mở PadBridge. |
| `tickRateHz` | Số lần gửi tín hiệu tay cầm mỗi giây, từ 60 đến 1000 (mặc định 250). |
| `mouse.enabled` | `false` thì chuột không điều khiển cần phải. |
| `mouse.sensitivity` | Độ nhạy chuột. 1.0 là mặc định, số lớn hơn thì xoay nhanh hơn với cùng một cú di chuột. |
| `mouse.fullSpeedCountsPerSecond` | Tốc độ di chuột (pixel/giây) để cần gạt hết cỡ khi `sensitivity` = 1. |
| `mouse.antiDeadzone` | Bù vùng chết, từ 0 đến 0.9. Nhiều game bỏ qua những cú gạt cần rất nhẹ (vùng chết), nên chuột vừa nhích là cần gạt nhảy thẳng tới mức này. Nếu camera **không chịu xoay khi di chuột chậm**, hãy tăng lên. Nếu camera **tự trôi hoặc giật**, hãy giảm xuống. |
| `mouse.curve` | Đường cong phản hồi. 1 là tuyến tính. Lớn hơn 1 thì di chậm chính xác hơn, di nhanh xoay mạnh hơn. |
| `mouse.smoothingMs` | Làm mượt, tính bằng mili-giây (0 đến 200). Lớn hơn thì mượt hơn nhưng trễ hơn một chút. |
| `mouse.invertY` / `mouse.invertX` | Đảo trục dọc / ngang. |

**Tên nút tay cầm** dùng trong `bindings`: `A`, `B`, `X`, `Y`, `LB`, `RB`, `LT`, `RT`, `Back`, `Start`, `Guide`,
`LS`, `RS`, `DPadUp`, `DPadDown`, `DPadLeft`, `DPadRight`,
`LeftStickUp`, `LeftStickDown`, `LeftStickLeft`, `LeftStickRight`,
`RightStickUp`, `RightStickDown`, `RightStickLeft`, `RightStickRight`, `LeftStickWalk`.
Tên khác được chấp nhận: `L1`/`R1` = LB/RB, `L2`/`R2` = LT/RT, `L3`/`R3` = LS/RS, `Select`/`View` = Back,
`Menu` = Start, `Home`/`Xbox` = Guide, `Walk` = LeftStickWalk.

**Tên phím / chuột:** chữ `A`–`Z`, số `0`–`9`, `F1`–`F24`, `Space`, `Enter`, `Tab`, `Escape`, `Backspace`, `CapsLock`,
`LShift`, `RShift`, `LCtrl`, `RCtrl`, `LAlt`, `RAlt`, `Up`, `Down`, `Left`, `Right`, `Insert`, `Delete`, `Home`, `End`,
`PageUp`, `PageDown`, `Numpad0`–`Numpad9`, `NumpadAdd`, `NumpadSubtract`, `NumpadMultiply`, `NumpadDivide`, `NumpadDecimal`,
`Semicolon`, `Equals`, `Comma`, `Minus`, `Period`, `Slash`, `Grave`, `LBracket`, `Backslash`, `RBracket`, `Quote`,
`MouseLeft`, `MouseRight`, `MouseMiddle`, `MouseX1`, `MouseX2`, `WheelUp`, `WheelDown`.

Nếu file có chỗ sai (ví dụ gõ nhầm tên phím), PadBridge sẽ báo dòng nào sai và bỏ qua dòng đó.
Nếu file hỏng hẳn (sai cú pháp JSON), PadBridge sẽ hỏi bạn có muốn khôi phục cấu hình mặc định không.
File cũ được giữ lại với tên `config.json.bak`.

## 5. Mẹo cho Roblox

- Cửa sổ Roblox phải **đang được chọn**. Hãy bấm vào nó trước rồi mới nhấn F8.
- Muốn PadBridge chỉ hoạt động trong Roblox thì đặt `"targetProcesses": [ "RobloxPlayerBeta.exe" ]`.
  Tên chương trình đang được chọn hiện ở dòng **"Cửa sổ đang chọn"** trong PadBridge.
- Roblox (và nhiều game khác) **giới hạn tốc độ xoay camera tối đa khi dùng tay cầm**. Vì vậy một cú vẩy chuột rất nhanh
  cũng chỉ xoay nhanh bằng lúc gạt cần hết cỡ. Đây là giới hạn của game, không phải lỗi. Hãy chỉnh **Độ nhạy chuột**
  trong PadBridge, và độ nhạy camera trong phần cài đặt của Roblox, cho vừa tay.
- Khi nhận được tín hiệu tay cầm, Roblox tự đổi sang giao diện tay cầm. Nếu giao diện cứ nhảy qua lại giữa tay cầm và
  bàn phím, hãy kiểm tra `blockMappedInput` đang là `true`.
- Để chat hoặc bấm menu: giữ **Alt trái** để dùng chuột tạm thời, nhấn **F7** để nhả chuột, hoặc **F8** để tắt hẳn.

## 6. Gặp sự cố?

| Vấn đề | Cách xử lý |
|---|---|
| PadBridge báo **"Chưa cài driver ViGEmBus"** | Cài driver ở bước 2.1, rồi bấm **"Thử kết nối lại"**. Nếu vẫn không được, khởi động lại máy. |
| Windows hiện **"Windows protected your PC"** | File chưa được ký số. Bấm **More info → Run anyway**. |
| Game không phản ứng gì | Kiểm tra dòng trạng thái có ghi **"ĐANG HOẠT ĐỘNG"** không. Nếu game được chạy bằng quyền quản trị (Run as administrator), hãy chạy PadBridge bằng quyền quản trị luôn, vì Windows không cho chương trình thường đọc phím khi một cửa sổ quản trị đang được chọn. |
| Không di chuột được | Đây là lúc chuột đang làm cần phải trong game. Giữ **Alt trái** để dùng chuột tạm thời, nhấn **F7** để nhả chuột, hoặc **F8** để tắt. |
| Phím hoặc chuột bị "kẹt", không dùng được | Nhấn **F8** để tắt giả lập. Nếu vẫn kẹt thì nhấn **Ctrl+Alt+Del**: tổ hợp này luôn hoạt động, rồi chọn Task Manager và tắt PadBridge. |
| Camera xoay quá chậm hoặc quá nhanh | Chỉnh **Độ nhạy chuột** trong cửa sổ PadBridge. |
| Camera không xoay khi di chuột chậm | Tăng **Bù vùng chết** (ví dụ 0.25 đến 0.30). |
| Game thấy 2 tay cầm, hoặc nhận nhầm tay cầm | Rút tay cầm thật ra, hoặc chọn đúng tay cầm trong phần cài đặt của game. |
| PadBridge báo lỗi rồi đóng | Xem file `PadBridge-error.log` cạnh `config.json`. |
| Muốn kiểm tra máy có chạy được không | Mở PowerShell trong thư mục PadBridge, chạy `.\PadBridge.exe --selftest selftest.log`, đợi vài giây rồi mở `selftest.log`. File này cho biết hook bàn phím/chuột và tay cầm ảo có hoạt động không (dòng `RESULT: PASS`). |

## 7. Tự build từ mã nguồn

Cần [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone <địa chỉ repo này>
cd <thư mục repo>
dotnet test tests/PadBridge.Tests
dotnet publish src/PadBridge -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

File chạy được nằm ở `publish\PadBridge.exe` và không cần cài .NET. Mỗi lần push, GitHub Actions cũng tự build
(xem `.github/workflows/build.yml`). Nếu push một tag dạng `v1.0.0`, Actions sẽ tự tạo Release kèm file zip.

### Cấu trúc dự án

```
src/PadBridge.Core/   Phần lõi, không phụ thuộc Windows: tên phím, cấu hình, ánh xạ phím → tay cầm, chuột → cần phải
src/PadBridge/        Ứng dụng Windows: bắt phím/chuột (low-level hook), tay cầm ảo (ViGEm), giao diện, khay hệ thống
tests/PadBridge.Tests/ Kiểm thử tự động cho phần lõi (xUnit)
.github/workflows/    Build trên Windows bằng GitHub Actions
```

Thư viện dùng: [Nefarius.ViGEm.Client](https://www.nuget.org/packages/Nefarius.ViGEm.Client) (giao tiếp với driver ViGEmBus).
