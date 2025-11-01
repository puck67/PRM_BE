# EV Service Center Backend API

Backend API cho ứng dụng quản lý trung tâm sửa chữa xe điện, được xây dựng với .NET Core và Clean Architecture.

## Kiến trúc

Dự án sử dụng Clean Architecture với 5 layers:

- **EVServiceCenter.Api** - REST API controllers, SignalR hubs
- **EVServiceCenter.Application** - Business logic, services, DTOs
- **EVServiceCenter.Domain** - Domain entities, interfaces
- **EVServiceCenter.Infrastructure** - Data access, external services
- **EVServiceCenter.Tests** - Unit và Integration tests

## Công nghệ

- .NET Core 8.0
- Entity Framework Core
- SQL Server (Azure)
- JWT Authentication
- SignalR (Real-time)
- Cloudinary (Image storage)
- PayOS (Payment gateway)

## Cài đặt

### 1. Clone repository

```bash
git clone https://github.com/puck67/PRM_BE.git
cd PRM_BE
```

### 2. Cấu hình appsettings

Tạo file `appsettings.Development.json` hoặc cập nhật placeholders trong file hiện tại:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Your_SQL_Server_Connection_String"
  },
  "JWT": {
    "SecretKey": "Your_JWT_Secret_Key_Min_32_Characters"
  },
  "Email": {
    "User": "your-email@gmail.com",
    "Password": "your-app-password"
  },
  "Google": {
    "ClientId": "your-google-client-id",
    "ClientSecret": "your-google-client-secret"
  },
  "Cloudinary": {
    "CloudName": "your-cloud-name",
    "ApiKey": "your-api-key",
    "ApiSecret": "your-api-secret"
  },
  "PayOS": {
    "ClientId": "your-payos-client-id",
    "ApiKey": "your-payos-api-key",
    "ChecksumKey": "your-payos-checksum-key"
  }
}
```

### 3. Restore packages

```bash
dotnet restore
```

### 4. Update database

```bash
cd src/EVServiceCenter.Api
dotnet ef database update
```

### 5. Run application

```bash
dotnet run
```

API sẽ chạy tại: `https://localhost:5001`

## API Documentation

Swagger UI: `https://localhost:5001/swagger`

## Features

- Authentication & Authorization (JWT, Google OAuth)
- Booking management với real-time availability
- Service center management
- Vehicle management
- Technician scheduling
- Payment integration (PayOS)
- Email notifications
- Real-time chat (SignalR)
- Maintenance reminders
- Promotion system

## Testing

```bash
dotnet test
```

## Database

Xem script SQL trong thư mục `Documentation/db.sql`

## License

Private - Team 05 SWP391 Spring 2025
