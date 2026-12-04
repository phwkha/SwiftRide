# Đặc tả dữ liệu API và realtime cho frontend SwiftRide

Tài liệu tập trung vào **gửi gì, nhận gì, gửi/nhận vào lúc nào** theo mã backend hiện tại. JSON bên dưới là ví dụ minh họa, không phải dữ liệu live; ID, thời gian, giá và token phải lấy từ response thực tế.

Đã đối chiếu code và kiểm tra trực tiếp server ngày **16/11/2026**. Phạm vi kiểm tra, kết quả từng endpoint và các giới hạn còn lại nằm trong [báo cáo kiểm tra server](FE_API_VERIFICATION_2026-11-16.md).

**Cập nhật code ngày 17/11/2026:** Đã bổ sung JWT tại các microservice và phân quyền Hub, availability, thanh toán/refund, đọc ví. Các quy tắc mới bên dưới có hiệu lực khi triển khai bản sửa; chưa triển khai hoặc xác minh lại server sau sửa. Chi tiết triển khai nằm ở phần cập nhật 17/11 trong báo cáo.

**Cập nhật ngày 20/11/2026:** Server demo đã xác nhận tạo nguồn tiền HTTP 201. Phần event mới, reconnect và rate limit bên dưới mô tả code trong workspace. Xem kết quả kiểm tra và phạm vi triển khai trong [báo cáo](FE_API_VERIFICATION_2026-11-16.md#cập-nhật-ngày-20112026).

## 1. Quy ước chung

- Base URL server bàn giao FE: `https://kha-dev.impala-tritone.ts.net`. Dùng cùng phiên bản API trên Gateway, TripService, MatchingService và PaymentService khi tích hợp hợp đồng trong tài liệu này.
- Base URL khi tự chạy backend local: `http://localhost:5000`. Các route REST nghiệp vụ dưới đây đều đi qua Gateway.
- Base URL **không bao gồm `/api`**: ví dụ login là `https://kha-dev.impala-tritone.ts.net/api/auth/login`. FE không gọi trực tiếp các port microservice.
- Header **Auth** trong từng mục nghĩa là `Authorization: Bearer <accessToken>`. Login/refresh không cần header này.
- Request có JSON body gửi thêm `Content-Type: application/json`. Các API ghi rõ “không có body” không cần gửi `{}`.
- Không tự gửi `X-User-Id`, `X-User-Role`, `X-User-Email`: Gateway gắn chúng từ JWT.
- ID là chuỗi GUID. Tiền là number theo VND; tọa độ là number; thời gian là chuỗi ISO 8601.
- `Trip.status` trong REST là number; `newStatus` trong event realtime là string.
- Thông báo `message`, `traceId`, ID và timestamp có thể thay đổi. Dùng HTTP status và `errors[].code` để xử lý logic.
- Trong collection SwiftRide, mở thư mục **02. Gọi API thủ công** và dùng **Send** cho từng request. Chọn environment server hoặc local và điền `demo_password` theo cấu hình môi trường. [Collection SwiftRide](../postman/SwiftRide.postman_collection.json) · [Môi trường Server](../postman/SwiftRide.Server.postman_environment.json) · [Môi trường Local](../postman/SwiftRide.postman_environment.json)

### Kết nối từ trình duyệt

- Preflight CORS trên server đã trả đúng header cho `http://localhost:3000`, `http://localhost:5173`, `http://localhost:5174`, bao gồm `Authorization`, `Content-Type`, `X-Idempotency-Key`.
- Nếu FE chạy bằng origin khác (khác scheme/host/port), BE phải thêm origin đó vào `Cors:AllowedOrigins` của Gateway. HTTP 204 của OPTIONS chưa đủ: cần có `Access-Control-Allow-Origin` khớp origin FE. Postman/cURL không kiểm tra chính sách CORS của trình duyệt.
- Dùng HTTPS cho REST và URL HTTPS của SignalR; SignalR tự dùng WSS khi chọn transport WebSocket.

### Envelope REST

Mỗi response minh họa trong phần REST đều có đầy đủ envelope. `data` có thể là object, array hoặc null. `meta`, `errors`, `traceId` thường null khi không có giá trị. Realtime **không** bọc envelope này.

```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "example": "dữ liệu của từng API"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

Ví dụ lỗi HTTP 403:
```json
{
  "statusCode": 403,
  "message": "Bạn không có quyền truy cập chuyến đi này.",
  "data": null,
  "meta": null,
  "errors": [
    {
      "code": "FORBIDDEN_TRIP_ACCESS",
      "message": "Bạn không có quyền truy cập chuyến đi này.",
      "field": null
    }
  ],
  "traceId": null
}
```

Không phải mọi lỗi đều có envelope: lỗi JWT/Gateway có thể trả body rỗng; lỗi JSON binding có thể trả plain text. FE kiểm tra HTTP status trước và không gọi JSON.parse vô điều kiện.

### Ý nghĩa các trường dùng lại

| Trường | Kiểu | Ý nghĩa |
|---|---|---|
| accessToken | string | JWT gửi trong Authorization |
| refreshToken | string | Dùng đổi token; refresh thành công làm token refresh cũ mất hiệu lực |
| expiresIn | number | Số giây access token có hiệu lực, không phải timestamp |
| user.id | GUID string | ID user đang đăng nhập; role Driver dùng ID này cho route vị trí của mình |
| quoteId | GUID string | ID dùng để gắn báo giá vào chuyến Requested |
| tripId / Trip.id | GUID string | ID chuyến, dùng cho action và phòng realtime |
| transactionId | GUID string | ID giao dịch thanh toán; dùng cho hoàn tiền, khác tripId |
| paymentTokenId | GUID string | ID nguồn tiền đã liên kết, khác token/maskedToken |
| rowVersion | Base64 string | Concurrency token trả trong Trip; action hiện không yêu cầu FE gửi lại |
| excludedDriverIds | string hoặc null | Chuỗi chứa JSON array GUID, không phải array JSON trực tiếp |

## 2. Authentication — 3 API

### 01. Đăng nhập

**POST `/api/auth/login`**

Dùng chung endpoint cho Rider, Driver, Admin. Ví dụ dưới đăng nhập Rider.

**Header:** Không cần Auth + `Content-Type: application/json`.

**Path/query:** Không có path parameter hoặc query string.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| email | string, cần gửi | Email tài khoản |
| password | string, cần gửi | Mật khẩu tài khoản |
| role | string, tùy chọn | Rider / Driver / Admin; nếu gửi phải khớp tài khoản |

**Request body:**
```json
{
  "email": "rider@swiftride.vn",
  "password": "<mật khẩu demo được cấu hình trong .env>",
  "role": "Rider"
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Đăng nhập thành công",
  "data": {
    "accessToken": "<access_token>",
    "refreshToken": "<refresh_token>",
    "expiresIn": 900,
    "user": {
      "id": "11111111-1111-1111-1111-111111111111",
      "email": "rider@swiftride.vn",
      "role": "Rider",
      "fullName": "Nguyễn Văn Khách Hàng",
      "name": "Nguyễn Văn Khách Hàng"
    }
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 401 INVALID_CREDENTIALS; 403 FORBIDDEN nếu role không khớp; 429 khi vượt giới hạn.

**Sau khi nhận response:** Lưu accessToken, refreshToken và user. Với Driver, email mẫu là driver1@swiftride.vn và role Driver. expiresIn phụ thuộc cấu hình, 900 chỉ là ví dụ.

### 02. Làm mới token

**POST `/api/auth/refresh`**

Đổi refresh token còn hiệu lực lấy cặp token mới.

**Header:** Không cần Auth + `Content-Type: application/json`.

**Path/query:** Không có path parameter hoặc query string.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| refreshToken | string, cần gửi | Token lấy từ login hoặc refresh gần nhất |

**Request body:**
```json
{
  "refreshToken": "<refresh_token hiện tại>"
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Làm mới token thành công",
  "data": {
    "accessToken": "<access_token mới>",
    "refreshToken": "<refresh_token mới>",
    "expiresIn": 900,
    "user": {
      "id": "11111111-1111-1111-1111-111111111111",
      "email": "rider@swiftride.vn",
      "role": "Rider",
      "fullName": "Nguyễn Văn Khách Hàng",
      "name": "Nguyễn Văn Khách Hàng"
    }
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 401 UNAUTHORIZED nếu hết hạn, sai hoặc đã dùng.

**Sau khi nhận response:** Thay cả hai token trong state. Chỉ để một request refresh chạy tại cùng thời điểm; không dùng lại token refresh cũ.

### 03. Thông tin user hiện tại

**GET `/api/auth/me`**

Đọc danh tính gắn với JWT.

**Header:** Auth của user.

**Path/query:** Không có path parameter hoặc query string.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Lấy thông tin người dùng thành công",
  "data": {
    "id": "11111111-1111-1111-1111-111111111111",
    "email": "rider@swiftride.vn",
    "role": "Rider",
    "fullName": "Nguyễn Văn Khách Hàng",
    "name": "Nguyễn Văn Khách Hàng"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 401 nếu JWT không hợp lệ; 404 USER_NOT_FOUND nếu không còn user.

## 3. Matching và vị trí tài xế — 5 API

### 04. Lấy báo giá

**POST `/api/matching/quote`**

Ước tính cước; chưa tạo Trip và chưa giữ tài xế.

**Header:** Auth của Rider + `Content-Type: application/json`.

**Path/query:** Không có path parameter hoặc query string.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| pickupLatitude / pickupLongitude | number, cần gửi | Vĩ độ [-90,90], kinh độ [-180,180] của điểm đón |
| dropoffLatitude / dropoffLongitude | number, cần gửi | Tọa độ điểm trả |
| vehicleType | string, cần gửi | Bike / Car4 / Car7 |

**Request body:**
```json
{
  "pickupLatitude": 10.7755,
  "pickupLongitude": 106.699,
  "dropoffLatitude": 10.785,
  "dropoffLongitude": 106.71,
  "vehicleType": "Bike"
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Quote generated successfully",
  "data": {
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "pricingBreakdown": {
      "distanceCost": 20800,
      "timeCost": 6000,
      "surgeMultiplier": 1.3,
      "tollFee": 0,
      "discountRate": 1,
      "taxRate": 0.1
    },
    "totalFare": 38324,
    "expiresAt": "2026-11-09T16:10:00Z"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 400 VALIDATION_ERROR; 404 PRICING_NOT_FOUND nếu không có cấu hình giá.

**Sau khi nhận response:** Hiển thị totalFare, distanceKm và estimatedDurationMinutes. Gắn quoteId vào chuyến Requested bằng PUT /api/trips/{id}/quote. Báo giá có hạn 10 phút. Khi đổi tuyến hoặc loại xe, tạo chuyến Requested với dữ liệu mới và lấy báo giá tương ứng. Nếu báo giá hết hạn, lấy báo giá mới cho cùng chuyến.

### 05. Tìm tài xế quanh điểm đón

**POST `/api/matching/find-drivers`**

Chỉ đọc tài xế khả dụng; không đặt giữ xe.

**Header:** Auth của user + `Content-Type: application/json`.

**Path/query:** Không có path parameter hoặc query string.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| pickupLatitude / pickupLongitude | number, cần gửi | Tọa độ điểm đón |
| vehicleType | string hoặc null, tùy chọn | Lọc loại xe |
| radiusKm | number, mặc định 5 | Trong (0,100] |
| limit | integer, mặc định 5 | Trong [1,100] |

**Request body:**
```json
{
  "pickupLatitude": 10.7755,
  "pickupLongitude": 106.699,
  "vehicleType": "Bike",
  "radiusKm": 5,
  "limit": 5
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Nearby drivers fetched successfully",
  "data": [
    {
      "driverId": "22222222-2222-2222-2222-222222222222",
      "latitude": 10.7755,
      "longitude": 106.699,
      "distanceKm": 0,
      "rating": 5,
      "vehicleType": "Bike"
    }
  ],
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 400 VALIDATION_ERROR.

**Sau khi nhận response:** data là array; không có xe thì data = [], không phải lỗi 404. Số lượng/vị trí xe trong ví dụ chỉ minh họa.

### 06. Đọc vị trí tài xế

**GET `/api/drivers/{id}/location`**

API trả tọa độ đang lưu trong MongoDB. Tài khoản demo có vị trí mẫu khi seed. Bản đồ của tài xế có thể hiển thị vị trí thiết bị trước khi gửi GPS lên backend. Đối chiếu `latitude` và `longitude` từ API với tọa độ trên bản đồ để kiểm tra đồng bộ.

Path id là GUID tài xế.

**Header:** Auth của user.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Driver location fetched successfully",
  "data": {
    "driverId": "22222222-2222-2222-2222-222222222222",
    "latitude": 10.7755,
    "longitude": 106.699,
    "bearing": 90,
    "speed": 20,
    "lastLocationUpdatedAt": "2026-11-09T16:00:00Z"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 400 INVALID_DRIVER_ID; 404 DRIVER_NOT_FOUND.

**Sau khi nhận response:** bearing/speed có thể null. lastLocationUpdatedAt khác tên updatedAt trong event realtime.

### 07. Cập nhật GPS của chính tài xế

**PUT `/api/drivers/{id}/location`**

Ứng dụng tài xế lấy vị trí từ thiết bị và gửi tọa độ cho backend. Trên web, chạy frontend trong secure context và cấp quyền vị trí. Tài xế có thể gửi GPS khi đứng chờ cuốc bằng cách bỏ `activeTripId` hoặc gửi `null`.

Backend kiểm tra role Driver và ID; Rider hoặc tài xế khác bị từ chối.

**Header:** Auth của Driver có user.id trùng path id + `Content-Type: application/json`.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| latitude / longitude | number, cần gửi | Tọa độ hợp lệ |
| bearing | number hoặc null, tùy chọn | Hướng [0,360) |
| speed | number hoặc null, tùy chọn | Tốc độ >= 0; hợp đồng hiện không khai báo đơn vị |
| activeTripId | GUID hoặc null, tùy chọn | Chuyến cần nhận broadcast vị trí |

**Request body:**
```json
{
  "latitude": 10.7755,
  "longitude": 106.699,
  "bearing": 90,
  "speed": 20,
  "activeTripId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Location updated",
  "data": {
    "status": "Success"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 400 INVALID_DRIVER_ID / VALIDATION_ERROR; 403 FORBIDDEN khi sai role/ID; 404 DRIVER_NOT_FOUND.

**Sau khi nhận response:** HTTP 200 là xác nhận cập nhật. Nếu activeTripId không null, backend phát DriverLocationUpdated vào phòng chuyến tương ứng. Không có activeTripId thì không có broadcast vào phòng chuyến.

### 08. Bật/tắt nhận chuyến

**PUT `/api/drivers/{id}/availability`**

Path id lấy từ tài khoản Driver đang đăng nhập.

**Header:** Auth của Driver có user.id trùng path id + `Content-Type: application/json`. Rider, Admin và tài xế khác không được sửa availability này.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| isAvailable | boolean, cần gửi | true: online nhận chuyến; false: ngừng nhận chuyến |

**Request body:**
```json
{
  "isAvailable": true
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Availability updated",
  "data": {
    "status": "Success"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 401 nếu thiếu/sai JWT; 403 FORBIDDEN khi sai role hoặc ID; 400 INVALID_DRIVER_ID; 404 DRIVER_NOT_FOUND; 409 DRIVER_RESERVED khi bật mà tài xế đang được giữ cho chuyến.

**Sau khi nhận response:** Kết nối và JoinDriverRoom trước khi bật online để nhận đề nghị.

## 4. Chuyến đi — 10 API

Các endpoint trong mục này trả `data` là cùng một **Trip object** đầy đủ. Mỗi ví dụ dưới hiển thị toàn bộ object để FE đối chiếu; chỉ dữ liệu và trạng thái thay đổi.

| Trường Trip | Kiểu | Ý nghĩa |
|---|---|---|
| id, riderId | GUID string | ID chuyến và chủ chuyến |
| driverId, quoteId | GUID string hoặc null | Tài xế được gán và báo giá liên quan |
| status | integer | Bảng trạng thái ở cuối tài liệu |
| pickup*/dropoff* | number/string | Tọa độ và địa chỉ hai điểm |
| distanceKm, estimatedDurationMinutes | number/integer | Khoảng cách, phút dự kiến |
| estimatedFare, actualFare | number / number hoặc null | Giá dự kiến và giá quyết toán |
| fareConfirmed | boolean | Rider đã xác nhận giá hay chưa |
| paymentMethod | string hoặc null | Phương thức Rider chọn khi chốt giá |
| vehicleType | string | Bike / Car4 / Car7 |
| driverRejectionCount | integer | Số lần tài xế từ chối |
| excludedDriverIds | string hoặc null | JSON array GUID được mã hóa thành chuỗi |
| createdAt | ISO string | Ngày tạo |
| updatedAt, acceptedAt, pickedUpAt, droppedOffAt, completedAt | ISO string hoặc null | Mốc vòng đời |
| cancellationReason | string hoặc null | Lý do hủy |
| rowVersion | Base64 string | Token version do server quản lý |

### 09. Tạo chuyến

**POST `/api/trips`**

Tạo Trip ở Requested; chưa bắt đầu ghép tài xế.

**Header:** Auth của Rider + `Content-Type: application/json`.

**Path/query:** Không có path parameter hoặc query string.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| quoteId | GUID hoặc null, tùy chọn | Client đã lấy báo giá có thể gắn ngay khi tạo chuyến |
| pickupLatitude / pickupLongitude / pickupAddress | number / number / string | Tọa độ hợp lệ và địa chỉ đón không rỗng |
| dropoffLatitude / dropoffLongitude / dropoffAddress | number / number / string | Tọa độ hợp lệ và địa chỉ trả không rỗng |
| distanceKm, estimatedDurationMinutes, estimatedFare | number, tùy chọn | Trường tương thích. Server lấy các số liệu từ báo giá đã xác minh |
| vehicleType | string, mặc định Bike | Bike / Car4 / Car7 |

**Request body:**
```json
{
  "pickupLatitude": 10.7755,
  "pickupLongitude": 106.699,
  "dropoffLatitude": 10.785,
  "dropoffLongitude": 106.71,
  "vehicleType": "Bike",
  "pickupAddress": "Điểm đón mẫu",
  "dropoffAddress": "Điểm trả mẫu"
}
```

**Response HTTP 201:**
```json
{
  "statusCode": 201,
  "message": "Created",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": null,
    "quoteId": null,
    "status": 0,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 0,
    "estimatedDurationMinutes": 0,
    "estimatedFare": 0,
    "actualFare": null,
    "fareConfirmed": false,
    "paymentMethod": null,
    "vehicleType": "Bike",
    "driverRejectionCount": 0,
    "excludedDriverIds": null,
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": null,
    "acceptedAt": null,
    "pickedUpAt": null,
    "droppedOffAt": null,
    "completedAt": null,
    "cancellationReason": null,
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Sau khi nhận response:** Lưu data.id làm tripId và tham gia phòng SignalR của chuyến. Lấy báo giá với cùng tọa độ và loại xe. Nếu yêu cầu tạo chuyến timeout, đọc active trip trước khi gửi lại.

#### Gắn báo giá vào chuyến Requested

**PUT `/api/trips/{id}/quote`** với token của Rider sở hữu chuyến.

```json
{"quoteId":"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb"}
```

HTTP 200 trả về Trip với quoteId, estimatedFare, distanceKm và estimatedDurationMinutes lấy từ Matching/Pricing. fareConfirmed vẫn là false.

| HTTP | Mã | Xử lý |
|---|---|---|
| 400 | QUOTE_REQUIRED, QUOTE_MISMATCH | Kiểm tra quoteId, tọa độ đón/trả và loại xe |
| 403 | FORBIDDEN_QUOTE_ACCESS, FORBIDDEN_TRIP_ACCESS | Dùng báo giá và chuyến của Rider đang đăng nhập |
| 404 | QUOTE_NOT_FOUND | Tạo báo giá mới nếu báo giá cũ đã được dọn |
| 409 | QUOTE_EXPIRED | Tạo báo giá mới và gắn lại |
| 409 | TRIP_INVALID_TRANSITION, TRIP_CONCURRENCY_CONFLICT | Tải lại chuyến |
| 503 | QUOTE_SERVICE_UNAVAILABLE | Thử lại khi dịch vụ báo giá hoạt động |

### 10. Chủ chuyến xác nhận giá

**POST `/api/trips/{id}/confirm-quote`**

Path id là tripId.

**Header:** Auth của chủ chuyến.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

Gửi `quoteId` của báo giá đang hiển thị và phương thức khách đã chọn. `paymentMethod` là bắt buộc. Với `Wallet`, bỏ `paymentTokenId`. Với `Momo`, `VNPay` hoặc `Stripe`, gửi `id` của nguồn tiền tương ứng trong `GET /api/payment-tokens`.

```json
{
  "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
  "paymentMethod": "Momo",
  "paymentTokenId": "e7b0a708-3bb8-4fc1-a589-cf7320b7a8a1"
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": null,
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "status": 0,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "estimatedFare": 38324,
    "actualFare": null,
    "fareConfirmed": true,
    "paymentMethod": "Momo",
    "vehicleType": "Bike",
    "driverRejectionCount": 0,
    "excludedDriverIds": null,
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": "2026-11-09T16:00:00Z",
    "acceptedAt": null,
    "pickedUpAt": null,
    "droppedOffAt": null,
    "completedAt": null,
    "cancellationReason": null,
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

Ngoài lỗi xác minh báo giá, xử lý `400 INVALID_PAYMENT_METHOD` hoặc `PAYMENT_TOKEN_REQUIRED` khi thiếu lựa chọn, `422 INVALID_PAYMENT_TOKEN` khi nguồn tiền không hợp lệ và `503 PAYMENT_SERVICE_UNAVAILABLE` khi chưa xác minh được nguồn tiền. `409 QUOTE_CHANGED` hoặc `PAYMENT_SELECTION_CHANGED` yêu cầu tải lại chuyến trước khi xác nhận.

Lần xác nhận đầu lưu giá và nguồn tiền trước khi bắt đầu tìm tài xế. Gửi lại cùng báo giá và lựa chọn thanh toán sẽ nhận trạng thái hiện tại của chuyến.

### 11. Lấy chuyến đang hoạt động

**GET `/api/trips/active`**

Server xác định user từ JWT; không truyền riderId bằng query.

**Header:** Auth của user.

**Path/query:** Không có path parameter hoặc query string.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": "22222222-2222-2222-2222-222222222222",
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "status": 1,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "estimatedFare": 38324,
    "actualFare": null,
    "fareConfirmed": true,
    "vehicleType": "Bike",
    "driverRejectionCount": 0,
    "excludedDriverIds": null,
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": "2026-11-09T16:00:00Z",
    "acceptedAt": "2026-11-09T16:00:00Z",
    "pickedUpAt": null,
    "droppedOffAt": null,
    "completedAt": null,
    "cancellationReason": null,
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

HTTP `404` kèm `errors[].code` là `TRIP_NOT_FOUND` nghĩa là tài khoản chưa có chuyến đang hoạt động. Frontend đặt `activeTrip` thành `null` và tiếp tục vào màn hình chính của vai trò đang đăng nhập.

Ứng dụng tài xế có thể tiếp tục lấy vị trí từ thiết bị và gửi `PUT /api/drivers/{id}/location` với `activeTripId: null` khi chưa có chuyến. Nếu phản hồi `404` thiếu mã `TRIP_NOT_FOUND`, kiểm tra response và cấu hình Gateway trước khi xử lý như trường hợp chưa có chuyến.

Khi nhận HTTP `200`, dùng đối tượng `data` để khôi phục màn hình chuyến đi sau đăng nhập hoặc tải lại trang.

Môi trường demo có sẵn chuyến seed `f47ac10b-58cc-4372-a567-0e02b2c3d479` ở Requested, `fareConfirmed:false`; do đó Rider có thể nhận HTTP 200 ngay lần đầu gọi active dù chưa thao tác đặt xe. Khôi phục theo dữ liệu response, không mặc định mọi tài khoản mới đều nhận 404. Dữ liệu như `distanceKm` có thể được làm tròn khi lưu; GET snapshot là dữ liệu hiện tại để đồng bộ UI.

### 12. Đọc chi tiết chuyến

**GET `/api/trips/{id}`**

Path id là tripId.

**Header:** Auth của chủ chuyến hoặc tài xế được gán.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": "22222222-2222-2222-2222-222222222222",
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "status": 1,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "estimatedFare": 38324,
    "actualFare": null,
    "fareConfirmed": true,
    "vehicleType": "Bike",
    "driverRejectionCount": 0,
    "excludedDriverIds": null,
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": "2026-11-09T16:00:00Z",
    "acceptedAt": "2026-11-09T16:00:00Z",
    "pickedUpAt": null,
    "droppedOffAt": null,
    "completedAt": null,
    "cancellationReason": null,
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 403 FORBIDDEN_TRIP_ACCESS; 404 TRIP_NOT_FOUND.

**Sau khi nhận response:** Dùng polling hoặc đồng bộ lại sau realtime; tài xế chưa được gán không đọc được Trip chỉ vì biết tripId.

### 13. Tài xế nhận chuyến

**PUT `/api/trips/{id}/accept`**

Path id là tripId trong ReceiveTripOffer.

**Header:** Auth của Driver trong luồng nhận đề nghị.

**Path/query:** Dùng tripId và gửi `?offerId=<GUID>` lấy từ ReceiveTripOffer. Client cũ có thể bỏ query. Backend luôn kiểm tra người nhận và hạn của offer đang mở.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": "22222222-2222-2222-2222-222222222222",
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "status": 1,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "estimatedFare": 38324,
    "actualFare": null,
    "fareConfirmed": true,
    "vehicleType": "Bike",
    "driverRejectionCount": 0,
    "excludedDriverIds": null,
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": "2026-11-09T16:00:00Z",
    "acceptedAt": "2026-11-09T16:00:00Z",
    "pickedUpAt": null,
    "droppedOffAt": null,
    "completedAt": null,
    "cancellationReason": null,
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 403 nếu thiếu role Driver hoặc FORBIDDEN_OFFER_ACCESS. 404 TRIP_NOT_FOUND. 409 OFFER_NOT_ACTIVE, OFFER_EXPIRED hoặc TRIP_CONCURRENCY_CONFLICT. Đóng popup và cập nhật giao diện nếu offer đã đóng.

**Sau khi nhận response:** driverId được lấy từ người gọi, status thành 1. Rider nhận TripStatusChanged với newStatus = DriverAccepted. FE không gửi driverId trong body.

### 14. Tài xế từ chối đề nghị

**PUT `/api/trips/{id}/reject`**

Nhánh thay thế cho accept; không gọi tiếp như bước bắt buộc sau accept.

**Header:** Auth của Driver trong luồng từ chối + `Content-Type: application/json`.

**Path/query:** Dùng tripId và gửi `?offerId=<GUID>` lấy từ ReceiveTripOffer. Client cũ có thể bỏ query. Backend luôn kiểm tra người nhận và hạn của offer đang mở.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| reason | string hoặc null, tùy chọn | Lý do từ chối |

**Request body:**
```json
{
  "reason": "Tài xế đang bận"
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": null,
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "status": 0,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "estimatedFare": 38324,
    "actualFare": null,
    "fareConfirmed": true,
    "vehicleType": "Bike",
    "driverRejectionCount": 1,
    "excludedDriverIds": "[\"22222222-2222-2222-2222-222222222222\"]",
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": "2026-11-09T16:00:00Z",
    "acceptedAt": null,
    "pickedUpAt": null,
    "droppedOffAt": null,
    "completedAt": null,
    "cancellationReason": null,
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 403 nếu thiếu role Driver hoặc FORBIDDEN_OFFER_ACCESS. 404 TRIP_NOT_FOUND. 409 OFFER_NOT_ACTIVE, OFFER_EXPIRED hoặc TRIP_CONCURRENCY_CONFLICT. Đóng popup và cập nhật giao diện nếu offer đã đóng.

**Sau khi nhận response:** Trong ví dụ lần từ chối đầu, status vẫn là 0 và driverRejectionCount tăng lên 1. Từ chối và hết hạn đều tính vào giới hạn 4 lượt ghép. Khi cạn lượt hoặc hết tài xế phù hợp, chuyến chuyển Failed (9).

### 15. Bắt đầu đến điểm đón

**PUT `/api/trips/{id}/start-route`**

Chỉ gọi sau accept.

**Header:** Auth của tài xế được gán.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": "22222222-2222-2222-2222-222222222222",
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "status": 2,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "estimatedFare": 38324,
    "actualFare": null,
    "fareConfirmed": true,
    "vehicleType": "Bike",
    "driverRejectionCount": 0,
    "excludedDriverIds": null,
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": "2026-11-09T16:00:00Z",
    "acceptedAt": "2026-11-09T16:00:00Z",
    "pickedUpAt": null,
    "droppedOffAt": null,
    "completedAt": null,
    "cancellationReason": null,
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 403 FORBIDDEN_TRIP_ACCESS; 404 TRIP_NOT_FOUND; 409 TRIP_INVALID_TRANSITION / TRIP_CONCURRENCY_CONFLICT.

**Sau khi nhận response:** REST trả status = 2. Client thực hiện action cập nhật UI từ response. Các client đang theo dõi nhận `TripStatusChanged` với `newStatus` là `EnRoute` sau khi lưu trạng thái.

### 16. Xác nhận đón khách

**PUT `/api/trips/{id}/pick-up`**

Chỉ gọi sau start-route.

**Header:** Auth của tài xế được gán.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": "22222222-2222-2222-2222-222222222222",
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "status": 3,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "estimatedFare": 38324,
    "actualFare": null,
    "fareConfirmed": true,
    "vehicleType": "Bike",
    "driverRejectionCount": 0,
    "excludedDriverIds": null,
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": "2026-11-09T16:00:00Z",
    "acceptedAt": "2026-11-09T16:00:00Z",
    "pickedUpAt": "2026-11-09T16:00:00Z",
    "droppedOffAt": null,
    "completedAt": null,
    "cancellationReason": null,
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 403 FORBIDDEN_TRIP_ACCESS; 404 TRIP_NOT_FOUND; 409 TRIP_INVALID_TRANSITION / TRIP_CONCURRENCY_CONFLICT.

REST trả `status: 3` và `pickedUpAt`. Sau khi lưu, backend phát `TripStatusChanged` với `newStatus: "PickedUp"` cho phòng chuyến.

### 17. Trả khách và yêu cầu thanh toán tự động

**PUT `/api/trips/{id}/drop-off`**

Chỉ gọi sau pick-up.

**Header:** Auth của tài xế được gán.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

Gửi request với body rỗng. Backend dùng phương thức và nguồn tiền đã lưu khi khách chốt giá.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": "22222222-2222-2222-2222-222222222222",
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "status": 4,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "estimatedFare": 38324,
    "actualFare": 38324,
    "fareConfirmed": true,
    "paymentMethod": "Momo",
    "vehicleType": "Bike",
    "driverRejectionCount": 0,
    "excludedDriverIds": null,
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": "2026-11-09T16:00:00Z",
    "acceptedAt": "2026-11-09T16:00:00Z",
    "pickedUpAt": "2026-11-09T16:00:00Z",
    "droppedOffAt": "2026-11-09T16:00:00Z",
    "completedAt": null,
    "cancellationReason": null,
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

Các mã lỗi gồm `403 FORBIDDEN_TRIP_ACCESS`, `404 TRIP_NOT_FOUND`, `409 TRIP_INVALID_TRANSITION`, `409 FARE_NOT_CONFIRMED`, `409 PAYMENT_SELECTION_REQUIRED` và `400 DRIVER_REQUIRED`.

Server trả `DroppedOff` (4) và yêu cầu quyết toán qua Kafka. Sau đó frontend nhận `PaymentCompleted` hoặc thấy `PaymentPending` khi đọc lại chuyến. Chỉ gọi `/api/payments/process` khi chuyến đã vào `PaymentPending`.

### 18. Hủy chuyến

**PUT `/api/trips/{id}/cancel`**

Nhánh hủy khi trạng thái còn cho phép; không chạy sau Completed.

**Header:** Auth của chủ chuyến hoặc tài xế được gán + `Content-Type: application/json`.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| reason | string hoặc null, tùy chọn | Lý do hủy |

**Request body:**
```json
{
  "reason": "Khách thay đổi kế hoạch"
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "riderId": "11111111-1111-1111-1111-111111111111",
    "driverId": null,
    "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "status": 8,
    "pickupLatitude": 10.7755,
    "pickupLongitude": 106.699,
    "dropoffLatitude": 10.785,
    "dropoffLongitude": 106.71,
    "pickupAddress": "Điểm đón mẫu",
    "dropoffAddress": "Điểm trả mẫu",
    "distanceKm": 2.08,
    "estimatedDurationMinutes": 6,
    "estimatedFare": 38324,
    "actualFare": null,
    "fareConfirmed": true,
    "vehicleType": "Bike",
    "driverRejectionCount": 0,
    "excludedDriverIds": null,
    "createdAt": "2026-11-09T16:00:00Z",
    "updatedAt": "2026-11-09T16:00:00Z",
    "acceptedAt": null,
    "pickedUpAt": null,
    "droppedOffAt": null,
    "completedAt": null,
    "cancellationReason": "Khách thay đổi kế hoạch",
    "rowVersion": "AAAAAAAAB9Q="
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 403 FORBIDDEN_TRIP_ACCESS; 404 TRIP_NOT_FOUND; 409 TRIP_INVALID_TRANSITION.

**Sau khi nhận response:** Ví dụ hủy trước khi có tài xế: driverId null. Nếu đã gán tài xế thì response vẫn giữ driverId. TripStatusChanged báo Cancelled; giải phóng xe và thông báo hủy offer chạy bất đồng bộ.

## 5. Gateway overview — 1 API

### 19. Tổng hợp chuyến và vị trí

**GET `/api/trips/{id}/overview`**

Path id là tripId. Gateway đọc Trip rồi ghép vị trí tài xế.

**Header:** Auth của người có quyền đọc Trip.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Aggregated trip overview fetched successfully",
  "data": {
    "trip": {
      "id": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
      "riderId": "11111111-1111-1111-1111-111111111111",
      "driverId": "22222222-2222-2222-2222-222222222222",
      "quoteId": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
      "status": 1,
      "pickupLatitude": 10.7755,
      "pickupLongitude": 106.699,
      "dropoffLatitude": 10.785,
      "dropoffLongitude": 106.71,
      "pickupAddress": "Điểm đón mẫu",
      "dropoffAddress": "Điểm trả mẫu",
      "distanceKm": 2.08,
      "estimatedDurationMinutes": 6,
      "estimatedFare": 38324,
      "actualFare": null,
      "fareConfirmed": true,
      "vehicleType": "Bike",
      "driverRejectionCount": 0,
      "excludedDriverIds": null,
      "createdAt": "2026-11-09T16:00:00Z",
      "updatedAt": "2026-11-09T16:00:00Z",
      "acceptedAt": "2026-11-09T16:00:00Z",
      "pickedUpAt": null,
      "droppedOffAt": null,
      "completedAt": null,
      "cancellationReason": null,
      "rowVersion": "AAAAAAAAB9Q="
    },
    "driverLocation": {
      "driverId": "22222222-2222-2222-2222-222222222222",
      "latitude": 10.7755,
      "longitude": 106.699,
      "bearing": 90,
      "speed": 20,
      "lastLocationUpdatedAt": "2026-11-09T16:00:00Z"
    }
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 401 nếu chưa đăng nhập; 403/404 từ TripService có thể được trả với body rỗng.

**Sau khi nhận response:** driverLocation có thể null khi chưa gán tài xế hoặc vị trí không sẵn sàng. data.trip là Trip object đầy đủ, không phải data trực tiếp của endpoint GET trip.

## 6. Thanh toán, nguồn tiền và ví — 5 API

### 20. Thanh toán thủ công

**POST `/api/payments/process`**

Dùng khi cần retry PaymentPending; không gọi ngay sau drop-off đang thanh toán tự động.

**Header:** Auth của Rider chủ chuyến + `Content-Type: application/json`. Driver và Admin không gọi API thanh toán lại thay Rider.

Server đọc lại Trip bằng JWT người gọi trước khi ghi sổ. Trip phải đang PaymentPending (5), có driverId và actualFare > 0. riderId, driverId và amount trong body phải khớp snapshot; không dùng estimatedFare khi actualFare đã có. Nếu không xác minh được Trip, server từ chối xử lý và không trừ tiền.

Header bổ sung:
```http
X-Idempotency-Key: manual_<tripId>_<id-thao-tac>
```

**Path/query:** Không có path parameter hoặc query string.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| tripId | GUID string | Chuyến cần thanh toán |
| riderId / driverId | GUID string | Lấy từ Trip, không tự thay chủ giao dịch |
| amount | number > 0 | Giá thanh toán, dùng actualFare |
| paymentMethod | string | Wallet / Momo / VNPay / Stripe |
| paymentTokenId | GUID hoặc null, tùy chọn | ID nguồn tiền, dùng khi thanh toán qua cổng ngoài |

**Request body:**
```json
{
  "tripId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
  "riderId": "11111111-1111-1111-1111-111111111111",
  "driverId": "22222222-2222-2222-2222-222222222222",
  "amount": 38324,
  "paymentMethod": "Wallet",
  "paymentTokenId": null
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Thanh toan thanh cong",
  "data": {
    "transactionId": "cccccccc-cccc-4ccc-8ccc-cccccccccccc",
    "tripId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    "status": "Success",
    "paymentMethod": "Wallet",
    "totalAmount": 38324,
    "riderDebitAmount": 38324,
    "driverCreditAmount": 30659.2,
    "platformFeeAmount": 7664.8,
    "description": "Thanh toan chuyen di qua Wallet",
    "createdAt": "2026-11-09T16:00:00Z"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 401 nếu thiếu/sai JWT; 403 FORBIDDEN khi sai role hoặc chủ chuyến; 404 NOT_FOUND nếu không có Trip; 400 PAYMENT_TRIP_MISMATCH khi rider/driver/amount không khớp; 400 VALIDATION_ERROR nếu thiếu key; 422 INSUFFICIENT_BALANCE / VALIDATION_ERROR; 409 PAYMENT_NOT_PENDING khi Trip chưa/sau giai đoạn thanh toán lại; 409 PAYMENT_DUPLICATE; 502 PAYMENT_GATEWAY_ERROR; 503 TRIP_SERVICE_UNAVAILABLE khi không xác minh được Trip.

**Sau khi nhận response:** Giữ nguyên key và payload khi retry lỗi tạm thời; không sinh key mới mỗi lần nhấn retry. Lưu transactionId. 409 không trả lại PaymentResponse thành công một cách bảo đảm: có thể giao dịch đang chạy/đã chạy. Các cổng ngoài hiện là giả lập.

### 21. Hoàn tiền giao dịch

**POST `/api/payments/{transactionId}/refund`**

Path dùng transactionId từ Payment response hoặc PaymentCompleted, không dùng tripId.

**Header:** Auth của Rider chủ chuyến gắn với giao dịch hoặc Admin + `Content-Type: application/json`. Driver và Rider khác bị từ chối. Với Rider, server xác minh quyền qua TripService trước khi hoàn tiền; không xác minh được thì không thay đổi số dư.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| reason | string | Lý do hoàn tiền |

**Request body:**
```json
{
  "reason": "Hoàn tiền theo yêu cầu"
}
```

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Hoan tien thanh cong",
  "data": {
    "transactionId": "cccccccc-cccc-4ccc-8ccc-cccccccccccc",
    "refundAmount": 38324,
    "status": "Refunded",
    "refundedAt": "2026-11-09T16:00:00Z"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 401 nếu thiếu/sai JWT; 403 FORBIDDEN khi không có quyền; 404 NOT_FOUND; 409 PAYMENT_DUPLICATE nếu không phải giao dịch có thể hoàn hoặc đã hoàn; 503 TRIP_SERVICE_UNAVAILABLE khi không xác minh được Trip cho Rider.

**Sau khi nhận response:** transactionId trong response là giao dịch gốc được hoàn, không phải ID bút toán hoàn mới. Đọc lại ví; không tự đổi Trip từ Completed về Requested.

### 22. Liên kết nguồn thanh toán

**POST `/api/payment-tokens`**

Server xác định user từ JWT.

**Header:** Auth của user sở hữu nguồn tiền + `Content-Type: application/json`.

**Path/query:** Không có path parameter hoặc query string.

**Dữ liệu gửi:**

| Trường | Kiểu / yêu cầu | Ý nghĩa |
|---|---|---|
| provider | string | Momo / VNPay / Stripe; Wallet không phải provider liên kết |
| token | string, dài 4–255 sau trim | Token do nhà cung cấp trả; không gửi PAN/CVV |
| isDefault | boolean hoặc null, tùy chọn | Nếu bỏ qua, nguồn đầu tiên có thể được đặt mặc định |

**Request body:**
```json
{
  "provider": "Momo",
  "token": "tok_momo_sample_1234",
  "isDefault": false
}
```

**Response HTTP 201:**
```json
{
  "statusCode": 201,
  "message": "Lien ket nguon tien thanh cong",
  "data": {
    "id": "dddddddd-dddd-4ddd-8ddd-dddddddddddd",
    "provider": "Momo",
    "maskedToken": "**** 1234",
    "isDefault": false,
    "createdAt": "2026-11-09T16:00:00Z"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 422 VALIDATION_ERROR; 401 nếu không có danh tính hợp lệ.

**Sau khi nhận response:** Response không trả raw token. Header Location là /api/payment-tokens/{id}, nhưng backend hiện không cung cấp GET detail tại route đó. Dùng GET danh sách để đọc lại.

### 23. Danh sách nguồn thanh toán

**GET `/api/payment-tokens`**

Không truyền userId bằng query; server lấy từ JWT.

**Header:** Auth của user.

**Path/query:** Không có path parameter hoặc query string.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": [
    {
      "id": "dddddddd-dddd-4ddd-8ddd-dddddddddddd",
      "provider": "Momo",
      "maskedToken": "**** 1234",
      "isDefault": false,
      "createdAt": "2026-11-09T16:00:00Z"
    }
  ],
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 401 nếu không có danh tính hợp lệ.

**Sau khi nhận response:** data là array, có thể []. id của mỗi item dùng làm paymentTokenId; maskedToken chỉ để hiển thị.

### 24. Đọc số dư ví

**GET `/api/accounts/{ownerId}`**

Path ownerId là user.id của ví cần hiển thị.

**Header:** Auth của user có user.id trùng ownerId hoặc Admin. User khác không được đọc ví này.

**Path/query:** Không có query string; thay các `{...}` trong route bằng GUID thực tế.

**Request body:**
Không có body.

**Response HTTP 200:**
```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "id": "eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee",
    "ownerId": "11111111-1111-1111-1111-111111111111",
    "ownerType": "Rider",
    "accountType": "WalletLiability",
    "currency": "VND",
    "balance": 500000,
    "updatedAt": "2026-11-09T16:00:00Z"
  },
  "meta": null,
  "errors": null,
  "traceId": null
}
```

**Lỗi cần xử lý:** 401 nếu thiếu/sai JWT; 403 FORBIDDEN khi không phải chủ ví hoặc Admin; 404 NOT_FOUND.

**Sau khi nhận response:** Ví Driver có ownerType Driver; accountType là chuỗi như WalletLiability/PlatformRevenue/EscrowHolding. Số dư ví là dữ liệu live, không mặc định luôn 500000. Refresh sau thanh toán/hoàn tiền.

## 7. Bảng trạng thái chuyến và thứ tự gọi REST

| REST status | Tên | Ý nghĩa |
|---|---|---|
| 0 | Requested | Chưa xác nhận giá hoặc đang ghép xe; xem fareConfirmed |
| 1 | DriverAccepted | Tài xế đã nhận |
| 2 | EnRoute | Tài xế đang đến điểm đón |
| 3 | PickedUp | Đã đón khách |
| 4 | DroppedOff | Đã trả khách, chờ quyết toán |
| 5 | PaymentPending | Cần xử lý thanh toán tiếp |
| 6 | Paid | Trung gian đã thanh toán |
| 7 | Completed | Hoàn tất |
| 8 | Cancelled | Đã hủy |
| 9 | Failed | Thất bại |

```text
Rider: login → create Requested → JoinTripRoom → quote → attach quote → confirm-quote
Driver: login → JoinDriverRoom → availability=true → nhận ReceiveTripOffer
Driver: accept → start-route → pick-up → drop-off
Backend: quyết toán tự động → PaymentCompleted và REST trip dần tới Completed
Nhánh thay thế: reject (tìm tài xế khác) hoặc cancel (khi còn được phép)
```

Không gọi accept rồi reject/cancel như các bước bắt buộc của cùng luồng. FE khóa nút khi request đang chạy; gặp 409 thì tải lại Trip. Không tự retry tạo chuyến khi kết quả mạng chưa rõ.

## 8. Realtime: kết nối và dữ liệu client gửi

### 8.1 Kết nối SignalR

- Hub URL server: `https://kha-dev.impala-tritone.ts.net/hubs/trips`; local: `http://localhost:5000/hubs/trips`.
- Dùng client SignalR với `accessTokenFactory` trả accessToken hiện tại. Client xử lý negotiate/transport; không gửi raw WebSocket JSON theo kiểu REST.
- Khi Trip chạy nhiều replica, client dùng `negotiate` cần gửi lại cookie `SwiftRide.TripHub` do Gateway cấp trong các request tiếp theo của kết nối.
- Đăng ký handler nhận event trước khi kết nối/join phòng.
- Các lời gọi hub dưới đây nhận **một chuỗi GUID**, không nhận object `{driverId:...}` hoặc `{tripId:...}`.
- Hub method không trả ApiResponse hay Trip. Promise invoke hoàn tất nghĩa là lời gọi hub đã xử lý; nếu lỗi thì promise reject.
- Hub bắt buộc JWT hợp lệ ở Gateway và TripService; negotiate thiếu/sai/hết hạn token trả 401. Driver chỉ join/leave phòng driverId của mình; JoinTripRoom chỉ cho Rider chủ chuyến hoặc Driver được gán. Admin không có quyền join phòng chuyến mặc định. ID phòng phải là GUID khác rỗng; server chuẩn hóa GUID trước khi đặt tên phòng.
- Hub invoke bị từ chối sẽ reject với lỗi như FORBIDDEN_DRIVER_ACCESS, FORBIDDEN_TRIP_ACCESS hoặc INVALID_ROOM_ID; không phải envelope REST. LeaveTripRoom chỉ xóa chính connection hiện tại, vẫn cho rời phòng khi assignment đã thay đổi. Kết nối đóng khi JWT hết hạn; client lấy token mới rồi reconnect và join lại phòng.

```ts
const apiBaseUrl = "https://kha-dev.impala-tritone.ts.net";
const hub = new signalR.HubConnectionBuilder()
  .withUrl(`${apiBaseUrl}/hubs/trips`, {
    accessTokenFactory: () => getFreshAccessToken(),
  })
  .withAutomaticReconnect()
  .build();
// signalR là client @microsoft/signalr đã import trong frontend.
// Nối getFreshAccessToken với auth store của ứng dụng theo phần reconnect.
// Đăng ký hub.on(...) và hub.onreconnected(...) trước start.
async function syncRooms() {
  // Hai hàm này là adapter của ứng dụng, dùng session và Trip snapshot hiện tại.
  const { driverId, tripId } = await getAuthorizedRooms();
  if (driverId) await hub.invoke("JoinDriverRoom", driverId);
  if (tripId) await hub.invoke("JoinTripRoom", tripId);
  if (tripId) await reloadTrip(tripId);
}

hub.onreconnected(() => syncRooms().catch(showRealtimeSyncError));
await hub.start();
await syncRooms();
```

### 8.2 Bốn lời gọi client → server

| Method | Arguments client truyền | Phòng thực tế | Dùng lúc nào |
|---|---|---|---|
| JoinDriverRoom | `[driverId]` (string) | `driver_<driverId chữ thường>` | Driver trước khi bật availability |
| LeaveDriverRoom | `[driverId]` (string) | Như trên | Driver ngừng theo dõi/đăng xuất |
| JoinTripRoom | `[tripId]` (string) | `trip_<tripId chữ thường>` | Rider sau tạo chuyến; Driver sau nhận chuyến |
| LeaveTripRoom | `[tripId]` (string) | Như trên | Rời chuyến/màn hình không theo dõi nữa |

Ví dụ dữ liệu gửi bằng client SignalR:
```ts
await hub.invoke("JoinDriverRoom", "22222222-2222-2222-2222-222222222222");
await hub.invoke("JoinTripRoom", "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
await hub.invoke("LeaveTripRoom", "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
await hub.invoke("LeaveDriverRoom", "22222222-2222-2222-2222-222222222222");
```

Ví dụ **invocation frame** bên dưới chỉ để hiểu cấu trúc dữ liệu trên đường truyền; SDK tự tạo invocationId và ký tự phân cách, FE không cần tự ghép:

```json
{
  "type": 1,
  "invocationId": "1",
  "target": "JoinTripRoom",
  "arguments": [
    "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"
  ]
}
```

Ví dụ server hoàn tất lời gọi không có kết quả:
```json
{
  "type": 3,
  "invocationId": "1"
}
```

## 9. Realtime: dữ liệu server gửi về

Server gửi một **payload object trực tiếp** vào callback `hub.on`. Không có `statusCode`, `data`, `errors` bọc ngoài. Tên event phân biệt đúng theo các mục bên dưới.

### 9.1 ReceiveTripOffer

**Người nhận:** Driver đã JoinDriverRoom(driverId).

**Khi nào gửi:** TripService lưu đề nghị sau khi Matching giữ được tài xế.

**Payload callback nhận được:**
```json
{
  "tripId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
  "offerId": "cccccccc-cccc-4ccc-8ccc-cccccccccccc",
  "driverId": "22222222-2222-2222-2222-222222222222",
  "pickupAddress": "Điểm đón mẫu",
  "pickupLatitude": 10.7755,
  "pickupLongitude": 106.699,
  "dropoffAddress": "Điểm trả mẫu",
  "dropoffLatitude": 10.785,
  "dropoffLongitude": 106.71,
  "estimatedFare": 38324,
  "distanceKm": 2.08,
  "durationMinutes": 6,
  "countdownSeconds": 15,
  "expiresAt": "2026-11-09T16:00:15Z"
}
```

| Field | Kiểu / ý nghĩa |
|---|---|
| tripId / driverId / offerId | GUID string; chuyến được đề nghị và tài xế nhận đề nghị |
| pickup*/dropoff* | Địa chỉ string và tọa độ number |
| estimatedFare / distanceKm | number; giá và km dự kiến |
| durationMinutes | integer; khác tên estimatedDurationMinutes trong Quote/Trip |
| countdownSeconds | integer; khoảng thời gian nhận đề nghị |
| expiresAt | ISO string; thời điểm hết hiệu lực đề nghị |

**FE xử lý:** Hiển thị mỗi offerId một lần và tính đếm ngược theo expiresAt. Gửi cùng offerId khi gọi accept hoặc reject.

### 9.2 TripOfferExpired

**Người nhận:** Driver trong phòng driverId.

**Khi nào gửi:** Backend phát khi offer hết hạn hoặc Rider hủy chuyến đang có offer. Matching thử tài xế khác sau hết hạn trong giới hạn 4 lượt.

**Payload callback nhận được:**
```json
{
  "tripId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
  "offerId": "cccccccc-cccc-4ccc-8ccc-cccccccccccc",
  "driverId": "22222222-2222-2222-2222-222222222222",
  "message": "Chuyến đi đã bị hủy"
}
```

| Field | Kiểu / ý nghĩa |
|---|---|
| tripId / driverId / offerId | GUID string; xác định popup cần đóng |
| message | string; thông báo từ backend |

**FE xử lý:** Đóng popup khớp offerId và dùng expiresAt để tự đóng khi đếm ngược kết thúc.

### 9.3 DriverLocationUpdated

**Người nhận:** User đã JoinTripRoom(activeTripId).

**Khi nào gửi:** Driver PUT location với activeTripId không null; cập nhật được phát qua Kafka.

**Payload callback nhận được:**
```json
{
  "driverId": "22222222-2222-2222-2222-222222222222",
  "latitude": 10.7755,
  "longitude": 106.699,
  "bearing": 90,
  "speed": 20,
  "updatedAt": "2026-11-09T16:00:00Z"
}
```

| Field | Kiểu / ý nghĩa |
|---|---|
| driverId | GUID string; tài xế vừa gửi vị trí |
| latitude / longitude | number; tọa độ mới |
| bearing / speed | number hoặc null; hướng/tốc độ |
| updatedAt | ISO string; không phải lastLocationUpdatedAt của REST |

**FE xử lý:** Di chuyển marker và lưu timestamp. Payload hiện không có tripId; frontend cần biết phòng/chuyến đang theo dõi và đối chiếu driverId. Không đăng ký cùng handler nhiều lần khi component render.

### 9.4 TripStatusChanged — tài xế nhận chuyến

**Người nhận:** User trong phòng tripId.

**Khi nào gửi:** Backend xử lý TripAcceptedEvent.

**Payload callback nhận được:**
```json
{
  "tripId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
  "newStatus": "DriverAccepted",
  "driverId": "22222222-2222-2222-2222-222222222222",
  "timestamp": "2026-11-09T16:00:00Z"
}
```

| Field | Kiểu / ý nghĩa |
|---|---|
| tripId | GUID string |
| newStatus | string DriverAccepted, khác REST status = 1 |
| driverId | GUID string; tài xế vừa nhận |
| timestamp | ISO string |

**FE xử lý:** Hiển thị đã có tài xế, đọc lại Trip/overview để đồng bộ. Event có thể tới trước khi các consumer khác hoàn tất.

### 9.5 TripStatusChanged — hủy chuyến

**Người nhận:** User trong phòng tripId.

**Khi nào gửi:** Backend xử lý TripCancelledEvent.

**Payload callback nhận được:**
```json
{
  "tripId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
  "newStatus": "Cancelled",
  "cancellationReason": "Khách thay đổi kế hoạch",
  "timestamp": "2026-11-09T16:00:00Z"
}
```

| Field | Kiểu / ý nghĩa |
|---|---|
| tripId | GUID string |
| newStatus | string Cancelled, REST = 8 |
| cancellationReason | string hoặc null; lý do hủy |
| timestamp | ISO string |

**FE xử lý:** Dừng theo dõi chuyến, cập nhật màn hình hủy và tải lại snapshot nếu cần. Biến thể này không có field driverId như biến thể DriverAccepted.

### 9.6 TripStatusChanged — không ghép được xe

**Người nhận:** User trong phòng tripId.

**Khi nào gửi:** Backend xử lý MatchingFailedEvent.

**Payload callback nhận được:**
```json
{
  "tripId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
  "newStatus": "Failed",
  "cancellationReason": "Không tìm thấy tài xế khả dụng quanh khu vực",
  "timestamp": "2026-11-09T16:00:00Z"
}
```

| Field | Kiểu / ý nghĩa |
|---|---|
| tripId | GUID string |
| newStatus | string Failed, REST = 9 |
| cancellationReason | string; field hiện dùng chung tên này cho lý do ghép thất bại |
| timestamp | ISO string |

**FE xử lý:** Thông báo tìm xe thất bại, đọc lại Trip. Đây là cùng tên event TripStatusChanged với hai mục trên, không phải tên event MatchingFailed cho frontend.

Với code ngày 20/11, server phát `Failed` sau khi đã ghi trạng thái Trip, kể cả khi vượt giới hạn từ chối. Payload có thể thêm `driverId` với giá trị `null`.

### 9.7 TripStatusChanged — di chuyển và thanh toán

| `newStatus` | Khi nào phát | Trạng thái REST liên quan |
|---|---|---|
| `EnRoute` | Lưu thành công action start-route | 2 |
| `PickedUp` | Lưu thành công action pick-up | 3 |
| `DroppedOff` | Lưu thành công action drop-off | 4 |
| `PaymentPending` | TripService lưu kết quả thanh toán cần thử lại | 5 |
| `Paid` | TripService lưu bước đã quyết toán | 6, có thể đọc thấy 7 ngay |
| `Completed` | TripService lưu chuyến hoàn tất | 7 |

Payload trực tiếp gồm `tripId`, `newStatus`, `driverId`, `timestamp` và `cancellationReason` (null ở các bước trên). `timestamp` là thời điểm chuyển trạng thái. `Paid` và `Completed` có thể được ghi trong cùng transaction với cùng timestamp. Khi nhận một trong hai sự kiện, FE đọc lại snapshot và áp dụng trạng thái hiện tại. Tiếp tục dùng `PaymentCompleted` để lấy transactionId.

### 9.8 PaymentCompleted

**Người nhận:** User trong phòng tripId.

**Khi nào gửi:** Backend nhận PaymentSettledEvent sau giao dịch thanh toán thành công.

**Payload callback nhận được:**
```json
{
  "tripId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
  "transactionId": "cccccccc-cccc-4ccc-8ccc-cccccccccccc",
  "totalAmount": 38324,
  "paymentMethod": "Wallet",
  "netEarnings": 30659.2,
  "status": "Success",
  "completedAt": "2026-11-09T16:00:00Z"
}
```

| Field | Kiểu / ý nghĩa |
|---|---|
| tripId / transactionId | GUID string; ID chuyến và giao dịch gốc |
| totalAmount | number; tổng tiền thanh toán |
| paymentMethod | string; phương thức |
| netEarnings | number; phần tài xế, tương ứng driverCreditAmount trong REST |
| status | string Success; đây là status thanh toán, không phải Trip.status |
| completedAt | ISO string; thời điểm consumer realtime tạo thông báo, không bảo đảm bằng Trip.completedAt |

**FE xử lý:** Lưu transactionId, hiển thị thanh toán thành công, tải lại ví và Trip. Có thể nhận event trước khi Trip chuyển Completed trong SQL; tiếp tục poll ngắn có giới hạn thay vì coi response Trip còn DroppedOff là thất bại.

### 9.9 Ví dụ đăng ký nhận payload

```ts
hub.on("ReceiveTripOffer", payload => {
  // payload.tripId, payload.offerId, payload.estimatedFare, payload.expiresAt
});
hub.on("DriverLocationUpdated", payload => {
  // payload.latitude, payload.longitude; KHÔNG phải payload.data.latitude
});
hub.on("TripStatusChanged", payload => {
  // payload.newStatus là string; tải REST snapshot để đồng bộ.
});
hub.on("PaymentCompleted", payload => {
  // payload.transactionId dùng cho hóa đơn/hoàn tiền.
});
hub.on("TripOfferExpired", payload => {
  // Đóng popup tương ứng payload.offerId.
});
```

## 10. Trình tự realtime từ đầu đến cuối

```mermaid
sequenceDiagram
    participant R as Rider FE
    participant API as Gateway / REST
    participant H as SignalR Hub
    participant B as Backend / Kafka
    participant D as Driver FE
    D->>H: Kết nối + JoinDriverRoom(driverId)
    D->>API: PUT availability {isAvailable:true}
    R->>API: POST trips (tọa độ, địa chỉ, loại xe)
    API-->>R: Trip Requested (id, status:0)
    R->>H: Kết nối + JoinTripRoom(tripId)
    R->>API: POST quote (tọa độ, loại xe)
    API-->>R: Quote (quoteId, totalFare, khoảng cách, phút)
    R->>API: PUT trips/{id}/quote (quoteId)
    R->>API: POST confirm-quote (quoteId, paymentMethod, paymentTokenId nếu cần)
    API-->>R: Trip status:0, fareConfirmed:true
    API->>B: Sự kiện ghép tài xế
    B->>H: TripOfferDispatchedEvent
    H-->>D: ReceiveTripOffer(payload)
    D->>API: PUT accept?offerId=...
    API-->>D: Trip status:1
    D->>H: JoinTripRoom(tripId)
    B->>H: TripAcceptedEvent
    H-->>R: TripStatusChanged(newStatus:DriverAccepted)
    D->>API: PUT location (tọa độ, activeTripId)
    B->>H: DriverLocationUpdatedEvent
    H-->>R: DriverLocationUpdated(payload)
    D->>API: PUT start-route rồi pick-up
    API-->>D: Trip status:2 rồi 3
    D->>API: PUT drop-off
    API-->>D: Trip status:4
    API->>B: Sự kiện quyết toán
    B->>H: PaymentSettledEvent
    H-->>R: PaymentCompleted(payload)
    H-->>D: PaymentCompleted(payload)
    R->>API: GET trip + GET ví (poll nếu cần)
    API-->>R: Trip dần tới status:7, số dư mới
```

### Reconnect, bỏ lỡ event và lỗi

- Dùng `accessTokenFactory` để đọc token mới từ auth store mỗi lần SDK cần token. `getFreshAccessToken()` nên gọi refresh khi sắp hết hạn, chẳng hạn còn dưới 30 giây. Dùng chung một promise refresh cho REST và SignalR để tránh đổi cùng refresh token hai lần. Cập nhật cả cặp token sau refresh. Nếu refresh trả 401, dừng kết nối và yêu cầu đăng nhập lại.
- Server đóng Hub khi JWT của kết nối hết hạn. SDK reconnect bằng token mới. Trong `onreconnected`, đọc lại chuyến đang theo dõi, gọi lại `JoinDriverRoom` nếu đang nhận chuyến và `JoinTripRoom` nếu vẫn có quyền, rồi GET lại Trip/overview để bù sự kiện bị lỡ. Nếu join hoặc GET lỗi, hiển thị trạng thái mất đồng bộ và dùng polling có giới hạn. Xử lý lần `start()` đầu thất bại riêng vì `withAutomaticReconnect()` chỉ xử lý sau lần kết nối đầu đã thành công.
- `TripStatusChanged` là tín hiệu để đọc lại snapshot. Event có thể đến trễ, lặp hoặc đảo thứ tự, nhất là `Paid` và `Completed`. Gộp các lần tải lại gần nhau để tránh dồn request. Offer bị lỡ khi mất kết nối không tự được gửi lại. Driver bỏ offer đã quá `expiresAt` và mở lại màn nhận chuyến sau khi reconnect.
- Khi chờ thanh toán hoặc mất realtime, có thể poll GET trip khoảng 2–3 giây với giới hạn thời gian; dừng khi Completed/Cancelled/Failed, rời màn hình hoặc logout. PaymentPending cần hiển thị nhánh xử lý riêng.
- Gateway xác thực trước rate limit. Hạn mức nghiệp vụ là 100 request/phút và auth là 10 request/phút. JWT hợp lệ dùng bucket theo user, request chưa xác thực dùng bucket theo địa chỉ kết nối. Khi đặt Gateway sau proxy, BE có thể khai báo địa chỉ proxy tin cậy bằng `ForwardedHeaders__TrustedProxies__0` để tính IP client. FE xử lý HTTP 429 bằng backoff. Endpoint overview và Hub hiện chưa gắn policy này.
- UI xử lý 401 bằng refresh một lần, 403 bằng dừng thao tác, 404 tùy ngữ cảnh, 409 bằng tải lại trạng thái. Không đổi idempotency key để vượt PAYMENT_DUPLICATE.

## 11. Endpoint tiện ích không thuộc luồng FE

`GET /` trả `{"service":"ApiGateway","status":"Running"}` để kiểm tra Gateway. Nó không dùng envelope nghiệp vụ.
