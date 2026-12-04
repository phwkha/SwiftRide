# Giải thích mã nguồn SwiftRide

Tài liệu tiếng Việt tra cứu mã nguồn trong `src/`, gồm mã C#, file dự án, cấu hình, Dockerfile và request mẫu.

Mỗi mục có đường dẫn nguồn. Dùng tên hàm và số dòng để tra trong editor. Với interface, mô tả là hợp đồng của lớp triển khai. Với record và entity, danh sách tham số hoặc thuộc tính trình bày cấu trúc dữ liệu.

## Luồng nghiệp vụ

1. Client đăng nhập qua Gateway để nhận JWT. Gateway xác thực và định tuyến request xuống service. Endpoint overview kết hợp dữ liệu chuyến và vị trí tài xế.
2. Matching tạo báo giá từ biểu phí, khoảng cách và surge. Khi khách chốt giá, Trip kiểm tra snapshot báo giá. Nếu khách chọn nguồn tiền liên kết, Trip gọi Payment bằng JWT của khách để xác minh ID nguồn và provider. TripDB lưu `PaymentMethod` và `PaymentTokenId` cùng giá đã chốt.
3. Trip phát yêu cầu ghép. Matching giữ tài xế và gửi đề xuất. Trip quản lý deadline, offer và phản hồi của tài xế, đồng thời phát cập nhật qua SignalR.
4. Tài xế gọi `drop-off` với body rỗng. Trip phát `TripDroppedOffEvent` kèm giá thực tế và lựa chọn đã lưu. Payment dùng đúng nguồn tiền của khách, chống ghi lặp, cập nhật sổ kép rồi phát kết quả qua Kafka. MoMo, VNPay và Stripe chạy qua bộ xử lý giả lập.

## Mục lục

