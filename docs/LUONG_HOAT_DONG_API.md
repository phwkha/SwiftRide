# Luồng hoạt động của từng API SwiftRide

Tài liệu theo mã hiện tại trong `src/`. Mỗi mục đi từ HTTP hoặc SignalR đến hàm xử lý, dữ liệu lưu và tác vụ chạy sau response. Xem [giải thích từng file và hàm](GIAI_THICH_MA_NGUON_SRC.md) để tra cấu trúc lớp và chữ ký.

Khách chọn phương thức khi chốt giá. TripService lưu lựa chọn vào TripDB, rồi chuyển phương thức và ID nguồn tiền đã lưu sang PaymentService khi tài xế trả khách. Wallet dùng ví SwiftRide. MoMo, VNPay và Stripe dùng bộ xử lý giả lập. [Hướng dẫn tích hợp và payload](FE_INTEGRATION_GUIDE.md#10-chủ-chuyến-xác-nhận-giá)

## Mục lục

- [Đường đi qua Gateway](#đường-đi-qua-gateway)
- [Xác thực và tổng hợp](#xác-thực-và-tổng-hợp)
- [Báo giá và tài xế](#báo-giá-và-tài-xế)
- [Vòng đời chuyến](#vòng-đời-chuyến)
- [Thanh toán và tài khoản](#thanh-toán-và-tài-khoản)
- [SignalR và endpoint hạ tầng](#signalr-và-endpoint-hạ-tầng)
- [Sơ đồ tuần tự](#sơ-đồ-tuần-tự)

## Đường đi qua Gateway

1. `ApiGateway/Program.cs` áp forwarded headers khi có proxy được cấu hình, CORS, xác thực JWT, rate limiting, phân quyền rồi gọi `HeaderInjectionMiddleware.InvokeAsync`. Các policy giới hạn tần suất dùng `GetPartitionKey` để lấy GUID người dùng hoặc IP. Khi vượt giới hạn trả HTTP 429.
2. Auth và overview có handler ngay trong Gateway. Với các route chuyển tiếp, YARP đọc `ReverseProxy:Routes` và `Clusters`. Trip nhận `/api/trips`, Matching nhận `/api/matching` và `/api/drivers`, Payment nhận `/api/payments`, `/api/payment-tokens` và `/api/accounts`. Hub `/hubs/trips` dùng cluster riêng trỏ TripService.
3. Các service kiểm tra Bearer token qua `AuthenticationExtensions.AddSwiftRideAuthentication`. Handler dùng `AuthenticatedUserId` hoặc helper của service để lấy danh tính trước khi kiểm tra vai trò và quyền đối với tài nguyên.
4. Khi dùng outbox, service lưu thay đổi và bản ghi sự kiện vào database trước. Worker nền đọc outbox rồi phát Kafka. Consumer xử lý ở một lượt riêng, nên HTTP thành công có thể về trước thông báo realtime hoặc kết quả thanh toán.
5. Local Compose dùng `http://localhost:5000` làm điểm truy cập. Cấu hình kiểm thử nhiều instance chạy 2 replica cho mỗi service Trip, Matching và Payment. [Lệnh Docker Compose](../README.md#chạy-nhiều-replica-backend)

Xem [Gateway Program](../src/ApiGateway/Program.cs), [YARP routes](../src/ApiGateway/appsettings.json), [HeaderInjectionMiddleware](../src/ApiGateway/Middleware/HeaderInjectionMiddleware.cs), [JWT dùng chung](../src/Shared.Security/AuthenticationExtensions.cs).

### Đường dẫn tương thích ở Gateway

| Request | Route đích sau transform |
| --- | --- |
| `POST /trips/{id}/driver-accept` | `PUT /api/trips/{id}/accept` |
| `POST /trips/{id}/pickup` | `PUT /api/trips/{id}/pick-up` |
| `POST /trips/{id}/dropoff` | `PUT /api/trips/{id}/drop-off` |
| `POST /payments/{id}/refund` | `POST /api/payments/{id}/refund` |
| `POST /match` | `POST /api/matching/find-drivers` |
| `POST /quote` | `POST /api/matching/quote` |
| `POST /payments` | `POST /api/payments/process` |
| `/trips` và `/trips/{**remainder}` | `/api/trips` và `/api/trips/{**remainder}`, giữ phương thức HTTP |

## Xác thực và tổng hợp

### POST /api/auth/login

1. `AuthEndpoints.MapAuthEndpoints` nhận `LoginRequest` gồm email, mật khẩu và role tùy chọn. Handler cho phép gọi ẩn danh và áp policy `auth`.
2. `InMemoryIdentityStore.ValidateCredentials` tra email và gọi BCrypt để đối chiếu mật khẩu. Sai thông tin trả 401. Nếu request yêu cầu role khác role của tài khoản, handler trả 403.
3. `JwtTokenService.GenerateAccessToken` tạo access token đã ký. `InMemoryIdentityStore.StoreRefreshToken` lưu refresh token cùng user ID và hạn trong bộ nhớ. Handler trả 200 với cặp token, thời hạn access token và `UserDto`.

Xem [AuthEndpoints](../src/ApiGateway/Auth/AuthEndpoints.cs#L15), [InMemoryIdentityStore](../src/ApiGateway/Auth/InMemoryIdentityStore.cs), [JwtTokenService](../src/ApiGateway/Auth/JwtTokenService.cs).

### POST /api/auth/refresh

1. Handler nhận `RefreshRequest` và gọi `ValidateRefreshToken`. Token không hợp lệ hoặc hết hạn trả 401.
2. `GetById` tìm lại người dùng. Nếu còn tồn tại, handler gọi `RevokeRefreshToken`, `GenerateAccessToken` và `StoreRefreshToken` theo thứ tự, rồi trả 200 với cặp token mới.

Xem [AuthEndpoints](../src/ApiGateway/Auth/AuthEndpoints.cs#L42), [InMemoryIdentityStore](../src/ApiGateway/Auth/InMemoryIdentityStore.cs).

### GET /api/auth/me

1. JWT middleware xác thực token. Handler đọc claim định danh và parse GUID.
2. `InMemoryIdentityStore.GetById` tra hồ sơ. Kết quả là 200 với `UserDto`, 401 nếu không đọc được danh tính hoặc 404 nếu không còn tài khoản.

Xem [AuthEndpoints](../src/ApiGateway/Auth/AuthEndpoints.cs#L70).

### GET /api/trips/{tripId}/overview

1. `TripAggregationEndpoints.MapTripAggregationEndpoints` đăng ký route riêng ở Gateway. Handler lấy client `DownstreamAggregator` và chuyển tiếp Bearer token cùng header người dùng/tương quan.
2. Handler gọi `GET /api/trips/{tripId}` của TripService. API đó xác minh requester là khách hoặc tài xế của chuyến. Nếu downstream trả lỗi, overview trả cùng HTTP status.
3. Nếu dữ liệu chuyến có `driverId`, handler gọi `GET /api/drivers/{driverId}/location` của Matching. Lỗi gọi vị trí hoặc thiếu dữ liệu vị trí vẫn cho phép trả 200 với `driverLocation = null`. Thành công trả `trip` và `driverLocation` trong cùng một response.

Xem [TripAggregationEndpoints](../src/ApiGateway/Aggregation/TripAggregationEndpoints.cs), [TripEndpoints](../src/TripService/Api/TripEndpoints.cs), [MatchingEndpoints](../src/MatchingService/Api/MatchingEndpoints.cs#L60).

## Báo giá và tài xế

### POST /api/matching/quote

1. `MatchingEndpoints.MapMatchingEndpoints` yêu cầu role Rider. Handler đọc GUID khách và gọi `PricingAppService.CreateQuoteAsync` với tọa độ đón, trả và loại xe.
2. `ValidateCoordinates` và `ValidateVehicleType` kiểm tra đầu vào. `CachedPricingRepository.GetActivePricingConfigAsync` và `GetActiveSurgeZoneAsync` tìm biểu phí và vùng surge, dùng Redis hoặc truy vấn `PricingRepository` trong MongoDB.
3. `TripQuoteSnapshot.NormalizeCoordinate` chuẩn hóa GPS. `CalculateRoadDistanceKm` dùng Haversine nhân 1,3. Service lấy quãng đường để ước tính thời lượng, tối thiểu 5 phút.
4. `FareCalculator.Calculate` gọi chuỗi `PromoTaxPricingStrategy → SurgePricingStrategy → StandardPricingStrategy`. Giá gốc cộng tiền theo km và phút, sau đó nhân surge, cộng phụ phí, nhân khuyến mãi và thuế rồi làm tròn.
5. `SaveQuoteAsync` lưu snapshot vào MongoDB. Response 200 gồm quote ID, giá, quãng đường, thời lượng, chi tiết cước và hạn 10 phút. Input sai trả 400, thiếu biểu phí trả 404.

Xem [MatchingEndpoints](../src/MatchingService/Api/MatchingEndpoints.cs#L26), [PricingAppService](../src/MatchingService/Application/Services/PricingAppService.cs), [CachedPricingRepository](../src/MatchingService/Infrastructure/Repositories/CachedPricingRepository.cs), [chiến lược giá](../src/MatchingService/Domain/Pricing/).

### GET /internal/quotes/{id}

1. `TripQuoteClient.GetAsync` lấy Bearer token từ request hiện tại và gọi trực tiếp Matching. Route nội bộ không có mapping công khai tương ứng trong YARP.
2. Handler ở `MatchingEndpoints` yêu cầu Rider, đọc GUID caller rồi gọi `PricingAppService.GetQuoteAsync`. Service qua `CachedPricingRepository.GetQuoteAsync` đến `PricingRepository.GetQuoteAsync` nếu cần đọc MongoDB, sau đó tạo `TripQuoteSnapshot`.
3. Handler so chủ sở hữu và trả snapshot trực tiếp. Thiếu snapshot trả 404, khác chủ trả 403. Trip tiếp tục kiểm tra hạn và tuyến đường ở `ApplyVerifiedQuoteAsync`.

Xem [TripQuoteClient](../src/TripService/Application/Services/TripQuoteClient.cs), [MatchingEndpoints](../src/MatchingService/Api/MatchingEndpoints.cs#L11), [PricingAppService](../src/MatchingService/Application/Services/PricingAppService.cs).

### POST /api/matching/find-drivers

1. Handler nhận bộ lọc điểm đón, bán kính, giới hạn, loại xe và gọi `DriverMatchingAppService.FindNearbyDriversAsync`.
2. Service kiểm tra GPS, bán kính lớn hơn 0 và không quá 100 km, giới hạn 1–100 và loại xe nếu có. `DriverRepository.FindNearbyAvailableDriversAsync` lọc tài xế khả dụng bằng truy vấn `NearSphere` của MongoDB.
3. Service chiếu từng bản ghi thành `NearbyDriverDto` và tính khoảng cách Haversine. Trả 200 với danh sách, kể cả danh sách rỗng. Đầu vào sai trả 400. Việc giữ tài xế cho chuyến xảy ra ở consumer ghép riêng.

Xem [MatchingEndpoints](../src/MatchingService/Api/MatchingEndpoints.cs#L47), [DriverMatchingAppService](../src/MatchingService/Application/Services/DriverMatchingAppService.cs), [DriverRepository](../src/MatchingService/Infrastructure/Repositories/DriverRepository.cs).

### GET /api/drivers/{id}/location

1. Handler kiểm tra GUID tài xế rồi gọi `DriverMatchingAppService.GetDriverLocationAsync`.
2. `DriverRepository.GetByDriverIdAsync` tìm bản ghi MongoDB. Service chiếu GPS, hướng, tốc độ và thời gian cập nhật thành `DriverLocationDto`.
3. Trả 200 nếu có vị trí, 400 nếu ID sai hoặc 404 nếu tài xế chưa có vị trí hay không tồn tại.

API đọc tọa độ đang lưu. Tài khoản mẫu có tọa độ do MongoDB seeder nạp ban đầu. Màn hình tài xế có thể hiển thị vị trí thiết bị ngay khi frontend lấy được GPS. Để đối chiếu với backend, so sánh tọa độ trên bản đồ với `latitude` và `longitude` từ API này. [MongoDB seeder](../src/MatchingService/Infrastructure/Data/MongoDbSeeder.cs)

Xem [MatchingEndpoints](../src/MatchingService/Api/MatchingEndpoints.cs#L60), [DriverMatchingAppService](../src/MatchingService/Application/Services/DriverMatchingAppService.cs), [DriverRepository](../src/MatchingService/Infrastructure/Repositories/DriverRepository.cs).

### PUT /api/drivers/{id}/location

1. Handler kiểm tra GUID rồi gọi `DriverRequestAuthorization.RequireDriver` để xác nhận caller là tài xế sở hữu ID trên route.
2. `UpdateDriverLocationAsync` kiểm tra GPS, hướng trong khoảng 0 đến dưới 360 và tốc độ không âm. `DriverRepository.UpdateLocationAsync` cập nhật MongoDB với vị trí GeoJSON, hướng, tốc độ và mốc UTC.
3. Sau khi ghi thành công, nếu request có `ActiveTripId` thì service phát `DriverLocationUpdatedEvent` vào Kafka với khóa chuyến. `DriverLocationUpdatedConsumer.Consume` gửi `DriverLocationUpdated` vào room `trip_{id}`.
4. Handler trả 200 khi cập nhật thành công, 400 khi dữ liệu sai hoặc 404 khi không tìm thấy tài xế.

Frontend có thể gửi tọa độ ngay khi tài xế chưa có chuyến, với `activeTripId: null` hoặc bỏ trường đó. Trình duyệt cần được cấp quyền vị trí trên trang chạy trong secure context.

Xem [MatchingEndpoints](../src/MatchingService/Api/MatchingEndpoints.cs#L73), [DriverRequestAuthorization](../src/MatchingService/Api/DriverRequestAuthorization.cs), [DriverMatchingAppService](../src/MatchingService/Application/Services/DriverMatchingAppService.cs), [SignalR consumers](../src/TripService/Api/Hubs/SignalRRealtimeConsumers.cs).

### PUT /api/drivers/{id}/availability

1. Handler kiểm tra GUID và quyền tài xế rồi truyền `IsAvailable` vào `DriverMatchingAppService.UpdateAvailabilityAsync`.
2. `DriverRepository.UpdateAvailabilityAsync` cập nhật `IsAvailable` và `LastLocationUpdatedAt` trong MongoDB. Khi mở khả dụng, bộ lọc yêu cầu tài xế chưa bị giữ cho chuyến. Đối chiếu cặp tọa độ để kiểm tra GPS có đổi hay không, vì thao tác này cũng làm mới timestamp.
3. Nếu cập nhật thất bại khi mở khả dụng, service dùng `ExistsAsync` để phân biệt tài xế đang được giữ với ID không tồn tại. Handler trả 200, 409 `DRIVER_RESERVED` hoặc 404 tùy nhánh.

Xem [MatchingEndpoints](../src/MatchingService/Api/MatchingEndpoints.cs#L97), [DriverMatchingAppService](../src/MatchingService/Application/Services/DriverMatchingAppService.cs), [DriverRepository](../src/MatchingService/Infrastructure/Repositories/DriverRepository.cs).

## Vòng đời chuyến

Các handler ở `TripEndpoints.cs` dùng `ReadUserId` để lấy GUID từ principal, gọi `ITripAppService` và dùng `ToResult` để chuyển mã nghiệp vụ thành HTTP. Khi cần dữ liệu mới để quyết định trạng thái, `GetCurrentByIdAsync` đi qua cache decorator đến kho EF Core. Các đường ghi qua `CachedTripRepository` chuyển xuống `TripRepository`, sau đó xóa cache liên quan. Chuyển sai trạng thái hoặc xung đột cập nhật thường trả 409.

Xem [TripEndpoints](../src/TripService/Api/TripEndpoints.cs), [CachedTripRepository](../src/TripService/Infrastructure/Repositories/CachedTripRepository.cs), [TripRepository](../src/TripService/Infrastructure/Repositories/TripRepository.cs), [TripState](../src/TripService/Domain/States/TripState.cs).

### POST /api/trips

1. Route yêu cầu Rider. `TripEndpoints.CreateTripAsync → TripAppService.CreateTripAsync` trong file `.Quotes.cs`.
2. `Validate` kiểm tra địa chỉ, tọa độ và loại xe. Service tạo `Trip` ở `Requested`, chuẩn hóa dữ liệu. Nếu có `QuoteId`, `ApplyVerifiedQuoteAsync` đọc snapshot nội bộ và đối chiếu chủ sở hữu, hạn, tọa độ, loại xe trước khi lưu các trường giá.
3. `CreateHistory` tạo mốc ban đầu. `ITripWriter.AddAsync` lưu chuyến và lịch sử, sau đó `TripDto.FromEntity` tạo response 201. Chuyến bắt đầu ghép sau thao tác xác nhận giá.

Xem [handler](../src/TripService/Api/TripEndpoints.cs#L28), [TripAppService.Quotes](../src/TripService/Application/Services/TripAppService.Quotes.cs), [TripRepository](../src/TripService/Infrastructure/Repositories/TripRepository.cs).

### PUT /api/trips/{id}/quote

1. `TripEndpoints.AttachQuoteAsync` nhận `AttachQuoteRequest.QuoteId`. `TripAppService.AttachQuoteAsync` đọc chuyến hiện hành, yêu cầu caller là Rider sở hữu chuyến và chuyến còn `Requested`, chưa xác nhận giá.
2. `ApplyVerifiedQuoteAsync → TripQuoteClient.GetAsync → GET /internal/quotes/{id}`. Service kiểm tra snapshot và sao chép giá, khoảng cách, thời lượng và hạn lên chuyến.
3. `SaveTransitionAsync → UpdateWithOutboxesAsync` lưu thay đổi và lịch sử với danh sách outbox rỗng. Trả 200, hoặc lỗi tương ứng như báo giá hết hạn, dữ liệu không khớp hay cập nhật cạnh tranh.

Xem [TripEndpoints](../src/TripService/Api/TripEndpoints.cs), [TripAppService.Quotes](../src/TripService/Application/Services/TripAppService.Quotes.cs), [TripQuoteClient](../src/TripService/Application/Services/TripQuoteClient.cs).

### POST /api/trips/{id}/confirm-quote

1. `TripEndpoints.ConfirmQuoteAsync` nhận `ConfirmQuoteRequest` gồm `quoteId`, `paymentMethod` và `paymentTokenId` tùy phương thức. `TripAppService.ConfirmQuoteAsync` kiểm tra chủ chuyến và trả 409 `QUOTE_CHANGED` nếu `quoteId` đi kèm khác báo giá đang gắn.
2. Service chuẩn hóa `paymentMethod`. Wallet dùng giá trị `Wallet` với ID nguồn tiền trống. Với `Momo`, `VNPay` hoặc `Stripe`, client gửi ID nguồn tiền đã liên kết. `ApplyVerifiedQuoteAsync` xác minh lại báo giá. `TripPaymentSourceClient.ExistsAsync` chuyển JWT của khách đến `GET /api/payment-tokens` của PaymentService để xác minh ID và provider. Nguồn sai trả 422 `INVALID_PAYMENT_TOKEN`, dịch vụ xác minh gián đoạn trả 503 `PAYMENT_SERVICE_UNAVAILABLE`.
3. Service lưu `PaymentMethod`, `PaymentTokenId`, `FareConfirmedAt`, lịch sử và outbox `TripRequestedEvent` trong cùng lần commit. `StartMatchingAttempt` đặt deadline tìm tài xế 1 phút. Matching chạy sau commit.
4. Gửi lại cùng báo giá và lựa chọn thanh toán trả dữ liệu hiện tại. Nếu phương thức hoặc nguồn tiền đã chốt khác request, trả 409 `PAYMENT_SELECTION_CHANGED`, kể cả khi phát hiện qua kiểm tra cập nhật đồng thời.

**Từ chốt giá đến tài xế nhận lời mời**

1. `OutboxPublisherService.ProcessOutboxMessagesAsync → PublishMessageAsync` phát `TripRequestedEvent` lên Kafka. Matching nhận ở `TripRequestedConsumer.Consume → DriverMatchingAppService.MatchTripAsync`.
2. Matching đóng lượt cũ qua `CloseMatchingAttemptsAsync`, kiểm tra deadline và mốc đã đóng. `GetReservedDriverAsync` dùng lại giữ chỗ nếu có, nếu chưa có thì `ReserveNearestDriverAsync` tìm và giữ tài xế phù hợp trong MongoDB. Service phát `TripOfferProposedEvent` hoặc `MatchingFailedEvent`.
3. Trip nhận đề xuất ở `TripOfferProposedConsumer.Consume → RegisterOfferAsync`. Hàm đọc lại chuyến, kiểm tra lượt và deadline, loại đề xuất cũ hoặc tài xế đã bị loại. Nếu hợp lệ, lưu `OfferId`, `OfferedDriverId`, hạn 15 giây, lịch sử và `TripOfferDispatchedEvent`. Khi đang chờ phản hồi offer, `MatchingDeadline` của lượt được xóa.
4. `TripOfferDispatchedConsumer.Consume` đọc lại offer trước khi gửi `ReceiveTripOffer` vào room tài xế. Nếu nhận `MatchingFailedEvent` cho lượt hiện hành, `MatchingFailedConsumer → FailMatchingAsync` đánh dấu thất bại và ghi sự kiện đóng lượt.

Xem [TripAppService.Quotes](../src/TripService/Application/Services/TripAppService.Quotes.cs), [TripPaymentSourceClient](../src/TripService/Application/Services/TripPaymentSourceClient.cs), [Trip outbox](../src/TripService/Infrastructure/BackgroundServices/OutboxPublisherService.cs), [TripRequestedConsumer](../src/MatchingService/Application/Consumers/TripRequestedConsumer.cs), [Matching AppService](../src/MatchingService/Application/Services/DriverMatchingAppService.cs), [consumer đề xuất/thất bại](../src/TripService/Application/Consumers/MatchingFailedConsumer.cs), [TripAppService.Offers](../src/TripService/Application/Services/TripAppService.Offers.cs), [SignalR consumers](../src/TripService/Api/Hubs/SignalRRealtimeConsumers.cs).

### GET /api/trips/active

1. `TripEndpoints.GetActiveTripAsync → TripAppService.GetActiveTripAsync → ITripReader.GetActiveTripByUserAsync`.
2. Kho lọc các chuyến đang hoạt động mà caller là khách hoặc tài xế và lấy chuyến được tạo gần nhất. Service trả 200 kèm `TripDto` hoặc 404 với `errors[].code: "TRIP_NOT_FOUND"` khi chưa có chuyến hoạt động.
3. Khi đăng nhập và nhận 404 `TRIP_NOT_FOUND`, frontend có thể mở màn hình chính với `activeTrip` rỗng. Tài xế vẫn có thể lấy và gửi GPS.

Xem [TripEndpoints](../src/TripService/Api/TripEndpoints.cs), [TripAppService](../src/TripService/Application/Services/TripAppService.cs), [TripRepository](../src/TripService/Infrastructure/Repositories/TripRepository.cs).

### GET /api/trips/{id}

1. `TripEndpoints.GetTripByIdAsync → TripAppService.GetTripByIdAsync → GetCurrentByIdAsync`.
2. Thiếu chuyến trả 404. Nếu GUID caller khác cả `RiderId` lẫn `DriverId`, trả 403. Khi hợp lệ, `TripDto.FromEntity` tạo dữ liệu trả 200. Overview và Payment đều gọi API này.

Xem [TripEndpoints](../src/TripService/Api/TripEndpoints.cs), [TripAppService](../src/TripService/Application/Services/TripAppService.cs), [TripSnapshotClient](../src/PaymentService/Application/Services/TripSnapshotClient.cs).

### PUT /api/trips/{id}/accept

1. Route yêu cầu Driver. `TripEndpoints.AcceptTripAsync → TripAppService.AcceptTripAsync` trong `.Offers.cs`. `ValidateOffer` kiểm tra chuyến `Requested` đã chốt giá, offer hiện hành, ID offer nếu được truyền qua query `?offerId=...`, đúng tài xế và còn hạn.
2. `RequestedState.Accept` trả `DriverAcceptedState`. Service gắn `DriverId`, đặt `AcceptedAt`, gọi `ClearOffer` rồi lưu lịch sử và `TripAcceptedEvent` qua `SaveTransitionAsync`.
3. Tài xế tiếp tục được giữ cho chuyến đến khi có sự kiện hủy hoặc hoàn tất. `TripAcceptedSignalRConsumer` gửi `TripStatusChanged` vào room chuyến. Offer lệch hoặc hết hạn trả 409. Offer của người khác trả 403.

Xem [TripAppService.Offers](../src/TripService/Application/Services/TripAppService.Offers.cs), [RequestedState](../src/TripService/Domain/States/RequestedState.cs), [DriverAvailabilityConsumer](../src/MatchingService/Application/Consumers/DriverAvailabilityConsumer.cs), [SignalR consumers](../src/TripService/Api/Hubs/SignalRRealtimeConsumers.cs).

### PUT /api/trips/{id}/reject

1. Route yêu cầu Driver. `TripEndpoints.RejectTripAsync → TripAppService.RejectTripAsync` đọc `offerId` tùy chọn từ query và lý do tùy chọn từ body. Nó kiểm tra lý do tối đa 255 ký tự rồi gọi `ValidateOffer`.
2. Service tăng `DriverRejectionCount` rồi gọi `CloseOfferAsync`. Hàm thêm tài xế vào danh sách loại trừ, ghi `MatchingAttemptClosedEvent` và xóa offer. Nếu chưa đến lượt thứ 4, `StartMatchingAttempt` mở lượt mới và ghi `RetryMatchingCommand`. Hết lượt thì `MarkMatchingFailed` và ghi thay đổi trạng thái.
3. `RetryMatchingConsumer.Consume → MatchTripAsync` tiếp tục ghép với danh sách loại trừ. Tương tự, `MatchingDeadlineService.ProcessDueTripsAsync → ProcessMatchingDeadlineAsync` xử lý offer quá 15 giây và có thêm `TripOfferExpiredEvent`. Nếu hết thời gian tìm mà chưa có offer thì gọi `FailMatchingAsync`.

Xem [TripAppService.Offers](../src/TripService/Application/Services/TripAppService.Offers.cs), [MatchingDeadlineService](../src/TripService/Infrastructure/BackgroundServices/MatchingDeadlineService.cs), [RetryMatchingConsumer](../src/MatchingService/Application/Consumers/RetryMatchingConsumer.cs).

### PUT /api/trips/{id}/start-route

1. `TripEndpoints.StartRouteAsync → TripAppService.StartRouteAsync` đọc dữ liệu và kiểm tra caller là tài xế được gắn vào chuyến.
2. `ApplyTransitionAsync` gọi `TripState.FromStatus(...).StartRoute()`. `DriverAcceptedState.StartRoute` chuyển sang `EnRoute`.
3. `UpdateWithOutboxAsync` lưu chuyến, lịch sử và `TripStatusChangedEvent`. Khi worker phát Kafka, consumer SignalR gửi cập nhật đến room chuyến.

Xem [TripAppService](../src/TripService/Application/Services/TripAppService.cs), [DriverAcceptedState](../src/TripService/Domain/States/DriverAcceptedState.cs), [TripStatusOutbox](../src/TripService/Application/TripStatusOutbox.cs).

### PUT /api/trips/{id}/pick-up

1. `TripEndpoints.PickUpAsync → TripAppService.PickUpAsync` kiểm tra tài xế được phân công.
2. `ApplyTransitionAsync` gọi `EnRouteState.PickUp` để chuyển sang `PickedUp` và chạy callback đặt `PickedUpAt`. Service lưu lịch sử và `TripStatusChangedEvent`, trả 200 khi commit thành công.

Xem [TripAppService](../src/TripService/Application/Services/TripAppService.cs), [EnRouteState](../src/TripService/Domain/States/EnRouteState.cs), [TripStatusOutbox](../src/TripService/Application/TripStatusOutbox.cs).

### PUT /api/trips/{id}/drop-off

1. Tài xế được phân công gọi endpoint với body rỗng. `TripEndpoints.DropOffAsync → TripAppService.DropOffAsync` kiểm tra tài xế, trạng thái, giá và phương thức khách đã chốt trong TripDB. Chuyến thiếu lựa chọn trả 409 `PAYMENT_SELECTION_REQUIRED`.
2. `PickedUpState.DropOff` chuyển sang `DroppedOff`. Service ghi `DroppedOffAt`, lấy `EstimatedFare` làm `ActualFare`, tạo `TripStatusChangedEvent` và `TripDroppedOffEvent`. Sự kiện trả khách mang `PaymentMethod`, `PaymentTokenId` đã lưu và khóa `pay_trip_{tripId}`.
3. `SaveTransitionAsync` lưu trạng thái, lịch sử và cả hai outbox. HTTP 200 thể hiện bước trả khách đã lưu. Việc thu cước đi theo luồng Kafka bên dưới.

Xem [TripEndpoints](../src/TripService/Api/TripEndpoints.cs), [TripAppService](../src/TripService/Application/Services/TripAppService.cs), [PickedUpState](../src/TripService/Domain/States/PickedUpState.cs).

### PUT /api/trips/{id}/cancel

1. `TripEndpoints.CancelTripAsync → TripAppService.CancelTripAsync`. Service đọc chuyến và xác minh caller là Rider hoặc Driver của chuyến theo GUID.
2. `TripState.FromStatus(...).Cancel` cho phép từ `Requested`, `DriverAccepted` hoặc `EnRoute` theo các lớp state tương ứng. Service đặt lý do, gọi `ClearOffer` và lưu lịch sử cùng `TripCancelledEvent`. Nếu đang có offer ở `Requested`, thêm `TripOfferExpiredEvent`.
3. `DriverAvailabilityConsumer` nhận thông báo hủy để đóng lượt giữ tài xế. `TripCancelledSignalRConsumer` báo thay đổi cho room chuyến. Thông báo offer hết hiệu lực đi riêng tới room tài xế nếu có.

Xem [TripAppService](../src/TripService/Application/Services/TripAppService.cs), [state machine](../src/TripService/Domain/States/), [DriverAvailabilityConsumer](../src/MatchingService/Application/Consumers/DriverAvailabilityConsumer.cs), [SignalR consumers](../src/TripService/Api/Hubs/SignalRRealtimeConsumers.cs).

## Thanh toán và tài khoản

`PaymentEndpoints.MapPaymentEndpoints` đăng ký các route dưới `/api`, có xác thực. `PaymentExceptionHandler.TryHandleAsync` chuyển `PaymentException` thành mã HTTP và phong bì lỗi. Các thao tác ghi số dư đi qua `PaymentRepository.SaveLedgerChangesAsync`.

Xem [PaymentEndpoints](../src/PaymentService/Api/PaymentEndpoints.cs), [PaymentExceptionHandler](../src/PaymentService/Api/PaymentExceptionHandler.cs), [PaymentRepository](../src/PaymentService/Infrastructure/Repositories/PaymentRepository.cs).

### POST /api/payments/process

1. Handler đọc `X-Idempotency-Key` và gọi `PaymentRequestAuthorization.AuthorizeProcessAsync`. Caller phải là Rider sở hữu chuyến. `TripSnapshotClient.GetAsync` chuyển tiếp Bearer token tới `GET /api/trips/{id}` để kiểm tra dữ liệu gốc.
2. REST dùng để thanh toán lại khi chuyến đang `PaymentPending` và có tài xế, cước thực tế dương. Nếu chưa ở trạng thái này, trả 409 `PAYMENT_NOT_PENDING`. Nếu rider, driver hoặc amount trong body khác snapshot, trả 400 `PAYMENT_TRIP_MISMATCH`.
3. `PaymentAppService.ProcessPaymentAsync → ProcessPaymentCoreAsync` kiểm tra khóa, số tiền và phương thức. `RedisIdempotencyGuard.AcquireLockAsync` cố lấy khóa Redis có TTL 24 giờ. Nếu đã có khóa, trả lỗi trùng 409. Nhánh lỗi sau khi lấy thành công giải phóng khóa.
4. `ProcessAcquiredPaymentAsync` tra `GetIdempotencyRecordAsync` trong PostgreSQL. Nó đối chiếu `ComputeHash`, dùng lại response đã lưu khi có bản ghi thành công khớp và request đi được đến bước này. Đang xử lý hoặc hash xung đột với bản ghi thành công trả 409. Bản ghi thất bại có thể chuyển về `Processing` để làm lại.
5. `SettleAsync` kiểm tra chuyến chưa có giao dịch thu thành công, lấy các tài khoản cần thiết và chọn processor qua `PaymentMethodFactory.Create`. Với phương thức token, `ResolveTokenAsync` lấy token phù hợp. `ChargeAsync` chạy processor tương ứng. Processor bên ngoài hiện mô phỏng nhà cung cấp.
6. Service ghi nợ toàn bộ cước vào ví khách đối với Wallet hoặc tài khoản escrow của nền tảng đối với phương thức token. Hai dòng ghi có chia 80% cho tài xế, số tiền còn lại cho nền tảng. Service kiểm tra sổ kép bằng `LedgerValidator.EnsureBalanced` rồi tạo giao dịch, ledger, kết quả idempotency và `PaymentSettledEvent`. `SaveLedgerChangesAsync` nhóm các dòng theo account ID, áp chênh lệch có trừ nợ và kiểm tra đủ số dư ở nhánh trừ ví. Nó lưu dữ liệu trong giao dịch PostgreSQL. Handler trả 200 sau khi service trả `PaymentResponse`.
7. `PaymentOutboxPublisherService` phát `PaymentSettledEvent` lên Kafka. Trip xử lý hoàn tất chuyến theo cùng đường đi với thanh toán tự động bên dưới.

Xem [PaymentEndpoints](../src/PaymentService/Api/PaymentEndpoints.cs#L18), [phân quyền thanh toán](../src/PaymentService/Api/PaymentRequestAuthorization.cs), [TripSnapshotClient](../src/PaymentService/Application/Services/TripSnapshotClient.cs), [PaymentAppService](../src/PaymentService/Application/Services/PaymentAppService.cs), [RedisIdempotencyGuard](../src/PaymentService/Infrastructure/RedisIdempotencyGuard.cs), [PaymentMethodFactory](../src/PaymentService/Domain/Factories/PaymentMethodFactory.cs), [PaymentRepository](../src/PaymentService/Infrastructure/Repositories/PaymentRepository.cs).

### Thanh toán tự động sau drop-off

1. Trip phát `TripDroppedOffEvent` qua outbox. `TripDroppedOffConsumer.Consume` giữ khóa Redis riêng theo chuyến và chuyển phương thức, ID nguồn tiền và cước thực tế trong sự kiện vào `ProcessPaymentAsync` với khóa nghiệp vụ `pay_trip_{tripId}`.
2. `PaymentAppService` dùng `WalletPaymentProcessor` để quyết toán từ ví SwiftRide hoặc chọn `TokenizedGatewayProcessor` cho `Momo`, `VNPay`, `Stripe`. Với nguồn tiền liên kết, repository đối chiếu ID với đúng Rider và provider. Bộ xử lý cổng ngoài giả lập thu tiền, ghi nợ tài khoản `EscrowHolding` trong PayDB.
3. Consumer bỏ qua giao dịch trùng. Lỗi cổng tạm thời được thử lại. Hết lượt hoặc khi gặp lỗi nghiệp vụ như thiếu số dư hay nguồn tiền không còn hợp lệ, `MarkPaymentPendingAsync` ghi giao dịch chờ và `PaymentFailedEvent`. `PaymentFailedConsumer.Consume` dùng `RequestPayment` chuyển `DroppedOff` sang `PaymentPending` nếu phù hợp. Rider có thể chọn lại nguồn tiền khi gọi API thanh toán lại.
4. `PaymentSettledConsumer.Consume` dùng `ConfirmPayment` rồi `Complete`. `UpdateWithHistoriesAndOutboxesAsync` lưu hai mốc `Paid` và `Completed`, cùng các sự kiện trạng thái và `TripCompletedEvent`. SignalR phát `PaymentCompleted` kèm phương thức đã quyết toán. Matching nhận sự kiện hoàn tất để giải phóng giữ chỗ.

Xem [TripDroppedOffConsumer](../src/PaymentService/Application/Consumers/TripDroppedOffConsumer.cs), [Payment outbox](../src/PaymentService/Infrastructure/BackgroundServices/PaymentOutboxPublisherService.cs), [PaymentFailedConsumer](../src/TripService/Application/Consumers/PaymentFailedConsumer.cs), [PaymentSettledConsumer](../src/TripService/Application/Consumers/PaymentSettledConsumer.cs), [SignalR consumers](../src/TripService/Api/Hubs/SignalRRealtimeConsumers.cs), [DriverAvailabilityConsumer](../src/MatchingService/Application/Consumers/DriverAvailabilityConsumer.cs).

### POST /api/payments/{transactionId}/refund

1. Handler gọi `AuthorizeRefundAsync`. Admin được qua bước phân quyền. Với Rider, `GetTransactionWithEntriesAsync` tra giao dịch và `TripSnapshotClient.GetAsync` xác minh chủ chuyến.
2. `PaymentAppService.RefundAsync` đọc giao dịch gốc cùng ledger, yêu cầu loại `RidePayment` và trạng thái `Success`. Thiếu giao dịch trả 404, giao dịch đã hoàn hoặc không đúng điều kiện trả 409.
3. Hàm tạo transaction loại `Refund`, đảo Debit/Credit trên từng dòng để tạo bút toán mới. `LedgerValidator.EnsureBalanced` kiểm tra tổng. Nó đánh dấu giao dịch gốc `Refunded`, gọi `AddOutbox` cho `PaymentRefundedEvent` và lưu qua `SaveLedgerChangesAsync`.
4. Handler trả 200 với `RefundPaymentResponse`. Worker phát sự kiện hoàn tiền sau khi dữ liệu được lưu.

Xem [PaymentEndpoints](../src/PaymentService/Api/PaymentEndpoints.cs#L33), [phân quyền](../src/PaymentService/Api/PaymentRequestAuthorization.cs), [RefundAsync](../src/PaymentService/Application/Services/PaymentAppService.cs#L307), [Payment outbox](../src/PaymentService/Infrastructure/BackgroundServices/PaymentOutboxPublisherService.cs).

### POST /api/payment-tokens

1. `PaymentRequestAuthorization.RequireUser` lấy GUID chủ token từ JWT. Handler chuyển `CreatePaymentTokenRequest` vào `PaymentAppService.CreateTokenAsync`.
2. Hàm kiểm tra provider Momo, VNPay hoặc Stripe và token dài 4–255 ký tự sau khi cắt khoảng trắng. `GetUserTokensAsync` đọc các token hiện có. Nếu token mới là mặc định, hàm bỏ cờ mặc định của các token cũ.
3. `AddPaymentToken → SaveChangesAsync` lưu bản ghi. `ToDto` trả thông tin token đã che và API phản hồi 201. Provider hoặc giá trị token sai trả 422.

Xem [PaymentEndpoints](../src/PaymentService/Api/PaymentEndpoints.cs#L48), [PaymentAppService](../src/PaymentService/Application/Services/PaymentAppService.cs#L365), [PaymentRepository](../src/PaymentService/Infrastructure/Repositories/PaymentRepository.cs).

### GET /api/payment-tokens

1. Handler lấy GUID người dùng bằng `RequireUser` rồi gọi `PaymentAppService.GetTokensAsync`.
2. `PaymentRepository.GetUserTokensAsync` truy vấn chỉ các token của caller ở chế độ không tracking, ưu tiên token mặc định rồi sắp mới trước. `ToDto` tạo danh sách trả 200 với dữ liệu token đã che.

Xem [PaymentEndpoints](../src/PaymentService/Api/PaymentEndpoints.cs#L61), [PaymentAppService](../src/PaymentService/Application/Services/PaymentAppService.cs#L396), [PaymentRepository](../src/PaymentService/Infrastructure/Repositories/PaymentRepository.cs).

### GET /api/accounts/{ownerId}

1. `RequireAccountAccess` kiểm tra GUID caller trùng `ownerId` hoặc caller có role Admin.
2. `PaymentAppService.GetAccountAsync → PaymentRepository.GetPrimaryAccountByOwnerAsync` đọc tài khoản từ PostgreSQL. Thiếu tài khoản trả 404, sai quyền trả 403. Khi có dữ liệu, `AccountDto` trả thông tin tài khoản và số dư với HTTP 200.

Xem [PaymentEndpoints](../src/PaymentService/Api/PaymentEndpoints.cs#L72), [PaymentRequestAuthorization](../src/PaymentService/Api/PaymentRequestAuthorization.cs), [PaymentAppService](../src/PaymentService/Application/Services/PaymentAppService.cs), [PaymentRepository](../src/PaymentService/Infrastructure/Repositories/PaymentRepository.cs).

## SignalR và endpoint hạ tầng

### /hubs/trips và /hubs/trips/negotiate

1. Gateway chuyển tiếp handshake và kết nối tới TripService. `TripService/Program.cs` đăng ký `MapHub<TripHub>` với xác thực và đóng kết nối khi xác thực hết hạn. Cấu hình JWT cho hub hỗ trợ access token qua query string.
2. `JoinDriverRoom` và `LeaveDriverRoom` gọi `RequireOwnDriverRoom → ParseRoomId`, kiểm tra role Driver và GUID trùng, rồi thêm hoặc bỏ kết nối khỏi `driver_{id}`.
3. `JoinTripRoom` lấy ID và caller, gọi `ITripReader.GetByIdAsync` để đọc chuyến, kiểm tra Rider hoặc Driver tương ứng rồi thêm kết nối vào `trip_{id}`. `LeaveTripRoom` xác thực caller và bỏ chính kết nối hiện tại khỏi group.
4. `SignalRRealtimeConsumers.cs` ánh xạ Kafka thành các thông báo sau.

| Dữ liệu Kafka | Thông báo SignalR | Room |
| --- | --- | --- |
| `TripOfferDispatchedEvent` | `ReceiveTripOffer` sau khi kiểm tra offer hiện hành | `driver_{id}` |
| `TripOfferExpiredEvent` | `TripOfferExpired` | `driver_{id}` |
| `DriverLocationUpdatedEvent` | `DriverLocationUpdated` | `trip_{id}` |
| `PaymentSettledEvent` | `PaymentCompleted` | `trip_{id}` |
| `TripAcceptedEvent`, `TripCancelledEvent`, `TripStatusChangedEvent` | `TripStatusChanged` | `trip_{id}` |

Xem [Trip Program](../src/TripService/Program.cs), [TripHub](../src/TripService/Api/Hubs/TripHub.cs), [SignalR consumers](../src/TripService/Api/Hubs/SignalRRealtimeConsumers.cs), [JWT dùng chung](../src/Shared.Security/AuthenticationExtensions.cs).

### GET / và API docs môi trường phát triển

- Mỗi service đăng ký `MapGet("/")` trong `Program.cs`, trả tên service và `Status = "Running"`. Gateway cấu hình active health check dùng đường dẫn này trên các downstream.
- Trong Development, Trip, Matching và Payment gọi `MapOpenApi` để xuất mô tả API. Payment còn gọi `MapScalarApiReference` để mở giao diện tra cứu. Đây là các endpoint do framework và thư viện sinh từ metadata route.

Xem [Gateway Program](../src/ApiGateway/Program.cs), [Trip Program](../src/TripService/Program.cs), [Matching Program](../src/MatchingService/Program.cs), [Payment Program](../src/PaymentService/Program.cs), [YARP health checks](../src/ApiGateway/appsettings.json).

## Sơ đồ tuần tự

Mũi tên liền biểu diễn request hoặc lời gọi. Mũi tên nét đứt biểu diễn phản hồi. Ở các luồng bất đồng bộ, worker đọc outbox sau khi commit rồi phát sự kiện qua Kafka.

### Redis xuất hiện ở đâu

| Luồng | Redis làm gì |
| --- | --- |
| Báo giá | Đọc cache biểu phí và vùng surge trước MongoDB. Lưu cache báo giá sau khi ghi MongoDB. |
| Đọc chuyến qua REST và overview | `GetCurrentByIdAsync` và `GetActiveTripByUserAsync` đi thẳng xuống kho SQL Server. |
| Ghi chuyến | Sau khi ghi xuống SQL Server, `CachedTripRepository` xóa cache của chuyến. |
| Tham gia room và nhận SignalR | `JoinTripRoom` gọi `GetByIdAsync` để tra cache chuyến. SignalR dùng Redis backplane để phân phối thông báo giữa các instance. |
| Thu cước | Redis giữ khóa chống xử lý trùng. Bản ghi idempotency, giao dịch và sổ cái được lưu trong PostgreSQL. |

Xem [CachedPricingRepository](../src/MatchingService/Infrastructure/Repositories/CachedPricingRepository.cs), [CachedTripRepository](../src/TripService/Infrastructure/Repositories/CachedTripRepository.cs), [RedisIdempotencyGuard](../src/PaymentService/Infrastructure/RedisIdempotencyGuard.cs), [cấu hình SignalR backplane](../src/TripService/Program.cs#L60).

### Đăng nhập, đổi token và đọc hồ sơ

```mermaid
sequenceDiagram
    actor C as Client
    participant G as AuthEndpoints
    participant I as InMemoryIdentityStore
    participant J as JwtTokenService
    alt POST /api/auth/login
        C->>G: Email, password, role tùy chọn
        G->>I: ValidateCredentials
        I-->>G: UserRecord hoặc null
        alt Đúng tài khoản và role
            G->>J: GenerateAccessToken
            J-->>G: JWT
            G->>I: StoreRefreshToken
            G-->>C: 200 LoginResponse
        else Sai thông tin hoặc role
            G-->>C: 401 hoặc 403
        end
    else POST /api/auth/refresh
        C->>G: Refresh token
        G->>I: ValidateRefreshToken và GetById
        alt Token và user hợp lệ
            G->>I: RevokeRefreshToken
            G->>J: GenerateAccessToken
            G->>I: StoreRefreshToken
            G-->>C: 200 cặp token mới
        else Token hoặc user không hợp lệ
            G-->>C: 401
        end
    else GET /api/auth/me
        C->>G: Bearer JWT
        G->>I: GetById với GUID từ claims
        I-->>G: Hồ sơ hoặc null
        G-->>C: 200 UserDto hoặc 404
    end
```

### Tạo báo giá, tạo chuyến và gắn báo giá

```mermaid
sequenceDiagram
    actor R as Rider
    participant G as Gateway
    participant M as MatchingEndpoints và PricingAppService
    participant P as CachedPricingRepository
    participant X as Redis
    participant B as PricingRepository và MongoDB
    participant T as TripEndpoints và TripAppService.Quotes
    participant Q as TripQuoteClient
    participant D as TripRepository và SQL Server TripDB
    R->>G: POST /api/matching/quote
    G->>M: JWT và TripQuoteRequest
    M->>P: GetActivePricingConfigAsync và GetActiveSurgeZoneAsync
    loop Kiểm tra từng khóa biểu phí và vùng surge
        P->>X: GetStringAsync
        alt Có dữ liệu đệm
            X-->>P: Dữ liệu JSON
        else Cache miss
            X-->>P: Không có khóa
            P->>B: Đọc biểu phí hoặc vùng surge
            B-->>P: Dữ liệu nếu có
            opt MongoDB có dữ liệu
                P->>X: SetStringAsync với TTL 60 phút cho biểu phí hoặc 2 phút cho surge
            end
        end
    end
    P-->>M: Biểu phí và vùng surge
    M->>M: CalculateRoadDistanceKm và FareCalculator.Calculate
    M->>P: SaveQuoteAsync
    P->>B: Lưu báo giá
    P->>X: Lưu báo giá vào cache 5 phút
    M-->>G: 200 TripQuoteResponse
    G-->>R: Quote ID và hạn dùng
    R->>G: POST /api/trips hoặc PUT /api/trips/{id}/quote
    G->>T: CreateTripAsync hoặc AttachQuoteAsync
    opt Có báo giá cần xác minh
        T->>Q: ApplyVerifiedQuoteAsync gọi GetAsync
        Q->>M: GET /internal/quotes/{id} với JWT của Rider
        M->>P: GetQuoteAsync
        P->>X: GetStringAsync theo quote ID
        alt Cache hit
            X-->>P: Báo giá đã lưu
        else Cache miss
            P->>B: Đọc báo giá từ MongoDB
            B-->>P: Báo giá nếu có
        end
        P-->>M: Kết quả tra báo giá
        M-->>Q: Snapshot nếu đúng chủ sở hữu
        Q-->>T: Snapshot hoặc lỗi
        T->>T: Đối chiếu chủ, hạn, GPS và loại xe
    end
    alt Dữ liệu hợp lệ
        T->>D: AddAsync hoặc UpdateWithOutboxesAsync
        D-->>T: Đã lưu chuyến và lịch sử
        T-->>G: 201 tạo mới hoặc 200 gắn giá
    else Dữ liệu hoặc báo giá không hợp lệ
        T-->>G: Mã lỗi theo nhánh kiểm tra
    end
    G-->>R: HTTP response
```

### Chốt giá, ghép tài xế và gửi offer

```mermaid
sequenceDiagram
    actor R as Rider
    participant G as Gateway
    participant T as TripAppService
    participant D as SQL Server TripDB
    participant O as OutboxPublisherService
    participant K as Kafka
    participant M as MatchingService
    participant P as PaymentService
    participant DB as MongoDB
    participant S as TripOfferDispatchedConsumer
    actor X as Driver
    R->>G: POST confirm-quote với quoteId, paymentMethod và paymentTokenId khi cần
    G->>T: ConfirmQuoteAsync
    T->>M: GET /internal/quotes/{id} kiểm tra lại báo giá
    opt Chọn nguồn tiền liên kết
        T->>P: GET /api/payment-tokens với JWT Rider
        P-->>T: Danh sách nguồn tiền của Rider
        T->>T: Đối chiếu ID và provider
    end
    T->>T: StartMatchingAttempt
    T->>D: Lưu lựa chọn thanh toán, giá chốt và outbox TripRequestedEvent
    D-->>T: Commit
    T-->>G: 200
    G-->>R: Chuyến đã chốt giá và paymentMethod
    O->>D: ProcessOutboxMessagesAsync
    O->>K: TripRequestedEvent
    K->>M: TripRequestedConsumer.Consume
    M->>DB: MatchTripAsync đọc hoặc giữ tài xế
    alt Có tài xế phù hợp
        M->>K: TripOfferProposedEvent
        K->>T: TripOfferProposedConsumer gọi RegisterOfferAsync
        T->>D: Lưu OfferId, hạn 15 giây và outbox
        O->>D: Đọc outbox đã lưu
        O->>K: TripOfferDispatchedEvent
        K->>S: Consume
        S->>D: GetCurrentByIdAsync kiểm tra offer hiện hành
        S->>X: ReceiveTripOffer vào room driver
    else Không có tài xế
        M->>K: MatchingFailedEvent
        K->>T: MatchingFailedConsumer gọi FailMatchingAsync
        T->>D: Lưu Failed và outbox đóng lượt
    end
```

### Tài xế nhận, từ chối hoặc để offer hết hạn

```mermaid
sequenceDiagram
    actor X as Driver
    participant G as Gateway
    participant T as TripAppService.Offers
    participant W as MatchingDeadlineService
    participant D as TripRepository
    participant O as Trip outbox worker
    participant K as Kafka
    participant M as MatchingService
    alt PUT /api/trips/{id}/accept
        X->>G: ID chuyến và offerId tùy chọn
        G->>T: AcceptTripAsync
        T->>D: GetCurrentByIdAsync
        T->>T: ValidateOffer và RequestedState.Accept
        T->>D: SaveTransitionAsync lưu DriverAccepted và TripAcceptedEvent
        T-->>G: 200 nếu hợp lệ
        G-->>X: HTTP response
    else Từ chối hoặc hết hạn
        alt PUT /api/trips/{id}/reject
            X->>G: ID chuyến và lý do tùy chọn
            G->>T: RejectTripAsync
            T->>T: ValidateOffer và tăng DriverRejectionCount
        else Quá hạn offer
            W->>T: ProcessMatchingDeadlineAsync
        end
        T->>T: CloseOfferAsync và đánh dấu tài xế bị loại
        T->>D: Lưu đóng lượt và RetryMatchingCommand nếu còn lượt
        O->>D: Đọc outbox
        O->>K: MatchingAttemptClosedEvent
        K->>M: CloseMatchingAttemptsAsync
        opt Còn lượt ghép
            O->>K: RetryMatchingCommand
            K->>M: RetryMatchingConsumer gọi MatchTripAsync
        end
    end
```

### Đọc chuyến, overview và cập nhật tài xế

```mermaid
sequenceDiagram
    actor C as Client
    participant G as Gateway
    participant T as TripEndpoints
    participant W as CachedTripRepository
    participant R as TripRepository
    participant M as MatchingEndpoints
    participant D as DriverRepository và MongoDB
    participant K as Kafka
    participant S as SignalR consumer
    alt GET /api/trips/active hoặc GET /api/trips/{id}
        C->>G: Đọc chuyến
        G->>T: GetActiveTripAsync hoặc GetTripByIdAsync
        T->>W: GetActiveTripByUserAsync hoặc GetCurrentByIdAsync qua TripAppService
        W->>R: Đọc trực tiếp từ SQL Server
        R-->>W: Trip
        W-->>T: Kết quả đọc
        T-->>G: TripDto hoặc lỗi
        G-->>C: HTTP response
    else GET /api/trips/{id}/overview
        C->>G: Đọc overview
        G->>T: GET /api/trips/{id}
        T-->>G: TripDto của thành viên chuyến
        opt Chuyến có tài xế
            G->>M: GET /api/drivers/{id}/location
            M->>D: GetByDriverIdAsync
            D-->>M: Tài xế và GPS
            M-->>G: DriverLocationDto hoặc lỗi
        end
        G-->>C: Chuyến và GPS nếu có
    else POST find-drivers, GET location hoặc PUT location / availability
        C->>G: Request Matching
        G->>M: Chuyển tiếp request và JWT
        M->>D: Qua DriverMatchingAppService để đọc hoặc cập nhật
        D-->>M: Danh sách, vị trí hoặc kết quả cập nhật
        opt Cập nhật GPS thành công và có ActiveTripId
            M->>K: DriverLocationUpdatedEvent
            K->>S: DriverLocationUpdatedConsumer.Consume
            S->>C: DriverLocationUpdated cho client trong room chuyến
        end
        M-->>G: Kết quả HTTP
        G-->>C: HTTP response
    end
```

### Khởi hành, đón khách, trả khách hoặc hủy chuyến

```mermaid
sequenceDiagram
    actor C as Client
    participant G as Gateway
    participant E as TripEndpoints
    participant T as TripAppService
    participant W as CachedTripRepository
    participant D as TripRepository và SQL Server
    participant X as Redis
    participant O as OutboxPublisherService
    participant K as Kafka
    C->>G: PUT start-route, pick-up, drop-off hoặc cancel
    G->>E: JWT, ID chuyến, body nếu có
    E->>T: Gọi handler nghiệp vụ tương ứng
    T->>W: GetCurrentByIdAsync
    W->>D: Đọc hiện hành từ SQL Server
    D-->>W: Trip hiện hành
    W-->>T: Trip hiện hành
    T->>T: Kiểm tra thành viên chuyến và TripState
    alt StartRoute hoặc PickUp
        T->>W: ApplyTransitionAsync lưu lịch sử và TripStatusChangedEvent
    else DropOff với body rỗng
        T->>W: Lưu DroppedOff, sự kiện trạng thái và TripDroppedOffEvent kèm nguồn tiền đã chốt
    else Cancel
        T->>W: SaveTransitionAsync lưu Cancelled và TripCancelledEvent
    end
    W->>D: Lưu thay đổi, lịch sử và outbox
    D-->>W: Commit
    W->>X: InvalidateCacheAsync xóa trip:active:{tripId}
    W-->>T: Hoàn tất ghi
    T-->>E: ApiResponse
    E-->>G: ToResult
    G-->>C: HTTP response
    O->>D: Đọc sự kiện sau commit
    O->>K: Phát đúng loại sự kiện
```

### Thu cước tự động và thanh toán lại bằng API

```mermaid
sequenceDiagram
    actor R as Rider
    participant G as Gateway
    participant K as Kafka
    participant C as TripDroppedOffConsumer
    participant A as PaymentEndpoints và phân quyền
    participant P as PaymentAppService
    participant X as Redis qua RedisIdempotencyGuard
    participant D as PaymentRepository và PostgreSQL
    participant O as PaymentOutboxPublisherService
    participant T as TripService
    alt Thu cước tự động
        K->>C: TripDroppedOffEvent với paymentMethod, paymentTokenId và actualFare
        C->>X: AcquireLockAsync với khóa trip-pay-{tripId}, TTL 24 giờ
        X-->>C: Kết quả lấy khóa
        Note over C,X: Consumer bỏ qua sự kiện trùng nếu khóa đã tồn tại
        C->>P: ProcessPaymentAsync với khóa pay_trip theo chuyến
    else Rider thanh toán lại
        R->>G: POST /api/payments/process
        G->>A: JWT, request và X-Idempotency-Key
        A->>T: TripSnapshotClient.GetAsync qua GET /api/trips/{id}
        T-->>A: Rider, Driver, trạng thái, ActualFare
        A->>P: ProcessPaymentAsync sau khi AuthorizeProcessAsync
    end
    P->>X: AcquireLockAsync với idempotency key, TTL 24 giờ
    X-->>P: Kết quả lấy khóa
    Note over P,X: Nếu đã có khóa, ProcessPaymentCoreAsync báo lỗi trùng 409
    P->>D: ProcessAcquiredPaymentAsync đọc hoặc ghi idempotency
    P->>P: SettleAsync đối chiếu nguồn với Rider và gọi bộ xử lý tương ứng
    alt Thu thành công
        P->>D: SaveLedgerChangesAsync lưu ledger và PaymentSettledEvent
        D-->>P: Commit
        opt Request thanh toán lại qua REST
            P-->>A: PaymentResponse
            A-->>G: 200
            G-->>R: HTTP response
        end
        O->>D: Đọc outbox
        O->>K: PaymentSettledEvent
        K->>T: PaymentSettledConsumer.Consume
        T->>T: ConfirmPayment rồi Complete
    else Thanh toán tự động thất bại thuộc nhánh xử lý
        P->>X: ReleaseLockOnFailureAsync cho khóa idempotency
        P-->>C: Lỗi thanh toán
        C->>P: MarkPaymentPendingAsync sau retry nếu cần
        P->>D: Lưu giao dịch chờ và PaymentFailedEvent
        O->>K: PaymentFailedEvent
        K->>T: PaymentFailedConsumer đưa chuyến sang PaymentPending
    end
```

### Hoàn tiền, token và số dư

```mermaid
sequenceDiagram
    actor C as Client
    participant G as Gateway
    participant E as PaymentEndpoints
    participant P as PaymentAppService
    participant D as PaymentRepository
    participant O as PaymentOutboxPublisherService
    participant K as Kafka
    C->>G: Request kèm JWT
    G->>E: Route Payment tương ứng
    alt POST /api/payments/{transactionId}/refund
        E->>E: AuthorizeRefundAsync
        E->>P: RefundAsync
        P->>D: GetTransactionWithEntriesAsync
        P->>D: SaveLedgerChangesAsync với bút toán đảo và outbox
        P-->>E: RefundPaymentResponse
        O->>D: Đọc outbox sau commit
        O->>K: PaymentRefundedEvent
    else POST /api/payment-tokens
        E->>P: RequireUser rồi CreateTokenAsync
        P->>D: GetUserTokensAsync, AddPaymentToken và SaveChangesAsync
        P-->>E: PaymentTokenDto đã che
    else GET /api/payment-tokens
        E->>P: RequireUser rồi GetTokensAsync
        P->>D: GetUserTokensAsync
        P-->>E: Danh sách token đã che
    else GET /api/accounts/{ownerId}
        E->>P: RequireAccountAccess rồi GetAccountAsync
        P->>D: GetPrimaryAccountByOwnerAsync
        P-->>E: AccountDto
    end
    E-->>G: HTTP response
    G-->>C: HTTP response
```

### Tham gia room SignalR và nhận sự kiện

```mermaid
sequenceDiagram
    actor C as Client
    participant G as Gateway
    participant H as TripHub
    participant D as CachedTripRepository
    participant X as Redis
    participant B as TripRepository và SQL Server
    participant K as Kafka
    participant S as SignalRRealtimeConsumers
    C->>G: Handshake /hubs/trips với JWT
    G->>H: Kết nối hub
    H-->>C: Kết nối SignalR
    alt JoinDriverRoom
        C->>H: JoinDriverRoom(driverId)
        H->>H: RequireOwnDriverRoom rồi AddToGroupAsync
    else JoinTripRoom
        C->>H: JoinTripRoom(tripId)
        H->>D: GetByIdAsync
        D->>X: GetStringAsync theo trip:active:{tripId}
        alt Cache hit
            X-->>D: Trip từ cache
        else Cache miss
            D->>B: GetByIdAsync
            B-->>D: Trip nếu tồn tại
            opt Tìm thấy chuyến
                D->>X: SetStringAsync với TTL 30 phút
            end
        end
        D-->>H: Trip hoặc null
        H->>H: Kiểm tra quyền rồi AddToGroupAsync
    end
    K->>S: Sự kiện offer, GPS, trạng thái hoặc thanh toán
    alt Client ở cùng instance TripService
        S->>C: SendAsync đến group trên instance hiện tại
    else Client ở instance TripService khác
        S->>X: SignalR backplane chuyển thông báo qua Redis Pub/Sub
        X->>H: Instance giữ kết nối nhận thông báo
        H->>C: Gửi thông báo đến client trong group
    end
    C->>H: LeaveDriverRoom hoặc LeaveTripRoom
    H->>H: RemoveFromGroupAsync
```
