# Vai trò từng file trong mã nguồn SwiftRide

Danh mục **157 file** trong thư mục `src/` của bản làm việc hiện tại. Mỗi hàng cho biết file chứa gì và chịu trách nhiệm cho bước nào. Đường dẫn trong bảng tính từ thư mục của project.

Đọc [phần giải thích từng hàm](GIAI_THICH_MA_NGUON_SRC.md) hoặc [luồng API và sơ đồ tuần tự](LUONG_HOAT_DONG_API.md) khi cần lần theo lời gọi.

## Mục lục

- [ApiGateway](#apigateway)
- [MatchingService](#matchingservice)
- [PaymentService](#paymentservice)
- [Shared.Contracts](#shared.contracts)
- [Shared.Messaging](#shared.messaging)
- [Shared.Security](#shared.security)
- [TripService](#tripservice)

## ApiGateway

Cổng HTTP công khai. Xác thực JWT, giới hạn tần suất, định tuyến YARP và tổng hợp dữ liệu chuyến.

| File | Chứa gì và làm gì |
| --- | --- |
| [`Aggregation/TripAggregationEndpoints.cs`](../src/ApiGateway/Aggregation/TripAggregationEndpoints.cs) | Tổng hợp chi tiết chuyến và vị trí tài xế thành một HTTP response. |
| [`ApiGateway.csproj`](../src/ApiGateway/ApiGateway.csproj) | Khai báo SDK, framework đích và các tham chiếu package/project dùng khi build ApiGateway. |
| [`Auth/AuthDtos.cs`](../src/ApiGateway/Auth/AuthDtos.cs) | Hợp đồng đăng nhập, đổi token và hồ sơ người dùng. UserRecord giữ hash nội bộ, UserDto là dữ liệu trả ra ngoài. |
| [`Auth/AuthEndpoints.cs`](../src/ApiGateway/Auth/AuthEndpoints.cs) | Đăng ký ba route xác thực dưới /api/auth và áp giới hạn tần suất riêng. |
| [`Auth/InMemoryIdentityStore.cs`](../src/ApiGateway/Auth/InMemoryIdentityStore.cs) | Kho tài khoản mẫu và refresh token trong bộ nhớ tiến trình. Dùng BCrypt và khóa đồng bộ khi thao tác kho token. |
| [`Auth/JwtSecretConfiguration.cs`](../src/ApiGateway/Auth/JwtSecretConfiguration.cs) | Đọc và kiểm tra cấu hình khóa ký JWT khi khởi động. |
| [`Auth/JwtTokenService.cs`](../src/ApiGateway/Auth/JwtTokenService.cs) | Tạo access token JWT có chữ ký, thời hạn và claims người dùng. |
| [`Dockerfile`](../src/ApiGateway/Dockerfile) | Mô tả các bước restore, publish và đóng gói ApiGateway trong container. |
| [`Middleware/HeaderInjectionMiddleware.cs`](../src/ApiGateway/Middleware/HeaderInjectionMiddleware.cs) | Chuẩn bị các header danh tính và tương quan cho request đi qua gateway. |
| [`Program.cs`](../src/ApiGateway/Program.cs) | Khởi động Gateway, cấu hình JWT, CORS, OpenTelemetry, giới hạn tần suất và YARP. Đăng ký auth, overview và route proxy. |
| [`Properties/launchSettings.json`](../src/ApiGateway/Properties/launchSettings.json) | Khai báo profile khởi chạy ApiGateway trên máy phát triển, gồm môi trường và URL lắng nghe. |
| [`appsettings.Development.json`](../src/ApiGateway/appsettings.Development.json) | Ghi đè cho môi trường Development. Các nhóm khóa gồm Logging. |
| [`appsettings.json`](../src/ApiGateway/appsettings.json) | Cấu hình mặc định của ApiGateway. Các nhóm khóa gồm Logging, AllowedHosts, ConnectionStrings, Jwt, Cors, ReverseProxy. |

## MatchingService

Tính báo giá, tra cứu vị trí, giữ tài xế và đề xuất tài xế cho chuyến. Dữ liệu chính nằm trong MongoDB.

| File | Chứa gì và làm gì |
| --- | --- |
| [`Api/.gitkeep`](../src/MatchingService/Api/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Api/DriverRequestAuthorization.cs`](../src/MatchingService/Api/DriverRequestAuthorization.cs) | Kiểm tra caller có quyền thao tác tài nguyên mang ID tài xế. |
| [`Api/MatchingEndpoints.cs`](../src/MatchingService/Api/MatchingEndpoints.cs) | Biên HTTP của báo giá, tìm tài xế, vị trí và trạng thái khả dụng. Có route nội bộ đọc snapshot báo giá. |
| [`Application/.gitkeep`](../src/MatchingService/Application/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Application/Consumers/DriverAvailabilityConsumer.cs`](../src/MatchingService/Application/Consumers/DriverAvailabilityConsumer.cs) | Đóng lượt ghép tương ứng khi chuyến đổi trạng thái hoặc lượt ghép bị đóng. |
| [`Application/Consumers/RetryMatchingConsumer.cs`](../src/MatchingService/Application/Consumers/RetryMatchingConsumer.cs) | Nhận lệnh ghép lại qua Kafka và chuyển dữ liệu sự kiện cho dịch vụ ghép. |
| [`Application/Consumers/TripRequestedConsumer.cs`](../src/MatchingService/Application/Consumers/TripRequestedConsumer.cs) | Bắt đầu ghép khi nhận sự kiện chuyến được yêu cầu. |
| [`Application/DTOs/MatchingDtos.cs`](../src/MatchingService/Application/DTOs/MatchingDtos.cs) | Dữ liệu API cho tìm tài xế, cập nhật GPS, trạng thái khả dụng, báo giá và phong bì kết quả. |
| [`Application/Services/DriverMatchingAppService.cs`](../src/MatchingService/Application/Services/DriverMatchingAppService.cs) | Điều phối ghép tài xế và cập nhật vị trí. Giữ tài xế trong MongoDB trước khi gửi đề xuất qua Kafka. |
| [`Application/Services/PricingAppService.cs`](../src/MatchingService/Application/Services/PricingAppService.cs) | Kiểm tra tọa độ, chọn biểu phí, ghép ba chiến lược tính giá, lưu báo giá và trả kết quả. |
| [`Dockerfile`](../src/MatchingService/Dockerfile) | Mô tả các bước restore, publish và đóng gói MatchingService trong container. |
| [`Domain/.gitkeep`](../src/MatchingService/Domain/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Domain/Entities/Driver.cs`](../src/MatchingService/Domain/Entities/Driver.cs) | Tài liệu MongoDB của tài xế. Vị trí dùng GeoJSON, thông tin giữ chỗ gắn với mã chuyến và lượt ghép. |
| [`Domain/Entities/MatchingClosure.cs`](../src/MatchingService/Domain/Entities/MatchingClosure.cs) | Mốc số lượt đã đóng của từng chuyến. Dùng để bỏ qua sự kiện cũ và dọn giữ chỗ muộn. |
| [`Domain/Entities/PricingConfig.cs`](../src/MatchingService/Domain/Entities/PricingConfig.cs) | Định mức chi phí theo loại xe, giảm giá, thuế và thời gian áp dụng. |
| [`Domain/Entities/SurgeZone.cs`](../src/MatchingService/Domain/Entities/SurgeZone.cs) | Vùng địa lý có hệ số tăng giá và thời gian áp dụng. |
| [`Domain/Entities/TripQuote.cs`](../src/MatchingService/Domain/Entities/TripQuote.cs) | Báo giá có hạn, lưu dữ liệu đầu vào chuẩn hóa và bảng chi tiết tiền để đối chiếu khi chốt chuyến. |
| [`Domain/Interfaces/IDriverRepository.cs`](../src/MatchingService/Domain/Interfaces/IDriverRepository.cs) | Hợp đồng lưu vị trí, truy vấn lân cận, giữ tài xế và đóng lượt ghép. |
| [`Domain/Interfaces/IPricingRepository.cs`](../src/MatchingService/Domain/Interfaces/IPricingRepository.cs) | Hợp đồng đọc biểu phí, vùng surge và lưu hoặc lấy báo giá. |
| [`Domain/Pricing/FareCalculator.cs`](../src/MatchingService/Domain/Pricing/FareCalculator.cs) | Điểm gọi chiến lược tính giá và xử lý kết quả tính cước. |
| [`Domain/Pricing/IPricingStrategy.cs`](../src/MatchingService/Domain/Pricing/IPricingStrategy.cs) | Hợp đồng tính giá và dữ liệu đầu vào chung cho các chiến lược. |
| [`Domain/Pricing/PromoTaxPricingStrategy.cs`](../src/MatchingService/Domain/Pricing/PromoTaxPricingStrategy.cs) | Lớp bọc chiến lược giá để áp khuyến mãi và thuế. |
| [`Domain/Pricing/StandardPricingStrategy.cs`](../src/MatchingService/Domain/Pricing/StandardPricingStrategy.cs) | Chiến lược giá cơ bản dựa trên số km và số phút. |
| [`Domain/Pricing/SurgePricingStrategy.cs`](../src/MatchingService/Domain/Pricing/SurgePricingStrategy.cs) | Lớp bọc chiến lược giá để nhân hệ số surge rồi cộng phụ phí. |
| [`Infrastructure/.gitkeep`](../src/MatchingService/Infrastructure/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Infrastructure/Data/MongoDbContext.cs`](../src/MatchingService/Infrastructure/Data/MongoDbContext.cs) | Mở database MongoDB, cung cấp các collection và khai báo chỉ mục. |
| [`Infrastructure/Data/MongoDbSeeder.cs`](../src/MatchingService/Infrastructure/Data/MongoDbSeeder.cs) | Tạo dữ liệu mẫu cho biểu phí, vùng tăng giá và tài xế. |
| [`Infrastructure/Repositories/CachedPricingRepository.cs`](../src/MatchingService/Infrastructure/Repositories/CachedPricingRepository.cs) | Bọc kho báo giá để giảm truy vấn lặp bằng cache. Các thao tác không cache được chuyển cho kho gốc. |
| [`Infrastructure/Repositories/DriverRepository.cs`](../src/MatchingService/Infrastructure/Repositories/DriverRepository.cs) | Truy vấn địa lý và cập nhật nguyên tử tài liệu tài xế trong MongoDB. |
| [`Infrastructure/Repositories/PricingRepository.cs`](../src/MatchingService/Infrastructure/Repositories/PricingRepository.cs) | Kho MongoDB cho biểu phí đang hiệu lực, vùng surge và báo giá. |
| [`MatchingService.csproj`](../src/MatchingService/MatchingService.csproj) | Khai báo SDK, framework đích và các tham chiếu package/project dùng khi build MatchingService. |
| [`MatchingService.http`](../src/MatchingService/MatchingService.http) | Chứa request mẫu để gọi thử MatchingService từ trình soạn thảo hỗ trợ HTTP. Ví dụ POST {{MatchingService_HostAddress}}/api/matching/quote, POST {{MatchingService_HostAddress}}/api/matching/find-drivers, GET {{MatchingService_HostAddress}}/api/drivers/22222222-2222-2222-2222-222222222222/location. |
| [`Program.cs`](../src/MatchingService/Program.cs) | Khởi động API ghép và báo giá. Nối MongoDB, Redis, Kafka, các chiến lược tính cước, chỉ mục và dữ liệu mẫu. |
| [`Properties/launchSettings.json`](../src/MatchingService/Properties/launchSettings.json) | Khai báo profile khởi chạy MatchingService trên máy phát triển, gồm môi trường và URL lắng nghe. |
| [`appsettings.Development.json`](../src/MatchingService/appsettings.Development.json) | Ghi đè cho môi trường Development. Các nhóm khóa gồm Logging. |
| [`appsettings.json`](../src/MatchingService/appsettings.json) | Cấu hình mặc định của MatchingService. Các nhóm khóa gồm Logging, AllowedHosts, MongoDbSettings, ConnectionStrings. |

## PaymentService

Thu cước, quản lý ví/token, ghi sổ kép và hoàn tiền. PostgreSQL giữ dữ liệu thanh toán, Redis hỗ trợ idempotency.

| File | Chứa gì và làm gì |
| --- | --- |
| [`Api/.gitkeep`](../src/PaymentService/Api/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Api/PaymentEndpoints.cs`](../src/PaymentService/Api/PaymentEndpoints.cs) | Biên HTTP của thanh toán, hoàn tiền, token và tài khoản. Handler chuyển yêu cầu sang tầng phân quyền và nghiệp vụ. |
| [`Api/PaymentExceptionHandler.cs`](../src/PaymentService/Api/PaymentExceptionHandler.cs) | Chuyển ngoại lệ thanh toán thành HTTP response có mã lỗi phù hợp. |
| [`Api/PaymentRequestAuthorization.cs`](../src/PaymentService/Api/PaymentRequestAuthorization.cs) | Kiểm tra danh tính, quyền thao tác và đối chiếu dữ liệu chuyến trước khi xử lý tiền. |
| [`Application/.gitkeep`](../src/PaymentService/Application/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Application/Consumers/TripDroppedOffConsumer.cs`](../src/PaymentService/Application/Consumers/TripDroppedOffConsumer.cs) | Nhận sự kiện trả khách, chuyển cả phương thức và token sang yêu cầu thu cước. Xử lý chống trùng, thử lại lỗi cổng và ghi chờ thanh toán khi cần. |
| [`Application/DTOs/PaymentDtos.cs`](../src/PaymentService/Application/DTOs/PaymentDtos.cs) | Hợp đồng HTTP của xử lý thanh toán, hoàn tiền, token và số dư tài khoản. |
| [`Application/Services/PaymentAppService.cs`](../src/PaymentService/Application/Services/PaymentAppService.cs) | Điều phối chống xử lý lặp, gọi bộ xử lý phương thức thanh toán, ghi sổ kép và lưu sự kiện outbox. |
| [`Application/Services/TripSnapshotClient.cs`](../src/PaymentService/Application/Services/TripSnapshotClient.cs) | HTTP client lấy thông tin chuyến làm nguồn đối chiếu cho thanh toán. |
| [`Dockerfile`](../src/PaymentService/Dockerfile) | Mô tả các bước restore, publish và đóng gói PaymentService trong container. |
| [`Domain/.gitkeep`](../src/PaymentService/Domain/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Domain/Entities/Account.cs`](../src/PaymentService/Domain/Entities/Account.cs) | Tài khoản sổ cái với chủ sở hữu, phân loại, số dư và tiền tệ. |
| [`Domain/Entities/IdempotencyRecord.cs`](../src/PaymentService/Domain/Entities/IdempotencyRecord.cs) | Lưu khóa yêu cầu, hash dữ liệu, trạng thái, kết quả và thời hạn để hỗ trợ lần gửi lại. |
| [`Domain/Entities/LedgerEntry.cs`](../src/PaymentService/Domain/Entities/LedgerEntry.cs) | Một dòng ghi nợ hoặc ghi có liên kết giao dịch và tài khoản. |
| [`Domain/Entities/OutboxMessage.cs`](../src/PaymentService/Domain/Entities/OutboxMessage.cs) | Bản ghi thông điệp cần phát Kafka sau khi thay đổi nghiệp vụ đã được lưu. Hai service có kiểu riêng cho database của mình. |
| [`Domain/Entities/PaymentToken.cs`](../src/PaymentService/Domain/Entities/PaymentToken.cs) | Đại diện token thanh toán của người dùng theo nhà cung cấp và trạng thái mặc định. |
| [`Domain/Entities/Transaction.cs`](../src/PaymentService/Domain/Entities/Transaction.cs) | Giao dịch tài chính của chuyến hoặc giao dịch hoàn tiền, gồm trạng thái và các dòng sổ cái. |
| [`Domain/Enums/PaymentEnums.cs`](../src/PaymentService/Domain/Enums/PaymentEnums.cs) | Tập enum, phương thức thanh toán và mã lỗi dùng trong miền thanh toán. |
| [`Domain/Exceptions/PaymentException.cs`](../src/PaymentService/Domain/Exceptions/PaymentException.cs) | Ngoại lệ nghiệp vụ mang mã lỗi và HTTP status. PaymentGatewayException dành cho lỗi cổng thanh toán. |
| [`Domain/Factories/IPaymentMethodProcessor.cs`](../src/PaymentService/Domain/Factories/IPaymentMethodProcessor.cs) | Hợp đồng thu tiền theo phương thức, trả kết quả thành công, tham chiếu hoặc lỗi. |
| [`Domain/Factories/PaymentMethodFactory.cs`](../src/PaymentService/Domain/Factories/PaymentMethodFactory.cs) | Chọn bộ xử lý ví hoặc cổng token dựa trên phương thức đã chuẩn hóa bằng PaymentMethods dùng chung. |
| [`Domain/Factories/TokenizedGatewayProcessor.cs`](../src/PaymentService/Domain/Factories/TokenizedGatewayProcessor.cs) | Bộ mô phỏng thu qua cổng token và ghi nhận khóa đã thu trong bộ nhớ. |
| [`Domain/Factories/WalletPaymentProcessor.cs`](../src/PaymentService/Domain/Factories/WalletPaymentProcessor.cs) | Bộ xử lý ví trong hệ thống. Thay đổi số dư được thực hiện ở bước ghi sổ. |
| [`Domain/Interfaces/IPaymentRepository.cs`](../src/PaymentService/Domain/Interfaces/IPaymentRepository.cs) | Hợp đồng truy vấn và ghi dữ liệu thanh toán, gồm thao tác lưu sổ cái. |
| [`Domain/Services/LedgerValidator.cs`](../src/PaymentService/Domain/Services/LedgerValidator.cs) | Kiểm tra điều kiện ghi sổ kép trước khi lưu. |
| [`Infrastructure/.gitkeep`](../src/PaymentService/Infrastructure/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Infrastructure/BackgroundServices/PaymentOutboxPublisherService.cs`](../src/PaymentService/Infrastructure/BackgroundServices/PaymentOutboxPublisherService.cs) | Worker lấy bản ghi outbox thanh toán và phát sự kiện Kafka. |
| [`Infrastructure/Data/Configurations/AccountConfiguration.cs`](../src/PaymentService/Infrastructure/Data/Configurations/AccountConfiguration.cs) | Cấu hình ánh xạ EF Core cho Account, gồm tên bảng và các thiết lập cột, khóa hoặc chỉ mục khai báo trong Configure. |
| [`Infrastructure/Data/Configurations/IdempotencyRecordConfiguration.cs`](../src/PaymentService/Infrastructure/Data/Configurations/IdempotencyRecordConfiguration.cs) | Cấu hình ánh xạ EF Core cho IdempotencyRecord, gồm tên bảng và các thiết lập cột, khóa hoặc chỉ mục khai báo trong Configure. |
| [`Infrastructure/Data/Configurations/LedgerEntryConfiguration.cs`](../src/PaymentService/Infrastructure/Data/Configurations/LedgerEntryConfiguration.cs) | Cấu hình ánh xạ EF Core cho LedgerEntry, gồm tên bảng và các thiết lập cột, khóa hoặc chỉ mục khai báo trong Configure. |
| [`Infrastructure/Data/Configurations/OutboxMessageConfiguration.cs`](../src/PaymentService/Infrastructure/Data/Configurations/OutboxMessageConfiguration.cs) | Cấu hình ánh xạ EF Core cho OutboxMessage, gồm tên bảng và các thiết lập cột, khóa hoặc chỉ mục khai báo trong Configure. |
| [`Infrastructure/Data/Configurations/PaymentTokenConfiguration.cs`](../src/PaymentService/Infrastructure/Data/Configurations/PaymentTokenConfiguration.cs) | Cấu hình ánh xạ EF Core cho PaymentToken, gồm tên bảng và các thiết lập cột, khóa hoặc chỉ mục khai báo trong Configure. |
| [`Infrastructure/Data/Configurations/TransactionConfiguration.cs`](../src/PaymentService/Infrastructure/Data/Configurations/TransactionConfiguration.cs) | Cấu hình ánh xạ EF Core cho Transaction, gồm tên bảng và các thiết lập cột, khóa hoặc chỉ mục khai báo trong Configure. |
| [`Infrastructure/Data/PaymentDbContext.cs`](../src/PaymentService/Infrastructure/Data/PaymentDbContext.cs) | Khai báo tập bảng EF Core cho payment và áp cấu hình ánh xạ entity. |
| [`Infrastructure/Data/PaymentDbSeeder.cs`](../src/PaymentService/Infrastructure/Data/PaymentDbSeeder.cs) | Khởi tạo schema và dữ liệu ví hoặc token mẫu phục vụ phát triển. |
| [`Infrastructure/RedisIdempotencyGuard.cs`](../src/PaymentService/Infrastructure/RedisIdempotencyGuard.cs) | Khóa ngắn hạn theo khóa idempotency để điều phối lần xử lý đồng thời. |
| [`Infrastructure/Repositories/PaymentRepository.cs`](../src/PaymentService/Infrastructure/Repositories/PaymentRepository.cs) | Thao tác EF Core cho tài khoản, giao dịch, token, idempotency và outbox. Lưu sổ cái và cập nhật số dư trong giao dịch DB. |
| [`PaymentService.csproj`](../src/PaymentService/PaymentService.csproj) | Khai báo SDK, framework đích và các tham chiếu package/project dùng khi build PaymentService. |
| [`PaymentService.http`](../src/PaymentService/PaymentService.http) | Chứa request mẫu để gọi thử PaymentService từ trình soạn thảo hỗ trợ HTTP. Ví dụ GET {{PaymentService_HostAddress}}/api/accounts/{{riderId}}, POST {{PaymentService_HostAddress}}/api/payments/process, POST {{PaymentService_HostAddress}}/api/payments/process. |
| [`Program.cs`](../src/PaymentService/Program.cs) | Khởi động API thanh toán, cấu hình PostgreSQL, Redis, Kafka, xử lý ngoại lệ, client đọc chuyến và worker outbox. |
| [`Properties/launchSettings.json`](../src/PaymentService/Properties/launchSettings.json) | Khai báo profile khởi chạy PaymentService trên máy phát triển, gồm môi trường và URL lắng nghe. |
| [`appsettings.Development.json`](../src/PaymentService/appsettings.Development.json) | Ghi đè cho môi trường Development. Các nhóm khóa gồm Logging. |
| [`appsettings.json`](../src/PaymentService/appsettings.json) | Cấu hình mặc định của PaymentService. Các nhóm khóa gồm Logging, AllowedHosts, ConnectionStrings. |

## Shared.Contracts

Thư viện hợp đồng sự kiện, kết quả HTTP và metric nghiệp vụ.

| File | Chứa gì và làm gì |
| --- | --- |
| [`BusinessMetrics.cs`](../src/Shared.Contracts/BusinessMetrics.cs) | Khai báo meter, bộ đếm kết quả ghép và thanh toán, histogram thời gian ghép. |
| [`Common/ApiResponse.cs`](../src/Shared.Contracts/Common/ApiResponse.cs) | Phong bì phản hồi HTTP gồm dữ liệu, mã trạng thái, lỗi và trace ID. |
| [`Common/PaymentMethods.cs`](../src/Shared.Contracts/Common/PaymentMethods.cs) | Định nghĩa các phương thức Wallet, Momo, VNPay và Stripe dùng chung giữa Trip và Payment. Normalize đổi tên đầu vào về giá trị chuẩn mà không phân biệt hoa thường. |
| [`Common/TripQuoteSnapshot.cs`](../src/Shared.Contracts/Common/TripQuoteSnapshot.cs) | Hợp đồng báo giá dùng giữa Matching và Trip, gồm giá, tọa độ, loại xe, chủ sở hữu và hạn dùng. |
| [`Events/IntegrationEvents.cs`](../src/Shared.Contracts/Events/IntegrationEvents.cs) | Chứa các hợp đồng Kafka cho ghép tài xế, GPS, vòng đời chuyến và thanh toán. Sự kiện trả khách mang phương thức và token để Payment thu đúng nguồn. |
| [`Shared.Contracts.csproj`](../src/Shared.Contracts/Shared.Contracts.csproj) | Khai báo SDK, framework đích và các tham chiếu package/project dùng khi build Shared.Contracts. |

## Shared.Messaging

Thư viện khởi tạo dữ liệu và kết nối Kafka bằng MassTransit.

| File | Chứa gì và làm gì |
| --- | --- |
| [`DatabaseStartup.cs`](../src/Shared.Messaging/DatabaseStartup.cs) | Chạy việc chuẩn bị database với cơ chế thử lại phục vụ lúc hạ tầng mới khởi động. |
| [`KafkaConsumerFailure.cs`](../src/Shared.Messaging/KafkaConsumerFailure.cs) | Mô tả thông điệp lỗi consumer để ghi lại ngữ cảnh xử lý thất bại. |
| [`KafkaMessaging.cs`](../src/Shared.Messaging/KafkaMessaging.cs) | Các extension và helper cấu hình Kafka rider, topics, producer, consumer và phát outbox. |
| [`KafkaTopics.cs`](../src/Shared.Messaging/KafkaTopics.cs) | Các hằng số tên topic giúp producer và consumer dùng cùng tên. |
| [`Shared.Messaging.csproj`](../src/Shared.Messaging/Shared.Messaging.csproj) | Khai báo SDK, framework đích và các tham chiếu package/project dùng khi build Shared.Messaging. |
| [`kafka-topics.json`](../src/Shared.Messaging/kafka-topics.json) | Định nghĩa topic Kafka cùng số partition, hệ số sao chép và các thiết lập giữ dữ liệu của từng topic. |

## Shared.Security

Thư viện cấu hình xác thực và đọc danh tính dùng chung.

| File | Chứa gì và làm gì |
| --- | --- |
| [`AuthenticationExtensions.cs`](../src/Shared.Security/AuthenticationExtensions.cs) | Đăng ký JWT bearer dùng chung và cung cấp extension lấy GUID người dùng từ principal. |
| [`Shared.Security.csproj`](../src/Shared.Security/Shared.Security.csproj) | Khai báo SDK, framework đích và các tham chiếu package/project dùng khi build Shared.Security. |

## TripService

Quản lý vòng đời chuyến, báo giá đã chốt, lời mời tài xế, lịch sử và cập nhật SignalR.

| File | Chứa gì và làm gì |
| --- | --- |
| [`Api/.gitkeep`](../src/TripService/Api/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Api/Hubs/SignalRRealtimeConsumers.cs`](../src/TripService/Api/Hubs/SignalRRealtimeConsumers.cs) | Chuyển sự kiện Kafka thành thông báo SignalR cho room chuyến hoặc room tài xế. |
| [`Api/Hubs/TripHub.cs`](../src/TripService/Api/Hubs/TripHub.cs) | Hub SignalR quản lý việc tham gia và rời room. Quyền room được xét theo tài xế hoặc thành viên chuyến. |
| [`Api/TripEndpoints.cs`](../src/TripService/Api/TripEndpoints.cs) | Ánh xạ các thao tác HTTP của TripService sang ITripAppService và chuyển kết quả nghiệp vụ thành HTTP. |
| [`Application/.gitkeep`](../src/TripService/Application/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Application/Consumers/MatchingFailedConsumer.cs`](../src/TripService/Application/Consumers/MatchingFailedConsumer.cs) | Chuyển sự kiện thất bại ghép và đề xuất tài xế sang TripAppService. |
| [`Application/Consumers/PaymentFailedConsumer.cs`](../src/TripService/Application/Consumers/PaymentFailedConsumer.cs) | Đồng bộ kết quả thanh toán lỗi hoặc chờ về trạng thái của chuyến. |
| [`Application/Consumers/PaymentSettledConsumer.cs`](../src/TripService/Application/Consumers/PaymentSettledConsumer.cs) | Nhận thanh toán thành công và lưu trạng thái chuyến, lịch sử cùng sự kiện tiếp theo. |
| [`Application/DTOs/TripDtos.cs`](../src/TripService/Application/DTOs/TripDtos.cs) | Hợp đồng request/response của TripService và phép ánh xạ Trip sang dữ liệu API. ConfirmQuoteRequest chứa lựa chọn phương thức và token khi chốt giá. |
| [`Application/Services/ITripAppService.cs`](../src/TripService/Application/Services/ITripAppService.cs) | Hợp đồng nghiệp vụ chuyến mà các HTTP handler gọi. |
| [`Application/Services/TripAppService.Offers.cs`](../src/TripService/Application/Services/TripAppService.Offers.cs) | Phần partial chuyên quản lý đề xuất, xác nhận, từ chối, timeout và thử lại ghép tài xế. |
| [`Application/Services/TripAppService.Quotes.cs`](../src/TripService/Application/Services/TripAppService.Quotes.cs) | Tạo chuyến, gắn báo giá và chốt cước. Khi chốt, xác minh báo giá, kiểm tra phương thức thanh toán và token nếu cần, lưu lựa chọn lên chuyến rồi phát yêu cầu ghép qua outbox. |
| [`Application/Services/TripAppService.cs`](../src/TripService/Application/Services/TripAppService.cs) | Điều phối các thao tác đọc chuyến, khởi hành, đón/trả khách và hủy chuyến. Khi trả khách, đưa phương thức và token đã lưu trên chuyến vào sự kiện thanh toán. |
| [`Application/Services/TripPaymentSourceClient.cs`](../src/TripService/Application/Services/TripPaymentSourceClient.cs) | Gọi GET /api/payment-tokens với JWT của Rider hiện tại. Được dùng khi chốt giá để xác nhận token thuộc người gọi và đúng nhà cung cấp. |
| [`Application/Services/TripQuoteClient.cs`](../src/TripService/Application/Services/TripQuoteClient.cs) | HTTP client đọc snapshot báo giá từ endpoint nội bộ MatchingService. |
| [`Application/TripStatusOutbox.cs`](../src/TripService/Application/TripStatusOutbox.cs) | Tạo thông điệp outbox từ một lần chuyển trạng thái chuyến. |
| [`Dockerfile`](../src/TripService/Dockerfile) | Mô tả các bước restore, publish và đóng gói TripService trong container. |
| [`Domain/.gitkeep`](../src/TripService/Domain/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Domain/Entities/OutboxMessage.cs`](../src/TripService/Domain/Entities/OutboxMessage.cs) | Bản ghi thông điệp cần phát Kafka sau khi thay đổi nghiệp vụ đã được lưu. Hai service có kiểu riêng cho database của mình. |
| [`Domain/Entities/Trip.cs`](../src/TripService/Domain/Entities/Trip.cs) | Entity trung tâm giữ khách, tài xế, GPS, trạng thái, báo giá, thông tin offer và lựa chọn phương thức/token thanh toán đã chốt. |
| [`Domain/Entities/TripStatusHistory.cs`](../src/TripService/Domain/Entities/TripStatusHistory.cs) | Bản ghi lịch sử một lần đổi trạng thái, phục vụ theo dõi và phát sự kiện. |
| [`Domain/Enums/TripStatus.cs`](../src/TripService/Domain/Enums/TripStatus.cs) | Enum các trạng thái vòng đời chuyến dùng bởi entity, state machine và thông điệp. |
| [`Domain/Interfaces/ITripReader.cs`](../src/TripService/Domain/Interfaces/ITripReader.cs) | Hợp đồng đọc chuyến theo ID hoặc người dùng, gồm truy vấn trạng thái hiện hành. |
| [`Domain/Interfaces/ITripWriter.cs`](../src/TripService/Domain/Interfaces/ITripWriter.cs) | Hợp đồng ghi chuyến, cho phép lưu cùng lịch sử và một hoặc nhiều outbox message. |
| [`Domain/States/CancelledState.cs`](../src/TripService/Domain/States/CancelledState.cs) | Biểu diễn trạng thái Cancelled, trạng thái kết thúc của chuyến. |
| [`Domain/States/CompletedState.cs`](../src/TripService/Domain/States/CompletedState.cs) | Biểu diễn trạng thái Completed, trạng thái kết thúc của chuyến. |
| [`Domain/States/DriverAcceptedState.cs`](../src/TripService/Domain/States/DriverAcceptedState.cs) | Biểu diễn trạng thái DriverAccepted và cho phép StartRoute → EnRoute, Cancel → Cancelled. |
| [`Domain/States/DroppedOffState.cs`](../src/TripService/Domain/States/DroppedOffState.cs) | Biểu diễn trạng thái DroppedOff và cho phép RequestPayment → PaymentPending, ConfirmPayment → Paid. |
| [`Domain/States/EnRouteState.cs`](../src/TripService/Domain/States/EnRouteState.cs) | Biểu diễn trạng thái EnRoute và cho phép PickUp → PickedUp, Cancel → Cancelled. |
| [`Domain/States/FailedState.cs`](../src/TripService/Domain/States/FailedState.cs) | Biểu diễn trạng thái Failed, trạng thái kết thúc của chuyến. |
| [`Domain/States/PaidState.cs`](../src/TripService/Domain/States/PaidState.cs) | Biểu diễn trạng thái Paid và cho phép Complete → Completed. |
| [`Domain/States/PaymentPendingState.cs`](../src/TripService/Domain/States/PaymentPendingState.cs) | Biểu diễn trạng thái PaymentPending và cho phép ConfirmPayment → Paid, Fail → Failed. |
| [`Domain/States/PickedUpState.cs`](../src/TripService/Domain/States/PickedUpState.cs) | Biểu diễn trạng thái PickedUp và cho phép DropOff → DroppedOff. |
| [`Domain/States/RequestedState.cs`](../src/TripService/Domain/States/RequestedState.cs) | Biểu diễn trạng thái Requested và cho phép Accept → DriverAccepted, Cancel → Cancelled, Fail → Failed. |
| [`Domain/States/TripState.cs`](../src/TripService/Domain/States/TripState.cs) | Lớp cơ sở của máy trạng thái. Chọn đối tượng tương ứng với TripStatus và từ chối các thao tác mà trạng thái hiện tại không hỗ trợ. |
| [`Infrastructure/.gitkeep`](../src/TripService/Infrastructure/.gitkeep) | File rỗng đánh dấu thư mục trong Git. |
| [`Infrastructure/BackgroundServices/MatchingDeadlineService.cs`](../src/TripService/Infrastructure/BackgroundServices/MatchingDeadlineService.cs) | Worker định kỳ quét các chuyến đến hạn ghép hoặc hết hạn lời mời. |
| [`Infrastructure/BackgroundServices/OutboxPublisherService.cs`](../src/TripService/Infrastructure/BackgroundServices/OutboxPublisherService.cs) | Worker lấy outbox của TripService rồi phát sự kiện chuyến lên Kafka. |
| [`Infrastructure/Data/Configurations/OutboxMessageConfiguration.cs`](../src/TripService/Infrastructure/Data/Configurations/OutboxMessageConfiguration.cs) | Cấu hình ánh xạ EF Core cho OutboxMessage, gồm tên bảng và các thiết lập cột, khóa hoặc chỉ mục khai báo trong Configure. |
| [`Infrastructure/Data/Configurations/TripConfiguration.cs`](../src/TripService/Infrastructure/Data/Configurations/TripConfiguration.cs) | Cấu hình ánh xạ EF Core cho Trip, gồm tên bảng và các thiết lập cột, khóa hoặc chỉ mục khai báo trong Configure. |
| [`Infrastructure/Data/Configurations/TripStatusHistoryConfiguration.cs`](../src/TripService/Infrastructure/Data/Configurations/TripStatusHistoryConfiguration.cs) | Cấu hình ánh xạ EF Core cho TripStatusHistory, gồm tên bảng và các thiết lập cột, khóa hoặc chỉ mục khai báo trong Configure. |
| [`Infrastructure/Data/TripDbContext.cs`](../src/TripService/Infrastructure/Data/TripDbContext.cs) | Khai báo DbSet cho chuyến, lịch sử và outbox, đồng thời nạp ánh xạ EF Core. |
| [`Infrastructure/Data/TripDbSeeder.cs`](../src/TripService/Infrastructure/Data/TripDbSeeder.cs) | Khởi tạo dữ liệu TripService và chuẩn bị các cột phục vụ báo giá, offer và nguồn thanh toán. |
| [`Infrastructure/Repositories/CachedTripRepository.cs`](../src/TripService/Infrastructure/Repositories/CachedTripRepository.cs) | Decorator Redis cho một số đường đọc chuyến và xóa cache sau khi cập nhật. |
| [`Infrastructure/Repositories/TripRepository.cs`](../src/TripService/Infrastructure/Repositories/TripRepository.cs) | Kho EF Core thực thi hợp đồng đọc/ghi chuyến, lưu chuyển trạng thái cùng lịch sử và outbox. |
| [`Program.cs`](../src/TripService/Program.cs) | Khởi động API chuyến, SignalR, worker và Kafka consumer. Nối PostgreSQL, Redis, client báo giá và client tra nguồn thanh toán. |
| [`Properties/launchSettings.json`](../src/TripService/Properties/launchSettings.json) | Khai báo profile khởi chạy TripService trên máy phát triển, gồm môi trường và URL lắng nghe. |
| [`TripService.csproj`](../src/TripService/TripService.csproj) | Khai báo SDK, framework đích và các tham chiếu package/project dùng khi build TripService. |
| [`TripService.http`](../src/TripService/TripService.http) | Chứa request mẫu để gọi thử TripService từ trình soạn thảo hỗ trợ HTTP. Ví dụ GET {{TripService_HostAddress}}/weatherforecast/. |
| [`appsettings.Development.json`](../src/TripService/appsettings.Development.json) | Ghi đè cho môi trường Development. Các nhóm khóa gồm Logging. |
| [`appsettings.json`](../src/TripService/appsettings.json) | Cấu hình mặc định của TripService. Các nhóm khóa gồm Logging, AllowedHosts, ConnectionStrings. |