- [ApiGateway](#apigateway)
- [MatchingService](#matchingservice)
- [PaymentService](#paymentservice)
- [Shared.Contracts](#sharedcontracts)
- [Shared.Messaging](#sharedmessaging)
- [Shared.Security](#sharedsecurity)
- [TripService](#tripservice)

## ApiGateway

Cổng HTTP công khai. Xác thực JWT, giới hạn tần suất, định tuyến YARP và tổng hợp dữ liệu chuyến.

### `Aggregation/TripAggregationEndpoints.cs`

[Mở file nguồn](../src/ApiGateway/Aggregation/TripAggregationEndpoints.cs)

Tổng hợp chi tiết chuyến và vị trí tài xế thành một HTTP response.

**Kiểu và dữ liệu**

- `TripAggregationEndpoints` (class, dòng 6).

**Hàm và handler**

- **`TripAggregationEndpoints.MapTripAggregationEndpoints`** (dòng 8). Đăng ký các route và handler của nhóm chức năng này.
  - Chữ ký `void MapTripAggregationEndpoints(this WebApplication app)`.
  - Điều kiện tiêu biểu `httpContext.Request.Headers.TryGetValue("Authorization", out var authorization)`, `httpContext.Request.Headers.TryGetValue("X-User-Id", out var userId)`, `httpContext.Request.Headers.TryGetValue("X-Correlation-Id", out var correlationId)`, `!tripResp.IsSuccessStatusCode`, `locResp.IsSuccessStatusCode`.
  - Lời gọi trong thân hàm `app.MapGet`, `httpClientFactory.CreateClient`, `httpContext.Request.Headers.TryGetValue`, `client.DefaultRequestHeaders.TryAddWithoutValidation`, `authorization.ToString`, `userId.ToString`, `correlationId.ToString`, `client.GetAsync`, `Results.StatusCode`, `tripResp.Content.ReadFromJsonAsync<JsonElement>`, `tripJson.TryGetProperty`, `tripData.TryGetProperty`.
- **`TripAggregationEndpoints.MapGet "/api/trips/{tripId:guid}/overview"`** (dòng 10). Đọc chuyến từ TripService rồi thử lấy vị trí từ Matching nếu có tài xế. Vị trí có thể là null khi downstream không trả được.
  - Điều kiện tiêu biểu `httpContext.Request.Headers.TryGetValue("Authorization", out var authorization)`, `httpContext.Request.Headers.TryGetValue("X-User-Id", out var userId)`, `httpContext.Request.Headers.TryGetValue("X-Correlation-Id", out var correlationId)`, `!tripResp.IsSuccessStatusCode`, `locResp.IsSuccessStatusCode`.
  - Lời gọi trong thân hàm `httpClientFactory.CreateClient`, `httpContext.Request.Headers.TryGetValue`, `client.DefaultRequestHeaders.TryAddWithoutValidation`, `authorization.ToString`, `userId.ToString`, `correlationId.ToString`, `client.GetAsync`, `Results.StatusCode`, `tripResp.Content.ReadFromJsonAsync<JsonElement>`, `tripJson.TryGetProperty`, `tripData.TryGetProperty`, `string.IsNullOrWhiteSpace`.

### `ApiGateway.csproj`

[Mở file nguồn](../src/ApiGateway/ApiGateway.csproj)

Cấu hình biên dịch và các phụ thuộc của project.

- SDK `Microsoft.NET.Sdk.Web`, framework `net10.0`.
- Gói NuGet `Yarp.ReverseProxy` phiên bản `2.3.0`.
- Gói NuGet `Microsoft.AspNetCore.Authentication.JwtBearer` phiên bản `10.0.12`.
- Gói NuGet `BCrypt.Net-Next` phiên bản `4.0.3`.
- Gói NuGet `OpenTelemetry.Extensions.Hosting` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Instrumentation.AspNetCore` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Instrumentation.Http` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Exporter.Console` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Exporter.OpenTelemetryProtocol` phiên bản `1.21.0`.
- Project tham chiếu `../Shared.Contracts/Shared.Contracts.csproj`.

### `Auth/AuthDtos.cs`

[Mở file nguồn](../src/ApiGateway/Auth/AuthDtos.cs)

Hợp đồng đăng nhập, đổi token và hồ sơ người dùng. UserRecord giữ hash nội bộ, UserDto là dữ liệu trả ra ngoài.

**Kiểu và dữ liệu**

- `LoginRequest` (record, dòng 3).
  - Tham số `(string Email, string Password, string? Role = null)`.
- `RefreshRequest` (record, dòng 5).
  - Tham số `(string RefreshToken)`.
- `UserDto` (record, dòng 7).
  - Tham số `(Guid Id, string Email, string Role, string FullName)`.
  - `string Name` có giá trị mặc định hoặc biểu thức `FullName`.
- `LoginResponse` (record, dòng 12).
  - Tham số `( string AccessToken, string RefreshToken, int ExpiresIn, UserDto User)`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Auth/AuthEndpoints.cs`

[Mở file nguồn](../src/ApiGateway/Auth/AuthEndpoints.cs)

Đăng ký ba route xác thực dưới /api/auth và áp giới hạn tần suất riêng.

**Kiểu và dữ liệu**

- `AuthEndpoints` (class, dòng 8).

**Hàm và handler**

- **`AuthEndpoints.MapAuthEndpoints`** (dòng 10). Đăng ký các route và handler của nhóm chức năng này.
  - Chữ ký `void MapAuthEndpoints(this WebApplication app)`.
  - Điều kiện tiêu biểu `user is null`, `!string.IsNullOrWhiteSpace(req.Role) && !string.Equals(user.Role, req.Role.Trim(), StringComparison.OrdinalIgnoreCase)`, `!isValid`, `!Guid.TryParse(userIdStr, out var userId)`.
  - Lời gọi trong thân hàm `app.MapGroup("/api/auth").RequireRateLimiting`, `app.MapGroup`, `group.MapPost`, `store.ValidateCredentials`, `Results.Json`, `ApiResponse<LoginResponse>.Fail`, `string.IsNullOrWhiteSpace`, `string.Equals`, `req.Role.Trim`, `jwt.GenerateAccessToken`, `store.StoreRefreshToken`, `Results.Ok`.
- **`AuthEndpoints.MapPost "/login"`** (dòng 15). Kiểm tra email, mật khẩu và role yêu cầu rồi cấp access token, refresh token, hồ sơ.
  - Điều kiện tiêu biểu `user is null`, `!string.IsNullOrWhiteSpace(req.Role) && !string.Equals(user.Role, req.Role.Trim(), StringComparison.OrdinalIgnoreCase)`.
  - Lời gọi trong thân hàm `store.ValidateCredentials`, `Results.Json`, `ApiResponse<LoginResponse>.Fail`, `string.IsNullOrWhiteSpace`, `string.Equals`, `req.Role.Trim`, `jwt.GenerateAccessToken`, `store.StoreRefreshToken`, `Results.Ok`, `ApiResponse<LoginResponse>.Ok`.
- **`AuthEndpoints.MapPost "/refresh"`** (dòng 42). Kiểm tra refresh token và người dùng, thu hồi token cũ rồi cấp cặp token mới.
  - Điều kiện tiêu biểu `!isValid`, `user is null`.
  - Lời gọi trong thân hàm `store.ValidateRefreshToken`, `Results.Json`, `ApiResponse<LoginResponse>.Fail`, `store.GetById`, `store.RevokeRefreshToken`, `jwt.GenerateAccessToken`, `store.StoreRefreshToken`, `Results.Ok`, `ApiResponse<LoginResponse>.Ok`.
- **`AuthEndpoints.MapGet "/me"`** (dòng 70). Đọc GUID đăng nhập và tra hồ sơ trong kho danh tính.
  - Điều kiện tiêu biểu `!Guid.TryParse(userIdStr, out var userId)`, `user is null`.
  - Lời gọi trong thân hàm `ctx.User.FindFirstValue`, `Guid.TryParse`, `Results.Json`, `ApiResponse<UserDto>.Fail`, `store.GetById`, `Results.Ok`, `ApiResponse<UserDto>.Ok`.

### `Auth/InMemoryIdentityStore.cs`

[Mở file nguồn](../src/ApiGateway/Auth/InMemoryIdentityStore.cs)

Kho tài khoản mẫu và refresh token trong bộ nhớ tiến trình. Dùng BCrypt và khóa đồng bộ khi thao tác kho token.

**Kiểu và dữ liệu**

- `UserRecord` (record, dòng 5).
  - Tham số `(Guid Id, string Email, string PasswordHash, string Role, string FullName)`.
- `InMemoryIdentityStore` (class, dòng 7).

Trường và hằng số khai báo trực tiếp `_refreshTokens = new()`, `_lock = new()`.

**Hàm và handler**

- **`InMemoryIdentityStore.InMemoryIdentityStore`** (dòng 13). Khởi tạo tài khoản mẫu dựa trên cấu hình.
  - Chữ ký `InMemoryIdentityStore(IConfiguration configuration)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(demoPassword)`.
  - Lời gọi trong thân hàm `string.IsNullOrWhiteSpace`, `Guid.Parse`, `HashPassword`, `users.ToDictionary`.
- **`InMemoryIdentityStore.ValidateCredentials`** (dòng 55). Tìm tài khoản theo email rồi dùng BCrypt xác minh mật khẩu trước khi trả bản ghi.
  - Chữ ký `UserRecord? ValidateCredentials(string email, string password)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)`, `_users.TryGetValue(email.Trim(), out var user)`, `BCrypt.Net.BCrypt.Verify(password, user.PasswordHash)`.
  - Lời gọi trong thân hàm `string.IsNullOrWhiteSpace`, `_users.TryGetValue`, `email.Trim`, `BCrypt.Net.BCrypt.Verify`.
- **`InMemoryIdentityStore.StoreRefreshToken`** (dòng 73). Tạo token, lưu cùng chủ sở hữu và mốc hết hạn, rồi trả token cho caller.
  - Chữ ký `string StoreRefreshToken(Guid userId, int expiryDays = 7)`.
  - Lời gọi trong thân hàm `Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant`, `Convert.ToHexString`, `RandomNumberGenerator.GetBytes`, `DateTimeOffset.UtcNow.AddDays`, `_refreshTokens .Where(kvp => kvp.Value.ExpiresAt <= now) .Select(kvp => kvp.Key) .ToList`, `_refreshTokens .Where(kvp => kvp.Value.ExpiresAt <= now) .Select`, `_refreshTokens .Where`, `_refreshTokens.Remove`.
- **`InMemoryIdentityStore.ValidateRefreshToken`** (dòng 98). Đối chiếu token với kho trong bộ nhớ và kiểm tra hạn sử dụng.
  - Chữ ký `(Guid UserId, bool IsValid) ValidateRefreshToken(string refreshToken)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(refreshToken)`, `_refreshTokens.TryGetValue(refreshToken.Trim(), out var entry)`, `entry.ExpiresAt > DateTimeOffset.UtcNow`.
  - Lời gọi trong thân hàm `string.IsNullOrWhiteSpace`, `_refreshTokens.TryGetValue`, `refreshToken.Trim`, `_refreshTokens.Remove`.
- **`InMemoryIdentityStore.RevokeRefreshToken`** (dòng 121). Xóa refresh token khỏi kho.
  - Chữ ký `void RevokeRefreshToken(string refreshToken)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(refreshToken)`.
  - Lời gọi trong thân hàm `string.IsNullOrWhiteSpace`, `_refreshTokens.Remove`, `refreshToken.Trim`.
- **`InMemoryIdentityStore.GetById`** (dòng 134). Tra hồ sơ theo ID.
  - Chữ ký `UserRecord? GetById(Guid id)`.
  - Lời gọi trong thân hàm `_users.Values.FirstOrDefault`.
- **`InMemoryIdentityStore.HashPassword`** (dòng 139). Tạo hash BCrypt của mật khẩu.
  - Chữ ký `string HashPassword(string password)`.
  - Biểu thức `BCrypt.Net.BCrypt.HashPassword(password)`.

### `Auth/JwtSecretConfiguration.cs`

[Mở file nguồn](../src/ApiGateway/Auth/JwtSecretConfiguration.cs)

Đọc và kiểm tra cấu hình khóa ký JWT khi khởi động.

**Kiểu và dữ liệu**

- `JwtSecretConfiguration` (class, dòng 3).

**Hàm và handler**

- **`JwtSecretConfiguration.GetRequiredSecret`** (dòng 5). Đọc khóa JWT và từ chối khởi động nếu cấu hình không đạt yêu cầu.
  - Chữ ký `string GetRequiredSecret(IConfigurationSection section)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32`.
  - Lời gọi trong thân hàm `string.IsNullOrWhiteSpace`, `Encoding.UTF8.GetByteCount`.

### `Auth/JwtTokenService.cs`

[Mở file nguồn](../src/ApiGateway/Auth/JwtTokenService.cs)

Tạo access token JWT có chữ ký, thời hạn và claims người dùng.

**Kiểu và dữ liệu**

- `JwtTokenService` (class, dòng 8).
  - `int AccessTokenExpiresInSeconds` có giá trị mặc định hoặc biểu thức `_accessTokenMinutes * 60`.

**Hàm và handler**

- **`JwtTokenService.JwtTokenService`** (dòng 15). Đọc cấu hình issuer, audience, khóa và hạn token.
  - Chữ ký `JwtTokenService(IConfigurationSection jwtSection)`.
  - Lời gọi trong thân hàm `JwtSecretConfiguration.GetRequiredSecret`, `int.TryParse`.
- **`JwtTokenService.GenerateAccessToken`** (dòng 25). Tạo claims, ký JWT bằng khóa đã cấu hình và serialize thành chuỗi.
  - Chữ ký `string GenerateAccessToken(UserRecord user)`.
  - Lời gọi trong thân hàm `tokenHandler.OutboundClaimTypeMap.Clear`, `Encoding.UTF8.GetBytes`, `user.Id.ToString`, `Guid.NewGuid().ToString`, `Guid.NewGuid`, `DateTime.UtcNow.AddMinutes`, `tokenHandler.CreateToken`, `tokenHandler.WriteToken`.

### `Dockerfile`

[Mở file nguồn](../src/ApiGateway/Dockerfile)

Build image nhiều giai đoạn. Các chỉ thị chọn SDK/runtime, phục hồi phụ thuộc, xuất bản binary và chạy service.

- `FROM mcr.microsoft.com/dotnet/aspnet:10.0.15 AS base`
- `WORKDIR /app`
- `EXPOSE 8080`
- `ENV ASPNETCORE_HTTP_PORTS=8080`
- `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build`
- `WORKDIR /src`
- `COPY ["src/Shared.Contracts/Shared.Contracts.csproj", "src/Shared.Contracts/"]`
- `COPY ["src/ApiGateway/ApiGateway.csproj", "src/ApiGateway/"]`
- `RUN dotnet restore "src/ApiGateway/ApiGateway.csproj"`
- `COPY ["src/Shared.Contracts/", "src/Shared.Contracts/"]`
- `COPY ["src/ApiGateway/", "src/ApiGateway/"]`
- `WORKDIR "/src/src/ApiGateway"`
- `RUN dotnet build "ApiGateway.csproj" -c Release -o /app/build`
- `FROM build AS publish`
- `RUN dotnet publish "ApiGateway.csproj" -c Release -o /app/publish /p:UseAppHost=false`
- `FROM base AS final`
- `WORKDIR /app`
- `COPY --from=publish /app/publish .`
- `ENTRYPOINT ["dotnet", "ApiGateway.dll"]`

### `Middleware/HeaderInjectionMiddleware.cs`

[Mở file nguồn](../src/ApiGateway/Middleware/HeaderInjectionMiddleware.cs)

Chuẩn bị các header danh tính và tương quan cho request đi qua gateway.

**Kiểu và dữ liệu**

- `HeaderInjectionMiddleware` (class, dòng 8).

**Hàm và handler**

- **`HeaderInjectionMiddleware.HeaderInjectionMiddleware`** (dòng 12). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `HeaderInjectionMiddleware(RequestDelegate next)`.
- **`HeaderInjectionMiddleware.InvokeAsync`** (dòng 17). Chuẩn hóa header nhận dạng và tương quan, rồi gọi middleware kế tiếp.
  - Chữ ký `Task InvokeAsync(HttpContext context)`.
  - Điều kiện tiêu biểu `!context.Request.Headers.TryGetValue("X-Correlation-Id", out var correlationHeader) || string.IsNullOrWhiteSpace(correlationHeader)`, `context.User.Identity?.IsAuthenticated == true`, `!string.IsNullOrEmpty(userId)`, `!string.IsNullOrEmpty(role)`, `!string.IsNullOrEmpty(email)`.
  - Lời gọi trong thân hàm `context.Request.Headers.Remove`, `context.Request.Headers.TryGetValue`, `string.IsNullOrWhiteSpace`, `Guid.NewGuid().ToString`, `Guid.NewGuid`, `context.Request.Headers["X-Correlation-Id"].ToString`, `context.Response.OnStarting`, `context.User.FindFirstValue`, `string.IsNullOrEmpty`, `_next`.

### `Program.cs`

[Mở file nguồn](../src/ApiGateway/Program.cs)

Đăng ký telemetry, CORS, JWT, rate limit và YARP. Khởi tạo kho danh tính và HTTP client tổng hợp, thiết lập pipeline middleware rồi đăng ký route.

**Hàm và handler**

- **`GetPartitionKey`** (dòng 117). Chọn khóa hạn mức theo GUID của người đã xác thực, dự phòng theo địa chỉ IP.
  - Chữ ký `string GetPartitionKey(HttpContext httpContext)`.
  - Lời gọi trong thân hàm `httpContext.User.FindFirstValue`, `Guid.TryParse`.
- **`MapGet "/"`** (dòng 200). Trả HTTP 200 kèm tên service và trạng thái Running.
  - Biểu thức `Results.Ok(new { Service = "ApiGateway", Status = "Running" })`.

Các điểm đăng ký trực tiếp `builder.Services.AddOpenTelemetry` (dòng 20), `builder.Services.AddCors` (dòng 39), `builder.Services.AddAuthentication` (dòng 67), `builder.Services.AddAuthorization` (dòng 100), `builder.Services.AddRateLimiter` (dòng 128), `builder.Services.AddReverseProxy` (dòng 164), `builder.Services.AddSingleton<InMemoryIdentityStore>` (dòng 169), `builder.Services.AddSingleton<JwtTokenService>` (dòng 170), `builder.Services.AddHttpClient` (dòng 174), `app.UseCors` (dòng 184), `app.UseAuthentication` (dòng 185), `app.UseRateLimiter` (dòng 186), `app.UseAuthorization` (dòng 187), `app.UseMiddleware<HeaderInjectionMiddleware>` (dòng 188), `app.MapAuthEndpoints` (dòng 191), `app.MapTripAggregationEndpoints` (dòng 194), `app.MapReverseProxy` (dòng 197), `app.MapGet` (dòng 200).

### `Properties/launchSettings.json`

[Mở file nguồn](../src/ApiGateway/Properties/launchSettings.json)

Profile chạy local cho IDE hoặc dotnet run, gồm URL và biến môi trường.

- `$schema`.
- `profiles` gồm `http`, `https`.

### `appsettings.Development.json`

[Mở file nguồn](../src/ApiGateway/appsettings.Development.json)

Cấu hình ghi đè khi chạy trong môi trường Development.

- `Logging` gồm `LogLevel`.

### `appsettings.json`

[Mở file nguồn](../src/ApiGateway/appsettings.json)

Thiết lập nền cho service, đọc từ cấu hình ASP.NET Core.

- `Logging` gồm `LogLevel`.
- `AllowedHosts`.
- `ConnectionStrings` gồm `Redis`.
- `Jwt` gồm `Issuer`, `Audience`, `AccessTokenMinutes`, `RefreshTokenDays`.
- `Cors` gồm `AllowedOrigins`.
- `ReverseProxy` gồm `Routes`, `Clusters`.

## MatchingService

Tính báo giá, tra cứu vị trí, giữ tài xế và đề xuất tài xế cho chuyến. Dữ liệu chính nằm trong MongoDB.

### `Api/.gitkeep`

[Mở file nguồn](../src/MatchingService/Api/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Api/DriverRequestAuthorization.cs`

[Mở file nguồn](../src/MatchingService/Api/DriverRequestAuthorization.cs)

Kiểm tra caller có quyền thao tác tài nguyên mang ID tài xế.

**Kiểu và dữ liệu**

- `DriverRequestAuthorization` (class, dòng 6).

**Hàm và handler**

- **`DriverRequestAuthorization.RequireDriver`** (dòng 9). Kiểm tra role Driver và GUID đã xác thực khớp với tài xế được yêu cầu.
  - Chữ ký `IResult? RequireDriver(HttpContext http, Guid driverId)`.
  - Điều kiện tiêu biểu `callerId is null`, `!http.User.IsInRole("Driver") || callerId != driverId`.
  - Lời gọi trong thân hàm `http.User.AuthenticatedUserId`, `Results.Json`, `ApiResponse<OperationResponse>.Fail`, `http.User.IsInRole`.

### `Api/MatchingEndpoints.cs`

[Mở file nguồn](../src/MatchingService/Api/MatchingEndpoints.cs)

Biên HTTP của báo giá, tìm tài xế, vị trí và trạng thái khả dụng. Có route nội bộ đọc snapshot báo giá.

**Kiểu và dữ liệu**

- `MatchingEndpoints` (class, dòng 7).

**Hàm và handler**

- **`MatchingEndpoints.MapMatchingEndpoints`** (dòng 9). Đăng ký các route và handler của nhóm chức năng này.
  - Chữ ký `IEndpointRouteBuilder MapMatchingEndpoints(this IEndpointRouteBuilder endpoints)`.
  - Điều kiện tiêu biểu `riderId is null`, `quote is null`, `!Guid.TryParse(id, out var driverId)`, `accessError is not null`.
  - Lời gọi trong thân hàm `endpoints.MapGet`, `http.User.AuthenticatedUserId`, `Results.Unauthorized`, `service.GetQuoteAsync`, `Results.NotFound`, `Results.Ok`, `Results.Forbid`, `policy.RequireRole`, `endpoints.MapGroup("/api").RequireAuthorization`, `endpoints.MapGroup`, `group.MapPost`, `.ToString`.
- **`MatchingEndpoints.MapGet "/internal/quotes/{id:guid}"`** (dòng 11). Lấy snapshot báo giá và đối chiếu quyền chủ sở hữu.
  - Điều kiện tiêu biểu `riderId is null`, `quote is null`.
  - Lời gọi trong thân hàm `http.User.AuthenticatedUserId`, `Results.Unauthorized`, `service.GetQuoteAsync`, `Results.NotFound`, `Results.Ok`, `Results.Forbid`.
- **`MatchingEndpoints.MapPost "/matching/quote"`** (dòng 26). Dùng danh tính khách để tạo báo giá và trả chi tiết cước.
  - Điều kiện tiêu biểu `riderId is null`.
  - Lời gọi trong thân hàm `http.User.AuthenticatedUserId`, `.ToString`, `Results.Unauthorized`, `service.CreateQuoteAsync`, `Results.Ok`, `ApiResponse<TripQuoteResponse>.Success`, `Results.BadRequest`, `ApiResponse<TripQuoteResponse>.Fail`, `Results.NotFound`.
- **`MatchingEndpoints.MapPost "/matching/find-drivers"`** (dòng 47). Gửi tọa độ và bộ lọc đến dịch vụ tìm tài xế.
  - Lời gọi trong thân hàm `service.FindNearbyDriversAsync`, `Results.Ok`, `ApiResponse<IReadOnlyList<NearbyDriverDto>>.Success`, `Results.BadRequest`, `ApiResponse<IReadOnlyList<NearbyDriverDto>>.Fail`.
- **`MatchingEndpoints.MapGet "/drivers/{id}/location"`** (dòng 60). Kiểm tra GUID và lấy vị trí mới nhất.
  - Điều kiện tiêu biểu `!Guid.TryParse(id, out var driverId)`.
  - Lời gọi trong thân hàm `Guid.TryParse`, `Results.BadRequest`, `ApiResponse<DriverLocationDto>.Fail`, `service.GetDriverLocationAsync`, `driverId.ToString`, `Results.NotFound`, `Results.Ok`, `ApiResponse<DriverLocationDto>.Success`.
- **`MatchingEndpoints.MapPut "/drivers/{id}/location"`** (dòng 73). Kiểm tra quyền của tài xế trước khi ghi vị trí.
  - Điều kiện tiêu biểu `!Guid.TryParse(id, out var driverId)`, `accessError is not null`.
  - Lời gọi trong thân hàm `Guid.TryParse`, `Results.BadRequest`, `ApiResponse<OperationResponse>.Fail`, `DriverRequestAuthorization.RequireDriver`, `service.UpdateDriverLocationAsync`, `driverId.ToString`, `Results.Ok`, `ApiResponse<OperationResponse>.Success`, `Results.NotFound`.
- **`MatchingEndpoints.MapPut "/drivers/{id}/availability"`** (dòng 97). Kiểm tra quyền rồi đổi trạng thái khả dụng. Trả xung đột trong trường hợp giữ chỗ.
  - Điều kiện tiêu biểu `!Guid.TryParse(id, out var driverId)`, `accessError is not null`.
  - Lời gọi trong thân hàm `Guid.TryParse`, `Results.BadRequest`, `ApiResponse<OperationResponse>.Fail`, `DriverRequestAuthorization.RequireDriver`, `service.UpdateAvailabilityAsync`, `driverId.ToString`, `Results.Ok`, `ApiResponse<OperationResponse>.Success`, `Results.NotFound`, `Results.Conflict`.

### `Application/.gitkeep`

[Mở file nguồn](../src/MatchingService/Application/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Application/Consumers/DriverAvailabilityConsumer.cs`

[Mở file nguồn](../src/MatchingService/Application/Consumers/DriverAvailabilityConsumer.cs)

Đóng lượt ghép tương ứng khi chuyến đổi trạng thái hoặc lượt ghép bị đóng.

**Kiểu và dữ liệu**

- `DriverAvailabilityConsumer` (class, dòng 7) khai báo `IConsumer<MatchingAttemptClosedEvent>, IConsumer<DriverRejectedOfferEvent>, IConsumer<TripCancelledEvent>, IConsumer<TripCompletedEvent>`.
  - Tham số `(DriverMatchingAppService matchingService)`.

**Hàm và handler**

- **`DriverAvailabilityConsumer.Consume`** (dòng 13). Đóng lượt ghép liên quan và giải phóng giữ chỗ qua CloseMatchingAttemptsAsync.
  - Chữ ký `Task Consume(ConsumeContext<MatchingAttemptClosedEvent> context)`.
  - Biểu thức `matchingService.CloseMatchingAttemptsAsync( context.Message.TripId, context.Message.Attempt, context.CancellationToken)`.
- **`DriverAvailabilityConsumer.Consume`** (dòng 17). Đóng lượt ghép liên quan và giải phóng giữ chỗ qua CloseMatchingAttemptsAsync.
  - Chữ ký `Task Consume(ConsumeContext<DriverRejectedOfferEvent> context)`.
  - Biểu thức `matchingService.CloseMatchingAttemptsAsync(context.Message.TripId, 0, context.CancellationToken)`.
- **`DriverAvailabilityConsumer.Consume`** (dòng 20). Đóng lượt ghép liên quan và giải phóng giữ chỗ qua CloseMatchingAttemptsAsync.
  - Chữ ký `Task Consume(ConsumeContext<TripCancelledEvent> context)`.
  - Biểu thức `matchingService.CloseMatchingAttemptsAsync(context.Message.TripId, int.MaxValue, context.CancellationToken)`.
- **`DriverAvailabilityConsumer.Consume`** (dòng 23). Đóng lượt ghép liên quan và giải phóng giữ chỗ qua CloseMatchingAttemptsAsync.
  - Chữ ký `Task Consume(ConsumeContext<TripCompletedEvent> context)`.
  - Biểu thức `matchingService.CloseMatchingAttemptsAsync(context.Message.TripId, int.MaxValue, context.CancellationToken)`.

### `Application/Consumers/RetryMatchingConsumer.cs`

[Mở file nguồn](../src/MatchingService/Application/Consumers/RetryMatchingConsumer.cs)

Nhận lệnh ghép lại qua Kafka và chuyển dữ liệu sự kiện cho dịch vụ ghép.

**Kiểu và dữ liệu**

- `RetryMatchingConsumer` (class, dòng 7) khai báo `IConsumer<RetryMatchingCommand>`.
  - Tham số `(DriverMatchingAppService matchingService)`.

**Hàm và handler**

- **`RetryMatchingConsumer.Consume`** (dòng 9). Chuyển lệnh retry với lượt, hạn và danh sách loại trừ sang MatchTripAsync.
  - Chữ ký `Task Consume(ConsumeContext<RetryMatchingCommand> context)`.
  - Lời gọi trong thân hàm `matchingService.MatchTripAsync`.

### `Application/Consumers/TripRequestedConsumer.cs`

[Mở file nguồn](../src/MatchingService/Application/Consumers/TripRequestedConsumer.cs)

Bắt đầu ghép khi nhận sự kiện chuyến được yêu cầu.

**Kiểu và dữ liệu**

- `TripRequestedConsumer` (class, dòng 7) khai báo `IConsumer<TripRequestedEvent>`.
  - Tham số `(DriverMatchingAppService matchingService)`.

**Hàm và handler**

- **`TripRequestedConsumer.Consume`** (dòng 9). Chuyển dữ liệu yêu cầu mới sang MatchTripAsync.
  - Chữ ký `Task Consume(ConsumeContext<TripRequestedEvent> context)`.
  - Lời gọi trong thân hàm `matchingService.MatchTripAsync`.

### `Application/DTOs/MatchingDtos.cs`

[Mở file nguồn](../src/MatchingService/Application/DTOs/MatchingDtos.cs)

Dữ liệu API cho tìm tài xế, cập nhật GPS, trạng thái khả dụng, báo giá và phong bì kết quả.

**Kiểu và dữ liệu**

- `TripQuoteRequest` (class, dòng 3).
  - `decimal PickupLatitude`.
  - `decimal PickupLongitude`.
  - `decimal DropoffLatitude`.
  - `decimal DropoffLongitude`.
  - `string VehicleType`.
- `PricingBreakdownDto` (record, dòng 12).
  - Tham số `( decimal DistanceCost, decimal TimeCost, decimal SurgeMultiplier, decimal TollFee, decimal DiscountRate, decimal TaxRate)`.
- `TripQuoteResponse` (record, dòng 20).
  - Tham số `( string QuoteId, decimal DistanceKm, int EstimatedDurationMinutes, PricingBreakdownDto PricingBreakdown, decimal TotalFare, DateTime ExpiresAt)`.
- `FindNearbyDriversRequest` (class, dòng 28).
  - `decimal PickupLatitude`.
  - `decimal PickupLongitude`.
  - `string? VehicleType`.
  - `double RadiusKm` có giá trị mặc định hoặc biểu thức `5d`.
  - `int Limit` có giá trị mặc định hoặc biểu thức `5`.
- `NearbyDriverDto` (record, dòng 37).
  - Tham số `( string DriverId, double Latitude, double Longitude, double DistanceKm, double Rating, string VehicleType)`.
- `DriverLocationDto` (record, dòng 45).
  - Tham số `( string DriverId, double Latitude, double Longitude, double? Bearing, double? Speed, DateTime LastLocationUpdatedAt)`.
- `DriverLocationUpdateRequest` (class, dòng 53).
  - `decimal Latitude`.
  - `decimal Longitude`.
  - `double? Bearing`.
  - `double? Speed`.
  - `Guid? ActiveTripId`.
- `DriverAvailabilityUpdateRequest` (class, dòng 62).
  - `bool IsAvailable`.
- `OperationResponse` (record, dòng 67).
  - Tham số `(string Status)`.
- `ApiError` (record, dòng 69).
  - Tham số `(string Code, string Message, string? Field = null)`.
- `ApiResponse` (record, dòng 71).
  - Tham số `( int StatusCode, string Message, T? Data, object? Meta, IReadOnlyList<ApiError>? Errors, string? TraceId)`.

**Hàm và handler**

- **`ApiResponse.Success`** (dòng 79). Đóng gói kết quả thành công của Matching API.
  - Chữ ký `ApiResponse<T> Success(T data, string message, string? traceId = null)`.
  - Biểu thức `new(200, message, data, null, null, traceId)`.
- **`ApiResponse.Fail`** (dòng 82). Tạo phản hồi lỗi hoặc từ chối chuyển trạng thái, tùy lớp khai báo.
  - Chữ ký `ApiResponse<T> Fail(int statusCode, string code, string message, string? field = null, string? traceId = null)`.
  - Biểu thức `new(statusCode, message, default, null, [new ApiError(code, message, field)], traceId)`.

### `Application/Services/DriverMatchingAppService.cs`

[Mở file nguồn](../src/MatchingService/Application/Services/DriverMatchingAppService.cs)

Điều phối ghép tài xế và cập nhật vị trí. Giữ tài xế trong MongoDB trước khi gửi đề xuất qua Kafka.

**Kiểu và dữ liệu**

- `DriverMatchingAppService` (class, dòng 10).
  - Tham số `( IDriverRepository driverRepository, ITopicProducer<string, DriverLocationUpdatedEvent> locationProducer, ITopicProducer<string, MatchingFailedEvent> matchingFailedProducer, ITopicProducer<string, TripOfferProposedEvent> tripOfferProducer, ILogger<DriverMatchingAppService>? logger = null)`.

**Hàm và handler**

- **`DriverMatchingAppService.FindNearbyDriversAsync`** (dòng 17). Kiểm tra tọa độ, bán kính, giới hạn và loại xe. Đọc danh sách khả dụng rồi tính khoảng cách tới từng tài xế để trả DTO.
  - Chữ ký `Task<IReadOnlyList<NearbyDriverDto>> FindNearbyDriversAsync(FindNearbyDriversRequest request, CancellationToken cancellationToken = default)`.
  - Điều kiện tiêu biểu `request.RadiusKm is <= 0 or > 100`, `request.Limit is <= 0 or > 100`, `!string.IsNullOrWhiteSpace(request.VehicleType)`.
  - Lời gọi trong thân hàm `PricingAppService.ValidateCoordinates`, `nameof`, `string.IsNullOrWhiteSpace`, `PricingAppService.ValidateVehicleType`, `driverRepository.FindNearbyAvailableDriversAsync`, `drivers .Where(driver => driver.Location is not null) .Select`, `drivers .Where`, `PricingAppService.HaversineKm`.
- **`DriverMatchingAppService.GetDriverLocationAsync`** (dòng 59). Đọc tài xế và trả vị trí, hướng, tốc độ, thời điểm cập nhật. Trả null nếu thiếu vị trí.
  - Chữ ký `Task<DriverLocationDto?> GetDriverLocationAsync(string driverId, CancellationToken cancellationToken = default)`.
  - Điều kiện tiêu biểu `driver?.Location is null`.
  - Lời gọi trong thân hàm `driverRepository.GetByDriverIdAsync`.
- **`DriverMatchingAppService.UpdateDriverLocationAsync`** (dòng 76). Kiểm tra GPS, hướng và tốc độ, ghi vào kho rồi phát DriverLocationUpdatedEvent nếu có chuyến được truyền vào.
  - Chữ ký `Task<bool> UpdateDriverLocationAsync(string driverId, DriverLocationUpdateRequest request, CancellationToken cancellationToken = default)`.
  - Điều kiện tiêu biểu `request.Bearing is < 0 or >= 360`, `request.Speed is < 0`, `!updated`, `request.ActiveTripId is Guid tripId`.
  - Lời gọi trong thân hàm `PricingAppService.ValidateCoordinates`, `nameof`, `driverRepository.UpdateLocationAsync`, `locationProducer.Produce`, `tripId.ToString`, `Guid.Parse`.
- **`DriverMatchingAppService.UpdateAvailabilityAsync`** (dòng 113). Cập nhật khả dụng của tài xế. Tầng nghiệp vụ phân biệt tài xế đang được giữ với trường hợp không tồn tại.
  - Chữ ký `Task<bool> UpdateAvailabilityAsync(string driverId, bool isAvailable, CancellationToken cancellationToken = default)`.
  - Điều kiện tiêu biểu `updated`, `isAvailable && await driverRepository.ExistsAsync(driverId, cancellationToken)`.
  - Lời gọi trong thân hàm `driverRepository.UpdateAvailabilityAsync`, `driverRepository.ExistsAsync`.
- **`DriverMatchingAppService.MatchTripAsync`** (dòng 129). Bỏ thông điệp cũ thiếu deadline hoặc attempt. Đóng lượt trước, kiểm tra lượt còn hiệu lực, đọc hoặc giữ tài xế, rồi phát đề xuất hoặc thất bại. Đo kết quả và thời gian.
  - Chữ ký `Task MatchTripAsync( Guid tripId, decimal pickupLatitude, decimal pickupLongitude, string vehicleType, IEnumerable<Guid> excludedDriverIds, int attempt, DateTimeOffset deadline, CancellationToken cancellationToken = default)`.
  - Điều kiện tiêu biểu `deadline == default || attempt < 1`, `await IsAttemptClosedAsync(tripKey, attempt, cancellationToken) || deadline <= DateTimeOffset.UtcNow`, `driver is null`, `await IsAttemptClosedAsync(tripKey, attempt, cancellationToken)`, `reservedAttempt < attempt`.
  - Lời gọi trong thân hàm `Stopwatch.GetTimestamp`, `tripId.ToString`, `PricingAppService.ValidateCoordinates`, `PricingAppService.ValidateVehicleType`, `CloseMatchingAttemptsAsync`, `IsAttemptClosedAsync`, `driverRepository.GetReservedDriverAsync`, `excludedDriverIds.Select`, `id.ToString`, `driverRepository.ReserveNearestDriverAsync`, `matchingFailedProducer.Produce`, `driver.ReservedAttempt.GetValueOrDefault`.
- **`DriverMatchingAppService.CloseMatchingAttemptsAsync`** (dòng 203). Ghi mốc đóng và giải phóng các lượt giữ chỗ đến mốc đó.
  - Chữ ký `Task CloseMatchingAttemptsAsync(Guid tripId, int attempt, CancellationToken ct)`.
  - Lời gọi trong thân hàm `tripId.ToString`, `driverRepository.RecordClosedAttemptsAsync`, `driverRepository.ReleaseReservationsThroughAsync`.
- **`DriverMatchingAppService.IsAttemptClosedAsync`** (dòng 210). Đối chiếu mốc đã đóng và dọn giữ chỗ có thể phát sinh đồng thời.
  - Chữ ký `Task<bool> IsAttemptClosedAsync(string tripId, int attempt, CancellationToken ct)`.
  - Điều kiện tiêu biểu `await driverRepository.GetClosedThroughAttemptAsync(tripId, ct) < attempt`.
  - Lời gọi trong thân hàm `driverRepository.GetClosedThroughAttemptAsync`, `driverRepository.ReleaseReservationsThroughAsync`.

### `Application/Services/PricingAppService.cs`

[Mở file nguồn](../src/MatchingService/Application/Services/PricingAppService.cs)

Kiểm tra tọa độ, chọn biểu phí, ghép ba chiến lược tính giá, lưu báo giá và trả kết quả.

**Kiểu và dữ liệu**

- `PricingAppService` (class, dòng 9).
  - Tham số `(IPricingRepository pricingRepository, FareCalculator fareCalculator, IPricingStrategy standardPricing)`.

**Hàm và handler**

- **`PricingAppService.CreateQuoteAsync`** (dòng 11). Kiểm tra đầu vào, đọc biểu phí và surge, chuẩn hóa tọa độ rồi ước tính km và phút. Tính tổng, lưu snapshot có hạn 10 phút và trả chi tiết.
  - Chữ ký `Task<TripQuoteResponse> CreateQuoteAsync(TripQuoteRequest request, string riderId, CancellationToken cancellationToken = default)`.
  - Điều kiện tiêu biểu `pricing is null`.
  - Lời gọi trong thân hàm `ValidateCoordinates`, `ValidateVehicleType`, `pricingRepository.GetActivePricingConfigAsync`, `pricingRepository.GetActiveSurgeZoneAsync`, `TripQuoteSnapshot.NormalizeCoordinate`, `Math.Round`, `CalculateRoadDistanceKm`, `Math.Max`, `Math.Ceiling`, `fareCalculator.Calculate`, `now.AddMinutes`, `Guid.NewGuid().ToString`.
- **`PricingAppService.GetQuoteAsync`** (dòng 89). Tra báo giá bằng ID. Tầng ứng dụng chuyển bản ghi sang snapshot dùng chung sau khi xác nhận ID khách hợp lệ.
  - Chữ ký `Task<TripQuoteSnapshot?> GetQuoteAsync(Guid id, CancellationToken ct)`.
  - Điều kiện tiêu biểu `quote is null || !Guid.TryParse(quote.RiderId, out var riderId)`.
  - Lời gọi trong thân hàm `pricingRepository.GetQuoteAsync`, `id.ToString`, `Guid.TryParse`.
- **`PricingAppService.CalculateRoadDistanceKm`** (dòng 100). Ước tính quãng đường bằng khoảng cách Haversine nhân 1,3.
  - Chữ ký `decimal CalculateRoadDistanceKm(decimal pickupLatitude, decimal pickupLongitude, decimal dropoffLatitude, decimal dropoffLongitude)`.
  - Biểu thức `HaversineKm(pickupLatitude, pickupLongitude, dropoffLatitude, dropoffLongitude) * 1.3m`.
- **`PricingAppService.HaversineKm`** (dòng 103). Tính khoảng cách cung tròn giữa hai tọa độ với bán kính Trái Đất 6371 km.
  - Chữ ký `decimal HaversineKm(decimal latitude1, decimal longitude1, decimal latitude2, decimal longitude2)`.
  - Lời gọi trong thân hàm `DegreesToRadians`, `Math.Pow`, `Math.Sin`, `Math.Cos`, `Math.Clamp`, `Math.Atan2`, `Math.Sqrt`.
- **`PricingAppService.ValidateCoordinates`** (dòng 117). Chặn vĩ độ ngoài khoảng −90 đến 90 hoặc kinh độ ngoài khoảng −180 đến 180.
  - Chữ ký `void ValidateCoordinates(decimal latitude, decimal longitude, string fieldPrefix)`.
  - Điều kiện tiêu biểu `latitude is < -90m or > 90m`, `longitude is < -180m or > 180m`.
- **`PricingAppService.ValidateVehicleType`** (dòng 130). Chỉ chấp nhận Bike, Car4 và Car7.
  - Chữ ký `void ValidateVehicleType(string vehicleType)`.
  - Điều kiện tiêu biểu `vehicleType is not ("Bike" or "Car4" or "Car7")`.
  - Lời gọi trong thân hàm `nameof`.
- **`PricingAppService.DegreesToRadians`** (dòng 138). Đổi độ sang radian để đưa vào hàm lượng giác.
  - Chữ ký `double DegreesToRadians(double degrees)`.
  - Biểu thức `degrees * Math.PI / 180.0`.

### `Dockerfile`

[Mở file nguồn](../src/MatchingService/Dockerfile)

Build image nhiều giai đoạn. Các chỉ thị chọn SDK/runtime, phục hồi phụ thuộc, xuất bản binary và chạy service.

- `FROM mcr.microsoft.com/dotnet/aspnet:10.0.15 AS base`
- `WORKDIR /app`
- `EXPOSE 8080`
- `ENV ASPNETCORE_HTTP_PORTS=8080`
- `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build`
- `WORKDIR /src`
- `COPY ["src/Shared.Contracts/Shared.Contracts.csproj", "src/Shared.Contracts/"]`
- `COPY ["src/Shared.Security/Shared.Security.csproj", "src/Shared.Security/"]`
- `COPY ["src/MatchingService/MatchingService.csproj", "src/MatchingService/"]`
- `COPY ["src/Shared.Messaging/Shared.Messaging.csproj", "src/Shared.Messaging/"]`
- `RUN dotnet restore "src/MatchingService/MatchingService.csproj"`
- `COPY ["src/Shared.Contracts/", "src/Shared.Contracts/"]`
- `COPY ["src/Shared.Security/", "src/Shared.Security/"]`
- `COPY ["src/Shared.Messaging/", "src/Shared.Messaging/"]`
- `COPY ["src/MatchingService/", "src/MatchingService/"]`
- `WORKDIR "/src/src/MatchingService"`
- `RUN dotnet build "MatchingService.csproj" -c Release -o /app/build`
- `FROM build AS publish`
- `RUN dotnet publish "MatchingService.csproj" -c Release -o /app/publish /p:UseAppHost=false`
- `FROM base AS final`
- `WORKDIR /app`
- `COPY --from=publish /app/publish .`
- `ENTRYPOINT ["dotnet", "MatchingService.dll"]`

### `Domain/.gitkeep`

[Mở file nguồn](../src/MatchingService/Domain/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Domain/Entities/Driver.cs`

[Mở file nguồn](../src/MatchingService/Domain/Entities/Driver.cs)

Tài liệu MongoDB của tài xế. Vị trí dùng GeoJSON, thông tin giữ chỗ gắn với mã chuyến và lượt ghép.

**Kiểu và dữ liệu**

- `Driver` (class, dòng 7).
  - `string Id` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string DriverId` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string Name` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string Phone` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `VehicleInfo Vehicle` có giá trị mặc định hoặc biểu thức `new()`.
  - `bool IsActive` có giá trị mặc định hoặc biểu thức `true`.
  - `bool IsAvailable` có giá trị mặc định hoặc biểu thức `true`.
  - `string? ReservedTripId`.
  - `int? ReservedAttempt`.
  - `double Rating` có giá trị mặc định hoặc biểu thức `5.0`.
  - `double? Bearing`.
  - `double? Speed`.
  - `GeoJsonPoint<GeoJson2DGeographicCoordinates>? Location`.
  - `DateTime LastLocationUpdatedAt` có giá trị mặc định hoặc biểu thức `DateTime.UtcNow`.
- `VehicleInfo` (class, dòng 56).
  - `string Make` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string Model` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string LicensePlate` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string Type` có giá trị mặc định hoặc biểu thức `"Bike"`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/MatchingClosure.cs`

[Mở file nguồn](../src/MatchingService/Domain/Entities/MatchingClosure.cs)

Mốc số lượt đã đóng của từng chuyến. Dùng để bỏ qua sự kiện cũ và dọn giữ chỗ muộn.

**Kiểu và dữ liệu**

- `MatchingClosure` (class, dòng 6).
  - `string TripId` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `int ClosedThroughAttempt`.
  - `DateTime ExpiresAt`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/PricingConfig.cs`

[Mở file nguồn](../src/MatchingService/Domain/Entities/PricingConfig.cs)

Định mức chi phí theo loại xe, giảm giá, thuế và thời gian áp dụng.

**Kiểu và dữ liệu**

- `PricingConfig` (class, dòng 6).
  - `string Id` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string VehicleType` có giá trị mặc định hoặc biểu thức `"Bike"`.
  - `decimal BaseDistanceRate` có giá trị mặc định hoặc biểu thức `10000m`.
  - `decimal BaseTimeRate` có giá trị mặc định hoặc biểu thức `1000m`.
  - `decimal BaseTollFee` có giá trị mặc định hoặc biểu thức `0m`.
  - `decimal TaxRate` có giá trị mặc định hoặc biểu thức `0.10m`.
  - `decimal PromoMultiplier` có giá trị mặc định hoặc biểu thức `1.0m`.
  - `bool IsActive` có giá trị mặc định hoặc biểu thức `true`.
  - `DateTime EffectiveFrom` có giá trị mặc định hoặc biểu thức `DateTime.UtcNow`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/SurgeZone.cs`

[Mở file nguồn](../src/MatchingService/Domain/Entities/SurgeZone.cs)

Vùng địa lý có hệ số tăng giá và thời gian áp dụng.

**Kiểu và dữ liệu**

- `SurgeZone` (class, dòng 7).
  - `string Id` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string ZoneName` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `decimal SurgeMultiplier` có giá trị mặc định hoặc biểu thức `1.0m`.
  - `GeoJsonPolygon<GeoJson2DGeographicCoordinates>? Boundary`.
  - `bool IsActive` có giá trị mặc định hoặc biểu thức `true`.
  - `DateTime ExpiresAt`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/TripQuote.cs`

[Mở file nguồn](../src/MatchingService/Domain/Entities/TripQuote.cs)

Báo giá có hạn, lưu dữ liệu đầu vào chuẩn hóa và bảng chi tiết tiền để đối chiếu khi chốt chuyến.

**Kiểu và dữ liệu**

- `TripQuote` (class, dòng 6).
  - `string Id` có giá trị mặc định hoặc biểu thức `Guid.NewGuid().ToString()`.
  - `string RiderId` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string VehicleType` có giá trị mặc định hoặc biểu thức `"Bike"`.
  - `decimal? PickupLatitude`.
  - `decimal? PickupLongitude`.
  - `decimal? DropoffLatitude`.
  - `decimal? DropoffLongitude`.
  - `decimal DistanceKm`.
  - `int EstimatedDurationMinutes`.
  - `PricingBreakdown Breakdown` có giá trị mặc định hoặc biểu thức `new()`.
  - `decimal TotalFare`.
  - `DateTime CreatedAt` có giá trị mặc định hoặc biểu thức `DateTime.UtcNow`.
  - `DateTime ExpiresAt` có giá trị mặc định hoặc biểu thức `DateTime.UtcNow.AddMinutes(10)`.
- `PricingBreakdown` (class, dòng 49).
  - `decimal DistanceCost`.
  - `decimal TimeCost`.
  - `decimal SurgeMultiplier` có giá trị mặc định hoặc biểu thức `1.0m`.
  - `decimal TollFee`.
  - `decimal DiscountRate` có giá trị mặc định hoặc biểu thức `1.0m`.
  - `decimal TaxRate` có giá trị mặc định hoặc biểu thức `0.10m`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Interfaces/IDriverRepository.cs`

[Mở file nguồn](../src/MatchingService/Domain/Interfaces/IDriverRepository.cs)

Hợp đồng lưu vị trí, truy vấn lân cận, giữ tài xế và đóng lượt ghép.

**Kiểu và dữ liệu**

- `IDriverRepository` (interface, dòng 5).

**Hàm và handler**

- **`IDriverRepository.FindNearbyAvailableDriversAsync`** (dòng 7). Truy vấn tài xế khả dụng quanh điểm đón theo bán kính, số lượng và loại xe.
  - Chữ ký `Task<IReadOnlyList<Driver>> FindNearbyAvailableDriversAsync( decimal pickupLatitude, decimal pickupLongitude, double radiusKm, int limit, string? vehicleType, CancellationToken ct = default)`.
- **`IDriverRepository.GetByDriverIdAsync`** (dòng 15). Đọc tài xế theo định danh nghiệp vụ DriverId.
  - Chữ ký `Task<Driver?> GetByDriverIdAsync(string driverId, CancellationToken ct = default)`.
- **`IDriverRepository.UpdateLocationAsync`** (dòng 16). Ghi vị trí GeoJSON, hướng, tốc độ và thời gian cập nhật.
  - Chữ ký `Task<bool> UpdateLocationAsync(string driverId, decimal latitude, decimal longitude, double? bearing, double? speed, DateTime updatedAtUtc, CancellationToken ct = default)`.
- **`IDriverRepository.UpdateAvailabilityAsync`** (dòng 17). Cập nhật khả dụng của tài xế. Tầng nghiệp vụ phân biệt tài xế đang được giữ với trường hợp không tồn tại.
  - Chữ ký `Task<bool> UpdateAvailabilityAsync(string driverId, bool isAvailable, CancellationToken ct = default)`.
- **`IDriverRepository.ExistsAsync`** (dòng 18). Kiểm tra tài xế có trong kho.
  - Chữ ký `Task<bool> ExistsAsync(string driverId, CancellationToken ct = default)`.
- **`IDriverRepository.ReserveNearestDriverAsync`** (dòng 19). Chọn tài xế gần nhất đủ điều kiện và đánh dấu giữ cho chuyến bằng cập nhật MongoDB.
  - Chữ ký `Task<Driver?> ReserveNearestDriverAsync( decimal pickupLatitude, decimal pickupLongitude, string vehicleType, IEnumerable<string> excludedDriverIds, string tripId, int attempt, CancellationToken ct = default)`.
- **`IDriverRepository.GetReservedDriverAsync`** (dòng 27). Tìm tài xế đã được giữ cho chuyến.
  - Chữ ký `Task<Driver?> GetReservedDriverAsync(string tripId, CancellationToken ct = default)`.
- **`IDriverRepository.ReleaseReservationsThroughAsync`** (dòng 28). Dọn giữ chỗ của chuyến tới số lượt chỉ định.
  - Chữ ký `Task ReleaseReservationsThroughAsync(string tripId, int attempt, CancellationToken ct = default)`.
- **`IDriverRepository.RecordClosedAttemptsAsync`** (dòng 29). Lưu mốc lượt đã đóng để chịu được sự kiện đến lặp hoặc sai thứ tự.
  - Chữ ký `Task RecordClosedAttemptsAsync(string tripId, int attempt, CancellationToken ct = default)`.
- **`IDriverRepository.GetClosedThroughAttemptAsync`** (dòng 30). Đọc số lượt lớn nhất đã đóng.
  - Chữ ký `Task<int> GetClosedThroughAttemptAsync(string tripId, CancellationToken ct = default)`.

### `Domain/Interfaces/IPricingRepository.cs`

[Mở file nguồn](../src/MatchingService/Domain/Interfaces/IPricingRepository.cs)

Hợp đồng đọc biểu phí, vùng surge và lưu hoặc lấy báo giá.

**Kiểu và dữ liệu**

- `IPricingRepository` (interface, dòng 5).

**Hàm và handler**

- **`IPricingRepository.GetActivePricingConfigAsync`** (dòng 7). Lấy biểu phí có hiệu lực ở thời điểm yêu cầu cho loại xe.
  - Chữ ký `Task<PricingConfig?> GetActivePricingConfigAsync(string vehicleType, DateTime asOfUtc, CancellationToken ct = default)`.
- **`IPricingRepository.GetActiveSurgeZoneAsync`** (dòng 8). Tìm vùng surge áp dụng tại tọa độ và thời điểm yêu cầu.
  - Chữ ký `Task<SurgeZone?> GetActiveSurgeZoneAsync(decimal latitude, decimal longitude, DateTime asOfUtc, CancellationToken ct = default)`.
- **`IPricingRepository.SaveQuoteAsync`** (dòng 9). Lưu snapshot báo giá cho bước đối chiếu sau đó.
  - Chữ ký `Task SaveQuoteAsync(TripQuote quote, CancellationToken ct = default)`.
- **`IPricingRepository.GetQuoteAsync`** (dòng 10). Tra báo giá bằng ID. Tầng ứng dụng chuyển bản ghi sang snapshot dùng chung sau khi xác nhận ID khách hợp lệ.
  - Chữ ký `Task<TripQuote?> GetQuoteAsync(string id, CancellationToken ct = default)`.

### `Domain/Pricing/FareCalculator.cs`

[Mở file nguồn](../src/MatchingService/Domain/Pricing/FareCalculator.cs)

Điểm gọi chiến lược tính giá và xử lý kết quả tính cước.

**Kiểu và dữ liệu**

- `FareCalculator` (class, dòng 3).

**Hàm và handler**

- **`FareCalculator.Calculate`** (dòng 5). Tính giá qua strategy được truyền vào, làm tròn về đơn vị nguyên và báo lỗi nếu kết quả âm.
  - Chữ ký `decimal Calculate(PricingContext context, IPricingStrategy strategy)`.
  - Điều kiện tiêu biểu `price < 0`.
  - Lời gọi trong thân hàm `Math.Round`, `strategy.GetPrice`.

### `Domain/Pricing/IPricingStrategy.cs`

[Mở file nguồn](../src/MatchingService/Domain/Pricing/IPricingStrategy.cs)

Hợp đồng tính giá và dữ liệu đầu vào chung cho các chiến lược.

**Kiểu và dữ liệu**

- `PricingContext` (record, dòng 3).
  - Tham số `( decimal DistanceKm, int DurationMinutes, decimal BaseDistanceRate, decimal BaseTimeRate, decimal SurgeMultiplier, decimal TollFee, decimal PromoMultiplier, decimal TaxRate)`.
- `IPricingStrategy` (interface, dòng 13).

**Hàm và handler**

- **`IPricingStrategy.GetPrice`** (dòng 15). Khai báo phép tính nhận PricingContext và trả giá.
  - Chữ ký `decimal GetPrice(PricingContext context)`.

### `Domain/Pricing/PromoTaxPricingStrategy.cs`

[Mở file nguồn](../src/MatchingService/Domain/Pricing/PromoTaxPricingStrategy.cs)

Lớp bọc chiến lược giá để áp khuyến mãi và thuế.

**Kiểu và dữ liệu**

- `PromoTaxPricingStrategy` (class, dòng 3) khai báo `IPricingStrategy`.
  - Tham số `(IPricingStrategy basePricing)`.

Trường và hằng số khai báo trực tiếp `_basePricing = basePricing`.

**Hàm và handler**

- **`PromoTaxPricingStrategy.GetPrice`** (dòng 7). Nhân giá bên trong với hệ số khuyến mãi và (1 + thuế suất).
  - Chữ ký `decimal GetPrice(PricingContext context)`.
  - Biểu thức `_basePricing.GetPrice(context) * context.PromoMultiplier * (1m + context.TaxRate)`.

### `Domain/Pricing/StandardPricingStrategy.cs`

[Mở file nguồn](../src/MatchingService/Domain/Pricing/StandardPricingStrategy.cs)

Chiến lược giá cơ bản dựa trên số km và số phút.

**Kiểu và dữ liệu**

- `StandardPricingStrategy` (class, dòng 3) khai báo `IPricingStrategy`.

**Hàm và handler**

- **`StandardPricingStrategy.GetPrice`** (dòng 5). Cộng tiền theo số km và số phút.
  - Chữ ký `decimal GetPrice(PricingContext context)`.
  - Biểu thức `(context.BaseDistanceRate * context.DistanceKm) + (context.BaseTimeRate * context.DurationMinutes)`.

### `Domain/Pricing/SurgePricingStrategy.cs`

[Mở file nguồn](../src/MatchingService/Domain/Pricing/SurgePricingStrategy.cs)

Lớp bọc chiến lược giá để nhân hệ số surge rồi cộng phụ phí.

**Kiểu và dữ liệu**

- `SurgePricingStrategy` (class, dòng 3) khai báo `IPricingStrategy`.
  - Tham số `(IPricingStrategy basePricing)`.

Trường và hằng số khai báo trực tiếp `_basePricing = basePricing`.

**Hàm và handler**

- **`SurgePricingStrategy.GetPrice`** (dòng 7). Nhân giá chiến lược bên trong với hệ số surge rồi cộng phụ phí.
  - Chữ ký `decimal GetPrice(PricingContext context)`.
  - Biểu thức `(_basePricing.GetPrice(context) * context.SurgeMultiplier) + context.TollFee`.

### `Infrastructure/.gitkeep`

[Mở file nguồn](../src/MatchingService/Infrastructure/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Infrastructure/Data/MongoDbContext.cs`

[Mở file nguồn](../src/MatchingService/Infrastructure/Data/MongoDbContext.cs)

Mở database MongoDB, cung cấp các collection và khai báo chỉ mục.

**Kiểu và dữ liệu**

- `MongoDbContext` (class, dòng 6).
  - `IMongoDatabase Database` có giá trị mặc định hoặc biểu thức `_database`.
  - `IMongoCollection<Driver> Drivers` có giá trị mặc định hoặc biểu thức `_database.GetCollection<Driver>("Drivers")`.
  - `IMongoCollection<PricingConfig> PricingConfigs` có giá trị mặc định hoặc biểu thức `_database.GetCollection<PricingConfig>("PricingConfigs")`.
  - `IMongoCollection<SurgeZone> SurgeZones` có giá trị mặc định hoặc biểu thức `_database.GetCollection<SurgeZone>("SurgeZones")`.
  - `IMongoCollection<TripQuote> TripQuotes` có giá trị mặc định hoặc biểu thức `_database.GetCollection<TripQuote>("TripQuotes")`.
  - `IMongoCollection<MatchingClosure> MatchingClosures` có giá trị mặc định hoặc biểu thức `_database.GetCollection<MatchingClosure>("CancelledTrips")`.

**Hàm và handler**

- **`MongoDbContext.MongoDbContext`** (dòng 10). Mở kết nối MongoDB và chọn database theo cấu hình.
  - Chữ ký `MongoDbContext(IConfiguration configuration)`.
  - Lời gọi trong thân hàm `configuration.GetConnectionString`, `client.GetDatabase`.
- **`MongoDbContext.InitializeIndexesAsync`** (dòng 33). Khai báo và tạo chỉ mục cho truy vấn và ràng buộc MongoDB.
  - Chữ ký `Task InitializeIndexesAsync(CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `Builders<Driver>.IndexKeys.Geo2DSphere`, `Drivers.Indexes.CreateOneAsync`, `Builders<Driver>.IndexKeys.Ascending`, `Builders<Driver>.IndexKeys .Ascending(d => d.IsActive) .Ascending(d => d.IsAvailable) .Ascending`, `Builders<Driver>.IndexKeys .Ascending(d => d.IsActive) .Ascending`, `Builders<Driver>.IndexKeys .Ascending`, `Builders<Driver>.Filter.Type`, `Builders<SurgeZone>.IndexKeys.Geo2DSphere`, `SurgeZones.Indexes.CreateOneAsync`, `Builders<TripQuote>.IndexKeys.Ascending`, `TripQuotes.Indexes.CreateOneAsync`, `Builders<PricingConfig>.IndexKeys .Ascending(p => p.VehicleType) .Ascending`.

### `Infrastructure/Data/MongoDbSeeder.cs`

[Mở file nguồn](../src/MatchingService/Infrastructure/Data/MongoDbSeeder.cs)

Tạo dữ liệu mẫu cho biểu phí, vùng tăng giá và tài xế.

**Kiểu và dữ liệu**

- `MongoDbSeeder` (class, dòng 7).
  - Tham số `(MongoDbContext mongoContext)`.

**Hàm và handler**

- **`MongoDbSeeder.SeedAsync`** (dòng 9). Chuẩn bị dữ liệu ban đầu.
  - Chữ ký `Task SeedAsync(CancellationToken cancellationToken = default)`.
  - Lời gọi trong thân hàm `SeedPricingConfigsAsync`, `SeedSurgeZoneAsync`, `SeedDriversAsync`.
- **`MongoDbSeeder.SeedPricingConfigsAsync`** (dòng 16). Thêm biểu phí mẫu khi cần.
  - Chữ ký `Task SeedPricingConfigsAsync(CancellationToken cancellationToken)`.
  - Lời gọi trong thân hàm `Builders<PricingConfig>.Update .SetOnInsert`, `mongoContext.PricingConfigs.UpdateOneAsync`.
- **`MongoDbSeeder.SeedSurgeZoneAsync`** (dòng 45). Chuẩn bị vùng tăng giá mẫu.
  - Chữ ký `Task SeedSurgeZoneAsync(CancellationToken cancellationToken)`.
  - Lời gọi trong thân hàm `GeoJson.Polygon<GeoJson2DGeographicCoordinates>`, `DateTime.UtcNow.AddYears`, `Builders<SurgeZone>.Update .SetOnInsert(z => z.SurgeMultiplier, zone.SurgeMultiplier) .SetOnInsert`, `Builders<SurgeZone>.Update .SetOnInsert`, `mongoContext.SurgeZones.UpdateOneAsync`.
- **`MongoDbSeeder.SeedDriversAsync`** (dòng 77). Chuẩn bị bản ghi tài xế mẫu và vị trí ban đầu.
  - Chữ ký `Task SeedDriversAsync(CancellationToken cancellationToken)`.
  - Lời gọi trong thân hàm `Point`, `Builders<Driver>.Update .Set(d => d.Name, driver.Name) .Set`, `Builders<Driver>.Update .Set`, `mongoContext.Drivers.UpdateOneAsync`.
- **`MongoDbSeeder.Point`** (dòng 106). Tạo điểm GeoJSON theo thứ tự kinh độ rồi vĩ độ.
  - Chữ ký `GeoJsonPoint<GeoJson2DGeographicCoordinates> Point(double longitude, double latitude)`.
  - Biểu thức `GeoJson.Point(GeoJson.Geographic(longitude, latitude))`.

### `Infrastructure/Repositories/CachedPricingRepository.cs`

[Mở file nguồn](../src/MatchingService/Infrastructure/Repositories/CachedPricingRepository.cs)

Bọc kho báo giá để giảm truy vấn lặp bằng cache. Các thao tác không cache được chuyển cho kho gốc.

**Kiểu và dữ liệu**

- `CachedPricingRepository` (class, dòng 9) khai báo `IPricingRepository`.

Trường và hằng số khai báo trực tiếp `PricingConfigKeyPrefix = "matching:pricing:config:"`, `SurgeZoneKeyPrefix = "matching:surge:"`, `QuoteKeyPrefix = "matching:quote:"`.

**Hàm và handler**

- **`CachedPricingRepository.CachedPricingRepository`** (dòng 19). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `CachedPricingRepository( IPricingRepository innerRepository, IDistributedCache cache, ILogger<CachedPricingRepository> logger)`.
- **`CachedPricingRepository.GetActivePricingConfigAsync`** (dòng 29). Lấy biểu phí có hiệu lực ở thời điểm yêu cầu cho loại xe.
  - Chữ ký `Task<PricingConfig?> GetActivePricingConfigAsync(string vehicleType, DateTime asOfUtc, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `!string.IsNullOrEmpty(cachedData)`, `config is not null`.
  - Lời gọi trong thân hàm `_cache.GetStringAsync`, `string.IsNullOrEmpty`, `_logger.LogInformation`, `JsonSerializer.Deserialize<PricingConfig>`, `_innerRepository.GetActivePricingConfigAsync`, `_cache.SetStringAsync`, `JsonSerializer.Serialize`, `TimeSpan.FromMinutes`.
- **`CachedPricingRepository.GetActiveSurgeZoneAsync`** (dòng 59). Tìm vùng surge áp dụng tại tọa độ và thời điểm yêu cầu.
  - Chữ ký `Task<SurgeZone?> GetActiveSurgeZoneAsync(decimal latitude, decimal longitude, DateTime asOfUtc, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `!string.IsNullOrEmpty(cachedData)`, `zone is not null`.
  - Lời gọi trong thân hàm `Math.Round`, `_cache.GetStringAsync`, `string.IsNullOrEmpty`, `_logger.LogInformation`, `JsonSerializer.Deserialize<SurgeZone>`, `_innerRepository.GetActiveSurgeZoneAsync`, `_cache.SetStringAsync`, `JsonSerializer.Serialize`, `TimeSpan.FromMinutes`.
- **`CachedPricingRepository.SaveQuoteAsync`** (dòng 94). Lưu snapshot báo giá cho bước đối chiếu sau đó.
  - Chữ ký `Task SaveQuoteAsync(TripQuote quote, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_innerRepository.SaveQuoteAsync`, `_cache.SetStringAsync`, `JsonSerializer.Serialize`, `TimeSpan.FromMinutes`.
- **`CachedPricingRepository.GetQuoteAsync`** (dòng 111). Tra báo giá bằng ID. Tầng ứng dụng chuyển bản ghi sang snapshot dùng chung sau khi xác nhận ID khách hợp lệ.
  - Chữ ký `Task<TripQuote?> GetQuoteAsync(string id, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_cache.GetStringAsync`, `_innerRepository.GetQuoteAsync`, `JsonSerializer.Deserialize<TripQuote>`.

### `Infrastructure/Repositories/DriverRepository.cs`

[Mở file nguồn](../src/MatchingService/Infrastructure/Repositories/DriverRepository.cs)

Truy vấn địa lý và cập nhật nguyên tử tài liệu tài xế trong MongoDB.

**Kiểu và dữ liệu**

- `DriverRepository` (class, dòng 9) khai báo `IDriverRepository`.
  - Tham số `(MongoDbContext mongoContext)`.

**Hàm và handler**

- **`DriverRepository.FindNearbyAvailableDriversAsync`** (dòng 11). Truy vấn tài xế khả dụng quanh điểm đón theo bán kính, số lượng và loại xe.
  - Chữ ký `Task<IReadOnlyList<Driver>> FindNearbyAvailableDriversAsync( decimal pickupLatitude, decimal pickupLongitude, double radiusKm, int limit, string? vehicleType, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `!string.IsNullOrWhiteSpace(vehicleType)`.
  - Lời gọi trong thân hàm `GeoJson.Point`, `GeoJson.Geographic`, `Builders<Driver>.Filter.Eq`, `Builders<Driver>.Filter.NearSphere`, `string.IsNullOrWhiteSpace`, `filters.Add`, `mongoContext.Drivers.Find(Builders<Driver>.Filter.And(filters)) .Limit(limit) .ToListAsync`, `mongoContext.Drivers.Find(Builders<Driver>.Filter.And(filters)) .Limit`, `mongoContext.Drivers.Find`, `Builders<Driver>.Filter.And`.
- **`DriverRepository.GetByDriverIdAsync`** (dòng 37). Đọc tài xế theo định danh nghiệp vụ DriverId.
  - Chữ ký `Task<Driver?> GetByDriverIdAsync(string driverId, CancellationToken ct = default)`.
  - Biểu thức `await mongoContext.Drivers.Find(d => d.DriverId == driverId).FirstOrDefaultAsync(ct)`.
- **`DriverRepository.UpdateLocationAsync`** (dòng 40). Ghi vị trí GeoJSON, hướng, tốc độ và thời gian cập nhật.
  - Chữ ký `Task<bool> UpdateLocationAsync(string driverId, decimal latitude, decimal longitude, double? bearing, double? speed, DateTime updatedAtUtc, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `Builders<Driver>.Update .Set`, `GeoJson.Point`, `GeoJson.Geographic`, `mongoContext.Drivers.UpdateOneAsync`.
- **`DriverRepository.UpdateAvailabilityAsync`** (dòng 52). Cập nhật khả dụng của tài xế. Tầng nghiệp vụ phân biệt tài xế đang được giữ với trường hợp không tồn tại.
  - Chữ ký `Task<bool> UpdateAvailabilityAsync(string driverId, bool isAvailable, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `isAvailable`.
  - Lời gọi trong thân hàm `Builders<Driver>.Filter.Eq`, `Builders<Driver>.Update .Set(driver => driver.IsAvailable, isAvailable) .Set`, `Builders<Driver>.Update .Set`, `mongoContext.Drivers.UpdateOneAsync`.
- **`DriverRepository.ExistsAsync`** (dòng 72). Kiểm tra tài xế có trong kho.
  - Chữ ký `Task<bool> ExistsAsync(string driverId, CancellationToken ct = default)`.
  - Biểu thức `await mongoContext.Drivers.Find(driver => driver.DriverId == driverId).AnyAsync(ct)`.
- **`DriverRepository.ReserveNearestDriverAsync`** (dòng 75). Chọn tài xế gần nhất đủ điều kiện và đánh dấu giữ cho chuyến bằng cập nhật MongoDB.
  - Chữ ký `Task<Driver?> ReserveNearestDriverAsync( decimal pickupLatitude, decimal pickupLongitude, string vehicleType, IEnumerable<string> excludedDriverIds, string tripId, int attempt, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `reserved is not null`.
  - Lời gọi trong thân hàm `GeoJson.Point`, `GeoJson.Geographic`, `Builders<Driver>.Filter.Where`, `Builders<Driver>.Filter.Nin`, `Builders<Driver>.Filter.NearSphere`, `Builders<Driver>.Update .Set(driver => driver.ReservedTripId, tripId) .Set`, `Builders<Driver>.Update .Set`, `mongoContext.Drivers.Find(nearby).Project(driver => driver.DriverId).ToCursorAsync`, `mongoContext.Drivers.Find(nearby).Project`, `mongoContext.Drivers.Find`, `candidates.MoveNextAsync`, `mongoContext.Drivers.FindOneAndUpdateAsync`.
- **`DriverRepository.GetReservedDriverAsync`** (dòng 119). Tìm tài xế đã được giữ cho chuyến.
  - Chữ ký `Task<Driver?> GetReservedDriverAsync(string tripId, CancellationToken ct = default)`.
  - Biểu thức `await mongoContext.Drivers.Find(driver => driver.ReservedTripId == tripId).FirstOrDefaultAsync(ct)`.
- **`DriverRepository.ReleaseReservationsThroughAsync`** (dòng 122). Dọn giữ chỗ của chuyến tới số lượt chỉ định.
  - Chữ ký `Task ReleaseReservationsThroughAsync(string tripId, int attempt, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `Builders<Driver>.Update .Set(driver => driver.ReservedTripId, null) .Set`, `Builders<Driver>.Update .Set`, `mongoContext.Drivers.UpdateManyAsync`, `release.Set`.
- **`DriverRepository.RecordClosedAttemptsAsync`** (dòng 137). Lưu mốc lượt đã đóng để chịu được sự kiện đến lặp hoặc sai thứ tự.
  - Chữ ký `Task RecordClosedAttemptsAsync(string tripId, int attempt, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `Builders<MatchingClosure>.Update .Max(trip => trip.ClosedThroughAttempt, attempt) .Max`, `Builders<MatchingClosure>.Update .Max`, `DateTime.UtcNow.AddDays`, `mongoContext.MatchingClosures.UpdateOneAsync`.
- **`DriverRepository.GetClosedThroughAttemptAsync`** (dòng 146). Đọc số lượt lớn nhất đã đóng.
  - Chữ ký `Task<int> GetClosedThroughAttemptAsync(string tripId, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `mongoContext.MatchingClosures.Find(trip => trip.TripId == tripId).FirstOrDefaultAsync`, `mongoContext.MatchingClosures.Find`.

### `Infrastructure/Repositories/PricingRepository.cs`

[Mở file nguồn](../src/MatchingService/Infrastructure/Repositories/PricingRepository.cs)

Kho MongoDB cho biểu phí đang hiệu lực, vùng surge và báo giá.

**Kiểu và dữ liệu**

- `PricingRepository` (class, dòng 9) khai báo `IPricingRepository`.
  - Tham số `(MongoDbContext mongoContext)`.

**Hàm và handler**

- **`PricingRepository.GetActivePricingConfigAsync`** (dòng 11). Lấy biểu phí có hiệu lực ở thời điểm yêu cầu cho loại xe.
  - Chữ ký `Task<PricingConfig?> GetActivePricingConfigAsync(string vehicleType, DateTime asOfUtc, CancellationToken ct = default)`.
  - Biểu thức `await mongoContext.PricingConfigs .Find(p => p.VehicleType == vehicleType && p.IsActive && p.EffectiveFrom <= asOfUtc) .SortByDescending(p => p.EffectiveFrom) .FirstOrDefaultAsync(ct)`.
- **`PricingRepository.GetActiveSurgeZoneAsync`** (dòng 17). Tìm vùng surge áp dụng tại tọa độ và thời điểm yêu cầu.
  - Chữ ký `Task<SurgeZone?> GetActiveSurgeZoneAsync(decimal latitude, decimal longitude, DateTime asOfUtc, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `GeoJson.Point`, `GeoJson.Geographic`, `Builders<SurgeZone>.Filter.And`, `Builders<SurgeZone>.Filter.Eq`, `Builders<SurgeZone>.Filter.Gt`, `Builders<SurgeZone>.Filter.GeoIntersects`, `mongoContext.SurgeZones.Find(zoneFilter).FirstOrDefaultAsync`, `mongoContext.SurgeZones.Find`.
- **`PricingRepository.SaveQuoteAsync`** (dòng 28). Lưu snapshot báo giá cho bước đối chiếu sau đó.
  - Chữ ký `Task SaveQuoteAsync(TripQuote quote, CancellationToken ct = default)`.
  - Biểu thức `mongoContext.TripQuotes.InsertOneAsync(quote, cancellationToken: ct)`.
- **`PricingRepository.GetQuoteAsync`** (dòng 31). Tra báo giá bằng ID. Tầng ứng dụng chuyển bản ghi sang snapshot dùng chung sau khi xác nhận ID khách hợp lệ.
  - Chữ ký `Task<TripQuote?> GetQuoteAsync(string id, CancellationToken ct = default)`.
  - Biểu thức `await mongoContext.TripQuotes.Find(quote => quote.Id == id).FirstOrDefaultAsync(ct)`.

### `MatchingService.csproj`

[Mở file nguồn](../src/MatchingService/MatchingService.csproj)

Cấu hình biên dịch và các phụ thuộc của project.

- SDK `Microsoft.NET.Sdk.Web`, framework `net10.0`.
- Gói NuGet `Microsoft.Extensions.Caching.StackExchangeRedis` phiên bản `10.0.14`.
- Gói NuGet `Microsoft.AspNetCore.OpenApi` phiên bản `10.0.12`.
- Gói NuGet `MongoDB.Driver` phiên bản `3.12.0`.
- Gói NuGet `OpenTelemetry.Extensions.Hosting` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Instrumentation.AspNetCore` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Instrumentation.Http` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Exporter.Console` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Exporter.OpenTelemetryProtocol` phiên bản `1.21.0`.
- Project tham chiếu `../Shared.Contracts/Shared.Contracts.csproj`.
- Project tham chiếu `../Shared.Security/Shared.Security.csproj`.
- Project tham chiếu `../Shared.Messaging/Shared.Messaging.csproj`.

### `MatchingService.http`

[Mở file nguồn](../src/MatchingService/MatchingService.http)

Mẫu gọi HTTP để chạy từ IDE. Biến đầu file thiết lập địa chỉ service. Các request minh họa thao tác sau.

- `POST {{MatchingService_HostAddress}}/api/matching/quote`
- `POST {{MatchingService_HostAddress}}/api/matching/find-drivers`
- `GET {{MatchingService_HostAddress}}/api/drivers/22222222-2222-2222-2222-222222222222/location`
- `PUT {{MatchingService_HostAddress}}/api/drivers/22222222-2222-2222-2222-222222222222/location`
- `PUT {{MatchingService_HostAddress}}/api/drivers/22222222-2222-2222-2222-222222222222/availability`

### `Program.cs`

[Mở file nguồn](../src/MatchingService/Program.cs)

Nối xác thực, Redis, MongoDB, các chiến lược giá và dịch vụ ghép. Đăng ký Kafka, tạo index và seed trước khi mở API.

**Hàm và handler**

- **`RetryMatching`** (dòng 104). Khai báo cấu hình thử lại dùng cho consumer ghép tài xế.
  - Chữ ký `void RetryMatching(IRetryConfigurator retry)`.
  - Biểu thức `retry.Interval(3, TimeSpan.FromSeconds(1))`.
- **`MapGet "/"`** (dòng 129). Trả HTTP 200 kèm tên service và trạng thái Running.
  - Biểu thức `Results.Ok(new { Service = "MatchingService", Status = "Running" })`.

Các điểm đăng ký trực tiếp `builder.Services.AddSwiftRideAuthentication` (dòng 18), `builder.Services.AddOpenTelemetry` (dòng 23), `builder.Services.AddOpenApi` (dòng 44), `builder.Services.AddStackExchangeRedisCache` (dòng 49), `builder.Services.AddSingleton<MongoDbContext>` (dòng 56), `builder.Services.AddSingleton<MongoDbSeeder>` (dòng 57), `builder.Services.AddSingleton<FareCalculator>` (dòng 58), `builder.Services.AddTransient<IPricingStrategy, StandardPricingStrategy>` (dòng 59), `builder.Services.AddScoped<PricingRepository>` (dòng 62), `builder.Services.AddScoped<IPricingRepository>` (dòng 63), `builder.Services.AddScoped<IDriverRepository, DriverRepository>` (dòng 69), `builder.Services.AddScoped<PricingAppService>` (dòng 70), `builder.Services.AddScoped<DriverMatchingAppService>` (dòng 71), `builder.Services.AddSwiftRideKafka` (dòng 73), `app.UseHttpsRedirection` (dòng 125), `app.UseAuthentication` (dòng 126), `app.UseAuthorization` (dòng 127), `app.MapGet` (dòng 129), `app.MapMatchingEndpoints` (dòng 130).

### `Properties/launchSettings.json`

[Mở file nguồn](../src/MatchingService/Properties/launchSettings.json)

Profile chạy local cho IDE hoặc dotnet run, gồm URL và biến môi trường.

- `$schema`
- `profiles`
- `http`
- `commandName`
- `dotnetRunMessages`
- `launchBrowser`
- `applicationUrl`
- `environmentVariables`
- `ASPNETCORE_ENVIRONMENT`
- `https`

### `appsettings.Development.json`

[Mở file nguồn](../src/MatchingService/appsettings.Development.json)

Cấu hình ghi đè khi chạy trong môi trường Development.

- `Logging` gồm `LogLevel`.

### `appsettings.json`

[Mở file nguồn](../src/MatchingService/appsettings.json)

Thiết lập nền cho service, đọc từ cấu hình ASP.NET Core.

- `Logging` gồm `LogLevel`.
- `AllowedHosts`.
- `MongoDbSettings` gồm `ConnectionString`, `DatabaseName`.
- `ConnectionStrings` gồm `Redis`.

## PaymentService

Thu cước, quản lý ví/token, ghi sổ kép và hoàn tiền. PostgreSQL giữ dữ liệu thanh toán, Redis hỗ trợ idempotency.

### `Api/.gitkeep`

[Mở file nguồn](../src/PaymentService/Api/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Api/PaymentEndpoints.cs`

[Mở file nguồn](../src/PaymentService/Api/PaymentEndpoints.cs)

Biên HTTP của thanh toán, hoàn tiền, token và tài khoản. Handler chuyển yêu cầu sang tầng phân quyền và nghiệp vụ.

**Kiểu và dữ liệu**

- `PaymentEndpoints` (class, dòng 12).

**Hàm và handler**

- **`PaymentEndpoints.MapPaymentEndpoints`** (dòng 14). Đăng ký các route và handler của nhóm chức năng này.
  - Chữ ký `IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)`.
  - Lời gọi trong thân hàm `app.MapGroup("/api").RequireAuthorization`, `app.MapGroup`, `api.MapPost`, `http.Request.Headers["X-Idempotency-Key"].ToString`, `access.AuthorizeProcessAsync`, `http.Request.Headers.Authorization.ToString`, `service.ProcessPaymentAsync`, `Results.Ok`, `ApiResponse<PaymentResponse>.Ok`, `access.AuthorizeRefundAsync`, `service.RefundAsync`, `ApiResponse<RefundPaymentResponse>.Ok`.
- **`PaymentEndpoints.MapPost "/payments/process"`** (dòng 18). Đọc khóa chống xử lý lặp, đối chiếu chuyến và gọi xử lý thanh toán.
  - Lời gọi trong thân hàm `http.Request.Headers["X-Idempotency-Key"].ToString`, `access.AuthorizeProcessAsync`, `http.Request.Headers.Authorization.ToString`, `service.ProcessPaymentAsync`, `Results.Ok`, `ApiResponse<PaymentResponse>.Ok`.
- **`PaymentEndpoints.MapPost "/payments/{transactionId:guid}/refund"`** (dòng 33). Xác minh quyền hoàn tiền trước khi gọi nghiệp vụ.
  - Lời gọi trong thân hàm `access.AuthorizeRefundAsync`, `http.Request.Headers.Authorization.ToString`, `service.RefundAsync`, `Results.Ok`, `ApiResponse<RefundPaymentResponse>.Ok`.
- **`PaymentEndpoints.MapPost "/payment-tokens"`** (dòng 48). Tạo token thuộc người gọi và trả HTTP 201.
  - Lời gọi trong thân hàm `service.CreateTokenAsync`, `PaymentRequestAuthorization.RequireUser`, `Results.Created`, `ApiResponse<PaymentTokenDto>.Created`.
- **`PaymentEndpoints.MapGet "/payment-tokens"`** (dòng 61). Lấy token của người gọi.
  - Lời gọi trong thân hàm `service.GetTokensAsync`, `PaymentRequestAuthorization.RequireUser`, `Results.Ok`, `ApiResponse<List<PaymentTokenDto>>.Ok`.
- **`PaymentEndpoints.MapGet "/accounts/{ownerId:guid}"`** (dòng 72). Kiểm tra quyền và trả thông tin tài khoản.
  - Lời gọi trong thân hàm `PaymentRequestAuthorization.RequireAccountAccess`, `service.GetAccountAsync`, `Results.Ok`, `ApiResponse<AccountDto>.Ok`.

### `Api/PaymentExceptionHandler.cs`

[Mở file nguồn](../src/PaymentService/Api/PaymentExceptionHandler.cs)

Chuyển ngoại lệ thanh toán thành HTTP response có mã lỗi phù hợp.

**Kiểu và dữ liệu**

- `PaymentExceptionHandler` (class, dòng 10) khai báo `IExceptionHandler`.

**Hàm và handler**

- **`PaymentExceptionHandler.PaymentExceptionHandler`** (dòng 14). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `PaymentExceptionHandler(ILogger<PaymentExceptionHandler> logger)`.
- **`PaymentExceptionHandler.TryHandleAsync`** (dòng 19). Phân loại ngoại lệ, chọn HTTP status và ghi phong bì lỗi cho client.
  - Chữ ký `ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)`.
  - Điều kiện tiêu biểu `statusCode >= 500`.
  - Lời gọi trong thân hàm `ex.Message.StartsWith`, `_logger.LogError`, `httpContext.Response.WriteAsJsonAsync`, `ApiResponse<object>.Fail`.

### `Api/PaymentRequestAuthorization.cs`

[Mở file nguồn](../src/PaymentService/Api/PaymentRequestAuthorization.cs)

Kiểm tra danh tính, quyền thao tác và đối chiếu dữ liệu chuyến trước khi xử lý tiền.

**Kiểu và dữ liệu**

- `PaymentRequestAuthorization` (class, dòng 10).
  - Tham số `(ITripSnapshotClient trips, IPaymentRepository payments)`.

**Hàm và handler**

- **`PaymentRequestAuthorization.RequireUser`** (dòng 12). Lấy GUID người dùng từ principal, báo lỗi nếu thiếu danh tính hợp lệ.
  - Chữ ký `Guid RequireUser(ClaimsPrincipal caller)`.
  - Biểu thức `caller.AuthenticatedUserId() ?? throw new PaymentException(ErrorCodes.Unauthorized, 401, "Thieu danh tinh da xac thuc.")`.
- **`PaymentRequestAuthorization.RequireAccountAccess`** (dòng 16). Đối chiếu quyền caller với chủ tài khoản.
  - Chữ ký `void RequireAccountAccess(ClaimsPrincipal caller, Guid ownerId)`.
  - Điều kiện tiêu biểu `id != ownerId && !caller.IsInRole("Admin")`.
  - Lời gọi trong thân hàm `RequireUser`, `caller.IsInRole`, `Forbidden`.
- **`PaymentRequestAuthorization.AuthorizeProcessAsync`** (dòng 23). Đọc snapshot chuyến và đối chiếu danh tính cùng dữ liệu thanh toán trước khi chuyển request cho nghiệp vụ.
  - Chữ ký `Task<ProcessPaymentRequest> AuthorizeProcessAsync( ClaimsPrincipal caller, string authorization, ProcessPaymentRequest request, CancellationToken ct)`.
  - Điều kiện tiêu biểu `!caller.IsInRole("Rider")`, `trip.RiderId != userId`, `trip.Status != 5 || trip.DriverId is null || trip.DriverId == Guid.Empty || trip.ActualFare is null or <= 0`, `request.RiderId != trip.RiderId || request.DriverId != trip.DriverId || request.Amount != trip.ActualFare`.
  - Lời gọi trong thân hàm `RequireUser`, `caller.IsInRole`, `Forbidden`, `trips.GetAsync`.
- **`PaymentRequestAuthorization.AuthorizeRefundAsync`** (dòng 42). Đọc giao dịch và kiểm tra quyền hoàn tiền của caller.
  - Chữ ký `Task AuthorizeRefundAsync( ClaimsPrincipal caller, string authorization, Guid transactionId, CancellationToken ct)`.
  - Điều kiện tiêu biểu `caller.IsInRole("Admin")`, `!caller.IsInRole("Rider")`, `payment.TripId is not Guid tripId || tripId == Guid.Empty`, `trip.RiderId != userId`.
  - Lời gọi trong thân hàm `RequireUser`, `caller.IsInRole`, `Forbidden`, `payments.GetTransactionWithEntriesAsync`, `trips.GetAsync`.
- **`PaymentRequestAuthorization.Forbidden`** (dòng 59). Tạo lỗi nghiệp vụ HTTP 403 khi người gọi thiếu quyền.
  - Chữ ký `PaymentException Forbidden()`.
  - Biểu thức `new(ErrorCodes.Forbidden, 403, "Ban khong co quyen thuc hien thao tac nay.")`.

### `Application/.gitkeep`

[Mở file nguồn](../src/PaymentService/Application/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Application/Consumers/TripDroppedOffConsumer.cs`

[Mở file nguồn](../src/PaymentService/Application/Consumers/TripDroppedOffConsumer.cs)

Nhận sự kiện trả khách, chuyển `PaymentMethod` và `PaymentTokenId` từ lựa chọn đã lưu vào `ProcessPaymentRequest`. Khi lỗi nghiệp vụ hoặc hết lượt xử lý lỗi tạm thời, consumer ghi nhận trạng thái chờ thanh toán.

**Kiểu và dữ liệu**

- `TripDroppedOffConsumer` (class, dòng 15) khai báo `IConsumer<TripDroppedOffEvent>`.
  - `TimeSpan BaseRetryDelay` có giá trị mặc định hoặc biểu thức `TimeSpan.FromSeconds(2)`.

Trường và hằng số khai báo trực tiếp `MaxRetries = 3`.

**Hàm và handler**

- **`TripDroppedOffConsumer.TripDroppedOffConsumer`** (dòng 23). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `TripDroppedOffConsumer( PaymentAppService paymentService, ILogger<TripDroppedOffConsumer> logger, RedisIdempotencyGuard? guard = null)`.
- **`TripDroppedOffConsumer.Consume`** (dòng 36). Gọi quy trình thu tiền sau trả khách. Dùng khóa và cơ chế retry, ghi trạng thái chờ trong nhánh lỗi tương ứng.
  - Chữ ký `Task Consume(ConsumeContext<TripDroppedOffEvent> context)`.
  - Điều kiện tiêu biểu `_guard is not null`, `!acquired`, `delay > TimeSpan.Zero`.
  - Lời gọi trong thân hàm `_guard.AcquireLockAsync`, `TimeSpan.FromHours`, `_logger.LogInformation`, `_paymentService.ProcessPaymentAsync`, `Math.Pow`, `TimeSpan.FromMilliseconds`, `Random.Shared.Next`, `_logger.LogWarning`, `Task.Delay`, `_paymentService.MarkPaymentPendingAsync`, `_guard.ReleaseLockOnFailureAsync`, `_logger.LogError`.

### `Application/DTOs/PaymentDtos.cs`

[Mở file nguồn](../src/PaymentService/Application/DTOs/PaymentDtos.cs)

Hợp đồng HTTP của xử lý thanh toán, hoàn tiền, token và số dư tài khoản.

**Kiểu và dữ liệu**

- `ProcessPaymentRequest` (record, dòng 5).
  - Tham số `( Guid TripId, Guid RiderId, Guid DriverId, decimal Amount, string PaymentMethod, Guid? PaymentTokenId = null)`.
- `PaymentResponse` (record, dòng 13).
  - Tham số `( Guid TransactionId, Guid TripId, string Status, string PaymentMethod, decimal TotalAmount, decimal RiderDebitAmount, decimal DriverCreditAmount, decimal PlatformFeeAmount, string Description, DateTimeOffset CreatedAt)`.
- `RefundPaymentRequest` (record, dòng 25).
  - Tham số `(string Reason)`.
- `RefundPaymentResponse` (record, dòng 27).
  - Tham số `( Guid TransactionId, decimal RefundAmount, string Status, DateTimeOffset RefundedAt)`.
- `CreatePaymentTokenRequest` (record, dòng 33).
  - Tham số `(string Provider, string Token, bool? IsDefault = null)`.
- `PaymentTokenDto` (record, dòng 35).
  - Tham số `( Guid Id, string Provider, string MaskedToken, bool IsDefault, DateTimeOffset CreatedAt)`.
- `AccountDto` (record, dòng 42).
  - Tham số `( Guid Id, Guid OwnerId, string OwnerType, string AccountType, string Currency, decimal Balance, DateTimeOffset? UpdatedAt)`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Application/Services/PaymentAppService.cs`

[Mở file nguồn](../src/PaymentService/Application/Services/PaymentAppService.cs)

Điều phối chống xử lý lặp, gọi bộ xử lý phương thức thanh toán, ghi sổ kép và lưu sự kiện outbox.

**Kiểu và dữ liệu**

- `PaymentAppService` (class, dòng 25).

Trường và hằng số khai báo trực tiếp `PlatformOwnerId = Guid.Parse("99999999-9999-9999-9999-999999999999")`, `DriverShareRate = 0.80m`.

**Hàm và handler**

- **`PaymentAppService.PaymentAppService`** (dòng 35). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `PaymentAppService( IPaymentRepository repo, PaymentMethodFactory factory, ILogger<PaymentAppService> logger, RedisIdempotencyGuard? idempotencyGuard = null)`.
- **`PaymentAppService.ProcessPaymentAsync`** (dòng 49). Bọc luồng xử lý chính và ghi metric kết quả.
  - Chữ ký `Task<PaymentResponse> ProcessPaymentAsync( ProcessPaymentRequest request, string idempotencyKey, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `ProcessPaymentCoreAsync`, `BusinessMetrics.PaymentResults.Add`.
- **`PaymentAppService.ProcessPaymentCoreAsync`** (dòng 70). Kiểm tra khóa, số tiền và phương thức. Dùng Redis khi được cấu hình rồi chuyển sang xử lý bản ghi idempotency.
  - Chữ ký `Task<PaymentResponse> ProcessPaymentCoreAsync( ProcessPaymentRequest request, string idempotencyKey, CancellationToken ct)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(idempotencyKey)`, `request.Amount <= 0`, `_idempotencyGuard is not null`, `!lockAcquired`.
  - Lời gọi trong thân hàm `string.IsNullOrWhiteSpace`, `PaymentMethods.Normalize`, `_idempotencyGuard.AcquireLockAsync`, `TimeSpan.FromHours`, `ProcessAcquiredPaymentAsync`, `_idempotencyGuard.ReleaseLockOnFailureAsync`, `_logger.LogError`.
- **`PaymentAppService.ProcessAcquiredPaymentAsync`** (dòng 114). So khớp hash và trạng thái yêu cầu. Trả kết quả đã lưu nếu có, chặn xung đột và điều phối bước quyết toán.
  - Chữ ký `Task<PaymentResponse> ProcessAcquiredPaymentAsync( ProcessPaymentRequest request, string method, string idempotencyKey, CancellationToken ct)`.
  - Điều kiện tiêu biểu `record is not null`, `record.Status == IdempotencyStatus.Success && record.RequestHash != ComputeHash(request)`, `record.Status == IdempotencyStatus.Success && record.ResponsePayload is not null`, `record.Status == IdempotencyStatus.Processing`, `failed is not null && failed.Status != IdempotencyStatus.Success`.
  - Lời gọi trong thân hàm `_repo.GetIdempotencyRecordAsync`, `ComputeHash`, `JsonSerializer.Deserialize<PaymentResponse>`, `DateTimeOffset.UtcNow.AddHours`, `_repo.AddIdempotencyRecord`, `_repo.SaveChangesAsync`, `_repo.ClearTracking`, `SettleAsync`, `_logger.LogError`.
- **`PaymentAppService.SettleAsync`** (dòng 178). Kiểm tra chuyến chưa thanh toán, lấy các tài khoản, gọi processor rồi chia tiền tài xế và nền tảng. Tạo dòng sổ kép và lưu giao dịch, số dư, idempotency cùng outbox.
  - Chữ ký `Task<PaymentResponse> SettleAsync( ProcessPaymentRequest request, string method, IdempotencyRecord record, CancellationToken ct)`.
  - Điều kiện tiêu biểu `tripAlreadyPaid`, `method == PaymentMethods.Wallet`, `!success`.
  - Lời gọi trong thân hàm `_repo.IsTripAlreadyPaidAsync`, `GetRequiredAccountAsync`, `ResolveTokenAsync`, `_factory.Create(method) .ChargeAsync`, `_factory.Create`, `Math.Round`, `LedgerValidator.EnsureBalanced`, `_repo.AddTransaction`, `_repo.AddLedgerEntries`, `tx.Status.ToString`, `JsonSerializer.Serialize`, `AddOutbox`.
- **`PaymentAppService.MarkPaymentPendingAsync`** (dòng 266). Ghi hoặc cập nhật giao dịch thanh toán chờ, cập nhật bản ghi idempotency và ghi sự kiện tương ứng.
  - Chữ ký `Task MarkPaymentPendingAsync(TripDroppedOffEvent message, string reason, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `pending is null`, `record is null`.
  - Lời gọi trong thân hàm `_repo.ClearTracking`, `_repo.GetPendingRideTransactionAsync`, `_repo.AddTransaction`, `PaymentMethods.Normalize`, `_repo.GetIdempotencyRecordAsync`, `_repo.AddIdempotencyRecord`, `AddOutbox`, `nameof`, `_repo.SaveChangesAsync`, `_logger.LogWarning`.
- **`PaymentAppService.RefundAsync`** (dòng 309). Đọc giao dịch gốc, kiểm tra điều kiện hoàn, tạo giao dịch mới với các dòng sổ đảo chiều và ghi outbox.
  - Chữ ký `Task<RefundPaymentResponse> RefundAsync(Guid transactionId, string reason, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `original.TransactionType != TransactionType.RidePayment || original.Status != TransactionStatus.Success`.
  - Lời gọi trong thân hàm `_repo.GetTransactionWithEntriesAsync`, `string.IsNullOrWhiteSpace`, `original.LedgerEntries .Select`, `LedgerValidator.EnsureBalanced`, `_repo.AddTransaction`, `_repo.AddLedgerEntries`, `AddOutbox`, `_repo.SaveLedgerChangesAsync`, `_repo.ClearTracking`, `_logger.LogInformation`, `nameof`.
- **`PaymentAppService.CreateTokenAsync`** (dòng 366). Chuẩn hóa tên provider, kiểm tra token, xử lý cờ mặc định, lưu token và trả DTO.
  - Chữ ký `Task<PaymentTokenDto> CreateTokenAsync( Guid userId, CreatePaymentTokenRequest request, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `provider is null or PaymentMethods.Wallet`, `token.Length is < 4 or > 255`, `isDefault`.
  - Lời gọi trong thân hàm `PaymentMethods.Normalize`, `.Trim`, `_repo.GetUserTokensAsync`, `_repo.AddPaymentToken`, `_repo.SaveChangesAsync`, `ToDto`.
- **`PaymentAppService.GetTokensAsync`** (dòng 396). Liệt kê token theo người dùng qua DTO.
  - Chữ ký `Task<List<PaymentTokenDto>> GetTokensAsync(Guid userId, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_repo.GetUserTokensAsync`, `tokens.Select(ToDto).ToList`, `tokens.Select`.
- **`PaymentAppService.GetAccountAsync`** (dòng 404). Tra tài khoản theo chủ sở hữu. Tầng ứng dụng trả AccountDto hoặc lỗi khi thiếu, repository tra thêm theo loại tài khoản.
  - Chữ ký `Task<AccountDto> GetAccountAsync(Guid ownerId, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_repo.GetPrimaryAccountByOwnerAsync`, `account.AccountType.ToString`.
- **`PaymentAppService.GetRequiredAccountAsync`** (dòng 416). Đọc tài khoản theo chủ sở hữu và loại, báo lỗi nghiệp vụ nếu thiếu.
  - Chữ ký `Task<Account> GetRequiredAccountAsync(Guid ownerId, AccountType type, CancellationToken ct)`.
  - Biểu thức `await _repo.GetAccountAsync(ownerId, type, ct) ?? throw new PaymentException(ErrorCodes.NotFound, 404, $"Khong tim thay tai khoan {type} cua {ownerId}.")`.
- **`PaymentAppService.ResolveTokenAsync`** (dòng 421). Tìm token của khách theo provider và ID, hoặc theo quy tắc mặc định.
  - Chữ ký `Task<PaymentToken> ResolveTokenAsync(Guid riderId, string provider, Guid? tokenId, CancellationToken ct)`.
  - Lời gọi trong thân hàm `_repo.ResolveTokenAsync`.
- **`PaymentAppService.AddOutbox`** (dòng 428). Serialize sự kiện và đưa vào kho outbox để phát sau.
  - Chữ ký `void AddOutbox<TEvent>(TEvent @event)`.
  - Lời gọi trong thân hàm `_repo.AddOutboxMessage`, `JsonSerializer.Serialize`.
- **`PaymentAppService.ComputeHash`** (dòng 437). Tạo dấu vân tay của payload nhằm phát hiện dùng lại cùng khóa cho dữ liệu khác.
  - Chữ ký `string ComputeHash(ProcessPaymentRequest request)`.
  - Biểu thức `Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request))))`.
- **`PaymentAppService.ToDto`** (dòng 440). Ánh xạ entity token sang kiểu trả về của API.
  - Chữ ký `PaymentTokenDto ToDto(PaymentToken t)`.
  - Biểu thức `new(t.Id, t.Provider, t.MaskedToken, t.IsDefault, t.CreatedAt)`.

### `Application/Services/TripSnapshotClient.cs`

[Mở file nguồn](../src/PaymentService/Application/Services/TripSnapshotClient.cs)

HTTP client lấy thông tin chuyến làm nguồn đối chiếu cho thanh toán.

**Kiểu và dữ liệu**

- `PaymentTripSnapshot` (record, dòng 9).
  - Tham số `(Guid Id, Guid RiderId, Guid? DriverId, int Status, decimal? ActualFare)`.
- `ITripSnapshotClient` (interface, dòng 11).
- `TripSnapshotClient` (class, dòng 16) khai báo `ITripSnapshotClient`.
  - Tham số `(HttpClient client)`.

**Hàm và handler**

- **`ITripSnapshotClient.GetAsync`** (dòng 13). Gọi HTTP tới TripService để đọc dữ liệu phục vụ thanh toán. Chuyển tiếp Bearer token và giải mã response.
  - Chữ ký `Task<PaymentTripSnapshot> GetAsync(Guid tripId, string authorization, CancellationToken ct)`.
- **`TripSnapshotClient.GetAsync`** (dòng 18). Gọi HTTP tới TripService để đọc dữ liệu phục vụ thanh toán. Chuyển tiếp Bearer token và giải mã response.
  - Chữ ký `Task<PaymentTripSnapshot> GetAsync(Guid tripId, string authorization, CancellationToken ct)`.
  - Điều kiện tiêu biểu `!AuthenticationHeaderValue.TryParse(authorization, out var bearer) || !string.Equals(bearer.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)`, `response.StatusCode == HttpStatusCode.NotFound`, `response.StatusCode == HttpStatusCode.Forbidden`, `response.StatusCode == HttpStatusCode.Unauthorized`, `envelope?.Data is not { } trip || trip.Id != tripId || trip.RiderId == Guid.Empty`.
  - Lời gọi trong thân hàm `AuthenticationHeaderValue.TryParse`, `string.Equals`, `client.SendAsync`, `response.EnsureSuccessStatusCode`, `response.Content.ReadFromJsonAsync<ApiResponse<PaymentTripSnapshot>>`.

### `Dockerfile`

[Mở file nguồn](../src/PaymentService/Dockerfile)

Build image nhiều giai đoạn. Các chỉ thị chọn SDK/runtime, phục hồi phụ thuộc, xuất bản binary và chạy service.

- `FROM mcr.microsoft.com/dotnet/aspnet:10.0.15 AS base`
- `WORKDIR /app`
- `EXPOSE 8080`
- `ENV ASPNETCORE_HTTP_PORTS=8080`
- `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build`
- `WORKDIR /src`
- `COPY ["src/Shared.Contracts/Shared.Contracts.csproj", "src/Shared.Contracts/"]`
- `COPY ["src/Shared.Security/Shared.Security.csproj", "src/Shared.Security/"]`
- `COPY ["src/PaymentService/PaymentService.csproj", "src/PaymentService/"]`
- `COPY ["src/Shared.Messaging/Shared.Messaging.csproj", "src/Shared.Messaging/"]`
- `RUN dotnet restore "src/PaymentService/PaymentService.csproj"`
- `COPY ["src/Shared.Contracts/", "src/Shared.Contracts/"]`
- `COPY ["src/Shared.Security/", "src/Shared.Security/"]`
- `COPY ["src/Shared.Messaging/", "src/Shared.Messaging/"]`
- `COPY ["src/PaymentService/", "src/PaymentService/"]`
- `WORKDIR "/src/src/PaymentService"`
- `RUN dotnet build "PaymentService.csproj" -c Release -o /app/build`
- `FROM build AS publish`
- `RUN dotnet publish "PaymentService.csproj" -c Release -o /app/publish /p:UseAppHost=false`
- `FROM base AS final`
- `WORKDIR /app`
- `COPY --from=publish /app/publish .`
- `ENTRYPOINT ["dotnet", "PaymentService.dll"]`

### `Domain/.gitkeep`

[Mở file nguồn](../src/PaymentService/Domain/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Domain/Entities/Account.cs`

[Mở file nguồn](../src/PaymentService/Domain/Entities/Account.cs)

Tài khoản sổ cái với chủ sở hữu, phân loại, số dư và tiền tệ.

**Kiểu và dữ liệu**

- `Account` (class, dòng 5).
  - `Guid Id` có giá trị mặc định hoặc biểu thức `Guid.NewGuid()`.
  - `Guid OwnerId`.
  - `string OwnerType` có giá trị mặc định hoặc biểu thức `"Rider"`.
  - `AccountType AccountType` có giá trị mặc định hoặc biểu thức `AccountType.WalletLiability`.
  - `string Currency` có giá trị mặc định hoặc biểu thức `"VND"`.
  - `decimal Balance` có giá trị mặc định hoặc biểu thức `0.00m`.
  - `DateTimeOffset CreatedAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow`.
  - `DateTimeOffset? UpdatedAt`.
  - `ICollection<LedgerEntry> LedgerEntries` có giá trị mặc định hoặc biểu thức `new List<LedgerEntry>()`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/IdempotencyRecord.cs`

[Mở file nguồn](../src/PaymentService/Domain/Entities/IdempotencyRecord.cs)

Lưu khóa yêu cầu, hash dữ liệu, trạng thái, kết quả và thời hạn để hỗ trợ lần gửi lại.

**Kiểu và dữ liệu**

- `IdempotencyRecord` (class, dòng 5).
  - `string IdempotencyKey` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string RequestHash` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `IdempotencyStatus Status` có giá trị mặc định hoặc biểu thức `IdempotencyStatus.Processing`.
  - `string? ResponsePayload`.
  - `DateTimeOffset CreatedAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow`.
  - `DateTimeOffset ExpiresAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow.AddHours(24)`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/LedgerEntry.cs`

[Mở file nguồn](../src/PaymentService/Domain/Entities/LedgerEntry.cs)

Một dòng ghi nợ hoặc ghi có liên kết giao dịch và tài khoản.

**Kiểu và dữ liệu**

- `LedgerEntry` (class, dòng 5).
  - `long Id`.
  - `Guid TransactionId`.
  - `Guid AccountId`.
  - `EntryType EntryType` có giá trị mặc định hoặc biểu thức `EntryType.Debit`.
  - `decimal Amount`.
  - `DateTimeOffset CreatedAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow`.
  - `Transaction? Transaction`.
  - `Account? Account`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/OutboxMessage.cs`

[Mở file nguồn](../src/PaymentService/Domain/Entities/OutboxMessage.cs)

Bản ghi thông điệp cần phát Kafka sau khi thay đổi nghiệp vụ đã được lưu. Hai service có kiểu riêng cho database của mình.

**Kiểu và dữ liệu**

- `OutboxMessage` (class, dòng 7).
  - `Guid Id` có giá trị mặc định hoặc biểu thức `Guid.NewGuid()`.
  - `string EventType` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string Payload` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `DateTimeOffset CreatedAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow`.
  - `DateTimeOffset? ProcessedAt`.
  - `string? Error`.
  - `string Type`.
  - `DateTimeOffset OccurredOn`.
  - `DateTimeOffset? ProcessedOn`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/PaymentToken.cs`

[Mở file nguồn](../src/PaymentService/Domain/Entities/PaymentToken.cs)

Đại diện token thanh toán của người dùng theo nhà cung cấp và trạng thái mặc định.

**Kiểu và dữ liệu**

- `PaymentToken` (class, dòng 3).
  - `Guid Id` có giá trị mặc định hoặc biểu thức `Guid.NewGuid()`.
  - `Guid UserId`.
  - `string Provider` có giá trị mặc định hoặc biểu thức `"Momo"`.
  - `string Token` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string MaskedToken` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `bool IsDefault` có giá trị mặc định hoặc biểu thức `false`.
  - `DateTimeOffset CreatedAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/Transaction.cs`

[Mở file nguồn](../src/PaymentService/Domain/Entities/Transaction.cs)

Giao dịch tài chính của chuyến hoặc giao dịch hoàn tiền, gồm trạng thái và các dòng sổ cái.

**Kiểu và dữ liệu**

- `Transaction` (class, dòng 5).
  - `Guid Id` có giá trị mặc định hoặc biểu thức `Guid.NewGuid()`.
  - `Guid? TripId`.
  - `TransactionType TransactionType` có giá trị mặc định hoặc biểu thức `TransactionType.RidePayment`.
  - `decimal TotalAmount`.
  - `string PaymentMethod` có giá trị mặc định hoặc biểu thức `"Wallet"`.
  - `TransactionStatus Status` có giá trị mặc định hoặc biểu thức `TransactionStatus.Success`.
  - `string Description` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string? ErrorDetail`.
  - `DateTimeOffset CreatedAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow`.
  - `ICollection<LedgerEntry> LedgerEntries` có giá trị mặc định hoặc biểu thức `new List<LedgerEntry>()`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Enums/PaymentEnums.cs`

[Mở file nguồn](../src/PaymentService/Domain/Enums/PaymentEnums.cs)

Tập enum, phương thức thanh toán và mã lỗi dùng trong miền thanh toán.

**Kiểu và dữ liệu**

- `AccountType` (enum, dòng 3).
  - Giá trị `WalletLiability = 0`, `PlatformRevenue = 1`, `EscrowHolding = 2`.
- `EntryType` (enum, dòng 10).
  - Giá trị `Debit = 0`, `Credit = 1`.
- `TransactionType` (enum, dòng 16).
  - Giá trị `RidePayment = 0`, `PlatformFee = 1`, `DriverPayout = 2`, `Refund = 3`.
- `IdempotencyStatus` (enum, dòng 24).
  - Giá trị `Processing = 0`, `Success = 1`, `Failed = 2`.
- `TransactionStatus` (enum, dòng 31).
  - Giá trị `Success = 0`, `PaymentPending = 1`, `Failed = 2`, `Refunded = 3`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Exceptions/PaymentException.cs`

[Mở file nguồn](../src/PaymentService/Domain/Exceptions/PaymentException.cs)

Ngoại lệ nghiệp vụ mang mã lỗi và HTTP status. PaymentGatewayException dành cho lỗi cổng thanh toán.

**Kiểu và dữ liệu**

- `ErrorCodes` (class, dòng 4).
- `PaymentException` (class, dòng 17) khai báo `Exception`.
  - `string Code`.
  - `int StatusCode`.
- `PaymentGatewayException` (class, dòng 30) khai báo `PaymentException`.

Trường và hằng số khai báo trực tiếp `ValidationError = "VALIDATION_ERROR"`, `Unauthorized = "UNAUTHORIZED"`, `Forbidden = "FORBIDDEN"`, `NotFound = "NOT_FOUND"`, `InsufficientBalance = "INSUFFICIENT_BALANCE"`, `PaymentDuplicate = "PAYMENT_DUPLICATE"`, `PaymentGatewayError = "PAYMENT_GATEWAY_ERROR"`, `LedgerUnbalanced = "LEDGER_UNBALANCED"`.

**Hàm và handler**

- **`PaymentException.PaymentException`** (dòng 19). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `PaymentException(string code, int statusCode, string message)`.
- **`PaymentGatewayException.PaymentGatewayException`** (dòng 32). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `PaymentGatewayException(string message)`.

### `Domain/Factories/IPaymentMethodProcessor.cs`

[Mở file nguồn](../src/PaymentService/Domain/Factories/IPaymentMethodProcessor.cs)

Hợp đồng thu tiền theo phương thức, trả kết quả thành công, tham chiếu hoặc lỗi.

**Kiểu và dữ liệu**

- `IPaymentMethodProcessor` (interface, dòng 7).
  - `string Method`.

**Hàm và handler**

- **`IPaymentMethodProcessor.ChargeAsync`** (dòng 15). Khai báo hợp đồng thu tiền, trả thành công, tham chiếu hoặc lỗi.
  - Chữ ký `Task<(bool Success, string? ExternalRef, string? Error)> ChargeAsync( Guid userId, decimal amount, string? token, string idempotencyKey)`.

### `Domain/Factories/PaymentMethodFactory.cs`

[Mở file nguồn](../src/PaymentService/Domain/Factories/PaymentMethodFactory.cs)

Chọn bộ xử lý tương ứng với phương thức đã chuẩn hóa.

**Kiểu và dữ liệu**

- `PaymentMethodFactory` (class, dòng 9) dùng danh mục [PaymentMethods](../src/Shared.Contracts/Common/PaymentMethods.cs) chung với TripService.

**Hàm và handler**

- **`PaymentMethodFactory.Create`** (dòng 11). Chọn `WalletPaymentProcessor` cho Wallet và `TokenizedGatewayProcessor` cho `Momo`, `VNPay` và `Stripe`.
  - Chữ ký `IPaymentMethodProcessor Create(string method)`.
  - Lời gọi trong thân hàm `PaymentMethods.Normalize`.

### `Domain/Factories/TokenizedGatewayProcessor.cs`

[Mở file nguồn](../src/PaymentService/Domain/Factories/TokenizedGatewayProcessor.cs)

Bộ mô phỏng thu qua cổng token và ghi nhận khóa đã thu trong bộ nhớ.

**Kiểu và dữ liệu**

- `TokenizedGatewayProcessor` (class, dòng 9) khai báo `IPaymentMethodProcessor`.
  - `string Method`.

Trường và hằng số khai báo trực tiếp `ChargedByKey = new()`.

**Hàm và handler**

- **`TokenizedGatewayProcessor.TokenizedGatewayProcessor`** (dòng 14). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `TokenizedGatewayProcessor(string provider)`.
- **`TokenizedGatewayProcessor.ChargeAsync`** (dòng 21). Mô phỏng thu tiền theo token và dùng lại tham chiếu nếu đã xử lý cùng khóa.
  - Chữ ký `Task<(bool Success, string? ExternalRef, string? Error)> ChargeAsync( Guid userId, decimal amount, string? token, string idempotencyKey)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(token)`, `token.StartsWith("tok_fail", StringComparison.OrdinalIgnoreCase)`.
  - Lời gọi trong thân hàm `Task.Delay`, `string.IsNullOrWhiteSpace`, `token.StartsWith`, `ChargedByKey.GetOrAdd`, `Method.ToLowerInvariant`, `Guid.NewGuid`.

### `Domain/Factories/WalletPaymentProcessor.cs`

[Mở file nguồn](../src/PaymentService/Domain/Factories/WalletPaymentProcessor.cs)

Bộ xử lý ví trong hệ thống. Thay đổi số dư được thực hiện ở bước ghi sổ.

**Kiểu và dữ liệu**

- `WalletPaymentProcessor` (class, dòng 9) khai báo `IPaymentMethodProcessor`.
  - `string Method` có giá trị mặc định hoặc biểu thức `PaymentMethods.Wallet`.

**Hàm và handler**

- **`WalletPaymentProcessor.ChargeAsync`** (dòng 13). Trả kết quả thành công cho phương thức ví. Bước ghi sổ sẽ cập nhật số dư.
  - Chữ ký `Task<(bool Success, string? ExternalRef, string? Error)> ChargeAsync( Guid userId, decimal amount, string? token, string idempotencyKey)`.
  - Biểu thức `Task.FromResult<(bool, string?, string?)>((true, null, null))`.

### `Domain/Interfaces/IPaymentRepository.cs`

[Mở file nguồn](../src/PaymentService/Domain/Interfaces/IPaymentRepository.cs)

Hợp đồng truy vấn và ghi dữ liệu thanh toán, gồm thao tác lưu sổ cái.

**Kiểu và dữ liệu**

- `IPaymentRepository` (interface, dòng 6).

**Hàm và handler**

- **`IPaymentRepository.GetIdempotencyRecordAsync`** (dòng 8). Tìm bản ghi theo khóa chống xử lý lặp.
  - Chữ ký `Task<IdempotencyRecord?> GetIdempotencyRecordAsync(string key, CancellationToken ct = default)`.
- **`IPaymentRepository.AddIdempotencyRecord`** (dòng 9). Đưa bản ghi idempotency mới vào bộ theo dõi EF.
  - Chữ ký `void AddIdempotencyRecord(IdempotencyRecord record)`.
- **`IPaymentRepository.IsTripAlreadyPaidAsync`** (dòng 10). Kiểm tra chuyến đã có giao dịch thu cước thành công.
  - Chữ ký `Task<bool> IsTripAlreadyPaidAsync(Guid tripId, CancellationToken ct = default)`.
- **`IPaymentRepository.GetPendingRideTransactionAsync`** (dòng 11). Tìm giao dịch thu cước đang chờ của chuyến.
  - Chữ ký `Task<Transaction?> GetPendingRideTransactionAsync(Guid tripId, CancellationToken ct = default)`.
- **`IPaymentRepository.GetTransactionWithEntriesAsync`** (dòng 12). Đọc giao dịch kèm các dòng sổ cái để đối chiếu hoặc đảo chiều.
  - Chữ ký `Task<Transaction?> GetTransactionWithEntriesAsync(Guid transactionId, CancellationToken ct = default)`.
- **`IPaymentRepository.GetAccountAsync`** (dòng 13). Tra tài khoản theo chủ sở hữu. Tầng ứng dụng trả AccountDto hoặc lỗi khi thiếu, repository tra thêm theo loại tài khoản.
  - Chữ ký `Task<Account?> GetAccountAsync(Guid ownerId, AccountType type, CancellationToken ct = default)`.
- **`IPaymentRepository.GetPrimaryAccountByOwnerAsync`** (dòng 14). Tra tài khoản chính theo ID chủ sở hữu.
  - Chữ ký `Task<Account?> GetPrimaryAccountByOwnerAsync(Guid ownerId, CancellationToken ct = default)`.
- **`IPaymentRepository.ResolveTokenAsync`** (dòng 15). Tìm token của khách theo provider và ID, hoặc theo quy tắc mặc định.
  - Chữ ký `Task<PaymentToken?> ResolveTokenAsync(Guid riderId, string provider, Guid? tokenId, CancellationToken ct = default)`.
- **`IPaymentRepository.GetUserTokensAsync`** (dòng 16). Đọc token của người dùng, có lựa chọn theo dõi thay đổi EF.
  - Chữ ký `Task<List<PaymentToken>> GetUserTokensAsync(Guid userId, bool asNoTracking = false, CancellationToken ct = default)`.
- **`IPaymentRepository.AddPaymentToken`** (dòng 17). Đưa token mới vào DbContext.
  - Chữ ký `void AddPaymentToken(PaymentToken token)`.
- **`IPaymentRepository.AddTransaction`** (dòng 18). Đưa giao dịch mới vào DbContext.
  - Chữ ký `void AddTransaction(Transaction transaction)`.
- **`IPaymentRepository.AddLedgerEntries`** (dòng 19). Đưa tập dòng sổ cái vào DbContext.
  - Chữ ký `void AddLedgerEntries(IEnumerable<LedgerEntry> entries)`.
- **`IPaymentRepository.AddOutboxMessage`** (dòng 20). Đưa thông điệp outbox vào DbContext.
  - Chữ ký `void AddOutboxMessage(OutboxMessage message)`.
- **`IPaymentRepository.ClearTracking`** (dòng 21). Xóa các entity đang được theo dõi trong EF trước khi xử lý tiếp.
  - Chữ ký `void ClearTracking()`.
- **`IPaymentRepository.SaveChangesAsync`** (dòng 22). Gọi EF Core lưu các thay đổi đang theo dõi.
  - Chữ ký `Task SaveChangesAsync(CancellationToken ct = default)`.
- **`IPaymentRepository.SaveLedgerChangesAsync`** (dòng 23). Lưu sổ cái và áp các thay đổi số dư trong giao dịch DB.
  - Chữ ký `Task SaveLedgerChangesAsync(IReadOnlyCollection<LedgerEntry> entries, Guid? walletToDebit, CancellationToken ct)`.

### `Domain/Services/LedgerValidator.cs`

[Mở file nguồn](../src/PaymentService/Domain/Services/LedgerValidator.cs)

Kiểm tra điều kiện ghi sổ kép trước khi lưu.

**Kiểu và dữ liệu**

- `LedgerValidator` (class, dòng 10).

**Hàm và handler**

- **`LedgerValidator.EnsureBalanced`** (dòng 16). Bảo đảm tổng ghi nợ bằng tổng ghi có trước khi ghi sổ.
  - Chữ ký `void EnsureBalanced(IEnumerable<LedgerEntry> entries)`.
  - Điều kiện tiêu biểu `entryList.Count == 0`, `totalDebit != totalCredit`.
  - Lời gọi trong thân hàm `entries.ToList`, `entryList .Where(e => e.EntryType == EntryType.Debit) .Sum`, `entryList .Where`, `entryList .Where(e => e.EntryType == EntryType.Credit) .Sum`.

### `Infrastructure/.gitkeep`

[Mở file nguồn](../src/PaymentService/Infrastructure/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Infrastructure/BackgroundServices/PaymentOutboxPublisherService.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/BackgroundServices/PaymentOutboxPublisherService.cs)

Worker lấy bản ghi outbox thanh toán và phát sự kiện Kafka.

**Kiểu và dữ liệu**

- `PaymentOutboxPublisherService` (class, dòng 12) khai báo `BackgroundService`.

Trường và hằng số khai báo trực tiếp `_pollingInterval = TimeSpan.FromSeconds(3)`, `BatchSize = 20`, `OutboxLockKey = 0x53574946544F5554`.

**Hàm và handler**

- **`PaymentOutboxPublisherService.PaymentOutboxPublisherService`** (dòng 20). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `PaymentOutboxPublisherService( IServiceScopeFactory scopeFactory, ILogger<PaymentOutboxPublisherService> logger)`.
- **`PaymentOutboxPublisherService.ExecuteAsync`** (dòng 28). Chờ theo nhịp timer, gọi bước xử lý của worker và ghi log lỗi, cho tới khi host yêu cầu dừng.
  - Chữ ký `Task ExecuteAsync(CancellationToken stoppingToken)`.
  - Lời gọi trong thân hàm `_logger.LogInformation`, `timer.WaitForNextTickAsync`, `ProcessOutboxMessagesAsync`, `_logger.LogError`.
- **`PaymentOutboxPublisherService.ProcessOutboxMessagesAsync`** (dòng 49). Lấy lô outbox đủ điều kiện, phát sự kiện và cập nhật trạng thái xử lý hoặc thông tin thử lại.
  - Chữ ký `Task ProcessOutboxMessagesAsync(CancellationToken stoppingToken)`.
  - Điều kiện tiêu biểu `!acquired`, `messages.Count == 0`.
  - Lời gọi trong thân hàm `_scopeFactory.CreateScope`, `scope.ServiceProvider.GetRequiredService<PaymentDbContext>`, `dbContext.Database.BeginTransactionAsync`, `dbContext.Database .SqlQuery<bool>`, `dbContext.OutboxMessages .Where(m => m.ProcessedAt == null) .OrderBy(m => m.CreatedAt) .Take`, `dbContext.OutboxMessages .Where(m => m.ProcessedAt == null) .OrderBy`, `dbContext.OutboxMessages .Where`, `_logger.LogInformation`, `PublishMessageAsync`, `_logger.LogDebug`, `_logger.LogWarning`, `dbContext.SaveChangesAsync`.
- **`PaymentOutboxPublisherService.PublishMessageAsync`** (dòng 92). Chọn hợp đồng sự kiện từ loại thông điệp và gọi producer để phát payload.
  - Chữ ký `Task PublishMessageAsync(IServiceProvider services, OutboxMessage message, CancellationToken cancellationToken)`.
  - Lời gọi trong thân hàm `services.PublishOutboxEvent`, `nameof`, `Produce<PaymentSettledEvent>`, `Produce<PaymentFailedEvent>`, `Produce<PaymentRefundedEvent>`.
- **`PaymentOutboxPublisherService.Produce`** (dòng 94). Hàm cục bộ chọn kiểu sự kiện để chuyển payload và khóa định tuyến sang producer dùng chung.
  - Chữ ký `Task Produce(Func<TEvent, Guid> getTripId)`.
  - Biểu thức `services.PublishOutboxEvent(message.Payload, null, getTripId, message.Id, cancellationToken)`.

### `Infrastructure/Data/Configurations/AccountConfiguration.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/Data/Configurations/AccountConfiguration.cs)

Cấu hình ánh xạ EF Core cho `Account`, gồm bảng, cột, khóa hoặc chỉ mục theo Configure.

**Kiểu và dữ liệu**

- `AccountConfiguration` (class, dòng 7) khai báo `IEntityTypeConfiguration<Account>`.

**Hàm và handler**

- **`AccountConfiguration.Configure`** (dòng 9). Ánh xạ bảng và áp cấu hình cột, khóa hay chỉ mục theo các lời gọi bên dưới.
  - Chữ ký `void Configure(EntityTypeBuilder<Account> builder)`.
  - Lời gọi trong thân hàm `builder.ToTable`, `builder.HasKey`, `builder.Property(a => a.Id).HasColumnName`, `builder.Property`, `builder.Property(a => a.OwnerId).HasColumnName("owner_id").IsRequired`, `builder.Property(a => a.OwnerId).HasColumnName`, `builder.HasIndex`, `builder.Property(a => a.OwnerType).HasColumnName("owner_type").HasMaxLength(50).IsRequired`, `builder.Property(a => a.OwnerType).HasColumnName("owner_type").HasMaxLength`, `builder.Property(a => a.OwnerType).HasColumnName`, `builder.Property(a => a.AccountType) .HasColumnName("account_type") .HasConversion<string>`, `builder.Property(a => a.AccountType) .HasColumnName`.

### `Infrastructure/Data/Configurations/IdempotencyRecordConfiguration.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/Data/Configurations/IdempotencyRecordConfiguration.cs)

Cấu hình ánh xạ EF Core cho `IdempotencyRecord`, gồm bảng, cột, khóa hoặc chỉ mục theo Configure.

**Kiểu và dữ liệu**

- `IdempotencyRecordConfiguration` (class, dòng 7) khai báo `IEntityTypeConfiguration<IdempotencyRecord>`.

**Hàm và handler**

- **`IdempotencyRecordConfiguration.Configure`** (dòng 9). Ánh xạ bảng và áp cấu hình cột, khóa hay chỉ mục theo các lời gọi bên dưới.
  - Chữ ký `void Configure(EntityTypeBuilder<IdempotencyRecord> builder)`.
  - Lời gọi trong thân hàm `builder.ToTable`, `builder.HasKey`, `builder.Property(r => r.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength`, `builder.Property(r => r.IdempotencyKey).HasColumnName`, `builder.Property`, `builder.Property(r => r.RequestHash).HasColumnName("request_hash").HasMaxLength(255).IsRequired`, `builder.Property(r => r.RequestHash).HasColumnName("request_hash").HasMaxLength`, `builder.Property(r => r.RequestHash).HasColumnName`, `builder.Property(r => r.Status) .HasColumnName("status") .HasConversion<string>() .HasMaxLength`, `builder.Property(r => r.Status) .HasColumnName("status") .HasConversion<string>`, `builder.Property(r => r.Status) .HasColumnName`, `builder.Property(r => r.ResponsePayload).HasColumnName`.

### `Infrastructure/Data/Configurations/LedgerEntryConfiguration.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/Data/Configurations/LedgerEntryConfiguration.cs)

Cấu hình ánh xạ EF Core cho `LedgerEntry`, gồm bảng, cột, khóa hoặc chỉ mục theo Configure.

**Kiểu và dữ liệu**

- `LedgerEntryConfiguration` (class, dòng 7) khai báo `IEntityTypeConfiguration<LedgerEntry>`.

**Hàm và handler**

- **`LedgerEntryConfiguration.Configure`** (dòng 9). Ánh xạ bảng và áp cấu hình cột, khóa hay chỉ mục theo các lời gọi bên dưới.
  - Chữ ký `void Configure(EntityTypeBuilder<LedgerEntry> builder)`.
  - Lời gọi trong thân hàm `builder.ToTable`, `builder.HasKey`, `builder.Property(e => e.Id).HasColumnName`, `builder.Property`, `builder.Property(e => e.TransactionId).HasColumnName("transaction_id").IsRequired`, `builder.Property(e => e.TransactionId).HasColumnName`, `builder.HasIndex`, `builder.Property(e => e.AccountId).HasColumnName("account_id").IsRequired`, `builder.Property(e => e.AccountId).HasColumnName`, `builder.Property(e => e.EntryType) .HasColumnName("entry_type") .HasConversion<string>`, `builder.Property(e => e.EntryType) .HasColumnName`, `builder.Property(e => e.Amount) .HasColumnName("amount") .HasPrecision(18, 2) .IsRequired`.

### `Infrastructure/Data/Configurations/OutboxMessageConfiguration.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/Data/Configurations/OutboxMessageConfiguration.cs)

Cấu hình ánh xạ EF Core cho `OutboxMessage`, gồm bảng, cột, khóa hoặc chỉ mục theo Configure.

**Kiểu và dữ liệu**

- `OutboxMessageConfiguration` (class, dòng 7) khai báo `IEntityTypeConfiguration<OutboxMessage>`.

**Hàm và handler**

- **`OutboxMessageConfiguration.Configure`** (dòng 9). Ánh xạ bảng và áp cấu hình cột, khóa hay chỉ mục theo các lời gọi bên dưới.
  - Chữ ký `void Configure(EntityTypeBuilder<OutboxMessage> builder)`.
  - Lời gọi trong thân hàm `builder.ToTable`, `builder.HasKey`, `builder.Property(m => m.Id).HasColumnName`, `builder.Property`, `builder.Property(m => m.EventType).HasColumnName("event_type").HasMaxLength(255).IsRequired`, `builder.Property(m => m.EventType).HasColumnName("event_type").HasMaxLength`, `builder.Property(m => m.EventType).HasColumnName`, `builder.Property(m => m.Payload).HasColumnName("payload").IsRequired`, `builder.Property(m => m.Payload).HasColumnName`, `builder.Property(m => m.CreatedAt).HasColumnName("created_at").IsRequired`, `builder.Property(m => m.CreatedAt).HasColumnName`, `builder.Property(m => m.ProcessedAt).HasColumnName("processed_at").IsRequired`.

### `Infrastructure/Data/Configurations/PaymentTokenConfiguration.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/Data/Configurations/PaymentTokenConfiguration.cs)

Cấu hình ánh xạ EF Core cho `PaymentToken`, gồm bảng, cột, khóa hoặc chỉ mục theo Configure.

**Kiểu và dữ liệu**

- `PaymentTokenConfiguration` (class, dòng 7) khai báo `IEntityTypeConfiguration<PaymentToken>`.

**Hàm và handler**

- **`PaymentTokenConfiguration.Configure`** (dòng 9). Ánh xạ bảng và áp cấu hình cột, khóa hay chỉ mục theo các lời gọi bên dưới.
  - Chữ ký `void Configure(EntityTypeBuilder<PaymentToken> builder)`.
  - Lời gọi trong thân hàm `builder.ToTable`, `builder.HasKey`, `builder.Property(t => t.Id).HasColumnName`, `builder.Property`, `builder.Property(t => t.UserId).HasColumnName("user_id").IsRequired`, `builder.Property(t => t.UserId).HasColumnName`, `builder.HasIndex`, `builder.Property(t => t.Provider).HasColumnName("provider").HasMaxLength(50).IsRequired`, `builder.Property(t => t.Provider).HasColumnName("provider").HasMaxLength`, `builder.Property(t => t.Provider).HasColumnName`, `builder.Property(t => t.Token).HasColumnName("token").HasMaxLength(255).IsRequired`, `builder.Property(t => t.Token).HasColumnName("token").HasMaxLength`.

### `Infrastructure/Data/Configurations/TransactionConfiguration.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/Data/Configurations/TransactionConfiguration.cs)

Cấu hình ánh xạ EF Core cho `Transaction`, gồm bảng, cột, khóa hoặc chỉ mục theo Configure.

**Kiểu và dữ liệu**

- `TransactionConfiguration` (class, dòng 7) khai báo `IEntityTypeConfiguration<Transaction>`.

**Hàm và handler**

- **`TransactionConfiguration.Configure`** (dòng 9). Ánh xạ bảng và áp cấu hình cột, khóa hay chỉ mục theo các lời gọi bên dưới.
  - Chữ ký `void Configure(EntityTypeBuilder<Transaction> builder)`.
  - Lời gọi trong thân hàm `builder.ToTable`, `builder.HasKey`, `builder.Property(t => t.Id).HasColumnName`, `builder.Property`, `builder.Property(t => t.TripId).HasColumnName("trip_id").IsRequired`, `builder.Property(t => t.TripId).HasColumnName`, `builder.HasIndex(t => t.TripId) .HasDatabaseName("ux_transactions_trip_success") .IsUnique`, `builder.HasIndex(t => t.TripId) .HasDatabaseName`, `builder.HasIndex`, `builder.Property(t => t.TransactionType) .HasColumnName("transaction_type") .HasConversion<string>`, `builder.Property(t => t.TransactionType) .HasColumnName`, `builder.Property(t => t.TotalAmount) .HasColumnName("total_amount") .HasPrecision`.

### `Infrastructure/Data/PaymentDbContext.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/Data/PaymentDbContext.cs)

Khai báo tập bảng EF Core cho payment và áp cấu hình ánh xạ entity.

**Kiểu và dữ liệu**

- `PaymentDbContext` (class, dòng 6) khai báo `DbContext`.
  - `DbSet<Account> Accounts` có giá trị mặc định hoặc biểu thức `Set<Account>()`.
  - `DbSet<Transaction> Transactions` có giá trị mặc định hoặc biểu thức `Set<Transaction>()`.
  - `DbSet<LedgerEntry> LedgerEntries` có giá trị mặc định hoặc biểu thức `Set<LedgerEntry>()`.
  - `DbSet<PaymentToken> PaymentTokens` có giá trị mặc định hoặc biểu thức `Set<PaymentToken>()`.
  - `DbSet<IdempotencyRecord> IdempotencyRecords` có giá trị mặc định hoặc biểu thức `Set<IdempotencyRecord>()`.
  - `DbSet<OutboxMessage> OutboxMessages` có giá trị mặc định hoặc biểu thức `Set<OutboxMessage>()`.

**Hàm và handler**

- **`PaymentDbContext.PaymentDbContext`** (dòng 8). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `PaymentDbContext(DbContextOptions<PaymentDbContext> options)`.
- **`PaymentDbContext.OnModelCreating`** (dòng 19). Áp các cấu hình ánh xạ entity khi EF xây mô hình.
  - Chữ ký `void OnModelCreating(ModelBuilder modelBuilder)`.
  - Lời gọi trong thân hàm `base.OnModelCreating`, `modelBuilder.ApplyConfigurationsFromAssembly`.

### `Infrastructure/Data/PaymentDbSeeder.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/Data/PaymentDbSeeder.cs)

Khởi tạo schema và dữ liệu ví hoặc token mẫu phục vụ phát triển.

**Kiểu và dữ liệu**

- `PaymentDbSeeder` (class, dòng 11).

Trường và hằng số khai báo trực tiếp `Rider1Id = Guid.Parse("11111111-1111-1111-1111-111111111111")`, `Driver1Id = Guid.Parse("22222222-2222-2222-2222-222222222222")`, `Driver2Id = Guid.Parse("33333333-3333-3333-3333-333333333333")`, `Driver3Id = Guid.Parse("44444444-4444-4444-4444-444444444444")`, `PlatformId = Guid.Parse("99999999-9999-9999-9999-999999999999")`, `Rider1MomoTokenId = Guid.Parse("e7b0a708-3bb8-4fc1-a589-cf7320b7a8a1")`.

**Hàm và handler**

- **`PaymentDbSeeder.SeedAsync`** (dòng 20). Bảo đảm schema tồn tại, thêm dữ liệu mẫu khi thiếu rồi lưu thay đổi với EF Core.
  - Chữ ký `Task SeedAsync(PaymentDbContext dbContext, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `!await dbContext.Accounts.AnyAsync(ct)`, `!await dbContext.PaymentTokens.AnyAsync(ct)`.
  - Lời gọi trong thân hàm `dbContext.Database.EnsureCreatedAsync`, `dbContext.Accounts.AnyAsync`, `dbContext.Accounts.AddRange`, `Wallet`, `dbContext.PaymentTokens.AnyAsync`, `dbContext.PaymentTokens.Add`, `dbContext.SaveChangesAsync`.
- **`PaymentDbSeeder.Wallet`** (dòng 51). Tạo tài khoản ví mẫu với chủ sở hữu và số dư ban đầu.
  - Chữ ký `Account Wallet(Guid ownerId, string ownerType, decimal balance)`.
  - Biểu thức `new() { OwnerId = ownerId, OwnerType = ownerType, AccountType = AccountType.WalletLiability, Balance = balance }`.

### `Infrastructure/RedisIdempotencyGuard.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/RedisIdempotencyGuard.cs)

Khóa ngắn hạn theo khóa idempotency để điều phối lần xử lý đồng thời.

**Kiểu và dữ liệu**

- `RedisIdempotencyGuard` (class, dòng 5).

**Hàm và handler**

- **`RedisIdempotencyGuard.RedisIdempotencyGuard`** (dòng 9). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `RedisIdempotencyGuard(IConnectionMultiplexer redis)`.
  - Biểu thức `_redis = redis`.
- **`RedisIdempotencyGuard.AcquireLockAsync`** (dòng 15). Thử lấy khóa Redis có TTL cho khóa idempotency.
  - Chữ ký `Task<bool> AcquireLockAsync(string idempotencyKey, TimeSpan ttl)`.
  - Lời gọi trong thân hàm `_redis.GetDatabase`, `db.StringSetAsync`.
- **`RedisIdempotencyGuard.ReleaseLockOnFailureAsync`** (dòng 22). Giải phóng khóa Redis ở đường xử lý lỗi.
  - Chữ ký `Task ReleaseLockOnFailureAsync(string idempotencyKey)`.
  - Lời gọi trong thân hàm `_redis.GetDatabase`, `db.KeyDeleteAsync`.

### `Infrastructure/Repositories/PaymentRepository.cs`

[Mở file nguồn](../src/PaymentService/Infrastructure/Repositories/PaymentRepository.cs)

Thao tác EF Core cho tài khoản, giao dịch, token, idempotency và outbox. Lưu sổ cái và cập nhật số dư trong giao dịch DB.

**Kiểu và dữ liệu**

- `PaymentRepository` (class, dòng 10) khai báo `IPaymentRepository`.
  - Tham số `(PaymentDbContext db)`.

**Hàm và handler**

- **`PaymentRepository.GetIdempotencyRecordAsync`** (dòng 12). Tìm bản ghi theo khóa chống xử lý lặp.
  - Chữ ký `Task<IdempotencyRecord?> GetIdempotencyRecordAsync(string key, CancellationToken ct = default)`.
  - Biểu thức `await db.IdempotencyRecords.FindAsync([key], ct)`.
- **`PaymentRepository.AddIdempotencyRecord`** (dòng 15). Đưa bản ghi idempotency mới vào bộ theo dõi EF.
  - Chữ ký `void AddIdempotencyRecord(IdempotencyRecord record)`.
  - Biểu thức `db.IdempotencyRecords.Add(record)`.
- **`PaymentRepository.IsTripAlreadyPaidAsync`** (dòng 18). Kiểm tra chuyến đã có giao dịch thu cước thành công.
  - Chữ ký `Task<bool> IsTripAlreadyPaidAsync(Guid tripId, CancellationToken ct = default)`.
  - Biểu thức `db.Transactions.AnyAsync(t => t.TripId == tripId && t.Status == TransactionStatus.Success, ct)`.
- **`PaymentRepository.GetPendingRideTransactionAsync`** (dòng 21). Tìm giao dịch thu cước đang chờ của chuyến.
  - Chữ ký `Task<Transaction?> GetPendingRideTransactionAsync(Guid tripId, CancellationToken ct = default)`.
  - Biểu thức `db.Transactions .Where(t => t.TripId == tripId && t.TransactionType == TransactionType.RidePayment && t.Status == TransactionStatus.PaymentPending) .OrderByDescending(t => t.CreatedAt) .FirstOrDefaultAsync(ct)`.
- **`PaymentRepository.GetTransactionWithEntriesAsync`** (dòng 27). Đọc giao dịch kèm các dòng sổ cái để đối chiếu hoặc đảo chiều.
  - Chữ ký `Task<Transaction?> GetTransactionWithEntriesAsync(Guid transactionId, CancellationToken ct = default)`.
  - Biểu thức `db.Transactions .Include(t => t.LedgerEntries) .FirstOrDefaultAsync(t => t.Id == transactionId, ct)`.
- **`PaymentRepository.GetAccountAsync`** (dòng 32). Tra tài khoản theo chủ sở hữu. Tầng ứng dụng trả AccountDto hoặc lỗi khi thiếu, repository tra thêm theo loại tài khoản.
  - Chữ ký `Task<Account?> GetAccountAsync(Guid ownerId, AccountType type, CancellationToken ct = default)`.
  - Biểu thức `db.Accounts.FirstOrDefaultAsync(a => a.OwnerId == ownerId && a.AccountType == type, ct)`.
- **`PaymentRepository.GetPrimaryAccountByOwnerAsync`** (dòng 35). Tra tài khoản chính theo ID chủ sở hữu.
  - Chữ ký `Task<Account?> GetPrimaryAccountByOwnerAsync(Guid ownerId, CancellationToken ct = default)`.
  - Biểu thức `db.Accounts .AsNoTracking() .Where(a => a.OwnerId == ownerId && a.AccountType != AccountType.EscrowHolding) .OrderBy(a => a.AccountType) .FirstOrDefaultAsync(ct)`.
- **`PaymentRepository.ResolveTokenAsync`** (dòng 42). Tìm token của khách theo provider và ID, hoặc theo quy tắc mặc định.
  - Chữ ký `Task<PaymentToken?> ResolveTokenAsync(Guid riderId, string provider, Guid? tokenId, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `tokenId.HasValue && tokenId.Value != Guid.Empty`.
  - Lời gọi trong thân hàm `db.PaymentTokens.Where`, `query.Where`, `query.OrderByDescending(t => t.IsDefault).ThenByDescending`, `query.OrderByDescending`, `query.FirstOrDefaultAsync`.
- **`PaymentRepository.GetUserTokensAsync`** (dòng 53). Đọc token của người dùng, có lựa chọn theo dõi thay đổi EF.
  - Chữ ký `Task<List<PaymentToken>> GetUserTokensAsync(Guid userId, bool asNoTracking = false, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `asNoTracking`.
  - Lời gọi trong thân hàm `db.PaymentTokens.Where`, `query.AsNoTracking`, `query.OrderByDescending(t => t.IsDefault).ThenByDescending(t => t.CreatedAt).ToListAsync`, `query.OrderByDescending(t => t.IsDefault).ThenByDescending`, `query.OrderByDescending`.
- **`PaymentRepository.AddPaymentToken`** (dòng 60). Đưa token mới vào DbContext.
  - Chữ ký `void AddPaymentToken(PaymentToken token)`.
  - Biểu thức `db.PaymentTokens.Add(token)`.
- **`PaymentRepository.AddTransaction`** (dòng 61). Đưa giao dịch mới vào DbContext.
  - Chữ ký `void AddTransaction(Transaction transaction)`.
  - Biểu thức `db.Transactions.Add(transaction)`.
- **`PaymentRepository.AddLedgerEntries`** (dòng 62). Đưa tập dòng sổ cái vào DbContext.
  - Chữ ký `void AddLedgerEntries(IEnumerable<LedgerEntry> entries)`.
  - Biểu thức `db.LedgerEntries.AddRange(entries)`.
- **`PaymentRepository.AddOutboxMessage`** (dòng 63). Đưa thông điệp outbox vào DbContext.
  - Chữ ký `void AddOutboxMessage(OutboxMessage message)`.
  - Biểu thức `db.OutboxMessages.Add(message)`.
- **`PaymentRepository.ClearTracking`** (dòng 64). Xóa các entity đang được theo dõi trong EF trước khi xử lý tiếp.
  - Chữ ký `void ClearTracking()`.
  - Biểu thức `db.ChangeTracker.Clear()`.
- **`PaymentRepository.SaveChangesAsync`** (dòng 65). Gọi EF Core lưu các thay đổi đang theo dõi.
  - Chữ ký `Task SaveChangesAsync(CancellationToken ct = default)`.
  - Biểu thức `db.SaveChangesAsync(ct)`.
- **`PaymentRepository.SaveLedgerChangesAsync`** (dòng 67). Lưu sổ cái và áp các thay đổi số dư trong giao dịch DB.
  - Chữ ký `Task SaveLedgerChangesAsync( IReadOnlyCollection<LedgerEntry> entries, Guid? walletToDebit, CancellationToken ct)`.
  - Điều kiện tiêu biểu `transaction is null`, `checkFunds && account.Balance < debits`, `checkFunds`, `updated == 0`, `transaction is not null`.
  - Lời gọi trong thân hàm `db.Database.IsRelational`, `db.Database.BeginTransactionAsync`, `entries.GroupBy(entry => entry.AccountId).OrderBy`, `entries.GroupBy`, `group.Where(entry => entry.EntryType == EntryType.Debit).Sum`, `group.Where`, `group.Where(entry => entry.EntryType == EntryType.Credit).Sum`, `db.Accounts.FindAsync`, `AccountNotFound`, `InsufficientFunds`, `db.Accounts.Where`, `accounts.Where`.
- **`PaymentRepository.InsufficientFunds`** (dòng 110). Tạo lỗi nghiệp vụ thiếu số dư.
  - Chữ ký `PaymentException InsufficientFunds()`.
  - Biểu thức `new(ErrorCodes.InsufficientBalance, 422, "So du trong vi khong du de thanh toan. Vui long nap them tien.")`.
- **`PaymentRepository.AccountNotFound`** (dòng 114). Tạo lỗi nghiệp vụ không tìm thấy tài khoản.
  - Chữ ký `PaymentException AccountNotFound(Guid accountId)`.
  - Biểu thức `new(ErrorCodes.NotFound, 404, $"Khong tim thay tai khoan {accountId}.")`.

### `PaymentService.csproj`

[Mở file nguồn](../src/PaymentService/PaymentService.csproj)

Cấu hình biên dịch và các phụ thuộc của project.

- SDK `Microsoft.NET.Sdk.Web`, framework `net10.0`.
- Gói NuGet `Microsoft.Extensions.Caching.StackExchangeRedis` phiên bản `10.0.14`.
- Gói NuGet `Microsoft.AspNetCore.OpenApi` phiên bản `10.0.12`.
- Gói NuGet `Microsoft.EntityFrameworkCore.Design` phiên bản `10.0.12`.
- Gói NuGet `Microsoft.EntityFrameworkCore.Relational` phiên bản `10.0.12`.
- Gói NuGet `Npgsql.EntityFrameworkCore.PostgreSQL` phiên bản `10.0.3`.
- Gói NuGet `Scalar.AspNetCore` phiên bản `2.17.12`.
- Gói NuGet `OpenTelemetry.Extensions.Hosting` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Instrumentation.AspNetCore` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Instrumentation.Http` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Exporter.Console` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Exporter.OpenTelemetryProtocol` phiên bản `1.21.0`.
- Project tham chiếu `../Shared.Contracts/Shared.Contracts.csproj`.
- Project tham chiếu `../Shared.Security/Shared.Security.csproj`.
- Project tham chiếu `../Shared.Messaging/Shared.Messaging.csproj`.

### `PaymentService.http`

[Mở file nguồn](../src/PaymentService/PaymentService.http)

Mẫu gọi HTTP để chạy từ IDE. Biến đầu file thiết lập địa chỉ service. Các request minh họa thao tác sau.

- `GET {{PaymentService_HostAddress}}/api/accounts/{{riderId}}`
- `POST {{PaymentService_HostAddress}}/api/payments/process`
- `POST {{PaymentService_HostAddress}}/api/payments/process`
- `POST {{PaymentService_HostAddress}}/api/payments/process`
- `GET {{PaymentService_HostAddress}}/api/accounts/{{driverId}}`
- `GET {{PaymentService_HostAddress}}/api/accounts/{{platformId}}`
- `POST {{PaymentService_HostAddress}}/api/payments/{{pay.response.body.$.data.transactionId}}/refund`
- `POST {{PaymentService_HostAddress}}/api/payment-tokens`
- `GET {{PaymentService_HostAddress}}/api/payment-tokens`
- `POST {{PaymentService_HostAddress}}/api/payments/process`

### `Program.cs`

[Mở file nguồn](../src/PaymentService/Program.cs)

Nối xác thực, xử lý ngoại lệ, PostgreSQL, Redis, snapshot client, nghiệp vụ và worker outbox. Chuẩn bị database rồi mở HTTP API.

**Hàm và handler**

- **`MapGet "/"`** (dòng 131). Trả HTTP 200 kèm tên service và trạng thái Running.
  - Biểu thức `Results.Ok(new { Service = "PaymentService", Status = "Running" })`.

Các điểm đăng ký trực tiếp `builder.Services.AddSwiftRideAuthentication` (dòng 21), `builder.Services.AddOpenTelemetry` (dòng 30), `builder.Services.AddOpenApi` (dòng 51), `builder.Services.AddExceptionHandler<PaymentExceptionHandler>` (dòng 52), `builder.Services.AddProblemDetails` (dòng 53), `builder.Services.AddStackExchangeRedisCache` (dòng 58), `builder.Services.AddSingleton<IConnectionMultiplexer>` (dòng 64), `builder.Services.AddSingleton<PaymentService.Infrastructure.RedisIdempotencyGuard>` (dòng 67), `builder.Services.AddDbContext<PaymentDbContext>` (dòng 70), `builder.Services.AddSingleton<PaymentMethodFactory>` (dòng 74), `builder.Services.AddScoped<IPaymentRepository, PaymentRepository>` (dòng 75), `builder.Services.AddScoped<PaymentAppService>` (dòng 76), `builder.Services.AddScoped<PaymentRequestAuthorization>` (dòng 77), `builder.Services.AddHttpClient<ITripSnapshotClient, TripSnapshotClient>` (dòng 78), `builder.Services.AddSwiftRideKafka` (dòng 85), `builder.Services.AddHostedService<PaymentOutboxPublisherService>` (dòng 105), `app.UseExceptionHandler` (dòng 119), `app.UseHttpsRedirection` (dòng 127), `app.UseAuthentication` (dòng 128), `app.UseAuthorization` (dòng 129), `app.MapGet` (dòng 131), `app.MapPaymentEndpoints` (dòng 132).

### `Properties/launchSettings.json`

[Mở file nguồn](../src/PaymentService/Properties/launchSettings.json)

Profile chạy local cho IDE hoặc dotnet run, gồm URL và biến môi trường.

- `$schema`
- `profiles`
- `http`
- `commandName`
- `dotnetRunMessages`
- `launchBrowser`
- `applicationUrl`
- `environmentVariables`
- `ASPNETCORE_ENVIRONMENT`
- `https`

### `appsettings.Development.json`

[Mở file nguồn](../src/PaymentService/appsettings.Development.json)

Cấu hình ghi đè khi chạy trong môi trường Development.

- `Logging` gồm `LogLevel`.

### `appsettings.json`

[Mở file nguồn](../src/PaymentService/appsettings.json)

Thiết lập nền cho service, đọc từ cấu hình ASP.NET Core.

- `Logging` gồm `LogLevel`.
- `AllowedHosts`.
- `ConnectionStrings` gồm `Redis`.

## Shared.Contracts

Thư viện hợp đồng sự kiện, kết quả HTTP và metric nghiệp vụ.

### `BusinessMetrics.cs`

[Mở file nguồn](../src/Shared.Contracts/BusinessMetrics.cs)

Khai báo meter, bộ đếm kết quả ghép và thanh toán, histogram thời gian ghép.

**Kiểu và dữ liệu**

- `BusinessMetrics` (class, dòng 3).

Trường và hằng số khai báo trực tiếp `Meter = new("SwiftRide.Metrics")`, `MatchingDuration = Meter.CreateHistogram<double>("swiftride.matching.duration", unit: "s")`, `PaymentResults = Meter.CreateCounter<long>("swiftride.payment.results", description: "Payment attempts by outcome, including retries.")`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Common/ApiResponse.cs`

[Mở file nguồn](../src/Shared.Contracts/Common/ApiResponse.cs)

Phong bì phản hồi HTTP gồm dữ liệu, mã trạng thái, lỗi và trace ID.

**Kiểu và dữ liệu**

- `ApiError` (record, dòng 5).
  - Tham số `(string Code, string Message, string? Field = null)`.
- `ApiResponse` (record, dòng 7).
  - Tham số `( int StatusCode, string Message, T? Data, object? Meta = null, List<ApiError>? Errors = null, string? TraceId = null)`.

**Hàm và handler**

- **`ApiResponse.Ok`** (dòng 15). Tạo phong bì thành công HTTP 200.
  - Chữ ký `ApiResponse<T> Ok(T data, string message = "Success", string? traceId = null)`.
  - Biểu thức `new(200, message, data, null, null, traceId ?? Activity.Current?.Id)`.
- **`ApiResponse.Created`** (dòng 18). Tạo phong bì thành công HTTP 201.
  - Chữ ký `ApiResponse<T> Created(T data, string message = "Created", string? traceId = null)`.
  - Biểu thức `new(201, message, data, null, null, traceId ?? Activity.Current?.Id)`.
- **`ApiResponse.Fail`** (dòng 21). Tạo phản hồi lỗi hoặc từ chối chuyển trạng thái, tùy lớp khai báo.
  - Chữ ký `ApiResponse<T> Fail(int statusCode, string code, string message, string? field = null, string? traceId = null)`.
  - Biểu thức `new(statusCode, message, default, null, [new ApiError(code, message, field)], traceId ?? Activity.Current?.Id)`.

### `Common/PaymentMethods.cs`

[Mở file nguồn](../src/Shared.Contracts/Common/PaymentMethods.cs)

Danh mục phương thức dùng chung cho TripService và PaymentService.

- Các hằng `Wallet`, `Momo`, `VNPay` và `Stripe` là giá trị chuẩn dùng trong REST, TripDB và Kafka.
- **`PaymentMethods.Normalize`** (dòng 12) nhận `string?`, đối chiếu tên không phân biệt chữ hoa thường và trả giá trị chuẩn hoặc `null`.

### `Common/TripQuoteSnapshot.cs`

[Mở file nguồn](../src/Shared.Contracts/Common/TripQuoteSnapshot.cs)

Hợp đồng báo giá dùng giữa Matching và Trip, gồm giá, tọa độ, loại xe, chủ sở hữu và hạn dùng.

**Kiểu và dữ liệu**

- `TripQuoteSnapshot` (record, dòng 3).
  - Tham số `( Guid QuoteId, Guid RiderId, decimal? PickupLatitude, decimal? PickupLongitude, decimal? DropoffLatitude, decimal? DropoffLongitude, string VehicleType, decimal DistanceKm, int EstimatedDurationMinutes, decimal TotalFare, DateTimeOffset ExpiresAt)`.

**Hàm và handler**

- **`TripQuoteSnapshot.NormalizeCoordinate`** (dòng 17). Chuẩn hóa độ chính xác tọa độ để các service dùng cùng cách đối chiếu.
  - Chữ ký `decimal NormalizeCoordinate(decimal coordinate)`.
  - Biểu thức `Math.Round(coordinate, 6, MidpointRounding.AwayFromZero)`.

### `Events/IntegrationEvents.cs`

[Mở file nguồn](../src/Shared.Contracts/Events/IntegrationEvents.cs)

Tập record Kafka dùng giữa các service. Mỗi record mô tả dữ liệu tối thiểu để bên nhận xử lý một sự kiện hoặc lệnh.

**Kiểu và dữ liệu**

- `TripRequestedEvent` (record, dòng 4).
  - Tham số `( Guid TripId, Guid RiderId, decimal PickupLatitude, decimal PickupLongitude, string PickupAddress, decimal DropoffLatitude, decimal DropoffLongitude, string DropoffAddress, string VehicleType, decimal DistanceKm, int EstimatedDurationMinutes, decimal EstimatedFare, List<Guid> ExcludedDriverIds, DateTimeOffset Deadline = default)`.
- `RetryMatchingCommand` (record, dòng 21).
  - Tham số `( Guid TripId, decimal PickupLatitude, decimal PickupLongitude, string PickupAddress, decimal DropoffLatitude, decimal DropoffLongitude, string DropoffAddress, string VehicleType, decimal DistanceKm, int EstimatedDurationMinutes, decimal EstimatedFare, int Attempt, List<Guid> ExcludedDriverIds, DateTimeOffset Deadline = default)`.
- `TripOfferProposedEvent` (record, dòng 38).
  - Tham số `(Guid TripId, Guid DriverId, int Attempt)`.
- `MatchingAttemptClosedEvent` (record, dòng 39).
  - Tham số `(Guid TripId, int Attempt)`.
- `TripOfferDispatchedEvent` (record, dòng 42).
  - Tham số `( Guid TripId, Guid DriverId, string PickupAddress, decimal PickupLatitude, decimal PickupLongitude, string DropoffAddress, decimal DropoffLatitude, decimal DropoffLongitude, decimal EstimatedFare, decimal DistanceKm, int DurationMinutes, int CountdownSeconds, DateTimeOffset ExpiresAt, Guid OfferId = default)`.
- `TripOfferExpiredEvent` (record, dòng 59).
  - Tham số `(Guid TripId, Guid DriverId, string Message, Guid OfferId = default)`.
- `DriverRejectedOfferEvent` (record, dòng 62).
  - Tham số `(Guid TripId, Guid DriverId, string? Reason)`.
- `MatchingFailedEvent` (record, dòng 65).
  - Tham số `(Guid TripId, string Reason, int Attempt = 0)`.
- `TripAcceptedEvent` (record, dòng 68).
  - Tham số `(Guid TripId, Guid DriverId, Guid RiderId)`.
- `DriverLocationUpdatedEvent` (record, dòng 71).
  - Tham số `( Guid? TripId, Guid DriverId, decimal Latitude, decimal Longitude, double? Bearing, double? Speed, DateTimeOffset UpdatedAt)`.
- `TripDroppedOffEvent` (record, dòng 81).
  - Tham số `(Guid TripId, Guid RiderId, Guid DriverId, decimal ActualFare, string PaymentMethod, string IdempotencyKey, Guid? PaymentTokenId = null)`.
  - `PaymentMethod` và `PaymentTokenId` đến từ TripDB. Wallet có `PaymentTokenId` bằng `null`.
- `PaymentSettledEvent` (record, dòng 91).
  - Tham số `( Guid TripId, Guid TransactionId, decimal TotalAmount, string PaymentMethod, decimal DriverCreditAmount)`.
- `PaymentFailedEvent` (record, dòng 99).
  - Tham số `(Guid TripId, string Status, string Reason)`.
- `TripCancelledEvent` (record, dòng 102).
  - Tham số `(Guid TripId, Guid? DriverId, Guid RiderId, string Reason)`.
- `TripCompletedEvent` (record, dòng 103).
  - Tham số `(Guid TripId, Guid RiderId, Guid DriverId, decimal TotalAmount, Guid TransactionId)`.
- `TripStatusChangedEvent` (record, dòng 106).
  - Tham số `( Guid TripId, string NewStatus, Guid? DriverId, DateTimeOffset Timestamp, string? CancellationReason = null)`.
- `PaymentRefundedEvent` (record, dòng 110).
  - Tham số `( Guid TransactionId, Guid TripId, Guid RefundTransactionId, decimal RefundAmount, string Reason)`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Shared.Contracts.csproj`

[Mở file nguồn](../src/Shared.Contracts/Shared.Contracts.csproj)

Cấu hình biên dịch và các phụ thuộc của project.

- SDK `Microsoft.NET.Sdk`, framework `net10.0`.

## Shared.Messaging

Thư viện khởi tạo dữ liệu và kết nối Kafka bằng MassTransit.

### `DatabaseStartup.cs`

[Mở file nguồn](../src/Shared.Messaging/DatabaseStartup.cs)

Chạy việc chuẩn bị database với cơ chế thử lại phục vụ lúc hạ tầng mới khởi động.

**Kiểu và dữ liệu**

- `DatabaseStartup` (class, dòng 6).

Trường và hằng số khai báo trực tiếp `Timeout = TimeSpan.FromMinutes(2)`, `LeaseDuration = TimeSpan.FromMinutes(3)`.

**Hàm và handler**

- **`DatabaseStartup.RunAsync`** (dòng 11). Chạy thao tác khởi tạo database, chờ và thử lại khi gặp lỗi theo giới hạn cấu hình.
  - Chữ ký `Task RunAsync( string redisConnection, string service, Func<CancellationToken, Task> initialize, ILogger logger)`.
  - Lời gọi trong thân hàm `ConnectionMultiplexer.ConnectAsync`, `redis.GetDatabase`, `Guid.NewGuid().ToString`, `Guid.NewGuid`, `database.LockTakeAsync`, `Task.Delay`, `TimeSpan.FromMilliseconds`, `timeout.Token.ThrowIfCancellationRequested`, `initialize`, `database.LockReleaseAsync`, `logger.LogWarning`.

### `KafkaConsumerFailure.cs`

[Mở file nguồn](../src/Shared.Messaging/KafkaConsumerFailure.cs)

Mô tả thông điệp lỗi consumer để ghi lại ngữ cảnh xử lý thất bại.

**Kiểu và dữ liệu**

- `KafkaConsumerFailure` (record, dòng 3).
  - Tham số `( string Topic, string ConsumerGroup, string MessageType, byte[] Body, string ExceptionType, string Error, DateTime ExceptionTimestamp)`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `KafkaMessaging.cs`

[Mở file nguồn](../src/Shared.Messaging/KafkaMessaging.cs)

Các extension và helper cấu hình Kafka rider, topics, producer, consumer và phát outbox.

**Kiểu và dữ liệu**

- `KafkaMessaging` (class, dòng 10).

Trường và hằng số khai báo trực tiếp `AdminRequestTimeout = TimeSpan.FromSeconds(15)`.

**Hàm và handler**

- **`KafkaMessaging.AddSwiftRideKafka`** (dòng 14). Đăng ký MassTransit và Kafka rider vào DI.
  - Chữ ký `IServiceCollection AddSwiftRideKafka( this IServiceCollection services, Action<IRiderRegistrationConfigurator> configure)`.
  - Lời gọi trong thân hàm `services.AddMassTransit`, `bus.UsingInMemory`, `bus.AddRider`, `rider.AddKafkaProducer<KafkaConsumerFailure>`, `configure`.
- **`KafkaMessaging.GetBootstrapServers`** (dòng 29). Đọc địa chỉ Kafka bootstrap từ cấu hình.
  - Chữ ký `string GetBootstrapServers(this IConfiguration configuration)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(bootstrapServers)`.
  - Lời gọi trong thân hàm `string.IsNullOrWhiteSpace`.
- **`KafkaMessaging.EnsureTopicsAsync`** (dòng 38). Đọc định nghĩa topic và yêu cầu Kafka tạo hoặc đối chiếu cấu hình.
  - Chữ ký `Task EnsureTopicsAsync(string bootstrapServers)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(topic.Name) || topic.NumPartitions < 1 || topic.ReplicationFactor < 1 || topic.Configs is not { Count: > 0 }`, `missing.Length > 0`, `existing.Length > 0`.
  - Lời gọi trong thân hàm `File.OpenRead`, `Path.Combine`, `JsonSerializer.DeserializeAsync<TopicSpecification[]>`, `string.IsNullOrWhiteSpace`, `specifications.ToDictionary`, `KafkaTopics.All.Where(name => !topics.ContainsKey(name)).ToArray`, `KafkaTopics.All.Where`, `topics.ContainsKey`, `string.Join`, `new AdminClientBuilder(new AdminClientConfig { BootstrapServers = bootstrapServers }).Build`, `admin.CreateTopicsAsync`, `exception.Results.All`.
- **`KafkaMessaging.ApplyTopicConfigsAsync`** (dòng 82). Áp cấu hình topic qua Kafka admin client.
  - Chữ ký `Task ApplyTopicConfigsAsync( IAdminClient admin, IReadOnlyDictionary<string, TopicSpecification> topics, IReadOnlyCollection<ConfigResource> existing)`.
  - Điều kiện tiêu biểu `updates.Count > 0`, `changes.Count > 0`.
  - Lời gọi trong thân hàm `admin.DescribeConfigsAsync`, `settings .Where`, `config.Entries.TryGetValue`, `changes.Add`, `admin.IncrementalAlterConfigsAsync`.
- **`KafkaMessaging.AddKafkaProducer`** (dòng 119). Đăng ký producer có kiểu sự kiện và topic tương ứng.
  - Chữ ký `void AddKafkaProducer<TEvent>(this IRiderRegistrationConfigurator rider, string topic)`.
  - Lời gọi trong thân hàm `rider.AddProducer<string, TEvent>`.
- **`KafkaMessaging.AddKafkaConsumerEndpoint`** (dòng 130). Cấu hình endpoint Kafka, consumer và đường xử lý lỗi.
  - Chữ ký `void AddKafkaConsumerEndpoint<TEvent, TConsumer>( this IKafkaFactoryConfigurator kafka, IRiderRegistrationContext context, string topic, string group, Action<IRetryConfigurator>? retry = null)`.
  - Điều kiện tiêu biểu `retry is not null`.
  - Lời gọi trong thân hàm `kafka.TopicEndpoint<string, TEvent>`, `TimeSpan.FromSeconds`, `endpoint.UseMessageRetry`, `endpoint.ConfigureConsumer<TConsumer>`, `endpoint.ConfigureError`, `pipe.UseExecuteAsync`, `context.CreateScope`, `scope.ServiceProvider.GetRequiredService<ITopicProducer<string, KafkaConsumerFailure>>`, `producer.Produce`, `failure.Body.GetBytes`, `failure.Exception.GetType`.
- **`KafkaMessaging.ProduceOutboxEvent`** (dòng 162). Lấy Kafka producer theo kiểu sự kiện, sau đó gửi thông điệp với khóa chuyến và ID outbox.
  - Chữ ký `Task ProduceOutboxEvent<TEvent>( this IServiceProvider services, TEvent message, Guid tripId, Guid messageId, CancellationToken cancellationToken)`.
  - Lời gọi trong thân hàm `services.GetRequiredService<ITopicProducer<string, TEvent>>`, `producer.Produce`, `tripId.ToString`, `Pipe.Execute<KafkaSendContext<string, TEvent>>`.
- **`KafkaMessaging.PublishOutboxEvent`** (dòng 176). Giải mã payload, chọn khóa và dùng producer để phát sự kiện outbox.
  - Chữ ký `Task<TEvent> PublishOutboxEvent<TEvent>( this IServiceProvider services, string payload, JsonSerializerOptions? jsonOptions, Func<TEvent, Guid> getTripId, Guid messageId, CancellationToken cancellationToken)`.
  - Lời gọi trong thân hàm `JsonSerializer.Deserialize<TEvent>`, `services.ProduceOutboxEvent`, `getTripId`.

### `KafkaTopics.cs`

[Mở file nguồn](../src/Shared.Messaging/KafkaTopics.cs)

Các hằng số tên topic giúp producer và consumer dùng cùng tên.

**Kiểu và dữ liệu**

- `KafkaTopics` (class, dòng 3).
  - `IReadOnlyList<string> All`.

Trường và hằng số khai báo trực tiếp `TripRequested = "swiftride.trip.requested.v1"`, `TripAccepted = "swiftride.trip.accepted.v1"`, `TripOfferProposed = "swiftride.trip.offer-proposed.v1"`, `TripOfferDispatched = "swiftride.trip.offer-dispatched.v1"`, `TripOfferExpired = "swiftride.trip.offer-expired.v1"`, `TripStatusChanged = "swiftride.trip.status-changed.v1"`, `TripDroppedOff = "swiftride.trip.dropped-off.v1"`, `TripCancelled = "swiftride.trip.cancelled.v1"`, `TripCompleted = "swiftride.trip.completed.v1"`, `MatchingRetry = "swiftride.matching.retry.v1"`, `MatchingFailed = "swiftride.matching.failed.v1"`, `MatchingAttemptClosed = "swiftride.matching.attempt-closed.v1"`, `DriverRejectedOffer = "swiftride.driver.rejected-offer.v1"`, `DriverLocationUpdated = "swiftride.driver.location-updated.v1"`, `PaymentSettled = "swiftride.payment.settled.v1"`, `PaymentFailed = "swiftride.payment.failed.v1"`, `PaymentRefunded = "swiftride.payment.refunded.v1"`, `ConsumerFailures = "swiftride.consumer-failures.v1"`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Shared.Messaging.csproj`

[Mở file nguồn](../src/Shared.Messaging/Shared.Messaging.csproj)

Cấu hình biên dịch và các phụ thuộc của project.

- SDK `Microsoft.NET.Sdk`, framework `net10.0`.
- Gói NuGet `MassTransit.Kafka` phiên bản `8.5.12`.
- Gói NuGet `StackExchange.Redis` phiên bản `2.7.27`.
- File kèm theo `kafka-topics.json`.

### `kafka-topics.json`

[Mở file nguồn](../src/Shared.Messaging/kafka-topics.json)

Danh sách topic Kafka, số partition, hệ số sao chép và cấu hình của topic.

- `swiftride.trip.requested.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.trip.accepted.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.trip.offer-proposed.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.trip.offer-dispatched.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.trip.offer-expired.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.trip.status-changed.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.trip.dropped-off.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.trip.cancelled.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.trip.completed.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.matching.retry.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.matching.failed.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.matching.attempt-closed.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.driver.rejected-offer.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.driver.location-updated.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.payment.settled.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.payment.failed.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.payment.refunded.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.
- `swiftride.consumer-failures.v1` có 3 partition, hệ số sao chép 1.
  - Thiết lập `cleanup.policy = delete`, `retention.ms = 604800000`, `retention.bytes = -1`, `max.message.bytes = 1048588`, `min.insync.replicas = 1`.

## Shared.Security

Thư viện cấu hình xác thực và đọc danh tính dùng chung.

### `AuthenticationExtensions.cs`

[Mở file nguồn](../src/Shared.Security/AuthenticationExtensions.cs)

Đăng ký JWT bearer dùng chung và cung cấp extension lấy GUID người dùng từ principal.

**Kiểu và dữ liệu**

- `AuthenticationExtensions` (class, dòng 10).

**Hàm và handler**

- **`AuthenticationExtensions.AddSwiftRideAuthentication`** (dòng 12). Đăng ký kiểm tra JWT bearer và cấu hình nhận token cho các đường dẫn được hỗ trợ.
  - Chữ ký `IServiceCollection AddSwiftRideAuthentication( this IServiceCollection services, IConfiguration configuration, bool signalR = false)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32`, `signalR`, `context.Request.Path.StartsWithSegments("/hubs/trips") && context.Request.Query.TryGetValue("access_token", out var token)`.
  - Lời gọi trong thân hàm `string.IsNullOrWhiteSpace`, `Encoding.UTF8.GetByteCount`, `services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer`, `services.AddAuthentication`, `Encoding.UTF8.GetBytes`, `context.Request.Path.StartsWithSegments`, `context.Request.Query.TryGetValue`, `services.AddAuthorization`.
- **`AuthenticationExtensions.AuthenticatedUserId`** (dòng 51). Lấy GUID từ claims của người đã xác thực.
  - Chữ ký `Guid? AuthenticatedUserId(this ClaimsPrincipal? principal)`.
  - Điều kiện tiêu biểu `principal?.Identity?.IsAuthenticated != true`.
  - Lời gọi trong thân hàm `principal.FindFirstValue`, `Guid.TryParse`.

### `Shared.Security.csproj`

[Mở file nguồn](../src/Shared.Security/Shared.Security.csproj)

Cấu hình biên dịch và các phụ thuộc của project.

- SDK `Microsoft.NET.Sdk`, framework `net10.0`.
- Gói NuGet `Microsoft.AspNetCore.Authentication.JwtBearer` phiên bản `10.0.12`.

## TripService

Quản lý vòng đời chuyến, báo giá đã chốt, lời mời tài xế, lịch sử và cập nhật SignalR.

### `Api/.gitkeep`

[Mở file nguồn](../src/TripService/Api/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Api/Hubs/SignalRRealtimeConsumers.cs`

[Mở file nguồn](../src/TripService/Api/Hubs/SignalRRealtimeConsumers.cs)

Chuyển sự kiện Kafka thành thông báo SignalR cho room chuyến hoặc room tài xế.

**Kiểu và dữ liệu**

- `TripOfferDispatchedConsumer` (class, dòng 10) khai báo `IConsumer<TripOfferDispatchedEvent>`.
  - Tham số `(IHubContext<TripHub> hubContext, ITripReader trips, TimeProvider clock)`.
- `TripOfferExpiredConsumer` (class, dòng 45) khai báo `IConsumer<TripOfferExpiredEvent>`.
  - Tham số `(IHubContext<TripHub> hubContext)`.
- `DriverLocationUpdatedConsumer` (class, dòng 64) khai báo `IConsumer<DriverLocationUpdatedEvent>`.
  - Tham số `(IHubContext<TripHub> hubContext)`.
- `PaymentSettledSignalRConsumer` (class, dòng 88) khai báo `IConsumer<PaymentSettledEvent>`.
  - Tham số `(IHubContext<TripHub> hubContext)`.
- `TripAcceptedSignalRConsumer` (class, dòng 110) khai báo `IConsumer<TripAcceptedEvent>`.
  - Tham số `(IHubContext<TripHub> hubContext)`.
- `TripCancelledSignalRConsumer` (class, dòng 129) khai báo `IConsumer<TripCancelledEvent>`.
  - Tham số `(IHubContext<TripHub> hubContext)`.
- `TripStatusChangedSignalRConsumer` (class, dòng 148) khai báo `IConsumer<TripStatusChangedEvent>`.
  - Tham số `(IHubContext<TripHub> hubContext)`.

**Hàm và handler**

- **`TripOfferDispatchedConsumer.Consume`** (dòng 13). Đọc lại chuyến, kiểm tra lời mời còn hiệu lực rồi gửi tới room tài xế.
  - Chữ ký `Task Consume(ConsumeContext<TripOfferDispatchedEvent> context)`.
  - Điều kiện tiêu biểu `trip is not { Status: TripStatus.Requested } || e.OfferId == Guid.Empty || trip.OfferId != e.OfferId || trip.OfferedDriverId != e.DriverId || remaining <= TimeSpan.Zero`.
  - Lời gọi trong thân hàm `trips.GetCurrentByIdAsync`, `clock.GetUtcNow`, `e.DriverId.ToString().ToLowerInvariant`, `e.DriverId.ToString`, `hubContext.Clients.Group(groupName) .SendAsync`, `hubContext.Clients.Group`, `Math.Ceiling`.
- **`TripOfferExpiredConsumer.Consume`** (dòng 48). Báo lời mời hết hiệu lực vào room tài xế.
  - Chữ ký `Task Consume(ConsumeContext<TripOfferExpiredEvent> context)`.
  - Lời gọi trong thân hàm `e.DriverId.ToString().ToLowerInvariant`, `e.DriverId.ToString`, `hubContext.Clients.Group(groupName) .SendAsync`, `hubContext.Clients.Group`.
- **`DriverLocationUpdatedConsumer.Consume`** (dòng 67). Gửi bản cập nhật GPS tới room chuyến nếu có TripId.
  - Chữ ký `Task Consume(ConsumeContext<DriverLocationUpdatedEvent> context)`.
  - Điều kiện tiêu biểu `e.TripId is not null`.
  - Lời gọi trong thân hàm `e.TripId.Value.ToString().ToLowerInvariant`, `e.TripId.Value.ToString`, `hubContext.Clients.Group(groupName) .SendAsync`, `hubContext.Clients.Group`.
- **`PaymentSettledSignalRConsumer.Consume`** (dòng 91). Báo thanh toán thành công vào room chuyến.
  - Chữ ký `Task Consume(ConsumeContext<PaymentSettledEvent> context)`.
  - Lời gọi trong thân hàm `e.TripId.ToString().ToLowerInvariant`, `e.TripId.ToString`, `hubContext.Clients.Group(groupName) .SendAsync`, `hubContext.Clients.Group`.
- **`TripAcceptedSignalRConsumer.Consume`** (dòng 113). Báo tài xế đã chấp nhận vào room chuyến.
  - Chữ ký `Task Consume(ConsumeContext<TripAcceptedEvent> context)`.
  - Lời gọi trong thân hàm `e.TripId.ToString().ToLowerInvariant`, `e.TripId.ToString`, `hubContext.Clients.Group(groupName) .SendAsync`, `hubContext.Clients.Group`.
- **`TripCancelledSignalRConsumer.Consume`** (dòng 132). Báo hủy vào room chuyến.
  - Chữ ký `Task Consume(ConsumeContext<TripCancelledEvent> context)`.
  - Lời gọi trong thân hàm `e.TripId.ToString().ToLowerInvariant`, `e.TripId.ToString`, `hubContext.Clients.Group(groupName) .SendAsync`, `hubContext.Clients.Group`.
- **`TripStatusChangedSignalRConsumer.Consume`** (dòng 151). Gửi trạng thái chuyến mới vào room chuyến.
  - Chữ ký `Task Consume(ConsumeContext<TripStatusChangedEvent> context)`.
  - Lời gọi trong thân hàm `hubContext.Clients.Group($"trip_{e.TripId:D}") .SendAsync`, `hubContext.Clients.Group`.

### `Api/Hubs/TripHub.cs`

[Mở file nguồn](../src/TripService/Api/Hubs/TripHub.cs)

Hub SignalR quản lý việc tham gia và rời room. Quyền room được xét theo tài xế hoặc thành viên chuyến.

**Kiểu và dữ liệu**

- `TripHub` (class, dòng 9) khai báo `Hub`.
  - Tham số `(ITripReader trips)`.

**Hàm và handler**

- **`TripHub.JoinDriverRoom`** (dòng 11). Kiểm tra người gọi sở hữu room tài xế rồi thêm kết nối vào group.
  - Chữ ký `Task JoinDriverRoom(string driverId)`.
  - Lời gọi trong thân hàm `RequireOwnDriverRoom`, `Groups.AddToGroupAsync`.
- **`TripHub.LeaveDriverRoom`** (dòng 17). Áp cùng kiểm tra quyền trước khi rời group tài xế.
  - Chữ ký `Task LeaveDriverRoom(string driverId)`.
  - Lời gọi trong thân hàm `RequireOwnDriverRoom`, `Groups.RemoveFromGroupAsync`.
- **`TripHub.JoinTripRoom`** (dòng 23). Kiểm tra người gọi thuộc chuyến rồi thêm kết nối vào group chuyến.
  - Chữ ký `Task JoinTripRoom(string tripId)`.
  - Điều kiện tiêu biểu `userId is null`, `trip is null || !((Context.User!.IsInRole("Rider") && trip.RiderId == userId) || (Context.User.IsInRole("Driver") && trip.DriverId == userId))`.
  - Lời gọi trong thân hàm `ParseRoomId`, `Context.User.AuthenticatedUserId`, `trips.GetByIdAsync`, `Context.User!.IsInRole`, `Context.User.IsInRole`, `Groups.AddToGroupAsync`.
- **`TripHub.LeaveTripRoom`** (dòng 37). Xóa kết nối khỏi group của mã chuyến.
  - Chữ ký `Task LeaveTripRoom(string tripId)`.
  - Điều kiện tiêu biểu `Context.User.AuthenticatedUserId() is null`.
  - Lời gọi trong thân hàm `ParseRoomId`, `Context.User.AuthenticatedUserId`, `Groups.RemoveFromGroupAsync`.
- **`TripHub.RequireOwnDriverRoom`** (dòng 46). Phân tích ID và kiểm tra role, GUID của người gọi.
  - Chữ ký `Guid RequireOwnDriverRoom(string value)`.
  - Điều kiện tiêu biểu `callerId is null`, `!Context.User!.IsInRole("Driver") || callerId != id`.
  - Lời gọi trong thân hàm `ParseRoomId`, `Context.User.AuthenticatedUserId`, `Context.User!.IsInRole`.
- **`TripHub.ParseRoomId`** (dòng 57). Chuyển chuỗi room ID sang GUID, báo lỗi Hub khi không hợp lệ.
  - Chữ ký `Guid ParseRoomId(string value)`.
  - Biểu thức `Guid.TryParse(value, out var id) && id != Guid.Empty ? id : throw new HubException("INVALID_ROOM_ID")`.

### `Api/TripEndpoints.cs`

[Mở file nguồn](../src/TripService/Api/TripEndpoints.cs)

Ánh xạ các thao tác HTTP của TripService sang ITripAppService và chuyển kết quả nghiệp vụ thành HTTP.

Các route bên dưới đều yêu cầu JWT. Vai trò bổ sung được khai báo cho nhóm tạo hoặc chốt chuyến và thao tác phản hồi offer.

- `POST /api/trips` gọi `CreateTripAsync` và yêu cầu vai trò `Rider`.
- `PUT /api/trips/{id:guid}/quote` gọi `AttachQuoteAsync` và yêu cầu vai trò `Rider`.
- `POST /api/trips/{id:guid}/confirm-quote` gọi `ConfirmQuoteAsync` và yêu cầu vai trò `Rider`.
- `GET /api/trips/active` gọi `GetActiveTripAsync`.
- `GET /api/trips/{id:guid}` gọi `GetTripByIdAsync`.
- `PUT /api/trips/{id:guid}/accept` gọi `AcceptTripAsync` và yêu cầu vai trò `Driver`.
- `PUT /api/trips/{id:guid}/reject` gọi `RejectTripAsync` và yêu cầu vai trò `Driver`.
- `PUT /api/trips/{id:guid}/start-route` gọi `StartRouteAsync`.
- `PUT /api/trips/{id:guid}/pick-up` gọi `PickUpAsync`.
- `PUT /api/trips/{id:guid}/drop-off` gọi `DropOffAsync`.
- `PUT /api/trips/{id:guid}/cancel` gọi `CancelTripAsync`.

**Kiểu và dữ liệu**

- `TripEndpoints` (class, dòng 7).

**Hàm và handler**

- **`TripEndpoints.MapTripEndpoints`** (dòng 9). Đăng ký các route và handler của nhóm chức năng này.
  - Chữ ký `IEndpointRouteBuilder MapTripEndpoints(this IEndpointRouteBuilder endpoints)`.
  - Lời gọi trong thân hàm `endpoints.MapGroup("/api/trips").RequireAuthorization`, `endpoints.MapGroup`, `trips.MapPost("", CreateTripAsync).RequireAuthorization`, `trips.MapPost`, `policy.RequireRole`, `trips.MapPut("/{id:guid}/quote", AttachQuoteAsync).RequireAuthorization`, `trips.MapPut`, `trips.MapPost("/{id:guid}/confirm-quote", ConfirmQuoteAsync).RequireAuthorization`, `trips.MapGet`, `trips.MapPut("/{id:guid}/accept", AcceptTripAsync).RequireAuthorization`, `trips.MapPut("/{id:guid}/reject", RejectTripAsync).RequireAuthorization`.
- **`TripEndpoints.CreateTripAsync`** (dòng 28). Đọc danh tính từ HTTP context, chuyển ID và dữ liệu đầu vào sang `ITripAppService.CreateTripAsync` rồi chuyển kết quả thành HTTP.
  - Chữ ký `Task<IResult> CreateTripAsync( HttpContext httpContext, CreateTripRequest request, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.CreateTripAsync`.
- **`TripEndpoints.ConfirmQuoteAsync`** (dòng 41). Đọc danh tính Rider, chuyển `ConfirmQuoteRequest` có lựa chọn thanh toán sang `ITripAppService.ConfirmQuoteAsync` rồi trả kết quả HTTP.
  - Chữ ký `Task<IResult> ConfirmQuoteAsync(Guid id, HttpContext httpContext, ConfirmQuoteRequest? request, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.ConfirmQuoteAsync`.
- **`TripEndpoints.AttachQuoteAsync`** (dòng 55). Đọc danh tính từ HTTP context, chuyển ID và dữ liệu đầu vào sang `ITripAppService.AttachQuoteAsync` rồi chuyển kết quả thành HTTP.
  - Chữ ký `Task<IResult> AttachQuoteAsync( Guid id, HttpContext httpContext, AttachQuoteRequest request, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.AttachQuoteAsync`.
- **`TripEndpoints.GetActiveTripAsync`** (dòng 69). Đọc danh tính từ HTTP context, chuyển ID và dữ liệu đầu vào sang `ITripAppService.GetActiveTripAsync` rồi chuyển kết quả thành HTTP.
  - Chữ ký `Task<IResult> GetActiveTripAsync( HttpContext httpContext, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.GetActiveTripAsync`.
- **`TripEndpoints.GetTripByIdAsync`** (dòng 81). Đọc danh tính từ HTTP context, chuyển ID và dữ liệu đầu vào sang `ITripAppService.GetTripByIdAsync` rồi chuyển kết quả thành HTTP.
  - Chữ ký `Task<IResult> GetTripByIdAsync( Guid id, HttpContext httpContext, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.GetTripByIdAsync`.
- **`TripEndpoints.AcceptTripAsync`** (dòng 94). Đọc danh tính từ HTTP context, chuyển ID và dữ liệu đầu vào sang `ITripAppService.AcceptTripAsync` rồi chuyển kết quả thành HTTP.
  - Chữ ký `Task<IResult> AcceptTripAsync( Guid id, Guid? offerId, HttpContext httpContext, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.AcceptTripAsync`.
- **`TripEndpoints.RejectTripAsync`** (dòng 108). Đọc danh tính từ HTTP context, chuyển ID và dữ liệu đầu vào sang `ITripAppService.RejectTripAsync` rồi chuyển kết quả thành HTTP.
  - Chữ ký `Task<IResult> RejectTripAsync( Guid id, Guid? offerId, HttpContext httpContext, TripActionRequest? request, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.RejectTripAsync`.
- **`TripEndpoints.StartRouteAsync`** (dòng 123). Đọc danh tính từ HTTP context, chuyển ID và dữ liệu đầu vào sang `ITripAppService.StartRouteAsync` rồi chuyển kết quả thành HTTP.
  - Chữ ký `Task<IResult> StartRouteAsync( Guid id, HttpContext httpContext, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.StartRouteAsync`.
- **`TripEndpoints.PickUpAsync`** (dòng 136). Đọc danh tính từ HTTP context, chuyển ID và dữ liệu đầu vào sang `ITripAppService.PickUpAsync` rồi chuyển kết quả thành HTTP.
  - Chữ ký `Task<IResult> PickUpAsync( Guid id, HttpContext httpContext, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.PickUpAsync`.
- **`TripEndpoints.DropOffAsync`** (dòng 149). Đọc danh tính từ HTTP context, chuyển GUID chuyến và GUID tài xế sang `ITripAppService.DropOffAsync`. Request dùng body rỗng.
  - Chữ ký `Task<IResult> DropOffAsync(Guid id, HttpContext httpContext, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.DropOffAsync`.
- **`TripEndpoints.CancelTripAsync`** (dòng 162). Đọc danh tính từ HTTP context, chuyển ID và dữ liệu đầu vào sang `ITripAppService.CancelTripAsync` rồi chuyển kết quả thành HTTP.
  - Chữ ký `Task<IResult> CancelTripAsync( Guid id, HttpContext httpContext, TripActionRequest? request, ITripAppService service, CancellationToken ct)`.
  - Điều kiện tiêu biểu `user.Error is not null`.
  - Lời gọi trong thân hàm `ReadUserId`, `ToResult`, `service.CancelTripAsync`.
- **`TripEndpoints.ToResult`** (dòng 176). Chuyển ApiResponse thành HTTP result với status tương ứng.
  - Chữ ký `IResult ToResult(ApiResponse<TripDto> response)`.
  - Biểu thức `Results.Json(response, statusCode: response.StatusCode)`.
- **`TripEndpoints.ReadUserId`** (dòng 179). Đọc GUID từ principal, đóng gói lỗi nếu không xác định được người dùng.
  - Chữ ký `(Guid Id, IResult? Error) ReadUserId(HttpContext httpContext)`.
  - Lời gọi trong thân hàm `httpContext.User.AuthenticatedUserId`, `ToResult`, `ApiResponse<TripDto>.Fail`.

### `Application/.gitkeep`

[Mở file nguồn](../src/TripService/Application/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Application/Consumers/MatchingFailedConsumer.cs`

[Mở file nguồn](../src/TripService/Application/Consumers/MatchingFailedConsumer.cs)

Chuyển sự kiện thất bại ghép và đề xuất tài xế sang TripAppService.

**Kiểu và dữ liệu**

- `MatchingFailedConsumer` (class, dòng 8) khai báo `IConsumer<MatchingFailedEvent>`.
  - Tham số `(TripAppService trips)`.
- `TripOfferProposedConsumer` (class, dòng 14) khai báo `IConsumer<TripOfferProposedEvent>`.
  - Tham số `(TripAppService trips)`.

**Hàm và handler**

- **`MatchingFailedConsumer.Consume`** (dòng 10). Chuyển lỗi ghép sang TripAppService để đối chiếu lượt và cập nhật chuyến.
  - Chữ ký `Task Consume(ConsumeContext<MatchingFailedEvent> context)`.
  - Biểu thức `trips.FailMatchingAsync(context.Message, context.CancellationToken)`.
- **`TripOfferProposedConsumer.Consume`** (dòng 16). Chuyển đề xuất tài xế đến luồng đăng ký offer của TripAppService.
  - Chữ ký `Task Consume(ConsumeContext<TripOfferProposedEvent> context)`.
  - Biểu thức `trips.RegisterOfferAsync(context.Message, context.CancellationToken)`.

### `Application/Consumers/PaymentFailedConsumer.cs`

[Mở file nguồn](../src/TripService/Application/Consumers/PaymentFailedConsumer.cs)

Đồng bộ kết quả thanh toán lỗi hoặc chờ về trạng thái của chuyến.

**Kiểu và dữ liệu**

- `PaymentFailedConsumer` (class, dòng 10) khai báo `IConsumer<PaymentFailedEvent>`.

**Hàm và handler**

- **`PaymentFailedConsumer.PaymentFailedConsumer`** (dòng 16). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `PaymentFailedConsumer( ITripReader tripReader, ITripWriter tripWriter, ILogger<PaymentFailedConsumer> logger)`.
- **`PaymentFailedConsumer.Consume`** (dòng 26). Đọc chuyến, kiểm tra trạng thái, ghi chuyển sang chờ thanh toán và outbox nếu đủ điều kiện.
  - Chữ ký `Task Consume(ConsumeContext<PaymentFailedEvent> context)`.
  - Điều kiện tiêu biểu `trip is null`, `trip.Status != TripStatus.DroppedOff`.
  - Lời gọi trong thân hàm `_tripReader.GetByIdAsync`, `_logger.LogWarning`, `_logger.LogInformation`, `TripState.FromStatus(trip.Status).RequestPayment`, `TripState.FromStatus`, `_tripWriter.UpdateWithOutboxAsync`, `TripStatusOutbox.Create`.

### `Application/Consumers/PaymentSettledConsumer.cs`

[Mở file nguồn](../src/TripService/Application/Consumers/PaymentSettledConsumer.cs)

Nhận thanh toán thành công và lưu trạng thái chuyến, lịch sử cùng sự kiện tiếp theo.

**Kiểu và dữ liệu**

- `PaymentSettledConsumer` (class, dòng 11) khai báo `IConsumer<PaymentSettledEvent>`.

Trường và hằng số khai báo trực tiếp `JsonOptions = new(JsonSerializerDefaults.Web)`.

**Hàm và handler**

- **`PaymentSettledConsumer.PaymentSettledConsumer`** (dòng 19). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `PaymentSettledConsumer( ITripReader tripReader, ITripWriter tripWriter, ILogger<PaymentSettledConsumer> logger)`.
- **`PaymentSettledConsumer.Consume`** (dòng 29). Đối chiếu trạng thái chuyến, áp Paid và Completed, lưu các mốc lịch sử và outbox.
  - Chữ ký `Task Consume(ConsumeContext<PaymentSettledEvent> context)`.
  - Điều kiện tiêu biểu `trip is null`, `trip.Status is not (TripStatus.DroppedOff or TripStatus.PaymentPending or TripStatus.Paid)`, `trip.DriverId is null`, `trip.Status is TripStatus.DroppedOff or TripStatus.PaymentPending`, `trip.Status == TripStatus.Paid`.
  - Lời gọi trong thân hàm `_tripReader.GetByIdAsync`, `_logger.LogWarning`, `_logger.LogInformation`, `TripState.FromStatus(trip.Status).ConfirmPayment`, `TripState.FromStatus`, `histories.Add`, `CreateHistory`, `TripState.FromStatus(trip.Status).Complete`, `nameof`, `JsonSerializer.Serialize`, `histories.Select(history => TripStatusOutbox.Create(trip, history)).ToList`, `histories.Select`.
- **`PaymentSettledConsumer.CreateHistory`** (dòng 92). Tạo bản ghi trạng thái trước và sau cùng thông tin theo dõi.
  - Chữ ký `TripStatusHistory CreateHistory( Guid tripId, TripStatus fromStatus, TripStatus toStatus, string reason, DateTimeOffset changedAt)`.
  - Biểu thức `new() { TripId = tripId, FromStatus = fromStatus, ToStatus = toStatus, Reason = reason, ChangedAt = changedAt }`.

### `Application/DTOs/TripDtos.cs`

[Mở file nguồn](../src/TripService/Application/DTOs/TripDtos.cs)

Hợp đồng request, response và ánh xạ Trip entity sang dữ liệu công khai.

**Kiểu và dữ liệu**

- `ApiError` (record, dòng 6).
  - Tham số `(string Code, string Message, string? Field = null)`.
- `ApiResponse` (record, dòng 8).
  - Tham số `( int StatusCode, string Message, T? Data, object? Meta = null, List<ApiError>? Errors = null, string? TraceId = null)`.
- `CreateTripRequest` (record, dòng 31).
  - Tham số `( Guid? QuoteId, decimal PickupLatitude, decimal PickupLongitude, string PickupAddress, decimal DropoffLatitude, decimal DropoffLongitude, string DropoffAddress, decimal DistanceKm = 0, int EstimatedDurationMinutes = 0, decimal EstimatedFare = 0, string VehicleType = "Bike")`.
- `AttachQuoteRequest` (record, dòng 44).
  - Tham số `(Guid QuoteId)`.
- `ConfirmQuoteRequest` (record, dòng 46).
  - Tham số `(Guid? QuoteId, string? PaymentMethod, Guid? PaymentTokenId = null)`. TripService yêu cầu phương thức và kiểm tra ID nguồn tiền theo phương thức.
- `TripActionRequest` (record, dòng 48).
  - Tham số `(string? Reason = null)` dùng cho từ chối và hủy chuyến.
- `TripDto` (record, dòng 50).
  - Có tọa độ, địa chỉ, các mốc thời gian, giá cước, `FareConfirmed`, `PaymentMethod` và `RowVersion`. `PaymentMethod` là `null` trước khi khách chốt giá. ID nguồn tiền được lưu trên entity để phục vụ quyết toán nội bộ.

**Hàm và handler**

- **`ApiResponse.Ok`** (dòng 16). Tạo phong bì thành công HTTP 200.
  - Chữ ký `ApiResponse<T> Ok(T data, string message = "Success", string? traceId = null)`.
  - Biểu thức `new(200, message, data, null, null, traceId)`.
- **`ApiResponse.Created`** (dòng 19). Tạo phong bì thành công HTTP 201.
  - Chữ ký `ApiResponse<T> Created(T data, string message = "Created", string? traceId = null)`.
  - Biểu thức `new(201, message, data, null, null, traceId)`.
- **`ApiResponse.Fail`** (dòng 22). Tạo phản hồi lỗi hoặc từ chối chuyển trạng thái, tùy lớp khai báo.
  - Chữ ký `ApiResponse<T> Fail( int statusCode, string code, string message, string? field = null, string? traceId = null)`.
  - Biểu thức `new(statusCode, message, default, null, [new ApiError(code, message, field)], traceId)`.
- **`TripDto.FromEntity`** (dòng 80). Chiếu Trip entity sang TripDto công khai.
  - Chữ ký `TripDto FromEntity(Trip trip)`.
  - Lời gọi trong thân hàm `trip.RowVersion.ToArray`.

### `Application/Services/ITripAppService.cs`

[Mở file nguồn](../src/TripService/Application/Services/ITripAppService.cs)

Hợp đồng nghiệp vụ chuyến mà các HTTP handler gọi.

**Kiểu và dữ liệu**

- `ITripAppService` (interface, dòng 5).

**Hàm và handler**

- **`ITripAppService.CreateTripAsync`** (dòng 7). Tạo yêu cầu chuyến, kiểm tra đầu vào và lưu trạng thái cùng dữ liệu nghiệp vụ theo luồng báo giá.
  - Chữ ký `Task<ApiResponse<TripDto>> CreateTripAsync( Guid riderId, CreateTripRequest request, CancellationToken ct = default)`.
- **`ITripAppService.ConfirmQuoteAsync`** (dòng 12). Xác minh và lưu báo giá cùng lựa chọn thanh toán, rồi bắt đầu ghép tài xế.
  - Chữ ký `Task<ApiResponse<TripDto>> ConfirmQuoteAsync(Guid tripId, Guid callerUserId, ConfirmQuoteRequest? request, CancellationToken ct = default)`.
- **`ITripAppService.AttachQuoteAsync`** (dòng 13). Gắn báo giá vào chuyến của người gọi sau khi đối chiếu quyền và trạng thái.
  - Chữ ký `Task<ApiResponse<TripDto>> AttachQuoteAsync(Guid tripId, Guid callerUserId, Guid quoteId, CancellationToken ct = default)`.
- **`ITripAppService.GetActiveTripAsync`** (dòng 14). Đọc chuyến đang hoạt động gắn với người dùng.
  - Chữ ký `Task<ApiResponse<TripDto>> GetActiveTripAsync(Guid userId, CancellationToken ct = default)`.
- **`ITripAppService.GetTripByIdAsync`** (dòng 15). Đọc chuyến theo ID và kiểm tra quyền xem.
  - Chữ ký `Task<ApiResponse<TripDto>> GetTripByIdAsync(Guid tripId, Guid callerUserId, CancellationToken ct = default)`.
- **`ITripAppService.AcceptTripAsync`** (dòng 16). Kiểm tra lời mời, tài xế, hạn và trạng thái trước khi chấp nhận, rồi lưu thay đổi cùng sự kiện.
  - Chữ ký `Task<ApiResponse<TripDto>> AcceptTripAsync(Guid tripId, Guid driverId, CancellationToken ct = default, Guid? offerId = null)`.
- **`ITripAppService.RejectTripAsync`** (dòng 17). Kiểm tra lời mời và tài xế, đóng lời mời và điều phối lượt tiếp theo nếu còn thời gian.
  - Chữ ký `Task<ApiResponse<TripDto>> RejectTripAsync(Guid tripId, Guid driverId, string? reason = null, CancellationToken ct = default, Guid? offerId = null)`.
- **`ITripAppService.StartRouteAsync`** (dòng 18). Chuyển chuyến đã nhận sang trạng thái tài xế đang đi tới điểm đón.
  - Chữ ký `Task<ApiResponse<TripDto>> StartRouteAsync(Guid tripId, Guid? driverId = null, CancellationToken ct = default)`.
- **`ITripAppService.PickUpAsync`** (dòng 19). Đánh dấu đã đón khách qua state machine.
  - Chữ ký `Task<ApiResponse<TripDto>> PickUpAsync(Guid tripId, Guid? driverId = null, CancellationToken ct = default)`.
- **`ITripAppService.DropOffAsync`** (dòng 20). Đánh dấu đã trả khách và phát yêu cầu quyết toán theo lựa chọn đã lưu.
  - Chữ ký `Task<ApiResponse<TripDto>> DropOffAsync(Guid tripId, Guid? driverId = null, CancellationToken ct = default)`.
- **`ITripAppService.CancelTripAsync`** (dòng 24). Xử lý hủy chuyến theo quyền của người gọi và trạng thái hiện thời.
  - Chữ ký `Task<ApiResponse<TripDto>> CancelTripAsync(Guid tripId, Guid? callerUserId = null, string? reason = null, CancellationToken ct = default)`.

### `Application/Services/TripAppService.Offers.cs`

[Mở file nguồn](../src/TripService/Application/Services/TripAppService.Offers.cs)

Phần partial chuyên quản lý đề xuất, xác nhận, từ chối, timeout và thử lại ghép tài xế.

**Kiểu và dữ liệu**

- `TripAppService` (class, dòng 11).

Trường và hằng số khai báo trực tiếp `MaxMatchingAttempts = 4`, `OfferDuration = TimeSpan.FromSeconds(15)`, `MatchingTimeout = TimeSpan.FromMinutes(1)`.

**Hàm và handler**

- **`TripAppService.AcceptTripAsync`** (dòng 17). Kiểm tra lời mời, tài xế, hạn và trạng thái trước khi chấp nhận, rồi lưu thay đổi cùng sự kiện.
  - Chữ ký `Task<ApiResponse<TripDto>> AcceptTripAsync(Guid tripId, Guid driverId, CancellationToken ct = default, Guid? offerId = null)`.
  - Điều kiện tiêu biểu `trip is null`, `error is not null`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `NotFoundResponse`, `_clock.GetUtcNow`, `ValidateOffer`, `TripState.FromStatus(trip.Status).Accept`, `TripState.FromStatus`, `ClearOffer`, `CreateHistory`, `CreateOutbox`, `nameof`, `SaveTransitionAsync`.
- **`TripAppService.RejectTripAsync`** (dòng 38). Kiểm tra lời mời và tài xế, đóng lời mời và điều phối lượt tiếp theo nếu còn thời gian.
  - Chữ ký `Task<ApiResponse<TripDto>> RejectTripAsync( Guid tripId, Guid driverId, string? reason = null, CancellationToken ct = default, Guid? offerId = null)`.
  - Điều kiện tiêu biểu `reason?.Length > 255`, `trip is null`, `error is not null`.
  - Lời gọi trong thân hàm `ApiResponse<TripDto>.Fail`, `_tripReader.GetCurrentByIdAsync`, `NotFoundResponse`, `_clock.GetUtcNow`, `ValidateOffer`, `CloseOfferAsync`, `ConcurrencyConflict`, `ApiResponse<TripDto>.Ok`, `TripDto.FromEntity`.
- **`TripAppService.RegisterOfferAsync`** (dòng 66). Nhận đề xuất từ Matching. Đối chiếu lượt hiện hành và hạn rồi lưu lời mời cùng sự kiện phát đến tài xế.
  - Chữ ký `Task RegisterOfferAsync(TripOfferProposedEvent proposal, CancellationToken ct)`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `_clock.GetUtcNow`, `GetExcludedDriverIds(trip).Contains`, `GetExcludedDriverIds`, `Guid.NewGuid`, `now.Add`, `CreateHistory`, `CreateOutbox`, `nameof`, `_tripWriter.UpdateWithOutboxesAsync`.
- **`TripAppService.FailMatchingAsync`** (dòng 91). Bỏ qua thất bại không còn tương ứng với lượt hiện tại hoặc chuyển chuyến sang thất bại ghép và ghi sự kiện.
  - Chữ ký `Task FailMatchingAsync(MatchingFailedEvent failure, CancellationToken ct)`.
  - Điều kiện tiêu biểu `trip is not { Status: TripStatus.Requested, FareConfirmedAt: not null, MatchingDeadline: not null } || trip.MatchingAttempt != failure.Attempt`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `FailMatchingAsync`, `_clock.GetUtcNow`.
- **`TripAppService.ProcessMatchingDeadlineAsync`** (dòng 101). Đọc lại chuyến khi tới hạn, xử lý hết hạn offer hoặc kết thúc ghép tùy dữ liệu hiện tại.
  - Chữ ký `Task ProcessMatchingDeadlineAsync(Guid tripId, CancellationToken ct)`.
  - Điều kiện tiêu biểu `trip is not { Status: TripStatus.Requested, FareConfirmedAt: not null }`, `trip.OfferExpiresAt <= now && trip.OfferedDriverId is Guid driverId`, `trip.MatchingDeadline <= now`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `_clock.GetUtcNow`, `CloseOfferAsync`, `FailMatchingAsync`.
- **`TripAppService.CloseOfferAsync`** (dòng 114). Dọn lời mời và lưu sự kiện đóng, hết hạn hoặc yêu cầu ghép lại theo điều kiện.
  - Chữ ký `Task CloseOfferAsync(Trip trip, Guid driverId, string reason, DateTimeOffset now, bool expired, CancellationToken ct)`.
  - Điều kiện tiêu biểu `expired`, `trip.MatchingAttempt >= MaxMatchingAttempts`, `trip.Status == TripStatus.Failed`.
  - Lời gọi trong thân hàm `GetExcludedDriverIds`, `excluded.Add`, `JsonSerializer.Serialize`, `CloseMatchingAttempt`, `outboxes.Add`, `CreateOfferExpired`, `ClearOffer`, `MarkMatchingFailed`, `StartMatchingAttempt`, `CreateOutbox`, `nameof`, `CreateHistory`.
- **`TripAppService.FailMatchingAsync`** (dòng 147). Bỏ qua thất bại không còn tương ứng với lượt hiện tại hoặc chuyển chuyến sang thất bại ghép và ghi sự kiện.
  - Chữ ký `Task FailMatchingAsync(Trip trip, string reason, DateTimeOffset now, CancellationToken ct)`.
  - Lời gọi trong thân hàm `MarkMatchingFailed`, `CreateHistory`, `_tripWriter.UpdateWithOutboxesAsync`, `CloseMatchingAttempt`, `TripStatusOutbox.Create`.
- **`TripAppService.MarkMatchingFailed`** (dòng 156). Đặt các trường trạng thái và lý do thất bại ghép trên entity.
  - Chữ ký `void MarkMatchingFailed(Trip trip, string reason)`.
  - Lời gọi trong thân hàm `ClearOffer`, `TripState.FromStatus(trip.Status).Fail`, `TripState.FromStatus`.
- **`TripAppService.ValidateOffer`** (dòng 163). Đối chiếu ID lời mời, tài xế và hạn dùng trước khi xử lý phản hồi.
  - Chữ ký `ApiResponse<TripDto>? ValidateOffer(Trip trip, Guid driverId, Guid? offerId, DateTimeOffset now)`.
  - Điều kiện tiêu biểu `driverId == Guid.Empty`, `trip.Status != TripStatus.Requested || trip.FareConfirmedAt is null || trip.OfferId is null || (offerId.HasValue && offerId != trip.OfferId)`, `trip.OfferedDriverId != driverId`, `trip.OfferExpiresAt is not { } expiresAt || expiresAt <= now`.
  - Lời gọi trong thân hàm `InvalidUserResponse`, `ApiResponse<TripDto>.Fail`.
- **`TripAppService.ClearOffer`** (dòng 178). Xóa dữ liệu lời mời đang hoạt động trên entity.
  - Chữ ký `void ClearOffer(Trip trip)`.
- **`TripAppService.StartMatchingAttempt`** (dòng 186). Cập nhật dữ liệu của lượt ghép mới trên chuyến.
  - Chữ ký `void StartMatchingAttempt(Trip trip, DateTimeOffset now)`.
  - Lời gọi trong thân hàm `now.Add`.
- **`TripAppService.CloseMatchingAttempt`** (dòng 192). Tạo thông điệp outbox để Matching đóng lượt và giải phóng giữ chỗ.
  - Chữ ký `OutboxMessage CloseMatchingAttempt(Trip trip)`.
  - Biểu thức `CreateOutbox(nameof(MatchingAttemptClosedEvent), new MatchingAttemptClosedEvent(trip.Id, trip.MatchingAttempt))`.
- **`TripAppService.CreateOfferExpired`** (dòng 195). Tạo outbox thông báo lời mời hết hiệu lực cho tài xế.
  - Chữ ký `OutboxMessage CreateOfferExpired(Guid tripId, Guid driverId, Guid offerId, string reason)`.
  - Biểu thức `CreateOutbox(nameof(TripOfferExpiredEvent), new TripOfferExpiredEvent(tripId, driverId, reason, offerId))`.
- **`TripAppService.SaveTransitionAsync`** (dòng 198). Ghi thay đổi chuyến kèm lịch sử và outbox, chuyển xung đột cập nhật sang phản hồi nghiệp vụ.
  - Chữ ký `Task<ApiResponse<TripDto>> SaveTransitionAsync( Trip trip, TripStatusHistory history, IReadOnlyCollection<OutboxMessage> messages, CancellationToken ct)`.
  - Lời gọi trong thân hàm `_tripWriter.UpdateWithOutboxesAsync`, `ConcurrencyConflict`, `ApiResponse<TripDto>.Ok`, `TripDto.FromEntity`.
- **`TripAppService.ConcurrencyConflict`** (dòng 213). Tạo HTTP 409 cho xung đột cập nhật song song.
  - Chữ ký `ApiResponse<TripDto> ConcurrencyConflict()`.
  - Biểu thức `ApiResponse<TripDto>.Fail(409, "TRIP_CONCURRENCY_CONFLICT", "The trip was modified by another request.")`.

### `Application/Services/TripAppService.Quotes.cs`

[Mở file nguồn](../src/TripService/Application/Services/TripAppService.Quotes.cs)

Phần partial tạo chuyến, gắn hoặc chốt báo giá và kiểm tra tính hợp lệ của báo giá.

**Kiểu và dữ liệu**

- `TripAppService` (class, dòng 13).

**Hàm và handler**

- **`TripAppService.CreateTripAsync`** (dòng 15). Xác thực dữ liệu, dựng Trip ở trạng thái Requested, xác minh báo giá nếu được truyền và lưu cùng lịch sử. Yêu cầu ghép được tạo ở bước chốt giá.
  - Chữ ký `Task<ApiResponse<TripDto>> CreateTripAsync( Guid riderId, CreateTripRequest request, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `validationError is { } error`, `request.QuoteId is Guid quoteId`, `quoteError is not null`.
  - Lời gọi trong thân hàm `Validate`, `ApiResponse<TripDto>.Fail`, `TripQuoteSnapshot.NormalizeCoordinate`, `request.PickupAddress.Trim`, `request.DropoffAddress.Trim`, `NormalizeVehicleType`, `_clock.GetUtcNow`, `ApplyVerifiedQuoteAsync`, `_tripWriter.AddAsync`, `ApiResponse<TripDto>.Created`, `TripDto.FromEntity`.
- **`TripAppService.AttachQuoteAsync`** (dòng 56). Gắn báo giá vào chuyến của người gọi sau khi đối chiếu quyền và trạng thái.
  - Chữ ký `Task<ApiResponse<TripDto>> AttachQuoteAsync(Guid tripId, Guid callerUserId, Guid quoteId, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `trip is null`, `callerUserId == Guid.Empty || trip.RiderId != callerUserId`, `trip.Status != TripStatus.Requested || trip.FareConfirmedAt is not null`, `error is not null`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `NotFoundResponse`, `ForbiddenTripResponse`, `InvalidTransitionResponse`, `ApplyVerifiedQuoteAsync`, `_clock.GetUtcNow`, `CreateHistory`, `SaveTransitionAsync`.
- **`TripAppService.ConfirmQuoteAsync`** (dòng 76). Kiểm tra chủ chuyến, báo giá kỳ vọng, trạng thái và phương thức. Với nguồn tiền liên kết, `TripPaymentSourceClient.ExistsAsync` xác minh ID và provider trước lần ghi đầu tiên.
  - Chữ ký `Task<ApiResponse<TripDto>> ConfirmQuoteAsync(Guid tripId, Guid callerUserId, ConfirmQuoteRequest? request, CancellationToken ct = default)`.
  - Ghi `PaymentMethod`, `PaymentTokenId`, giá đã chốt, lịch sử và `TripRequestedEvent` trong cùng giao dịch. `StartMatchingAttempt` thiết lập lượt ghép đầu tiên.
- **`TripAppService.ConfirmedQuoteResponse`** (dòng 154). Trả trạng thái đã lưu khi request xác nhận lại cùng phương thức và ID nguồn. Chọn nguồn khác sau khi đã chốt trả 409 `PAYMENT_SELECTION_CHANGED`.
- **`TripAppService.ApplyVerifiedQuoteAsync`** (dòng 159). Đọc báo giá và đối chiếu chủ sở hữu, hạn, tọa độ và loại xe trước khi áp dữ liệu giá lên chuyến.
  - Chữ ký `Task<ApiResponse<TripDto>?> ApplyVerifiedQuoteAsync(Trip trip, Guid quoteId, CancellationToken ct)`.
  - Điều kiện tiêu biểu `quoteId == Guid.Empty`, `quote is null`, `quote.RiderId != trip.RiderId`, `quote.ExpiresAt <= _clock.GetUtcNow()`.
  - Lời gọi trong thân hàm `ApiResponse<TripDto>.Fail`, `_quoteClient.GetAsync`, `_clock.GetUtcNow`.
- **`TripAppService.Validate`** (dòng 192). Kiểm tra dữ liệu đầu vào chuyến và trả mã lỗi, thông báo, tên trường khi sai.
  - Chữ ký `(string Code, string Message, string Field)? Validate( Guid riderId, CreateTripRequest request)`.
  - Điều kiện tiêu biểu `riderId == Guid.Empty`, `string.IsNullOrWhiteSpace(request.PickupAddress)`, `string.IsNullOrWhiteSpace(request.DropoffAddress)`, `!IsLatitude(request.PickupLatitude)`, `!IsLongitude(request.PickupLongitude)`.
  - Lời gọi trong thân hàm `nameof`, `string.IsNullOrWhiteSpace`, `IsLatitude`, `IsLongitude`, `SupportedVehicleTypes.Contains`, `request.VehicleType.Trim`.
- **`TripAppService.IsLatitude`** (dòng 224). Kiểm tra giới hạn vĩ độ.
  - Chữ ký `bool IsLatitude(decimal value)`.
  - Biểu thức `value is >= -90m and <= 90m`.
- **`TripAppService.IsLongitude`** (dòng 226). Kiểm tra giới hạn kinh độ.
  - Chữ ký `bool IsLongitude(decimal value)`.
  - Biểu thức `value is >= -180m and <= 180m`.
- **`TripAppService.NormalizeVehicleType`** (dòng 228). Chuẩn hóa tên loại xe trước khi đối chiếu hoặc lưu.
  - Chữ ký `string NormalizeVehicleType(string value)`.
  - Lời gọi trong thân hàm `value.Trim`, `normalized.Equals`.

### `Application/Services/TripAppService.cs`

[Mở file nguồn](../src/TripService/Application/Services/TripAppService.cs)

Phần chính của dịch vụ chuyến. Đọc dữ liệu theo quyền người dùng và điều phối các chuyển trạng thái sau ghép.

**Kiểu và dữ liệu**

- `TripAppService` (class, dòng 12) khai báo `ITripAppService`.

Trường và hằng số khai báo trực tiếp `SupportedVehicleTypes = new(StringComparer.OrdinalIgnoreCase) { "Bike", "Car4", "Car7" }`, `JsonOptions = new(JsonSerializerDefaults.Web)`.

**Hàm và handler**

- **`TripAppService.TripAppService`** (dòng 24). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `TripAppService(ITripWriter tripWriter, ITripReader tripReader, ITripQuoteClient quoteClient, ITripPaymentSourceClient paymentSourceClient, TimeProvider clock)`.
- **`TripAppService.ForbiddenTripResponse`** (dòng 34). Tạo phản hồi từ chối truy cập chuyến.
  - Chữ ký `ApiResponse<TripDto> ForbiddenTripResponse()`.
  - Biểu thức `ApiResponse<TripDto>.Fail(403, "FORBIDDEN_TRIP_ACCESS", "Bạn không có quyền truy cập chuyến đi này.")`.
- **`TripAppService.GetActiveTripAsync`** (dòng 37). Đọc chuyến đang hoạt động gắn với Rider hoặc Driver. Khi chưa có chuyến, trả 404 `TRIP_NOT_FOUND`.
  - Chữ ký `Task<ApiResponse<TripDto>> GetActiveTripAsync( Guid userId, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `userId == Guid.Empty`.
  - Lời gọi trong thân hàm `InvalidUserResponse`, `_tripReader.GetActiveTripByUserAsync`, `NotFoundResponse`, `ApiResponse<TripDto>.Ok`, `TripDto.FromEntity`.
- **`TripAppService.GetTripByIdAsync`** (dòng 50). Đọc chuyến theo ID và kiểm tra quyền xem.
  - Chữ ký `Task<ApiResponse<TripDto>> GetTripByIdAsync( Guid tripId, Guid callerUserId, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `trip is null`, `callerUserId == Guid.Empty || (trip.RiderId != callerUserId && trip.DriverId != callerUserId)`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `NotFoundResponse`, `ForbiddenTripResponse`, `ApiResponse<TripDto>.Ok`, `TripDto.FromEntity`.
- **`TripAppService.StartRouteAsync`** (dòng 63). Chuyển chuyến đã nhận sang trạng thái tài xế đang đi tới điểm đón.
  - Chữ ký `Task<ApiResponse<TripDto>> StartRouteAsync( Guid tripId, Guid? driverId = null, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `trip is null`, `driverId.HasValue && driverId.Value != Guid.Empty && trip.DriverId != driverId.Value`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `NotFoundResponse`, `ApiResponse<TripDto>.Fail`, `ApplyTransitionAsync`, `TripState.FromStatus(trip.Status).StartRoute`, `TripState.FromStatus`.
- **`TripAppService.PickUpAsync`** (dòng 88). Đánh dấu đã đón khách qua state machine.
  - Chữ ký `Task<ApiResponse<TripDto>> PickUpAsync( Guid tripId, Guid? driverId = null, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `trip is null`, `driverId.HasValue && driverId.Value != Guid.Empty && trip.DriverId != driverId.Value`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `NotFoundResponse`, `ApiResponse<TripDto>.Fail`, `_clock.GetUtcNow`, `ApplyTransitionAsync`, `TripState.FromStatus(trip.Status).PickUp`, `TripState.FromStatus`.
- **`TripAppService.DropOffAsync`** (dòng 116). Kiểm tra tài xế, trạng thái và lựa chọn đã chốt. Ghi `DroppedOff`, `ActualFare` và `TripDroppedOffEvent` kèm phương thức và ID nguồn đã lưu.
  - Chữ ký `Task<ApiResponse<TripDto>> DropOffAsync(Guid tripId, Guid? driverId = null, CancellationToken ct = default)`.
  - Nếu chuyến đã chốt giá nhưng thiếu `PaymentMethod`, trả 409 `PAYMENT_SELECTION_REQUIRED`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `NotFoundResponse`, `ApiResponse<TripDto>.Fail`, `_clock.GetUtcNow`, `TripState.FromStatus(trip.Status).DropOff`, `TripState.FromStatus`, `InvalidTransitionResponse`, `CreateHistory`, `CreateOutbox`, `nameof`, `paymentMethod.Trim`.
- **`TripAppService.CancelTripAsync`** (dòng 171). Xử lý hủy chuyến theo quyền của người gọi và trạng thái hiện thời.
  - Chữ ký `Task<ApiResponse<TripDto>> CancelTripAsync( Guid tripId, Guid? callerUserId = null, string? reason = null, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `trip is null`, `callerUserId.HasValue && callerUserId.Value != Guid.Empty && trip.RiderId != callerUserId.Value && trip.DriverId != callerUserId.Value`, `previousStatus == TripStatus.Requested && trip.OfferId is Guid offerId && trip.OfferedDriverId is Guid offeredDriverId`.
  - Lời gọi trong thân hàm `_tripReader.GetCurrentByIdAsync`, `NotFoundResponse`, `ApiResponse<TripDto>.Fail`, `TripState.FromStatus(trip.Status).Cancel`, `TripState.FromStatus`, `InvalidTransitionResponse`, `_clock.GetUtcNow`, `CreateHistory`, `CreateOutbox`, `nameof`, `outboxes.Add`, `CreateOfferExpired`.
- **`TripAppService.ApplyTransitionAsync`** (dòng 217). Đọc chuyến hiện hành, kiểm tra quyền, áp state machine rồi ghi lịch sử và sự kiện.
  - Chữ ký `Task<ApiResponse<TripDto>> ApplyTransitionAsync( Trip trip, Func<TripState> transition, string historyReason, CancellationToken ct, DateTimeOffset? changedAt = null, Action<Trip>? applyAdditionalChanges = null, string concurrencyErrorCode = "TRIP_ALREADY_ACCEPTED")`.
  - Lời gọi trong thân hàm `_clock.GetUtcNow`, `transition`, `ApiResponse<TripDto>.Fail`, `.Invoke`, `_tripWriter.UpdateWithOutboxAsync`, `TripStatusOutbox.Create`, `ApiResponse<TripDto>.Ok`, `TripDto.FromEntity`.
- **`TripAppService.CreateHistory`** (dòng 266). Tạo bản ghi trạng thái trước và sau cùng thông tin theo dõi.
  - Chữ ký `TripStatusHistory CreateHistory( Trip trip, TripStatus fromStatus, string reason, DateTimeOffset changedAt)`.
  - Biểu thức `new() { TripId = trip.Id, FromStatus = fromStatus, ToStatus = trip.Status, Reason = reason, ChangedAt = changedAt }`.
- **`TripAppService.CreateOutbox`** (dòng 280). Serialize một payload sự kiện thành bản ghi chờ phát.
  - Chữ ký `OutboxMessage CreateOutbox(string eventType, object payload)`.
  - Biểu thức `new() { EventType = eventType, Payload = JsonSerializer.Serialize(payload, JsonOptions) }`.
- **`TripAppService.GetExcludedDriverIds`** (dòng 287). Lấy danh sách tài xế cần loại khỏi các lượt ghép sau.
  - Chữ ký `List<Guid> GetExcludedDriverIds(Trip trip)`.
  - Điều kiện tiêu biểu `string.IsNullOrWhiteSpace(trip.ExcludedDriverIds)`.
  - Lời gọi trong thân hàm `string.IsNullOrWhiteSpace`, `JsonSerializer.Deserialize<List<Guid>>`.
- **`TripAppService.InvalidTransitionResponse`** (dòng 302). Tạo phản hồi chuyển trạng thái không hợp lệ.
  - Chữ ký `ApiResponse<TripDto> InvalidTransitionResponse(string message)`.
  - Biểu thức `ApiResponse<TripDto>.Fail(409, "TRIP_INVALID_TRANSITION", message)`.
- **`TripAppService.NotFoundResponse`** (dòng 305). Tạo phản hồi không tìm thấy chuyến.
  - Chữ ký `ApiResponse<TripDto> NotFoundResponse()`.
  - Biểu thức `ApiResponse<TripDto>.Fail(404, "TRIP_NOT_FOUND", "Trip was not found.")`.
- **`TripAppService.InvalidUserResponse`** (dòng 308). Tạo phản hồi danh tính người gọi không hợp lệ.
  - Chữ ký `ApiResponse<TripDto> InvalidUserResponse()`.
  - Biểu thức `ApiResponse<TripDto>.Fail(400, "INVALID_USER_ID", "X-User-Id must be a non-empty GUID.")`.

### `Application/Services/TripPaymentSourceClient.cs`

[Mở file nguồn](../src/TripService/Application/Services/TripPaymentSourceClient.cs)

- **`ITripPaymentSourceClient.ExistsAsync`** nhận ID nguồn tiền và provider đã chuẩn hóa.
- **`TripPaymentSourceClient.ExistsAsync`** chuyển Bearer token của Rider đến `GET /api/payment-tokens` ở PaymentService. Client đọc JSON trong `ApiResponse`, rồi đối chiếu `id` và `provider` trong danh sách nguồn của chính Rider.
- `TripAppService.ConfirmQuoteAsync` chuyển lỗi xác thực thành 401 và lỗi gọi dịch vụ hoặc đọc dữ liệu thành 503 `PAYMENT_SERVICE_UNAVAILABLE`.

### `Application/Services/TripQuoteClient.cs`

[Mở file nguồn](../src/TripService/Application/Services/TripQuoteClient.cs)

HTTP client đọc snapshot báo giá từ endpoint nội bộ MatchingService.

**Kiểu và dữ liệu**

- `ITripQuoteClient` (interface, dòng 8).
- `TripQuoteClient` (class, dòng 13) khai báo `ITripQuoteClient`.
  - Tham số `(HttpClient httpClient, IHttpContextAccessor httpContext)`.
- `QuoteLookupException` (class, dòng 48) khai báo `Exception(message)`.
  - Tham số `(int statusCode, string code, string message)`.
  - `int StatusCode` có giá trị mặc định hoặc biểu thức `statusCode`.
  - `string Code` có giá trị mặc định hoặc biểu thức `code`.

**Hàm và handler**

- **`ITripQuoteClient.GetAsync`** (dòng 10). Gọi HTTP tới MatchingService để đọc snapshot báo giá. Chuyển tiếp Bearer token và giải mã response.
  - Chữ ký `Task<TripQuoteSnapshot?> GetAsync(Guid quoteId, CancellationToken ct)`.
- **`TripQuoteClient.GetAsync`** (dòng 15). Gọi HTTP tới MatchingService để đọc snapshot báo giá. Chuyển tiếp Bearer token và giải mã response.
  - Chữ ký `Task<TripQuoteSnapshot?> GetAsync(Guid quoteId, CancellationToken ct)`.
  - Điều kiện tiêu biểu `!AuthenticationHeaderValue.TryParse(authorization, out var bearer) || !string.Equals(bearer.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)`, `response.StatusCode == HttpStatusCode.NotFound`, `response.StatusCode == HttpStatusCode.Forbidden`, `response.StatusCode == HttpStatusCode.Unauthorized`, `quote is null || quote.QuoteId != quoteId || quote.RiderId == Guid.Empty`.
  - Lời gọi trong thân hàm `.Request.Headers.Authorization.ToString`, `AuthenticationHeaderValue.TryParse`, `string.Equals`, `httpClient.SendAsync`, `response.EnsureSuccessStatusCode`, `response.Content.ReadFromJsonAsync<TripQuoteSnapshot>`.

### `Application/TripStatusOutbox.cs`

[Mở file nguồn](../src/TripService/Application/TripStatusOutbox.cs)

Tạo thông điệp outbox từ một lần chuyển trạng thái chuyến.

**Kiểu và dữ liệu**

- `TripStatusOutbox` (class, dòng 7).

Trường và hằng số khai báo trực tiếp `JsonOptions = new(JsonSerializerDefaults.Web)`.

**Hàm và handler**

- **`TripStatusOutbox.Create`** (dòng 11). Tạo TripStatusChangedEvent rồi serialize vào bản ghi outbox.
  - Chữ ký `OutboxMessage Create(Trip trip, TripStatusHistory history, string? cancellationReason = null)`.
  - Biểu thức `new() { EventType = nameof(TripStatusChangedEvent), Payload = JsonSerializer.Serialize(new TripStatusChangedEvent( trip.Id, history.ToStatus.ToString(), trip.DriverId, history.ChangedAt, cancellationReason), JsonOptions) }`.

### `Dockerfile`

[Mở file nguồn](../src/TripService/Dockerfile)

Build image nhiều giai đoạn. Các chỉ thị chọn SDK/runtime, phục hồi phụ thuộc, xuất bản binary và chạy service.

- `FROM mcr.microsoft.com/dotnet/aspnet:10.0.15 AS base`
- `WORKDIR /app`
- `EXPOSE 8080`
- `ENV ASPNETCORE_HTTP_PORTS=8080`
- `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build`
- `WORKDIR /src`
- `COPY ["src/Shared.Contracts/Shared.Contracts.csproj", "src/Shared.Contracts/"]`
- `COPY ["src/Shared.Security/Shared.Security.csproj", "src/Shared.Security/"]`
- `COPY ["src/TripService/TripService.csproj", "src/TripService/"]`
- `COPY ["src/Shared.Messaging/Shared.Messaging.csproj", "src/Shared.Messaging/"]`
- `RUN dotnet restore "src/TripService/TripService.csproj"`
- `COPY ["src/Shared.Contracts/", "src/Shared.Contracts/"]`
- `COPY ["src/Shared.Security/", "src/Shared.Security/"]`
- `COPY ["src/Shared.Messaging/", "src/Shared.Messaging/"]`
- `COPY ["src/TripService/", "src/TripService/"]`
- `WORKDIR "/src/src/TripService"`
- `RUN dotnet build "TripService.csproj" -c Release -o /app/build`
- `FROM build AS publish`
- `RUN dotnet publish "TripService.csproj" -c Release -o /app/publish /p:UseAppHost=false`
- `FROM base AS final`
- `WORKDIR /app`
- `COPY --from=publish /app/publish .`
- `ENTRYPOINT ["dotnet", "TripService.dll"]`

### `Domain/.gitkeep`

[Mở file nguồn](../src/TripService/Domain/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Domain/Entities/OutboxMessage.cs`

[Mở file nguồn](../src/TripService/Domain/Entities/OutboxMessage.cs)

Bản ghi thông điệp cần phát Kafka sau khi thay đổi nghiệp vụ đã được lưu. Hai service có kiểu riêng cho database của mình.

**Kiểu và dữ liệu**

- `OutboxMessage` (class, dòng 3).
  - `Guid Id` có giá trị mặc định hoặc biểu thức `Guid.NewGuid()`.
  - `string EventType` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `string Payload` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `DateTimeOffset CreatedAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow`.
  - `DateTimeOffset? ProcessedAt`.
  - `string? Error`.
  - `string Type`.
  - `DateTimeOffset OccurredOn`.
  - `DateTimeOffset? ProcessedOn`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/Trip.cs`

[Mở file nguồn](../src/TripService/Domain/Entities/Trip.cs)

Entity trung tâm của TripService, giữ thông tin khách, tài xế, điểm đón/trả, giá, trạng thái và dữ liệu lời mời.

**Kiểu và dữ liệu**

- `Trip` (class, dòng 5).
  - `Guid Id` có giá trị mặc định hoặc biểu thức `Guid.NewGuid()`.
  - `Guid RiderId`.
  - `Guid? DriverId`.
  - `Guid? QuoteId`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.Requested`.
  - `decimal PickupLatitude`.
  - `decimal PickupLongitude`.
  - `string PickupAddress` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `decimal DropoffLatitude`.
  - `decimal DropoffLongitude`.
  - `string DropoffAddress` có giá trị mặc định hoặc biểu thức `string.Empty`.
  - `decimal DistanceKm`.
  - `int EstimatedDurationMinutes`.
  - `decimal EstimatedFare`.
  - `decimal? ActualFare`.
  - `bool FareConfirmed` có giá trị mặc định hoặc biểu thức `false`.
  - `DateTimeOffset? FareConfirmedAt`.
  - `string? PaymentMethod` và `Guid? PaymentTokenId` lưu lựa chọn của Rider tại lần chốt giá đầu tiên.
  - `string VehicleType` có giá trị mặc định hoặc biểu thức `"Bike"`.
  - `int DriverRejectionCount` có giá trị mặc định hoặc biểu thức `0`.
  - `string? ExcludedDriverIds`.
  - `int MatchingAttempt`.
  - `DateTimeOffset? MatchingDeadline`.
  - `Guid? OfferId`.
  - `Guid? OfferedDriverId`.
  - `DateTimeOffset? OfferExpiresAt`.
  - `DateTimeOffset CreatedAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow`.
  - `DateTimeOffset? UpdatedAt`.
  - `DateTimeOffset? AcceptedAt`.
  - `DateTimeOffset? PickedUpAt`.
  - `DateTimeOffset? DroppedOffAt`.
  - `DateTimeOffset? CompletedAt`.
  - `string? CancellationReason`.
  - `byte[] RowVersion` có giá trị mặc định hoặc biểu thức `[]`.
  - `ICollection<TripStatusHistory> StatusHistories` có giá trị mặc định hoặc biểu thức `new List<TripStatusHistory>()`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Entities/TripStatusHistory.cs`

[Mở file nguồn](../src/TripService/Domain/Entities/TripStatusHistory.cs)

Bản ghi lịch sử một lần đổi trạng thái, phục vụ theo dõi và phát sự kiện.

**Kiểu và dữ liệu**

- `TripStatusHistory` (class, dòng 5).
  - `long Id`.
  - `Guid TripId`.
  - `TripStatus? FromStatus`.
  - `TripStatus ToStatus`.
  - `string? Reason`.
  - `DateTimeOffset ChangedAt` có giá trị mặc định hoặc biểu thức `DateTimeOffset.UtcNow`.
  - `Trip? Trip`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Enums/TripStatus.cs`

[Mở file nguồn](../src/TripService/Domain/Enums/TripStatus.cs)

Enum các trạng thái vòng đời chuyến dùng bởi entity, state machine và thông điệp.

**Kiểu và dữ liệu**

- `TripStatus` (enum, dòng 3).
  - Giá trị `Requested = 0`, `DriverAccepted = 1`, `EnRoute = 2`, `PickedUp = 3`, `DroppedOff = 4`, `PaymentPending = 5`, `Paid = 6`, `Completed = 7`, `Cancelled = 8`, `Failed = 9`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/Interfaces/ITripReader.cs`

[Mở file nguồn](../src/TripService/Domain/Interfaces/ITripReader.cs)

Hợp đồng đọc chuyến theo ID hoặc người dùng, gồm truy vấn trạng thái hiện hành.

**Kiểu và dữ liệu**

- `ITripReader` (interface, dòng 5).

**Hàm và handler**

- **`ITripReader.GetByIdAsync`** (dòng 7). Đọc chuyến theo ID. Kho cache có thể phục vụ bản ghi đã lưu, kho EF truy vấn database.
  - Chữ ký `Task<Trip?> GetByIdAsync( Guid id, CancellationToken ct = default)`.
- **`ITripReader.GetCurrentByIdAsync`** (dòng 11). Đọc bản ghi hiện hành để ra quyết định nghiệp vụ với dữ liệu mới.
  - Chữ ký `Task<Trip?> GetCurrentByIdAsync(Guid id, CancellationToken ct = default)`.
- **`ITripReader.GetActiveTripByUserAsync`** (dòng 13). Tìm chuyến còn hoạt động của tài xế hoặc khách.
  - Chữ ký `Task<Trip?> GetActiveTripByUserAsync( Guid userId, CancellationToken ct = default)`.

### `Domain/Interfaces/ITripWriter.cs`

[Mở file nguồn](../src/TripService/Domain/Interfaces/ITripWriter.cs)

Hợp đồng ghi chuyến, cho phép lưu cùng lịch sử và một hoặc nhiều outbox message.

**Kiểu và dữ liệu**

- `ITripWriter` (interface, dòng 5).

**Hàm và handler**

- **`ITripWriter.AddAsync`** (dòng 7). Thêm chuyến và lưu các bản ghi liên quan được truyền vào.
  - Chữ ký `Task AddAsync(Trip trip, TripStatusHistory history, OutboxMessage? outbox = null, CancellationToken ct = default)`.
- **`ITripWriter.UpdateWithOutboxAsync`** (dòng 8). Lưu cập nhật chuyến cùng lịch sử và một thông điệp outbox.
  - Chữ ký `Task UpdateWithOutboxAsync(Trip trip, TripStatusHistory history, OutboxMessage? outbox = null, CancellationToken ct = default)`.
- **`ITripWriter.UpdateWithOutboxesAsync`** (dòng 9). Lưu cập nhật chuyến cùng lịch sử và danh sách thông điệp outbox.
  - Chữ ký `Task UpdateWithOutboxesAsync( Trip trip, TripStatusHistory history, IReadOnlyCollection<OutboxMessage> outboxes, CancellationToken ct = default)`.
- **`ITripWriter.UpdateWithHistoriesAndOutboxesAsync`** (dòng 14). Lưu một thay đổi chuyến có nhiều mốc lịch sử và nhiều outbox.
  - Chữ ký `Task UpdateWithHistoriesAndOutboxesAsync( Trip trip, IReadOnlyCollection<TripStatusHistory> histories, IReadOnlyCollection<OutboxMessage> outboxes, CancellationToken ct = default)`.

### `Domain/States/CancelledState.cs`

[Mở file nguồn](../src/TripService/Domain/States/CancelledState.cs)

Triển khai trạng thái `Cancelled` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `CancelledState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.Cancelled`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/States/CompletedState.cs`

[Mở file nguồn](../src/TripService/Domain/States/CompletedState.cs)

Triển khai trạng thái `Completed` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `CompletedState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.Completed`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/States/DriverAcceptedState.cs`

[Mở file nguồn](../src/TripService/Domain/States/DriverAcceptedState.cs)

Triển khai trạng thái `DriverAccepted` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `DriverAcceptedState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.DriverAccepted`.

**Hàm và handler**

- **`DriverAcceptedState.StartRoute`** (dòng 9). Cho phép thao tác và trả trạng thái `EnRouteState`.
  - Chữ ký `TripState StartRoute()`.
  - Biểu thức `new EnRouteState()`.
- **`DriverAcceptedState.Cancel`** (dòng 11). Cho phép thao tác và trả trạng thái `CancelledState`.
  - Chữ ký `TripState Cancel(string? reason = null)`.
  - Biểu thức `new CancelledState()`.

### `Domain/States/DroppedOffState.cs`

[Mở file nguồn](../src/TripService/Domain/States/DroppedOffState.cs)

Triển khai trạng thái `DroppedOff` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `DroppedOffState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.DroppedOff`.

**Hàm và handler**

- **`DroppedOffState.RequestPayment`** (dòng 9). Cho phép thao tác và trả trạng thái `PaymentPendingState`.
  - Chữ ký `TripState RequestPayment()`.
  - Biểu thức `new PaymentPendingState()`.
- **`DroppedOffState.ConfirmPayment`** (dòng 11). Cho phép thao tác và trả trạng thái `PaidState`.
  - Chữ ký `TripState ConfirmPayment()`.
  - Biểu thức `new PaidState()`.

### `Domain/States/EnRouteState.cs`

[Mở file nguồn](../src/TripService/Domain/States/EnRouteState.cs)

Triển khai trạng thái `EnRoute` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `EnRouteState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.EnRoute`.

**Hàm và handler**

- **`EnRouteState.PickUp`** (dòng 9). Cho phép thao tác và trả trạng thái `PickedUpState`.
  - Chữ ký `TripState PickUp()`.
  - Biểu thức `new PickedUpState()`.
- **`EnRouteState.Cancel`** (dòng 11). Cho phép thao tác và trả trạng thái `CancelledState`.
  - Chữ ký `TripState Cancel(string? reason = null)`.
  - Biểu thức `new CancelledState()`.

### `Domain/States/FailedState.cs`

[Mở file nguồn](../src/TripService/Domain/States/FailedState.cs)

Triển khai trạng thái `Failed` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `FailedState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.Failed`.

File khai báo dữ liệu và không định nghĩa thân hàm riêng.

### `Domain/States/PaidState.cs`

[Mở file nguồn](../src/TripService/Domain/States/PaidState.cs)

Triển khai trạng thái `Paid` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `PaidState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.Paid`.

**Hàm và handler**

- **`PaidState.Complete`** (dòng 9). Cho phép thao tác và trả trạng thái `CompletedState`.
  - Chữ ký `TripState Complete()`.
  - Biểu thức `new CompletedState()`.

### `Domain/States/PaymentPendingState.cs`

[Mở file nguồn](../src/TripService/Domain/States/PaymentPendingState.cs)

Triển khai trạng thái `PaymentPending` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `PaymentPendingState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.PaymentPending`.

**Hàm và handler**

- **`PaymentPendingState.ConfirmPayment`** (dòng 9). Cho phép thao tác và trả trạng thái `PaidState`.
  - Chữ ký `TripState ConfirmPayment()`.
  - Biểu thức `new PaidState()`.
- **`PaymentPendingState.Fail`** (dòng 11). Cho phép thao tác và trả trạng thái `FailedState`.
  - Chữ ký `TripState Fail(string? reason = null)`.
  - Biểu thức `new FailedState()`.

### `Domain/States/PickedUpState.cs`

[Mở file nguồn](../src/TripService/Domain/States/PickedUpState.cs)

Triển khai trạng thái `PickedUp` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `PickedUpState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.PickedUp`.

**Hàm và handler**

- **`PickedUpState.DropOff`** (dòng 9). Cho phép thao tác và trả trạng thái `DroppedOffState`.
  - Chữ ký `TripState DropOff()`.
  - Biểu thức `new DroppedOffState()`.

### `Domain/States/RequestedState.cs`

[Mở file nguồn](../src/TripService/Domain/States/RequestedState.cs)

Triển khai trạng thái `Requested` của vòng đời chuyến. Các hàm override khai báo chuyển trạng thái được phép.

**Kiểu và dữ liệu**

- `RequestedState` (class, dòng 5) khai báo `TripState`.
  - `TripStatus Status` có giá trị mặc định hoặc biểu thức `TripStatus.Requested`.

**Hàm và handler**

- **`RequestedState.Accept`** (dòng 9). Cho phép thao tác và trả trạng thái `DriverAcceptedState`.
  - Chữ ký `TripState Accept()`.
  - Biểu thức `new DriverAcceptedState()`.
- **`RequestedState.Cancel`** (dòng 11). Cho phép thao tác và trả trạng thái `CancelledState`.
  - Chữ ký `TripState Cancel(string? reason = null)`.
  - Biểu thức `new CancelledState()`.
- **`RequestedState.Fail`** (dòng 13). Cho phép thao tác và trả trạng thái `FailedState`.
  - Chữ ký `TripState Fail(string? reason = null)`.
  - Biểu thức `new FailedState()`.

### `Domain/States/TripState.cs`

[Mở file nguồn](../src/TripService/Domain/States/TripState.cs)

Lớp cơ sở định nghĩa các thao tác của state machine và chọn lớp trạng thái từ enum.

**Kiểu và dữ liệu**

- `TripState` (class, dòng 9).
  - `TripStatus Status`.

**Hàm và handler**

- **`TripState.Accept`** (dòng 13). Từ chối phép chuyển mặc định bằng ngoại lệ. Lớp con override để cho phép chuyển.
  - Chữ ký `TripState Accept()`.
  - Biểu thức `throw new InvalidOperationException($"Khong the chap nhan chuyen di o trang thai {Status}")`.
- **`TripState.StartRoute`** (dòng 16). Từ chối phép chuyển mặc định bằng ngoại lệ. Lớp con override để cho phép chuyển.
  - Chữ ký `TripState StartRoute()`.
  - Biểu thức `throw new InvalidOperationException($"Khong the bat dau di o trang thai {Status}")`.
- **`TripState.PickUp`** (dòng 19). Từ chối phép chuyển mặc định bằng ngoại lệ. Lớp con override để cho phép chuyển.
  - Chữ ký `TripState PickUp()`.
  - Biểu thức `throw new InvalidOperationException($"Khong the don khach o trang thai {Status}")`.
- **`TripState.DropOff`** (dòng 22). Từ chối phép chuyển mặc định bằng ngoại lệ. Lớp con override để cho phép chuyển.
  - Chữ ký `TripState DropOff()`.
  - Biểu thức `throw new InvalidOperationException($"Khong the tra khach o trang thai {Status}")`.
- **`TripState.RequestPayment`** (dòng 25). Từ chối phép chuyển mặc định bằng ngoại lệ. Lớp con override để cho phép chuyển.
  - Chữ ký `TripState RequestPayment()`.
  - Biểu thức `throw new InvalidOperationException($"Khong the yeu cau thanh toan o trang thai {Status}")`.
- **`TripState.ConfirmPayment`** (dòng 28). Từ chối phép chuyển mặc định bằng ngoại lệ. Lớp con override để cho phép chuyển.
  - Chữ ký `TripState ConfirmPayment()`.
  - Biểu thức `throw new InvalidOperationException($"Khong the xac nhan thanh toan o trang thai {Status}")`.
- **`TripState.Complete`** (dòng 31). Từ chối phép chuyển mặc định bằng ngoại lệ. Lớp con override để cho phép chuyển.
  - Chữ ký `TripState Complete()`.
  - Biểu thức `throw new InvalidOperationException($"Khong the hoan tat chuyen di o trang thai {Status}")`.
- **`TripState.Cancel`** (dòng 34). Từ chối phép chuyển mặc định bằng ngoại lệ. Lớp con override để cho phép chuyển.
  - Chữ ký `TripState Cancel(string? reason = null)`.
  - Biểu thức `throw new InvalidOperationException($"Khong the huy chuyen di o trang thai {Status}")`.
- **`TripState.Fail`** (dòng 37). Từ chối phép chuyển mặc định bằng ngoại lệ. Lớp con override để cho phép chuyển.
  - Chữ ký `TripState Fail(string? reason = null)`.
  - Biểu thức `throw new InvalidOperationException($"Khong the danh dau that bai o trang thai {Status}")`.
- **`TripState.FromStatus`** (dòng 43). Chọn đối tượng trạng thái tương ứng với giá trị enum.
  - Chữ ký `TripState FromStatus(TripStatus status)`.
  - Lời gọi trong thân hàm `nameof`.

### `Infrastructure/.gitkeep`

[Mở file nguồn](../src/TripService/Infrastructure/.gitkeep)

File rỗng dùng để Git giữ thư mục trong cây dự án. File không có cấu hình hay hàm.

### `Infrastructure/BackgroundServices/MatchingDeadlineService.cs`

[Mở file nguồn](../src/TripService/Infrastructure/BackgroundServices/MatchingDeadlineService.cs)

Worker định kỳ quét các chuyến đến hạn ghép hoặc hết hạn lời mời.

**Kiểu và dữ liệu**

- `MatchingDeadlineService` (class, dòng 8) khai báo `BackgroundService`.
  - Tham số `( IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<MatchingDeadlineService> logger)`.

**Hàm và handler**

- **`MatchingDeadlineService.ExecuteAsync`** (dòng 11). Chờ theo nhịp timer, gọi bước xử lý của worker và ghi log lỗi, cho tới khi host yêu cầu dừng.
  - Chữ ký `Task ExecuteAsync(CancellationToken stoppingToken)`.
  - Lời gọi trong thân hàm `TimeSpan.FromSeconds`, `timer.WaitForNextTickAsync`, `ProcessDueTripsAsync`, `logger.LogError`.
- **`MatchingDeadlineService.ProcessDueTripsAsync`** (dòng 27). Tìm các chuyến đã đến hạn rồi chuyển ID cho luồng xử lý deadline.
  - Chữ ký `Task ProcessDueTripsAsync(CancellationToken ct)`.
  - Lời gọi trong thân hàm `scopeFactory.CreateAsyncScope`, `scope.ServiceProvider.GetRequiredService<TripDbContext>`, `clock.GetUtcNow`, `db.Trips .Where`, `tripScope.ServiceProvider.GetRequiredService<TripAppService>`, `trips.ProcessMatchingDeadlineAsync`, `logger.LogError`.

### `Infrastructure/BackgroundServices/OutboxPublisherService.cs`

[Mở file nguồn](../src/TripService/Infrastructure/BackgroundServices/OutboxPublisherService.cs)

Worker lấy outbox của TripService rồi phát sự kiện chuyến lên Kafka.

**Kiểu và dữ liệu**

- `OutboxPublisherService` (class, dòng 17) khai báo `BackgroundService`.

Trường và hằng số khai báo trực tiếp `_pollingInterval = TimeSpan.FromSeconds(1)`, `BatchSize = 20`, `JsonOptions = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true }`.

**Hàm và handler**

- **`OutboxPublisherService.OutboxPublisherService`** (dòng 28). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `OutboxPublisherService( IServiceScopeFactory scopeFactory, ILogger<OutboxPublisherService> logger)`.
- **`OutboxPublisherService.ExecuteAsync`** (dòng 36). Chờ theo nhịp timer, gọi bước xử lý của worker và ghi log lỗi, cho tới khi host yêu cầu dừng.
  - Chữ ký `Task ExecuteAsync(CancellationToken stoppingToken)`.
  - Lời gọi trong thân hàm `_logger.LogInformation`, `timer.WaitForNextTickAsync`, `ProcessOutboxMessagesAsync`, `_logger.LogError`.
- **`OutboxPublisherService.ProcessOutboxMessagesAsync`** (dòng 57). Lấy lô outbox đủ điều kiện, phát sự kiện và cập nhật trạng thái xử lý hoặc thông tin thử lại.
  - Chữ ký `Task ProcessOutboxMessagesAsync(CancellationToken stoppingToken)`.
  - Điều kiện tiêu biểu `lockResult == -1`, `lockResult < 0`, `messages.Count == 0`.
  - Lời gọi trong thân hàm `_scopeFactory.CreateScope`, `scope.ServiceProvider.GetRequiredService<TripDbContext>`, `dbContext.Database.BeginTransactionAsync`, `dbContext.Database.ExecuteSqlRawAsync`, `dbContext.OutboxMessages .Where(m => m.ProcessedAt == null) .OrderBy(m => m.CreatedAt) .Take`, `dbContext.OutboxMessages .Where(m => m.ProcessedAt == null) .OrderBy`, `dbContext.OutboxMessages .Where`, `_logger.LogInformation`, `PublishMessageAsync`, `_logger.LogDebug`, `_logger.LogWarning`, `dbContext.SaveChangesAsync`.
- **`OutboxPublisherService.PublishMessageAsync`** (dòng 108). Chọn hợp đồng sự kiện từ loại thông điệp và gọi producer để phát payload.
  - Chữ ký `Task PublishMessageAsync(IServiceProvider services, OutboxMessage message, CancellationToken cancellationToken)`.
  - Lời gọi trong thân hàm `services.PublishOutboxEvent`, `nameof`, `Produce<TripRequestedEvent>`, `_logger.LogInformation`, `Produce<RetryMatchingCommand>`, `Produce<TripAcceptedEvent>`, `Produce<TripOfferDispatchedEvent>`, `Produce<TripOfferExpiredEvent>`, `Produce<MatchingAttemptClosedEvent>`, `Produce<DriverRejectedOfferEvent>`, `Produce<TripDroppedOffEvent>`, `Produce<TripCancelledEvent>`.
- **`OutboxPublisherService.Produce`** (dòng 110). Hàm cục bộ chọn kiểu sự kiện để chuyển payload và khóa định tuyến sang producer dùng chung.
  - Chữ ký `Task<TEvent> Produce(Func<TEvent, Guid> getTripId)`.
  - Biểu thức `services.PublishOutboxEvent(message.Payload, JsonOptions, getTripId, message.Id, cancellationToken)`.

### `Infrastructure/Data/Configurations/OutboxMessageConfiguration.cs`

[Mở file nguồn](../src/TripService/Infrastructure/Data/Configurations/OutboxMessageConfiguration.cs)

Cấu hình ánh xạ EF Core cho `OutboxMessage`, gồm bảng, cột, khóa hoặc chỉ mục theo Configure.

**Kiểu và dữ liệu**

- `OutboxMessageConfiguration` (class, dòng 7) khai báo `IEntityTypeConfiguration<OutboxMessage>`.

**Hàm và handler**

- **`OutboxMessageConfiguration.Configure`** (dòng 9). Ánh xạ bảng và áp cấu hình cột, khóa hay chỉ mục theo các lời gọi bên dưới.
  - Chữ ký `void Configure(EntityTypeBuilder<OutboxMessage> builder)`.
  - Lời gọi trong thân hàm `builder.ToTable`, `builder.HasKey`, `builder.Property(m => m.EventType).HasMaxLength(255).IsRequired`, `builder.Property(m => m.EventType).HasMaxLength`, `builder.Property`, `builder.Property(m => m.Payload).IsRequired`, `builder.Property(m => m.CreatedAt).IsRequired`, `builder.Property(m => m.ProcessedAt).IsRequired`, `builder.HasIndex`, `builder.Ignore`.

### `Infrastructure/Data/Configurations/TripConfiguration.cs`

[Mở file nguồn](../src/TripService/Infrastructure/Data/Configurations/TripConfiguration.cs)

Cấu hình ánh xạ EF Core cho `Trip`, gồm bảng, cột, khóa hoặc chỉ mục theo Configure.

**Kiểu và dữ liệu**

- `TripConfiguration` (class, dòng 7) khai báo `IEntityTypeConfiguration<Trip>`.

**Hàm và handler**

- **`TripConfiguration.Configure`** (dòng 9). Ánh xạ bảng và áp cấu hình cột, khóa hay chỉ mục theo các lời gọi bên dưới.
  - Chữ ký `void Configure(EntityTypeBuilder<Trip> builder)`.
  - Lời gọi trong thân hàm `builder.ToTable`, `builder.HasKey`, `builder.Property(t => t.RiderId).IsRequired`, `builder.Property`, `builder.HasIndex`, `builder.Property(t => t.DriverId).IsRequired`, `builder.Property(t => t.QuoteId) .IsRequired`, `builder.Property(t => t.Status) .HasConversion<string>() .HasMaxLength(50) .IsRequired`, `builder.Property(t => t.Status) .HasConversion<string>() .HasMaxLength`, `builder.Property(t => t.Status) .HasConversion<string>`, `builder.Property(t => t.PickupLatitude).HasPrecision(9, 6).IsRequired`, `builder.Property(t => t.PickupLatitude).HasPrecision`.

### `Infrastructure/Data/Configurations/TripStatusHistoryConfiguration.cs`

[Mở file nguồn](../src/TripService/Infrastructure/Data/Configurations/TripStatusHistoryConfiguration.cs)

Cấu hình ánh xạ EF Core cho `TripStatusHistory`, gồm bảng, cột, khóa hoặc chỉ mục theo Configure.

**Kiểu và dữ liệu**

- `TripStatusHistoryConfiguration` (class, dòng 7) khai báo `IEntityTypeConfiguration<TripStatusHistory>`.

**Hàm và handler**

- **`TripStatusHistoryConfiguration.Configure`** (dòng 9). Ánh xạ bảng và áp cấu hình cột, khóa hay chỉ mục theo các lời gọi bên dưới.
  - Chữ ký `void Configure(EntityTypeBuilder<TripStatusHistory> builder)`.
  - Lời gọi trong thân hàm `builder.ToTable`, `builder.HasKey`, `builder.Property(h => h.FromStatus) .HasConversion<string>() .HasMaxLength(50) .IsRequired`, `builder.Property(h => h.FromStatus) .HasConversion<string>() .HasMaxLength`, `builder.Property(h => h.FromStatus) .HasConversion<string>`, `builder.Property`, `builder.Property(h => h.ToStatus) .HasConversion<string>() .HasMaxLength(50) .IsRequired`, `builder.Property(h => h.ToStatus) .HasConversion<string>() .HasMaxLength`, `builder.Property(h => h.ToStatus) .HasConversion<string>`, `builder.Property(h => h.Reason) .HasMaxLength`, `builder.Property(h => h.ChangedAt) .IsRequired`.

### `Infrastructure/Data/TripDbContext.cs`

[Mở file nguồn](../src/TripService/Infrastructure/Data/TripDbContext.cs)

Khai báo DbSet cho chuyến, lịch sử và outbox, đồng thời nạp ánh xạ EF Core.

**Kiểu và dữ liệu**

- `TripDbContext` (class, dòng 6) khai báo `DbContext`.
  - `DbSet<Trip> Trips` có giá trị mặc định hoặc biểu thức `Set<Trip>()`.
  - `DbSet<TripStatusHistory> TripStatusHistories` có giá trị mặc định hoặc biểu thức `Set<TripStatusHistory>()`.
  - `DbSet<OutboxMessage> OutboxMessages` có giá trị mặc định hoặc biểu thức `Set<OutboxMessage>()`.

**Hàm và handler**

- **`TripDbContext.TripDbContext`** (dòng 8). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `TripDbContext(DbContextOptions<TripDbContext> options)`.
- **`TripDbContext.OnModelCreating`** (dòng 16). Áp các cấu hình ánh xạ entity khi EF xây mô hình.
  - Chữ ký `void OnModelCreating(ModelBuilder modelBuilder)`.
  - Lời gọi trong thân hàm `base.OnModelCreating`, `modelBuilder.ApplyConfigurationsFromAssembly`.

### `Infrastructure/Data/TripDbSeeder.cs`

[Mở file nguồn](../src/TripService/Infrastructure/Data/TripDbSeeder.cs)

Chuẩn bị schema SQL Server của TripService và bổ sung các cột cho báo giá, offer và lựa chọn thanh toán.

**Kiểu và dữ liệu**

- `TripDbSeeder` (class, dòng 7).

**Hàm và handler**

- **`TripDbSeeder.SeedAsync`** (dòng 9). Bảo đảm schema tồn tại, thêm dữ liệu mẫu khi thiếu rồi lưu thay đổi với EF Core.
  - Chữ ký `Task SeedAsync( TripDbContext dbContext, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `await dbContext.Trips.AnyAsync(t => t.Id == tripId, ct)`.
  - Lời gọi trong thân hàm `dbContext.Database.EnsureCreatedAsync`, `EnsureTripColumnsAsync`, `dbContext.Trips.AnyAsync`, `dbContext.Trips.AddAsync`, `dbContext.TripStatusHistories.AddAsync`, `dbContext.SaveChangesAsync`.
- **`TripDbSeeder.EnsureTripColumnsAsync`** (dòng 67). Dùng `sp_getapplock` để cập nhật schema trong giao dịch SQL. Thêm `PaymentMethod nvarchar(20)` và `PaymentTokenId uniqueidentifier` khi cột còn thiếu.
  - Chữ ký `Task EnsureTripColumnsAsync(TripDbContext dbContext, CancellationToken ct)`.
  - Lời gọi trong thân hàm `dbContext.Database.BeginTransactionAsync`, `dbContext.Database.ExecuteSqlRawAsync`, `transaction.CommitAsync`.

### `Infrastructure/Repositories/CachedTripRepository.cs`

[Mở file nguồn](../src/TripService/Infrastructure/Repositories/CachedTripRepository.cs)

Decorator Redis cho một số đường đọc chuyến và xóa cache sau khi cập nhật.

**Kiểu và dữ liệu**

- `CachedTripRepository` (class, dòng 10) khai báo `ITripReader, ITripWriter`.

Trường và hằng số khai báo trực tiếp `JsonOptions = new() { ReferenceHandler = ReferenceHandler.IgnoreCycles, PropertyNameCaseInsensitive = true }`.

**Hàm và handler**

- **`CachedTripRepository.GetTripKey`** (dòng 22). Tạo khóa Redis dành cho một chuyến.
  - Chữ ký `string GetTripKey(Guid tripId)`.
  - Biểu thức `$"trip:active:{tripId}"`.
- **`CachedTripRepository.CachedTripRepository`** (dòng 24). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `CachedTripRepository( TripRepository innerRepo, IDistributedCache cache, ILogger<CachedTripRepository>? logger = null)`.
- **`CachedTripRepository.GetByIdAsync`** (dòng 34). Đọc chuyến theo ID. Kho cache có thể phục vụ bản ghi đã lưu, kho EF truy vấn database.
  - Chữ ký `Task<Trip?> GetByIdAsync(Guid id, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `!string.IsNullOrEmpty(cached)`, `trip is not null`.
  - Lời gọi trong thân hàm `GetTripKey`, `_cache.GetStringAsync`, `string.IsNullOrEmpty`, `.LogInformation`, `JsonSerializer.Deserialize<Trip>`, `_innerRepo.GetByIdAsync`, `_cache.SetStringAsync`, `JsonSerializer.Serialize`, `TimeSpan.FromMinutes`.
- **`CachedTripRepository.GetActiveTripByUserAsync`** (dòng 61). Tìm chuyến còn hoạt động của tài xế hoặc khách.
  - Chữ ký `Task<Trip?> GetActiveTripByUserAsync(Guid userId, CancellationToken ct = default)`.
  - Biểu thức `_innerRepo.GetActiveTripByUserAsync(userId, ct)`.
- **`CachedTripRepository.GetCurrentByIdAsync`** (dòng 64). Đọc bản ghi hiện hành để ra quyết định nghiệp vụ với dữ liệu mới.
  - Chữ ký `Task<Trip?> GetCurrentByIdAsync(Guid id, CancellationToken ct = default)`.
  - Biểu thức `_innerRepo.GetCurrentByIdAsync(id, ct)`.
- **`CachedTripRepository.AddAsync`** (dòng 67). Thêm chuyến và lưu các bản ghi liên quan được truyền vào.
  - Chữ ký `Task AddAsync( Trip trip, TripStatusHistory history, OutboxMessage? outbox = null, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_innerRepo.AddAsync`, `InvalidateCacheAsync`.
- **`CachedTripRepository.UpdateWithOutboxAsync`** (dòng 77). Lưu cập nhật chuyến cùng lịch sử và một thông điệp outbox.
  - Chữ ký `Task UpdateWithOutboxAsync( Trip trip, TripStatusHistory history, OutboxMessage? outbox = null, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_innerRepo.UpdateWithOutboxAsync`, `InvalidateCacheAsync`.
- **`CachedTripRepository.UpdateWithOutboxesAsync`** (dòng 87). Lưu cập nhật chuyến cùng lịch sử và danh sách thông điệp outbox.
  - Chữ ký `Task UpdateWithOutboxesAsync( Trip trip, TripStatusHistory history, IReadOnlyCollection<OutboxMessage> outboxes, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_innerRepo.UpdateWithOutboxesAsync`, `InvalidateCacheAsync`.
- **`CachedTripRepository.UpdateWithHistoriesAndOutboxesAsync`** (dòng 97). Lưu một thay đổi chuyến có nhiều mốc lịch sử và nhiều outbox.
  - Chữ ký `Task UpdateWithHistoriesAndOutboxesAsync( Trip trip, IReadOnlyCollection<TripStatusHistory> histories, IReadOnlyCollection<OutboxMessage> outboxes, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_innerRepo.UpdateWithHistoriesAndOutboxesAsync`, `InvalidateCacheAsync`.
- **`CachedTripRepository.InvalidateCacheAsync`** (dòng 107). Xóa cache của chuyến sau khi dữ liệu gốc thay đổi.
  - Chữ ký `Task InvalidateCacheAsync(Guid tripId, CancellationToken ct)`.
  - Lời gọi trong thân hàm `GetTripKey`, `_cache.RemoveAsync`, `.LogInformation`.

### `Infrastructure/Repositories/TripRepository.cs`

[Mở file nguồn](../src/TripService/Infrastructure/Repositories/TripRepository.cs)

Kho EF Core thực thi hợp đồng đọc/ghi chuyến, lưu chuyển trạng thái cùng lịch sử và outbox.

**Kiểu và dữ liệu**

- `TripRepository` (class, dòng 9) khai báo `ITripReader, ITripWriter`.

Trường và hằng số khai báo trực tiếp `_context = null!`.

**Hàm và handler**

- **`TripRepository.TripRepository`** (dòng 13). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `TripRepository()`.
- **`TripRepository.TripRepository`** (dòng 17). Khởi tạo đối tượng với các tham số hoặc phụ thuộc trong chữ ký.
  - Chữ ký `TripRepository(TripDbContext context)`.
- **`TripRepository.GetByIdAsync`** (dòng 22). Đọc chuyến theo ID. Kho cache có thể phục vụ bản ghi đã lưu, kho EF truy vấn database.
  - Chữ ký `Task<Trip?> GetByIdAsync( Guid id, CancellationToken ct = default)`.
  - Biểu thức `await _context.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct)`.
- **`TripRepository.GetCurrentByIdAsync`** (dòng 27). Đọc bản ghi hiện hành để ra quyết định nghiệp vụ với dữ liệu mới.
  - Chữ ký `Task<Trip?> GetCurrentByIdAsync(Guid id, CancellationToken ct = default)`.
  - Biểu thức `GetByIdAsync(id, ct)`.
- **`TripRepository.GetActiveTripByUserAsync`** (dòng 30). Tìm chuyến còn hoạt động của tài xế hoặc khách.
  - Chữ ký `Task<Trip?> GetActiveTripByUserAsync( Guid userId, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_context.Trips.AsNoTracking() .Where`, `_context.Trips.AsNoTracking`, `activeStatuses.Contains`.
- **`TripRepository.AddAsync`** (dòng 52). Thêm chuyến và lưu các bản ghi liên quan được truyền vào.
  - Chữ ký `Task AddAsync( Trip trip, TripStatusHistory history, OutboxMessage? outbox = null, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `outbox is not null`.
  - Lời gọi trong thân hàm `_context.Trips.AddAsync`, `_context.TripStatusHistories.AddAsync`, `_context.OutboxMessages.AddAsync`, `_context.SaveChangesAsync`.
- **`TripRepository.UpdateWithOutboxAsync`** (dòng 71). Lưu cập nhật chuyến cùng lịch sử và một thông điệp outbox.
  - Chữ ký `Task UpdateWithOutboxAsync( Trip trip, TripStatusHistory history, OutboxMessage? outbox = null, CancellationToken ct = default)`.
  - Điều kiện tiêu biểu `outbox is not null`.
  - Lời gọi trong thân hàm `_context.Trips.Update`, `_context.TripStatusHistories.AddAsync`, `_context.OutboxMessages.AddAsync`, `SaveTripChangesAsync`.
- **`TripRepository.UpdateWithOutboxesAsync`** (dòng 90). Lưu cập nhật chuyến cùng lịch sử và danh sách thông điệp outbox.
  - Chữ ký `Task UpdateWithOutboxesAsync( Trip trip, TripStatusHistory history, IReadOnlyCollection<OutboxMessage> outboxes, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_context.Trips.Update`, `_context.TripStatusHistories.Add`, `_context.OutboxMessages.AddRange`, `SaveTripChangesAsync`.
- **`TripRepository.UpdateWithHistoriesAndOutboxesAsync`** (dòng 103). Lưu một thay đổi chuyến có nhiều mốc lịch sử và nhiều outbox.
  - Chữ ký `Task UpdateWithHistoriesAndOutboxesAsync( Trip trip, IReadOnlyCollection<TripStatusHistory> histories, IReadOnlyCollection<OutboxMessage> outboxes, CancellationToken ct = default)`.
  - Lời gọi trong thân hàm `_context.Trips.Update`, `_context.TripStatusHistories.AddRangeAsync`, `_context.OutboxMessages.AddRangeAsync`, `_context.SaveChangesAsync`.
- **`TripRepository.SaveTripChangesAsync`** (dòng 115). Ghi các thay đổi của chuyến qua EF Core.
  - Chữ ký `Task SaveTripChangesAsync(CancellationToken ct)`.
  - Lời gọi trong thân hàm `_context.SaveChangesAsync`, `_context.ChangeTracker.Clear`.

### `Program.cs`

[Mở file nguồn](../src/TripService/Program.cs)

Nối xác thực, SQL Server, Redis, SignalR, kho chuyến, HTTP client xác minh giá và nguồn tiền, consumer Kafka và các worker outbox/deadline. HTTP client nguồn tiền dùng `Downstream:PaymentService`, mặc định local là `http://localhost:5114` và dịch vụ Compose dùng `http://payment-service:8080`.

**Hàm và handler**

- **`RetryTripConcurrency`** (dòng 163). Khai báo điều kiện thử lại khi consumer gặp xung đột cập nhật chuyến.
  - Chữ ký `void RetryTripConcurrency(IRetryConfigurator retry)`.
  - Lời gọi trong thân hàm `retry.Handle<DbUpdateConcurrencyException>`, `retry.Immediate`.
- **`MapHub<TripHub> "/hubs/trips"`** (dòng 195). Mở hub realtime có yêu cầu xác thực và đóng kết nối khi xác thực hết hạn.
  - Biểu thức `options.CloseOnAuthenticationExpiration = true`.
- **`MapGet "/"`** (dòng 197). Trả HTTP 200 kèm tên service và trạng thái Running.
  - Biểu thức `Results.Ok(new { Service = "TripService", Status = "Running" })`.

Các điểm đăng ký trực tiếp `builder.Services.AddSwiftRideAuthentication` (dòng 19), `builder.Services.AddOpenTelemetry` (dòng 28), `builder.Services.AddOpenApi` (dòng 49), `builder.Services.AddStackExchangeRedisCache` (dòng 54), `builder.Services.AddDbContext<TripDbContext>` (dòng 75), `builder.Services.AddScoped<TripRepository>` (dòng 79), `builder.Services.AddScoped<CachedTripRepository>` (dòng 80), `builder.Services.AddScoped<ITripReader>` (dòng 82), `builder.Services.AddScoped<ITripWriter>` (dòng 85), `builder.Services.AddSingleton` (dòng 88), `builder.Services.AddHttpContextAccessor` (dòng 89), `builder.Services.AddHttpClient<ITripQuoteClient, TripQuoteClient>` (dòng 90), `builder.Services.AddHttpClient<ITripPaymentSourceClient, TripPaymentSourceClient>` (dòng 96), `builder.Services.AddScoped<TripAppService>` (dòng 102), `builder.Services.AddScoped<ITripAppService>` (dòng 103), `builder.Services.AddSwiftRideKafka` (dòng 105), `builder.Services.AddHostedService<OutboxPublisherService>` (dòng 170), `builder.Services.AddHostedService<MatchingDeadlineService>` (dòng 171), `app.UseHttpsRedirection` (dòng 190), `app.UseAuthentication` (dòng 191), `app.UseAuthorization` (dòng 192), `app.MapHub<TripHub>` (dòng 195), `app.MapGet` (dòng 197), `app.MapTripEndpoints` (dòng 198).

### `Properties/launchSettings.json`

[Mở file nguồn](../src/TripService/Properties/launchSettings.json)

Profile chạy local cho IDE hoặc dotnet run, gồm URL và biến môi trường.

- `$schema`
- `profiles`
- `http`
- `commandName`
- `dotnetRunMessages`
- `launchBrowser`
- `applicationUrl`
- `environmentVariables`
- `ASPNETCORE_ENVIRONMENT`
- `https`

### `TripService.csproj`

[Mở file nguồn](../src/TripService/TripService.csproj)

Cấu hình biên dịch và các phụ thuộc của project.

- SDK `Microsoft.NET.Sdk.Web`, framework `net10.0`.
- Gói NuGet `Microsoft.AspNetCore.SignalR.StackExchangeRedis` phiên bản `10.0.15`.
- Gói NuGet `Microsoft.Extensions.Caching.StackExchangeRedis` phiên bản `10.0.14`.
- Gói NuGet `MassTransit.EntityFrameworkCore` phiên bản `8.5.12`.
- Gói NuGet `Microsoft.AspNetCore.OpenApi` phiên bản `10.0.12`.
- Gói NuGet `Microsoft.EntityFrameworkCore.Design` phiên bản `10.0.12`.
- Gói NuGet `Microsoft.EntityFrameworkCore.SqlServer` phiên bản `10.0.12`.
- Gói NuGet `System.Security.Cryptography.Pkcs` phiên bản `10.0.13`.
- Gói NuGet `OpenTelemetry.Extensions.Hosting` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Instrumentation.AspNetCore` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Instrumentation.Http` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Exporter.Console` phiên bản `1.21.0`.
- Gói NuGet `OpenTelemetry.Exporter.OpenTelemetryProtocol` phiên bản `1.21.0`.
- Project tham chiếu `../Shared.Contracts/Shared.Contracts.csproj`.
- Project tham chiếu `../Shared.Security/Shared.Security.csproj`.
- Project tham chiếu `../Shared.Messaging/Shared.Messaging.csproj`.

### `TripService.http`

[Mở file nguồn](../src/TripService/TripService.http)

Mẫu gọi HTTP để chạy từ IDE. Biến đầu file thiết lập địa chỉ service. Các request minh họa thao tác sau.

- `GET {{TripService_HostAddress}}/weatherforecast/`

### `appsettings.Development.json`

[Mở file nguồn](../src/TripService/appsettings.Development.json)

Cấu hình ghi đè khi chạy trong môi trường Development.

- `Logging` gồm `LogLevel`.

### `appsettings.json`

[Mở file nguồn](../src/TripService/appsettings.json)

Thiết lập nền cho service, đọc từ cấu hình ASP.NET Core.

- `Logging` gồm `LogLevel`.
- `AllowedHosts`.
- `ConnectionStrings` gồm `Redis`.
