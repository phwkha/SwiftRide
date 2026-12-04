# Xem Kafka khi kiểm thử SwiftRide

Chạy các lệnh dưới đây từ thư mục gốc của SwiftRide khi Docker Compose đang chạy. Service Kafka tên `kafka`, container tên `swiftride-kafka` và địa chỉ broker trong mạng Docker là `kafka:29092`. [Cấu hình Docker Compose](../docker-compose.yml)

## Log container Kafka

Xem 100 dòng gần nhất kèm thời gian.

```bash
docker compose logs --tail=100 --timestamps kafka
```

Mở một terminal để theo dõi log trực tiếp, rồi chạy ca kiểm thử trong Postman. Bấm `Ctrl+C` để dừng theo dõi.

```bash
docker compose logs --follow --tail=50 --timestamps kafka
```

Xem lại log trong 10 phút gần nhất hoặc đọc log theo tên container.

```bash
docker compose logs --since=10m --timestamps kafka
docker logs --follow --tail=50 --timestamps swiftride-kafka
```

Log container ghi trạng thái của broker và các lỗi Kafka. Để xem nội dung sự kiện SwiftRide, mở consumer bên trong container như dưới đây.

## Xem topic và sự kiện khi chạy Postman

Liệt kê các topic hiện có.

```bash
docker compose exec -T kafka /opt/kafka/bin/kafka-topics.sh \
  --bootstrap-server kafka:29092 --list
```

Mở lệnh sau trước khi chạy chuyến Wallet hoặc MoMo giả lập. Khi thanh toán thành công, consumer đọc sự kiện mới trong `swiftride.payment.settled.v1` và in cả key lẫn nội dung. Đối chiếu `paymentMethod` với lựa chọn của Rider ở bước chốt giá. Bấm `Ctrl+C` để thoát.

```bash
docker compose exec -T kafka /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server kafka:29092 \
  --topic swiftride.payment.settled.v1 \
  --property print.key=true
```

Nếu đã chạy test xong, đọc tối đa 5 sự kiện từ đầu phần dữ liệu còn lưu của topic. Nếu topic có ít hơn 5 sự kiện, bấm `Ctrl+C` khi đã xem xong.

```bash
docker compose exec -T kafka /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server kafka:29092 \
  --topic swiftride.payment.settled.v1 \
  --from-beginning --max-messages 5 --property print.key=true
```

Đổi giá trị `--topic` theo bước cần kiểm tra. Đối chiếu key của sự kiện nghiệp vụ với `tripId` trong Postman. [Danh sách topic](../src/Shared.Messaging/KafkaTopics.cs)

| Bước kiểm thử | Topic |
|---|---|
| Rider chốt báo giá và yêu cầu ghép tài xế | `swiftride.trip.requested.v1` |
| Driver trả khách | `swiftride.trip.dropped-off.v1` |
| Thanh toán thành công | `swiftride.payment.settled.v1` |
| Thanh toán thất bại | `swiftride.payment.failed.v1` |
| Chuyến hoàn tất | `swiftride.trip.completed.v1` |
| Consumer gặp lỗi sau khi xử lý | `swiftride.consumer-failures.v1` |

## Kiểm tra consumer group

Xem cột `LAG` để biết số message mà consumer group còn phải đọc theo từng partition. Nếu cần đối chiếu ở phía ứng dụng, xem thêm log TripService, MatchingService và PaymentService trong cùng khoảng thời gian. [Hướng dẫn kiểm thử API](API_TESTING_GUIDE.md#kiểm-tra-kafka)

```bash
docker compose exec -T kafka /opt/kafka/bin/kafka-consumer-groups.sh \
  --bootstrap-server kafka:29092 --describe --all-groups

docker compose logs --since=10m --timestamps trip-service matching-service payment-service
```
